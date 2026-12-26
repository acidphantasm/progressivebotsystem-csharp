const viewers = new WeakMap();
const scenes = new Map();
const pendingRequests = new WeakMap();
const previewUrl = "/acidphantasm-progressivebotsystem/preview";
let cachedBytes = 0;
const cacheLimit = 48 * 1024 * 1024;

function unpack(value, Type) {
    if (Uint8Array.fromBase64) return new Type(Uint8Array.fromBase64(value).buffer);
    const binary = atob(value);
    const result = new Uint8Array(binary.length);
    for (let i = 0; i < binary.length; i++) result[i] = binary.charCodeAt(i);
    return new Type(result.buffer);
}

function compose(a, b) {
    return Array.from({ length: 12 }, (_, i) => {
        const r = i & ~3, c = i % 4;
        return a[r]*b[c] + a[r+1]*b[c+4] + a[r+2]*b[c+8] + (c === 3 ? a[r+3] : 0);
    });
}

function shader(gl, type, source) {
    const handle = gl.createShader(type);
    gl.shaderSource(handle, source);
    gl.compileShader(handle);
    if (!gl.getShaderParameter(handle, gl.COMPILE_STATUS)) throw Error(gl.getShaderInfoLog(handle));
    return handle;
}

// WebGL 2 does not require desktop block compression on every GPU.
function unpackDxt(image, data) {
    const rgb = word => [Math.round((word >>> 11)*255/31), Math.round(((word >>> 5) & 63)*255/63),
        Math.round((word & 31)*255/31)];
    const pixels = new Uint8Array(image.width * image.height * 4);
    let offset = 0;
    for (let y = 0; y < image.height; y += 4) {
        for (let x = 0; x < image.width; x += 4) {
            if (image.format === 12) offset += 8;
            const a = data[offset] | data[offset+1] << 8, b = data[offset+2] | data[offset+3] << 8;
            const first = rgb(a), second = rgb(b);
            const colors = [first, second];
            if (a > b || image.format === 12) {
                colors.push(first.map((v,i) => (2*v + second[i])/3), second.map((v,i) => (2*v + first[i])/3));
            } else {
                colors.push(first.map((v,i) => (v + second[i])/2), [0,0,0]);
            }
            for (let dy = 0; dy < 4 && y+dy < image.height; dy++) {
                for (let dx = 0; dx < 4 && x+dx < image.width; dx++) {
                    const index = (data[offset+4+dy] >>> (2*dx)) & 3;
                    const dest = ((y+dy)*image.width + x+dx)*4;
                    pixels.set(colors[index], dest);
                    pixels[dest+3] = 255;
                }
            }
            offset += 8;
        }
    }
    return pixels;
}

export function release(canvas) {
    pendingRequests.get(canvas)?.abort();
    viewers.get(canvas)?.();
}

export async function getPreviewAvailability() {
    const response = await fetch(previewUrl, { cache: "no-store", redirect: "error" });
    return response.status;
}

export async function render(canvas, key, firearmsOnly) {
    if (!canvas?.isConnected) return null;
    const request = new AbortController();
    pendingRequests.set(canvas, request);
    const dialog = canvas.closest(".apbs-log-details");
    const cancelOnNavigation = event => {
        if (event.target.closest("[data-preview-navigation]:not(:disabled)")) release(canvas);
    };
    dialog?.addEventListener("click", cancelOnNavigation, true);
    // Blazor may already have removed the element before its disposal call reaches JS.
    const observer = new MutationObserver(() => {
        if (!canvas.isConnected) release(canvas);
    });
    observer.observe(document.body, { childList: true, subtree: true });
    try {
        const entry = scenes.get(key);
        if (entry) {
            scenes.delete(key);
            scenes.set(key, entry);
            return await drawScene(canvas, entry.scene, firearmsOnly, request.signal);
        }

        const response = await fetch(previewUrl + "/" + encodeURIComponent(key), { signal: request.signal, redirect: "error" });
        if (!response.ok) throw Error("Could not load preview (" + response.status + ").");
        const bytes = await new Response(response.body.pipeThrough(new DecompressionStream("gzip"))).arrayBuffer();
        request.signal.throwIfAborted();
        if (!canvas.isConnected) return [];
        const scene = JSON.parse(new TextDecoder().decode(bytes));
        const missing = await drawScene(canvas, scene, firearmsOnly, request.signal);
        request.signal.throwIfAborted();
        if (bytes.byteLength <= cacheLimit) {
            if (scenes.has(key)) cachedBytes -= scenes.get(key).size;
            scenes.set(key, { scene, size: bytes.byteLength });
            cachedBytes += bytes.byteLength;
            while (cachedBytes > cacheLimit) {
                const [old, entry] = scenes.entries().next().value;
                scenes.delete(old);
                cachedBytes -= entry.size;
            }
        }
        return missing;
    } catch (error) {
        if (request.signal.aborted) return null;
        throw error;
    } finally {
        dialog?.removeEventListener("click", cancelOnNavigation, true);
        observer.disconnect();
        pendingRequests.delete(canvas);
    }
}

async function drawScene(canvas, scene, firearmsOnly, signal) {
    let lastYield = performance.now();
    async function yieldToNavigation() {
        await new Promise(resolve => setTimeout(resolve, 0));
        signal.throwIfAborted();
        lastYield = performance.now();
    }
    await yieldToNavigation();
    if (!canvas.isConnected) return [];
    const gl = canvas.getContext("webgl2", { antialias: true });
    if (!gl) throw Error("WebGL 2 is required.");
    const events = new AbortController();
    const dispose = () => {
        if (events.signal.aborted) return;
        events.abort();
        gl.getExtension("WEBGL_lose_context")?.loseContext();
        viewers.delete(canvas);
    };
    viewers.set(canvas, dispose);
    try {
        const program = gl.createProgram();
        const lighting = `
            uniform vec3 center; uniform float radius;
            const vec3 light = normalize(vec3(1.007, .7, .10));
            vec3 lightPosition(vec3 point) {
                vec3 right = normalize(cross(vec3(0,1,0), light));
                vec3 p = (point-center)/(1.85*radius);
                return vec3(dot(p,right), dot(p,cross(light,right)), -dot(p,light));
            }`;
        gl.attachShader(program, shader(gl, gl.VERTEX_SHADER, `#version 300 es
            in vec3 position; in vec2 uv; in vec3 skinNormal; out vec2 tex; out vec3 world; out vec3 smoothNormal;
            ${lighting}
            uniform vec2 angle; uniform vec2 pan; uniform vec2 framing; uniform float zoom; uniform bool shadowPass;
            uniform bool floorPass;
            void main() {
                vec3 p = position - center;
                float x = cos(angle.x)*p.x - sin(angle.x)*p.z;
                float z = sin(angle.x)*p.x + cos(angle.x)*p.z;
                float y = cos(angle.y)*p.y - sin(angle.y)*z;
                gl_Position = shadowPass ? vec4(lightPosition(position),1.) :
                    vec4(vec2(-x,y)*framing*zoom, -(cos(angle.y)*z+sin(angle.y)*p.y)*.5, radius);
                if (floorPass) gl_Position.z=.99*gl_Position.w;
                if (!shadowPass) gl_Position.xy += pan*gl_Position.w;
                tex=uv; world=position; smoothNormal=skinNormal;
            }`));
        gl.attachShader(program, shader(gl, gl.FRAGMENT_SHADER, `#version 300 es
            precision highp float; in vec2 tex; in vec3 world; in vec3 smoothNormal; out vec4 color;
            ${lighting}
            uniform sampler2D diffuse; uniform sampler2D shadowMap;
            uniform bool textured; uniform bool shadowPass; uniform bool floorPass; uniform vec2 angle;
            uniform bool characterFloor;
            void main() {
                if (shadowPass) { color=vec4(1.); return; }
                vec3 projected=lightPosition(world)*.5+.5;
                if (floorPass) {
                    vec2 texel=1./vec2(textureSize(shadowMap,0));
                    float nearestDepth=texture(shadowMap,projected.xy).r;
                    float softness=nearestDepth<1. ? clamp((projected.z-nearestDepth)*12.,1.,4.) : 3.;
                    float shadow=0.;
                    for (int i=-7; i<=7; i++) for (int j=-7; j<=7; j++) {
                        float weight=float((8-abs(i))*(8-abs(j)))/4096.;
                        vec2 sampleUv=projected.xy+vec2(i,j)*texel*softness*3.3;
                        if (any(lessThan(sampleUv,vec2(0.))) || any(greaterThan(sampleUv,vec2(1.)))) continue;
                        float depth=texture(shadowMap,sampleUv).r;
                        shadow += depth<1. && projected.z-.0018>depth ? weight : 0.;
                    }
                    float shadowAlpha=.42*shadow*smoothstep(0.,.12,angle.y);
                    color=vec4(0.,0.,0.,shadowAlpha);
                    if (characterFloor) {
                        float distanceToCenter=length((world-center).xz)/radius;
                        float edge=max(fwidth(distanceToCenter),.001);
                        float disc=1.-smoothstep(.70-edge,.70+edge,distanceToCenter);
                        float rim=smoothstep(.694-edge,.694+edge,distanceToCenter)*disc;
                        float floorAlpha=(.24*disc+.24*rim)*smoothstep(0.,.12,angle.y);
                        vec3 graphite=mix(vec3(.27,.29,.30),vec3(.44,.47,.48),rim);
                        color+=vec4(graphite*floorAlpha,floorAlpha)*(1.-shadowAlpha);
                    }
                    return;
                }
                float shade=0.;
                for (int i=-1; i<=1; i++) for (int j=-1; j<=1; j++) {
                    float depth=texture(shadowMap, projected.xy+vec2(i,j)/1024.).r;
                    shade += projected.z-.0018 > depth ? 1./9. : 0.;
                }
                vec3 n=normalize(dot(smoothNormal,smoothNormal)>.001 ? smoothNormal : cross(dFdx(world),dFdy(world)));
                vec3 eye=vec3(sin(angle.x)*cos(angle.y),sin(angle.y),cos(angle.x)*cos(angle.y));
                if (dot(n,eye)<0.) n=-n;
                float key=max(dot(n,light),0.)*(1.-.78*shade);
                vec3 base=textured?texture(diffuse,tex).rgb:vec3(.42);
                color=vec4(base*(.55+1.12*key),1.);
            }`));
        gl.linkProgram(program);
        if (!gl.getProgramParameter(program, gl.LINK_STATUS)) throw Error(gl.getProgramInfoLog(program));
        gl.useProgram(program);
        const textures = new Map();
        const unavailable = new Set();
        const s3tc = gl.getExtension("WEBGL_compressed_texture_s3tc");
        const bptc = gl.getExtension("EXT_texture_compression_bptc");
        for (const [key, image] of Object.entries(scene.textures)) {
            if (performance.now()-lastYield > 12) await yieldToNavigation();
            const texture = gl.createTexture();
            gl.bindTexture(gl.TEXTURE_2D, texture);
            const data = unpack(image.data, Uint8Array);
            const format = { 10: s3tc?.COMPRESSED_RGBA_S3TC_DXT1_EXT, 12: s3tc?.COMPRESSED_RGBA_S3TC_DXT5_EXT,
                25: bptc?.COMPRESSED_RGBA_BPTC_UNORM_EXT }[image.format];
            if (format) {
                gl.compressedTexImage2D(gl.TEXTURE_2D, 0, format, image.width, image.height, 0, data);
            } else if (image.format === 3 || image.format === 4) {
                const layout = image.format === 3 ? gl.RGB : gl.RGBA;
                gl.pixelStorei(gl.UNPACK_ALIGNMENT, 1);
                gl.texImage2D(gl.TEXTURE_2D, 0, layout, image.width, image.height, 0, layout, gl.UNSIGNED_BYTE, data);
            } else if (image.format === 10 || image.format === 12) {
                gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, image.width, image.height, 0, gl.RGBA,
                    gl.UNSIGNED_BYTE, unpackDxt(image, data));
            } else {
                gl.deleteTexture(texture);
                unavailable.add(key);
                continue;
            }
            gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
            textures.set(key, texture);
        }
        const groups = [];
        const low = [Infinity, Infinity, Infinity], high = low.map(() => -Infinity);
        function buffer(target, data) {
            const handle = gl.createBuffer();
            gl.bindBuffer(target, handle);
            gl.bufferData(target, data, gl.STATIC_DRAW);
            return handle;
        }
        function attribute(name, data, size, type = gl.FLOAT, normalized = false) {
            const location = gl.getAttribLocation(program, name);
            buffer(gl.ARRAY_BUFFER, data);
            gl.enableVertexAttribArray(location);
            gl.vertexAttribPointer(location, size, type, normalized, 0, 0);
        }
        for (const panel of scene.panels) {
            for (const entry of panel.instances) {
                for (const mesh of scene.models[entry.model]) {
                    if (performance.now()-lastYield > 12) await yieldToNavigation();
                    const packed = unpack(mesh.positions, Uint16Array);
                    const vertices = new Float32Array(packed.length);
                    const m = compose(entry.matrix, mesh.matrix);
                    for (let i = 0; i < vertices.length; i += 3) {
                        if ((i & 4095) === 0 && performance.now()-lastYield > 12) await yieldToNavigation();
                        const x = mesh.origin[0] + packed[i]*mesh.step[0];
                        const y = mesh.origin[1] + packed[i+1]*mesh.step[1];
                        const z = mesh.origin[2] + packed[i+2]*mesh.step[2];
                        for (let axis = 0; axis < 3; axis++) {
                            const r = axis * 4;
                            const v = m[r]*x + m[r+1]*y + m[r+2]*z + m[r+3];
                            vertices[i+axis] = v;
                            low[axis] = Math.min(low[axis], v);
                            high[axis] = Math.max(high[axis], v);
                        }
                    }
                    const vao = gl.createVertexArray();
                    gl.bindVertexArray(vao);
                    attribute("position", vertices, 3);
                    if (mesh.normals) attribute("skinNormal", unpack(mesh.normals, Int8Array), 3, gl.BYTE, true);
                    if (mesh.uv) attribute("uv", unpack(mesh.uv, Uint16Array), 2, gl.HALF_FLOAT);
                    for (const group of mesh.groups) {
                        const indices = unpack(group.indices, group.shortIndices ? Uint16Array : Uint32Array);
                        groups.push({ vao, index: buffer(gl.ELEMENT_ARRAY_BUFFER, indices),
                            count: indices.length, type: group.shortIndices ? gl.UNSIGNED_SHORT : gl.UNSIGNED_INT,
                            texture: mesh.uv && textures.get(group.texture) });
                    }
                }
            }
        }
        if (!groups.length) throw Error("No drawable client models were found for this bot.");
        gl.uniform3fv(gl.getUniformLocation(program, "center"), low.map((n,i) => (n+high[i])/2));
        const [width, height, depth] = high.map((value, axis) => value-low[axis]);
        const radius = Math.max(height, Math.hypot(width, depth)*.75)*.55;
        gl.uniform1f(gl.getUniformLocation(program, "radius"), radius);
        gl.enable(gl.DEPTH_TEST);
        gl.clearColor(0,0,0,0);
        gl.uniform1i(gl.getUniformLocation(program, "characterFloor"), !firearmsOnly);
        let yaw = .35, pitch = .16, zoom = 1;
        const aspect = canvas.width/canvas.height;
        let framing = 1;
        if (firearmsOnly) {
            yaw = (depth > width ? Math.PI/2 : 0) - .48;
            pitch = .36;
            const projectedWidth = Math.abs(Math.cos(yaw))*width + Math.abs(Math.sin(yaw))*depth;
            const projectedDepth = Math.abs(Math.sin(yaw))*width + Math.abs(Math.cos(yaw))*depth;
            const projectedHeight = Math.cos(pitch)*height + Math.sin(pitch)*projectedDepth;
            const fill = scene.panels[0]?.slot === "Holster" ? .98 : .90;
            framing = 2*radius*fill/Math.max(projectedWidth/aspect, projectedHeight);
        }
        gl.uniform2f(gl.getUniformLocation(program, "framing"), framing/aspect, framing);
        let panX = 0, panY = 0;
        const pan = gl.getUniformLocation(program, "pan");
        const angles = gl.getUniformLocation(program, "angle"), textured = gl.getUniformLocation(program, "textured");
        function drawGroups() {
            for (const group of groups) {
                gl.bindVertexArray(group.vao);
                gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, group.index);
                gl.bindTexture(gl.TEXTURE_2D, group.texture || null);
                gl.uniform1i(textured, Boolean(group.texture));
                gl.drawElements(gl.TRIANGLES, group.count, group.type, 0);
            }
        }
        const depthMap = gl.createTexture();
        gl.bindTexture(gl.TEXTURE_2D, depthMap);
        gl.texStorage2D(gl.TEXTURE_2D, 1, gl.DEPTH_COMPONENT24, 1024, 1024);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.NEAREST);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.NEAREST);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
        const framebuffer = gl.createFramebuffer();
        gl.bindFramebuffer(gl.FRAMEBUFFER, framebuffer);
        gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.TEXTURE_2D, depthMap, 0);
        gl.drawBuffers([gl.NONE]);
        gl.readBuffer(gl.NONE);
        if (gl.checkFramebufferStatus(gl.FRAMEBUFFER) !== gl.FRAMEBUFFER_COMPLETE) throw Error("Could not create the preview shadow map.");
        const shadowPass = gl.getUniformLocation(program, "shadowPass");
        gl.uniform1i(gl.getUniformLocation(program, "shadowMap"), 1);
        gl.uniform1i(shadowPass, true);
        gl.viewport(0, 0, 1024, 1024);
        gl.clear(gl.DEPTH_BUFFER_BIT);
        drawGroups();
        gl.bindFramebuffer(gl.FRAMEBUFFER, null);
        gl.deleteFramebuffer(framebuffer);
        gl.uniform1i(shadowPass, false);
        gl.activeTexture(gl.TEXTURE1);
        gl.bindTexture(gl.TEXTURE_2D, depthMap);
        gl.activeTexture(gl.TEXTURE0);
        gl.viewport(0, 0, canvas.width, canvas.height);
        const floor = gl.createVertexArray();
        gl.bindVertexArray(floor);
        const size = Math.max(...high.map((v,i) => v-low[i]))*2;
        const clearance = firearmsOnly ? radius*.16 : .002;
        const x = (low[0]+high[0])/2, y = low[1]-clearance, z = (low[2]+high[2])/2;
        attribute("position", new Float32Array([x-size,y,z-size, x+size,y,z-size, x-size,y,z+size, x+size,y,z+size]), 3);
        const floorPass = gl.getUniformLocation(program, "floorPass");
        function draw() {
            if (!firearmsOnly) {
                const stage = canvas.parentElement;
                const width = stage.clientWidth, height = stage.clientHeight;
                if (width && height) {
                    if (canvas.width !== width) canvas.width = width;
                    if (canvas.height !== height) canvas.height = height;
                    gl.viewport(0, 0, width, height);
                    gl.uniform2f(gl.getUniformLocation(program, "framing"), height/width, 1);
                }
            }
            pitch = Math.max(-.9, Math.min(.9, pitch));
            zoom = Math.max(.65, Math.min(3, zoom));
            gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
            gl.uniform2f(angles, yaw, pitch);
            gl.uniform2f(pan, panX, panY);
            gl.uniform1f(gl.getUniformLocation(program, "zoom"), zoom);
            if (pitch > 0) {
                gl.bindVertexArray(floor);
                gl.uniform1i(floorPass, true);
                gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4);
                gl.uniform1i(floorPass, false);
            }
            drawGroups();
        }
        const options = { signal: events.signal };
        if (!firearmsOnly) {
            const resize = new ResizeObserver(() => {
                if (!events.signal.aborted && canvas.isConnected) draw();
            });
            resize.observe(canvas.parentElement);
            events.signal.addEventListener("abort", () => resize.disconnect(), { once: true });
        }
        canvas.addEventListener("wheel", e => {
            e.preventDefault();
            const units = e.deltaMode === 1 ? 16 : e.deltaMode === 2 ? canvas.clientHeight : 1;
            zoom *= Math.exp(-e.deltaY*units*.0016);
            draw();
        }, { ...options, passive: false });
        canvas.addEventListener("contextmenu", e => e.preventDefault(), options);
        canvas.addEventListener("pointerdown", e => {
            if (e.button === 0 || e.button === 2) canvas.setPointerCapture(e.pointerId);
        }, options);
        canvas.addEventListener("pointermove", e => {
            if (!canvas.hasPointerCapture(e.pointerId)) return;
            const bounds = canvas.getBoundingClientRect();
            if (e.clientX < bounds.left || e.clientX >= bounds.right || e.clientY < bounds.top || e.clientY >= bounds.bottom) {
                canvas.releasePointerCapture(e.pointerId);
                return;
            }
            if (e.buttons & 2) {
                const scale = Math.min(canvas.clientWidth/canvas.width, canvas.clientHeight/canvas.height);
                if (!scale) return;
                panX += 2*e.movementX/(canvas.width*scale);
                panY -= 2*e.movementY/(canvas.height*scale);
            } else if (e.buttons & 1) {
                yaw += e.movementX * .012;
                pitch += e.movementY * .007;
            } else {
                return;
            }
            draw();
        }, options);
        canvas.addEventListener("keydown", e => {
            if (["+", "=", "-", "0"].includes(e.key)) {
                e.preventDefault();
                zoom = e.key === "0" ? 1 : zoom * (e.key === "-" ? 1/1.18 : 1.18);
                if (e.key === "0") panX = panY = 0;
                draw();
                return;
            }
            if (!["ArrowLeft","ArrowRight","ArrowUp","ArrowDown"].includes(e.key)) return;
            e.preventDefault();
            yaw += e.key === "ArrowRight" ? .12 : e.key === "ArrowLeft" ? -.12 : 0;
            pitch += e.key === "ArrowUp" ? .08 : e.key === "ArrowDown" ? -.08 : 0;
            draw();
        }, options);
        await yieldToNavigation();
        draw();
        const missing = scene.panels.flatMap(p => p.missing);
        for (const panel of scene.panels) {
            if (panel.instances.some(entry => scene.models[entry.model].some(mesh =>
                mesh.groups.some(group => unavailable.has(group.texture))))) {
                missing.push(panel.name + " (GPU texture format unavailable)");
            }
        }
        return missing;
    } catch (error) {
        dispose();
        throw error;
    }
}
