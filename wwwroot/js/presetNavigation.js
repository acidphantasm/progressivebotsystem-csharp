const navigations = new WeakMap();

export function observe(root) {
    if (navigations.has(root)) {
        navigations.get(root).update();
        return;
    }

    const nav = root.querySelector("nav");
    const previous = root.querySelector("button[data-direction='-1']");
    const next = root.querySelector("button[data-direction='1']");
    const update = () => {
        const overflow = nav.scrollWidth > nav.clientWidth + 1;
        root.dataset.overflow = String(overflow);
        previous.disabled = nav.scrollLeft <= 1;
        next.disabled = nav.scrollLeft + nav.clientWidth >= nav.scrollWidth - 1;
    };
    const resize = new ResizeObserver(update);
    resize.observe(nav);
    nav.addEventListener("scroll", update, {passive: true});
    navigations.set(root, {nav, resize, update});
    update();
}

export function scroll(root, direction) {
    const entry = navigations.get(root);
    if (entry) {
        const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
        entry.nav.scrollBy({left: direction * entry.nav.clientWidth * .75, behavior: reducedMotion ? "instant" : "smooth"});
    }
}

export function disconnect(root) {
    const entry = navigations.get(root);
    if (entry) {
        entry.resize.disconnect();
        entry.nav.removeEventListener("scroll", entry.update);
        navigations.delete(root);
    }
}
