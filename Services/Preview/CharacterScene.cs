using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace ProgressiveBotSystem.Services.Preview;

internal sealed partial class CharacterScene(ClientBundles bundles, IReadOnlyList<PreviewItem> items, CancellationToken token)
{
    private static readonly Matrix4x4 _socketBasis = Matrix4x4.CreateRotationX(MathF.PI / 2);
    private static readonly Regex _hiddenMesh = MyRegex();
    private readonly HashSet<string> _fixedModels = [];
    private readonly Dictionary<string, Model> _models = [];
    private readonly Dictionary<string, SceneTexture> _textures = [];
    private bool _bodyIncludesHands;
    private Dictionary<string, Matrix4x4> _bones = [];
    private Matrix4x4 _headBasis;
    private PreviewItem? _heldItem;
    private Matrix4x4? _heldPose;

    private string? ResolveMaterialTexture(UnityAssets source, Field material, string key)
    {
        if (material.PathId == 0)
        {
            return null;
        }
        var (file, data) = bundles.Resolve(source, material, key, token);
        foreach (var binding in data["m_SavedProperties"]["m_TexEnvs"].Items)
        {
            var pointer = binding["second"]["m_Texture"];
            if (binding["first"].Text is not ("_MainTex" or "_BaseMap" or "_BaseColorMap") || pointer.PathId == 0)
            {
                continue;
            }
            var (owner, texture) = bundles.Resolve(file, pointer, key, token);
            var id = owner.Name + pointer.PathId;
            if (_textures.ContainsKey(id))
            {
                return id;
            }
            var format = texture["m_TextureFormat"].Int;
            var width = texture["m_Width"].Int;
            var height = texture["m_Height"].Int;
            var bytes = ClientBundles.Resource(owner, texture["m_StreamData"], texture["image data"].Bytes);
            int Size()
            {
                return format switch
                {
                    10 => (width + 3) / 4 * ((height + 3) / 4) * 8,
                    12 or 25 => (width + 3) / 4 * ((height + 3) / 4) * 16,
                    3 => width * height * 3,
                    4 => width * height * 4,
                    _ => throw new InvalidDataException($"Unsupported client texture format {format}."),
                };
            }
            int offset = 0,
                mips = texture["m_MipCount"].Int;
            var limit =
                key.Contains("/items/mods/", StringComparison.OrdinalIgnoreCase) ? 128
                : key.Contains("/characters/") || key.Contains("/equipment/") ? 512
                : 256;
            while (Math.Max(width, height) > limit && mips-- > 1)
            {
                offset += Size();
                width = Math.Max(1, width / 2);
                height = Math.Max(1, height / 2);
            }
            _textures[id] = new SceneTexture(format, width, height, bytes.AsSpan(offset, Size()).ToArray());
            return id;
        }
        return null;
    }

    private string GetModelKey(string bundle, bool fold)
    {
        return fold && !_fixedModels.Contains(bundle) ? bundle + "#folded" : bundle;
    }

    private (Dictionary<long, Field> WornMeshes, HashSet<long> Hidden, bool Foldable) ReadMeshVisibility(
        UnityAssets file,
        Hierarchy hierarchy,
        Dictionary<long, Field> components,
        bool armor,
        bool vest,
        bool fold
    )
    {
        var wornMeshes = new Dictionary<long, Field>();
        var hidden = new HashSet<long>();
        var foldable = false;
        var wornVariant =
            armor && vest ? "ArmorVest"
            : armor ? "Armor"
            : vest ? "Vest"
            : "Body";
        foreach (var component in components.Values)
        {
            var script = component["m_Script"];
            if (
                component["Mode"] != Field.Empty
                && script["m_FileID"].Int == 0
                && file.Objects.TryGetValue(script.PathId, out var definition)
                && definition.Read(token)["m_ClassName"].Text == "AutoFoldableSight"
            )
            {
                foldable = true;
                if (component["Mode"].Int != (fold ? 1 : 0))
                {
                    hidden.Add(hierarchy._owners[component["m_GameObject"].PathId]);
                }
            }
            var modes = component["_scopeModeInfos"].Items;
            if (modes.Length > 1)
            {
                var selected = (modes.FirstOrDefault(m => m["OpticSight"].PathId != 0) ?? modes[0])["ModeGameObject"].PathId;
                foreach (var mode in modes)
                {
                    var owner = mode["ModeGameObject"].PathId;
                    if (owner != selected && hierarchy._owners.TryGetValue(owner, out var node))
                    {
                        hidden.Add(node);
                    }
                }
            }
            if (components.TryGetValue(component["Skin"].PathId, out var skin) && skin["_skinnedMeshRenderer"].PathId != 0)
            {
                var data = component["Data"];
                var mesh = data[wornVariant].PathId != 0 ? data[wornVariant] : data["Body"];
                if (mesh.PathId != 0)
                {
                    wornMeshes[skin["_skinnedMeshRenderer"].PathId] = mesh;
                }
            }
        }
        return (wornMeshes, hidden, foldable);
    }

    private Model LoadModel(string key, bool fold = false)
    {
        var modelKey = GetModelKey(key, fold);
        if (_models.TryGetValue(modelKey, out var cached))
        {
            return cached;
        }
        token.ThrowIfCancellationRequested();
        return ReadModel(bundles.Open(key, token), key, fold);
    }

    private Model ReadModel(UnityAssets file, string key, bool fold, long? prefabOwner = null)
    {
        var hierarchy = new Hierarchy(file, token);
        var prefabRoot = prefabOwner.HasValue ? hierarchy._owners[prefabOwner.Value] : (long?)null;
        var components = file.Objects.Values.Where(o => o.Class == 114).ToDictionary(o => o.Id, o => o.Read(token));
        var armor = items.Any(p => p.Slot == "ArmorVest");
        var vest = items.Any(p => p.Slot == "TacticalVest");
        var (wornMeshes, hidden, foldable) = ReadMeshVisibility(file, hierarchy, components, armor, vest, fold);
        var parts = file
            .Objects.Values.Where(o => o.Class is 33 or 137)
            .Select(o => (o.Id, Part: o.Read(token)))
            .Where(p => p.Part["m_Mesh"].PathId != 0 || wornMeshes.ContainsKey(p.Id))
            .Select(p => (p.Id, p.Part, Node: hierarchy._owners[p.Part["m_GameObject"].PathId]))
            .Where(p => prefabRoot is null || hierarchy.IsUnder(p.Node, prefabRoot.Value))
            .Where(p => !hierarchy._names[p.Node].Contains("collider", StringComparison.OrdinalIgnoreCase))
            .Where(p => !hidden.Any(ancestor => hierarchy.IsUnder(p.Node, ancestor)))
            .Where(p => !_hiddenMesh.IsMatch(hierarchy._names[p.Node]))
            .GroupBy(p => hierarchy._roots[p.Node])
            .OrderBy(g => hierarchy._names[g.Key].Contains("simple", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(g => hierarchy._names[g.Key].EndsWith("_model.generated", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(g => g.Count())
            .FirstOrDefault();
        if (parts is null)
        {
            // Some containers keep only effects locally and reference the weapon prefab in another bundle.
            var weapon = components
                .Values.Select(component => component["_weaponObject"])
                .FirstOrDefault(pointer => pointer["m_FileID"].Int > 0);
            if (prefabRoot is null && weapon is not null)
            {
                var (owner, _) = bundles.Resolve(file, weapon, key, token);
                return ReadModel(owner, key, fold, weapon.PathId);
            }
            throw new InvalidDataException("No drawable mesh in the model prefab.");
        }
        var visible = parts.ToList();
        foreach (var branch in new[] { "Skin", "Loot" })
        {
            var matches = visible.Where(p => hierarchy.IsUnder(p.Node, branch)).ToList();
            if (matches.Count > 0)
            {
                visible = matches;
                break;
            }
        }
        var bindings = new Dictionary<long, string[]>();
        var variants = new Dictionary<long, Field>();
        var mount = _socketBasis;
        var variant =
            armor ? "_armor"
            : vest ? "_vest"
            : "";
        var grips = new List<Grip>();
        foreach (var component in components.Values)
        {
            if (component["_bonePaths"].Items.Length > 0)
            {
                bindings[component["_skinnedMeshRenderer"].PathId] = component["_bonePaths"]
                    .Items.Select(p => p.Text.Split('/')[^1])
                    .ToArray();
            }
            if (component[variant].PathId != 0)
            {
                variants[component["_base"].PathId] = component[variant];
            }
            if (
                component["GripType"] != Field.Empty
                && component["GripType"].Int == 0
                && component["Hand"] != Field.Empty
                && hierarchy._owners.TryGetValue(component["m_GameObject"].PathId, out var palm)
                && hierarchy._roots[palm] == parts.Key
            )
            {
                var side = component["Hand"].Int == 0 ? "L" : "R";
                var fingerBones = new Dictionary<string, Matrix4x4> { ["Base Human" + side + "Palm"] = hierarchy._world[palm] };
                foreach (var (node, name) in hierarchy._names)
                {
                    if (name.StartsWith("Base Human" + side + "Digit") && hierarchy.IsUnder(node, palm))
                    {
                        fingerBones[name] = hierarchy._world[node];
                    }
                }
                grips.Add(new Grip(side, fingerBones));
            }
            if (
                component["ModRotation"] != Field.Empty
                && hierarchy._owners.GetValueOrDefault(component["m_GameObject"].PathId) == parts.Key
            )
            {
                var angles = PreviewMesh.Vector(component["ModRotation"]) * (MathF.PI / 180);
                mount =
                    Matrix4x4.CreateScale(PreviewMesh.Vector(component["ModScale"]))
                    * Matrix4x4.CreateFromYawPitchRoll(angles.Y, angles.X, angles.Z)
                    * Matrix4x4.CreateTranslation(PreviewMesh.Vector(component["ModPosition"]));
            }
        }
        var renderers = file.Objects.Values.Where(o => o.Class == 23).Select(o => o.Read(token)).ToLookup(r => r["m_GameObject"].PathId);
        var meshes = new List<SceneMesh>();
        var skinned = false;
        foreach (var (id, part, node) in visible)
        {
            var pointer = wornMeshes.GetValueOrDefault(id, part["m_Mesh"]);
            var external = pointer["m_FileID"].Int;
            if (external > 0 && file.Externals[external - 1].Equals("unity default resources", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var (owner, mesh) = bundles.Resolve(file, variants.GetValueOrDefault(pointer.PathId, pointer), key, token);
            var vertices = ClientBundles.Resource(owner, mesh["m_StreamData"], mesh["m_VertexData"]["m_DataSize"].Bytes);
            var renderer = renderers[part["m_GameObject"].PathId].FirstOrDefault() ?? part;
            var textures = renderer["m_Materials"].Items.Select(m => ResolveMaterialTexture(file, m, key)).ToList();
            var binds = mesh["m_BindPose"].Items;
            Matrix4x4?[] palette = [];
            if (bindings.TryGetValue(id, out var paths))
            {
                if (items.Any(p => p.Slot == "Body" && p.Bundle == key) && paths.Any(p => p.StartsWith("Base HumanRDigit")))
                {
                    _bodyIncludesHands = true;
                }
                palette = paths
                    .Zip(binds, (path, pose) => _bones.TryGetValue(path, out var bone) ? PreviewMesh.Bind(pose) * bone : (Matrix4x4?)null)
                    .ToArray();
                skinned |= palette.Length > 0;
            }
            meshes.Add(PreviewMesh.Decode(mesh, vertices, hierarchy._world[node], palette, textures, token));
        }
        if (meshes.Count == 0)
        {
            throw new InvalidDataException("No drawable mesh.");
        }
        if (!foldable)
        {
            _fixedModels.Add(key);
        }
        return _models[GetModelKey(key, fold)] = new Model(hierarchy.Rig(parts.Key), mount, meshes, skinned, grips);
    }

    private static Matrix4x4 Inverse(Matrix4x4 matrix)
    {
        return Matrix4x4.Invert(matrix, out var inverse) ? inverse : throw new InvalidDataException("Singular rig transform.");
    }

    private void PoseHands(Model model, int index, ILookup<int, (PreviewItem Part, int Index)> children, bool fold)
    {
        if (model.Rig.TryGetValue("Weapon_root", out var origin))
        {
            _heldPose = Inverse(origin) * _bones["Weapon_root_3rd_anim"];
        }
        else if (model.Rig.TryGetValue("Base HumanRPalm", out var palm))
        {
            _heldPose = Inverse(palm) * _bones["Base HumanRPalm"];
        }
        else
        {
            return;
        }
        var targets = new Dictionary<string, (int Priority, Dictionary<string, Matrix4x4> Bones, Matrix4x4 World)>();
        foreach (var side in new[] { "L", "R" })
        {
            if (model.Rig.ContainsKey("Base Human" + side + "Palm"))
            {
                targets[side] = (0, model.Rig, _heldPose.Value);
            }
        }
        void Visit(Model part, int parent, Matrix4x4 world)
        {
            foreach (var grip in part.Grips)
            {
                var priority = items[parent].Slot switch
                {
                    "mod_foregrip" or "mod_pistol_grip" => 3,
                    "mod_handguard" => 2,
                    _ => 1,
                };
                if (!targets.TryGetValue(grip.Side, out var current) || priority > current.Priority)
                {
                    targets[grip.Side] = (priority, grip.Bones, world);
                }
            }
            foreach (var child in children[parent])
            {
                if (!part.Rig.TryGetValue(child.Part.Slot, out var socket))
                {
                    continue;
                }
                Model attachment;
                try
                {
                    attachment = LoadModel(child.Part.Bundle, fold);
                }
                catch (Exception ex) when (!token.IsCancellationRequested && ex is not OutOfMemoryException)
                {
                    // Attach reports unavailable parts in the preview.
                    continue;
                }
                Visit(attachment, child.Index, attachment.Mount * socket * world);
            }
        }
        Visit(model, index, _heldPose.Value);
        var placement = Matrix4x4.Identity;
        if (targets.TryGetValue("R", out var right))
        {
            // The weapon prefab includes its first-person rig offset. Seat its actual trigger hand in the menu pose.
            placement = Inverse(right.Bones["Base HumanRPalm"] * right.World) * _bones["Base HumanRPalm"];
            _heldPose *= placement;
        }
        foreach (var (side, target) in targets)
        {
            FitArm(side, target.Bones, target.World * placement);
        }
    }

    private static Matrix4x4 AimSegment(Vector3 from, Vector3 to)
    {
        var a = Vector3.Normalize(from);
        var b = Vector3.Normalize(to);
        var dot = Math.Clamp(Vector3.Dot(a, b), -1, 1);
        if (dot > .99999f)
        {
            return Matrix4x4.Identity;
        }
        var axis = Vector3.Cross(a, b);
        if (axis.LengthSquared() < 1e-8f)
        {
            axis = Vector3.Cross(a, Math.Abs(a.Y) < .9f ? Vector3.UnitY : Vector3.UnitX);
        }
        return Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(dot));
    }

    private void FitArm(string side, Dictionary<string, Matrix4x4> grip, Matrix4x4 world)
    {
        var prefix = "Base Human" + side;
        var upper = _bones[prefix + "Upperarm"];
        var elbow = _bones[prefix + "Forearm1"].Translation;
        var wrist = _bones[prefix + "Palm"];
        var target = grip[prefix + "Palm"] * world;
        var shoulder = upper.Translation;
        var reach = target.Translation - shoulder;
        var humerus = Vector3.Distance(shoulder, elbow);
        var forearm = Vector3.Distance(elbow, wrist.Translation);
        if (reach.LengthSquared() < 1e-8f || Math.Min(humerus, forearm) < .001f)
        {
            return;
        }

        // Keep the idle elbow bend and both segment lengths while reaching for the authored grip.
        var direction = Vector3.Normalize(reach);
        var bend = elbow - shoulder;
        bend -= direction * Vector3.Dot(bend, direction);
        if (bend.LengthSquared() < 1e-8f)
        {
            return;
        }
        var distance = Math.Clamp(reach.Length(), Math.Abs(humerus - forearm) + .0001f, humerus + forearm - .0001f);
        var along = (humerus * humerus - forearm * forearm + distance * distance) / (2 * distance);
        var joint = shoulder + direction * along + Vector3.Normalize(bend) * MathF.Sqrt(Math.Max(0, humerus * humerus - along * along));
        var hand = shoulder + direction * distance;
        _bones[prefix + "Upperarm"] =
            upper
            * Matrix4x4.CreateTranslation(-shoulder)
            * AimSegment(elbow - shoulder, joint - shoulder)
            * Matrix4x4.CreateTranslation(shoulder);
        var lower =
            Matrix4x4.CreateTranslation(-elbow) * AimSegment(wrist.Translation - elbow, hand - joint) * Matrix4x4.CreateTranslation(joint);
        foreach (var suffix in new[] { "Forearm1", "Forearm2", "Forearm3" })
        {
            _bones[prefix + suffix] *= lower;
        }
        var correction = Matrix4x4.CreateTranslation(hand - target.Translation);
        target *= correction;
        var wristChange = Inverse(wrist) * target;
        foreach (var name in _bones.Keys.Where(n => n.StartsWith(prefix + "Digit")).ToArray())
        {
            _bones[name] = grip.TryGetValue(name, out var finger) ? finger * world * correction : _bones[name] * wristChange;
        }
        _bones[prefix + "Palm"] = target;
    }

    private Matrix4x4 GetPlacement(Model model, string slot)
    {
        if (model.Skinned)
        {
            return Matrix4x4.Identity;
        }
        var anchor = slot switch
        {
            "FirstPrimaryWeapon" => "Weapon_root",
            "SecondPrimaryWeapon" => "weapon_holster1",
            "Holster" => "Base HumanRThigh2",
            "Scabbard" => "Base HumanPelvis",
            "Headwear" or "Eyewear" or "FaceCover" or "Earpiece" => "Base HumanHead",
            "Armband" => "Base HumanLUpperarm",
            "Backpack" => "Base HumanBackpack",
            "TacticalVest" or "ArmorVest" => "Base HumanRibcage",
            _ => null,
        };
        if (anchor is null)
        {
            return Matrix4x4.Identity;
        }
        var bone = _bones[anchor];
        if (slot == _heldItem?.Slot && _heldPose.HasValue)
        {
            return _heldPose.Value;
        }
        if (slot is "SecondPrimaryWeapon" or "Holster" or "Scabbard")
        {
            var min = new Vector3(float.PositiveInfinity);
            var max = new Vector3(float.NegativeInfinity);
            foreach (var mesh in model.Meshes)
            {
                var m = mesh.Matrix;
                var world = new Matrix4x4(m[0], m[4], m[8], 0, m[1], m[5], m[9], 0, m[2], m[6], m[10], 0, m[3], m[7], m[11], 1);
                foreach (var point in MemoryMarshal.Cast<byte, Vector3>(mesh.Positions))
                {
                    var p = Vector3.Transform(point, world);
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
            }
            var offset = slot switch
            {
                "Holster" => new Vector3(.11f, 0, 0),
                "Scabbard" => new Vector3(-.18f, 0, 0),
                _ => new Vector3(0, -.2f, 0),
            };
            return Matrix4x4.CreateTranslation(-(min + max) / 2) * _socketBasis * Matrix4x4.CreateTranslation(bone.Translation + offset);
        }
        return anchor == "Base HumanHead" ? _headBasis * bone : bone;
    }

    internal object Build(bool firearmsOnly = false)
    {
        var children = items.Select((part, index) => (Part: part, Index: index)).ToLookup(x => x.Part.Parent);
        var firearms = children[-1].Where(x => x.Part.Slot is "FirstPrimaryWeapon" or "SecondPrimaryWeapon" or "Holster").ToArray();
        bool HasOptic(int index)
        {
            return items[index].IsOptic || children[index].Any(child => HasOptic(child.Index));
        }
        var scoped = firearms.Where(x => HasOptic(x.Index)).Select(x => x.Index).ToHashSet();
        if (!firearmsOnly)
        {
            var menu = bundles.Open("assets/content/commonprefabs/menuplayer.bundle", token);
            var rest = new Hierarchy(menu, token).Rig(null);
            _headBasis = Matrix4x4.CreateTranslation(rest["Base HumanHead"].Translation) * Inverse(rest["Base HumanHead"]);
            var held = firearms
                .OrderBy(x =>
                    x.Part.Slot switch
                    {
                        "FirstPrimaryWeapon" => 0,
                        "SecondPrimaryWeapon" => 1,
                        _ => 2,
                    }
                )
                .FirstOrDefault();
            _heldItem = held.Part;
            var clip = _heldItem?.Slot switch
            {
                null => "inv_idle_handsdown_lookout_subtle",
                "Holster" => "gui_characterSelection_idle_selected_1h",
                _ => "inv_idle_lookout_subtle",
            };
            _bones = new Hierarchy(menu, token, pose: new MenuIdlePose(menu, clip, token)).Rig(null);

            if (_heldItem is not null)
            {
                var fold = scoped.Contains(held.Index);
                try
                {
                    PoseHands(LoadModel(_heldItem.Bundle, fold), held.Index, children, fold);
                }
                catch (Exception ex) when (!token.IsCancellationRequested && ex is not OutOfMemoryException)
                {
                    /* Attach reports missing models. */
                }
            }
        }
        var panels = new List<Panel>();
        void Attach(Panel panel, PreviewItem part, int index, Matrix4x4 socket, bool fold)
        {
            try
            {
                var model = LoadModel(part.Bundle, fold);
                var matrix =
                    part.Parent >= 0 ? model.Mount * socket
                    : firearmsOnly ? Matrix4x4.Identity
                    : GetPlacement(model, part.Slot);
                panel.Instances.Add(new Instance(GetModelKey(part.Bundle, fold), PreviewMesh.Rows(matrix)));
                foreach (var child in children[index])
                {
                    if (model.Rig.TryGetValue(child.Part.Slot, out var childSocket))
                    {
                        Attach(panel, child.Part, child.Index, childSocket * matrix, fold);
                    }
                    else
                    {
                        panel.Missing.Add(child.Part.Name + " (" + child.Part.Slot + ")");
                    }
                }
            }
            catch (Exception ex) when (!token.IsCancellationRequested && ex is not OutOfMemoryException)
            {
                panel.Missing.Add(part.Name + " (" + ex.Message + ")");
            }
        }
        foreach (var (part, index) in children[-1].OrderByDescending(x => x.Part.Slot == "Body"))
        {
            if (part.Slot == "Hands" && _bodyIncludesHands)
            {
                continue;
            }
            var panel = new Panel(part.Slot, part.Name, [], []);
            Attach(panel, part, index, Matrix4x4.Identity, scoped.Contains(index));
            panels.Add(panel);
        }
        return new
        {
            panels,
            models = _models.ToDictionary(p => p.Key, p => p.Value.Meshes.Select(mesh => PreviewMesh.Pack(mesh, token))),
            textures = _textures,
        };
    }

    [GeneratedRegex("lod[_ ]?[1-9]|shadow|muzzlejet|lightcone|laserbeam", RegexOptions.IgnoreCase, "en-US")]
    private static partial Regex MyRegex();

    private sealed record Grip(string Side, Dictionary<string, Matrix4x4> Bones);

    private sealed record Model(Dictionary<string, Matrix4x4> Rig, Matrix4x4 Mount, List<SceneMesh> Meshes, bool Skinned, List<Grip> Grips);

    private sealed record Instance(string Model, float[] Matrix);

    private sealed record Panel(string Slot, string Name, List<Instance> Instances, List<string> Missing);

    private sealed class Hierarchy
    {
        internal readonly Dictionary<long, string> _names = [];
        internal readonly Dictionary<long, long> _owners = [];
        internal readonly Dictionary<long, long> _parents = [];
        internal readonly Dictionary<long, long> _roots = [];
        internal readonly Dictionary<long, Matrix4x4> _world = [];

        internal Hierarchy(UnityAssets file, CancellationToken token, bool skeleton = false, MenuIdlePose? pose = null)
        {
            var local = new Dictionary<long, Matrix4x4>();
            foreach (var obj in file.Objects.Values.Where(o => o.Class == 4))
            {
                var transform = obj.Read(token);
                var owner = transform["m_GameObject"].PathId;
                _owners[owner] = obj.Id;
                _names[obj.Id] = file.Objects[owner].Read(token)["m_Name"].Text;
                local[obj.Id] = PreviewMesh.Transform(transform);
                _parents[obj.Id] = transform["m_Father"].PathId;
            }
            var paths = new Dictionary<long, string>();
            Matrix4x4 GetWorldTransform(long id)
            {
                if (!_world.TryGetValue(id, out var matrix))
                {
                    var parent = _parents[id];
                    if (local.ContainsKey(parent))
                    {
                        var parentMatrix = GetWorldTransform(parent);
                        paths[id] = paths[parent].Length == 0 ? _names[id] : paths[parent] + "/" + _names[id];
                        matrix = (pose?.Apply(paths[id], local[id]) ?? local[id]) * parentMatrix;
                    }
                    else
                    {
                        paths[id] = "";
                        matrix = skeleton ? local[id] : Matrix4x4.Identity;
                    }
                    _roots[id] = _roots.GetValueOrDefault(parent, id);
                    _world.Add(id, matrix);
                }
                return matrix;
            }
            foreach (var id in local.Keys)
            {
                GetWorldTransform(id);
            }
        }

        internal Dictionary<string, Matrix4x4> Rig(long? root)
        {
            var result = new Dictionary<string, Matrix4x4>(StringComparer.OrdinalIgnoreCase);
            foreach (var (id, name) in _names)
            {
                if (root is null || _roots[id] == root)
                {
                    result[name] = _world[id];
                }
            }
            return result;
        }

        internal bool IsUnder(long id, long ancestor)
        {
            while (_parents.TryGetValue(id, out var parent))
            {
                if (id == ancestor)
                {
                    return true;
                }
                id = parent;
            }
            return false;
        }

        internal bool IsUnder(long id, string name)
        {
            while (_parents.TryGetValue(id, out var parent))
            {
                if (_names[id].Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                id = parent;
            }
            return false;
        }
    }
}
