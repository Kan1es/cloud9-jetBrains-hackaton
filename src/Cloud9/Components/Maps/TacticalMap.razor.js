export function attach(root) {
    const viewport = root.querySelector("[data-map-viewport]");
    const scene = root.querySelector("[data-map-scene]");
    const scaleOutput = root.querySelector("[data-map-scale]");
    const zoomOut = root.querySelector('[data-map-action="zoom-out"]');
    const zoomIn = root.querySelector('[data-map-action="zoom-in"]');
    const fullscreen = root.querySelector('[data-map-action="fullscreen"]');
    const message = root.querySelector("[data-map-message]");
    const listeners = new AbortController();
    const { signal } = listeners;
    const maxScale = 4;
    let scale = 1;
    let panX = 0;
    let panY = 0;
    let drag;
    let activeMarker;

    function positionTooltip() {
        if (!activeMarker?.isConnected) return;
        const tip = activeMarker.querySelector(".map-tooltip");
        const view = viewport.getBoundingClientRect();
        const point = activeMarker.getBoundingClientRect();
        const center = point.left + point.width / 2;
        const margin = tip.offsetWidth / 2 + 6;
        const x = Math.max(view.left + margin, Math.min(view.right - margin, center));
        tip.style.setProperty("--tooltip-shift", `${x - center}px`);
        activeMarker.dataset.tooltip = point.top - view.top < tip.offsetHeight + 12 ? "below" : "above";
    }

    function showTooltip(marker) {
        activeMarker?.removeAttribute("data-tooltip");
        activeMarker = marker;
        if (marker) {
            marker.dataset.tooltip = "above";
            positionTooltip();
        }
    }

    viewport.addEventListener("pointerover", event => {
        if (event.pointerType === "touch") return;
        const marker = event.target.closest("[data-map-marker]");
        if (marker !== activeMarker) showTooltip(marker);
    }, { signal });
    viewport.addEventListener("pointerleave", () => showTooltip(null), { signal });
    viewport.addEventListener("focusout", () => showTooltip(null), { signal });

    function render() {
        const rangeX = Math.max(0, (scene.offsetWidth * scale - viewport.clientWidth) / 2 + 16);
        const rangeY = Math.max(0, (scene.offsetHeight * scale - viewport.clientHeight) / 2 + 16);
        panX = Math.max(-rangeX, Math.min(rangeX, panX));
        panY = Math.max(-rangeY, Math.min(rangeY, panY));

        scene.style.setProperty("--map-pan-x", `${panX}px`);
        scene.style.setProperty("--map-pan-y", `${panY}px`);
        scene.style.setProperty("--map-zoom", scale);
        viewport.toggleAttribute("data-can-pan", rangeX > 0 || rangeY > 0);
        positionTooltip();
        scaleOutput.value = `${Math.round(scale * 100)}%`;
        zoomOut.setAttribute("aria-disabled", String(scale === 1));
        zoomIn.setAttribute("aria-disabled", String(scale === maxScale));
    }

    function zoomBy(factor, offsetX = 0, offsetY = 0) {
        const nextScale = Math.min(maxScale, Math.max(1, scale * factor));
        const ratio = nextScale / scale;
        panX = offsetX - (offsetX - panX) * ratio;
        panY = offsetY - (offsetY - panY) * ratio;
        scale = nextScale;
        render();
    }

    function reset() {
        scale = 1;
        panX = panY = 0;
        render();
    }

    function revealMarker(marker) {
        const view = viewport.getBoundingClientRect();
        const point = marker.getBoundingClientRect();
        const padding = 6;
        panX += Math.max(0, view.left + padding - point.left) - Math.max(0, point.right - view.right + padding);
        panY += Math.max(0, view.top + padding - point.top) - Math.max(0, point.bottom - view.bottom + padding);
        render();
    }

    async function toggleFullscreen() {
        try {
            if (document.fullscreenElement === root) {
                await document.exitFullscreen();
            } else {
                await root.requestFullscreen();
            }
            message.hidden = true;
        } catch {
            message.textContent = "Full screen is unavailable in this browser window.";
            message.hidden = false;
        }
    }

    fullscreen.hidden = !document.fullscreenEnabled;
    fullscreen.title = "Coach mode";
    fullscreen.setAttribute("aria-label", "Coach mode");
    document.addEventListener("keydown", event => {
        if (event.key === "Escape" && document.fullscreenElement === root) void toggleFullscreen();
    }, { signal });
    root.addEventListener("fullscreenchange", () => {
        const label = document.fullscreenElement === root ? "Exit coach mode" : "Coach mode";
        fullscreen.setAttribute("aria-label", label);
        fullscreen.title = label;
    }, { signal });

    root.addEventListener("click", event => {
        switch (event.target.closest("[data-map-action]")?.dataset.mapAction) {
            case "zoom-out": zoomBy(0.8); break;
            case "zoom-in": zoomBy(1.25); break;
            case "reset": reset(); break;
            case "fullscreen": void toggleFullscreen(); break;
        }
    }, { signal });

    viewport.addEventListener("wheel", event => {
        if (!viewport.contains(document.activeElement) || event.ctrlKey || event.metaKey || event.deltaY === 0) return;
        event.preventDefault();
        const rect = viewport.getBoundingClientRect();
        zoomBy(event.deltaY < 0 ? 1.15 : 1 / 1.15,
            event.clientX - rect.left - rect.width / 2, event.clientY - rect.top - rect.height / 2);
    }, { passive: false, signal });

    viewport.addEventListener("keydown", event => {
        if (event.key === "Escape") showTooltip(null);
        if (event.target !== viewport || event.ctrlKey || event.metaKey || event.altKey) return;
        if (event.key.startsWith("Arrow") && !viewport.hasAttribute("data-can-pan")) return;
        const step = 48;
        switch (event.key) {
            case "+":
            case "=": zoomBy(1.25); break;
            case "-": zoomBy(0.8); break;
            case "0": reset(); break;
            case "ArrowLeft": panX += step; render(); break;
            case "ArrowRight": panX -= step; render(); break;
            case "ArrowUp": panY += step; render(); break;
            case "ArrowDown": panY -= step; render(); break;
            default: return;
        }
        event.preventDefault();
    }, { signal });

    viewport.addEventListener("pointerdown", event => {
        if (!event.isPrimary || event.button !== 0 || event.target.closest("button")) return;
        viewport.focus({ preventScroll: true });
        if (!viewport.hasAttribute("data-can-pan")) return;
        drag = { id: event.pointerId, x: event.clientX, y: event.clientY };
        viewport.setPointerCapture(event.pointerId);
        viewport.setAttribute("data-dragging", "");
    }, { signal });

    viewport.addEventListener("pointermove", event => {
        if (drag?.id !== event.pointerId) return;
        panX += event.clientX - drag.x;
        panY += event.clientY - drag.y;
        drag.x = event.clientX;
        drag.y = event.clientY;
        render();
    }, { signal });

    viewport.addEventListener("lostpointercapture", () => {
        drag = undefined;
        viewport.removeAttribute("data-dragging");
    }, { signal });

    viewport.addEventListener("focusin", event => {
        if (event.target.matches("[data-map-marker]:focus-visible")) {
            revealMarker(event.target);
            showTooltip(event.target);
        }
    }, { signal });

    const resize = new ResizeObserver(render);
    resize.observe(viewport);
    render();

    return {
        reveal(id) {
            const marker = viewport.querySelector(`[data-map-marker="${CSS.escape(id)}"]`);
            if (marker) revealMarker(marker);
        },
        dispose() {
            resize.disconnect();
            listeners.abort();
        }
    };
}
