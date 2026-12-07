// Press, hold and drag on the body map: a rectangle selects every region whose center lies in it.
// A plain swipe still scrolls the page; only after the hold does the gesture take over, and the click that
// follows the release must not toggle the region under the finger.
const HOLD_MS = 300;
const MOVE_LIMIT = 8;

const maps = new WeakMap();

// Haptic feedback goes through haptics.js, which knows whether it is on.
const feel = (kind) => document.dispatchEvent(new CustomEvent("neapnote:haptic", { detail: kind }));

export function attach(svg, dotnet) {
    if (!svg || maps.has(svg)) {
        return;
    }

    const lasso = svg.querySelector(".body-map__lasso");
    const state = { timer: null, active: false, start: null, x: 0, y: 0, suppressClick: false };

    const toMap = (e) => {
        const point = svg.createSVGPoint();
        point.x = e.clientX;
        point.y = e.clientY;
        return point.matrixTransform(svg.getScreenCTM().inverse());
    };

    const draw = (end) => {
        const x = Math.min(state.start.x, end.x);
        const y = Math.min(state.start.y, end.y);
        lasso.setAttribute("x", x);
        lasso.setAttribute("y", y);
        lasso.setAttribute("width", Math.abs(end.x - state.start.x));
        lasso.setAttribute("height", Math.abs(end.y - state.start.y));
    };

    const cancel = () => {
        clearTimeout(state.timer);
        state.timer = null;
        state.active = false;
        lasso.style.display = "none";
    };

    const onDown = (e) => {
        if (e.pointerType === "mouse" && e.button !== 0) {
            return;
        }

        cancel();
        state.suppressClick = false;
        state.x = e.clientX;
        state.y = e.clientY;
        state.start = toMap(e);
        const pointerId = e.pointerId;
        state.timer = setTimeout(() => {
            state.timer = null;
            state.active = true;
            draw(state.start);
            lasso.style.display = "block";
            feel("confirm");
            try {
                svg.setPointerCapture(pointerId);
            } catch {
                // The pointer may already be gone; the gesture then ends with the next event.
            }
        }, HOLD_MS);
    };

    const onMove = (e) => {
        if (state.timer !== null && Math.hypot(e.clientX - state.x, e.clientY - state.y) > MOVE_LIMIT) {
            cancel();
        }

        if (state.active) {
            e.preventDefault();
            draw(toMap(e));
        }
    };

    const onUp = (e) => {
        if (!state.active) {
            cancel();
            return;
        }

        const end = toMap(e);
        const start = state.start;
        cancel();
        state.suppressClick = true;
        feel("tap");
        dotnet.invokeMethodAsync("OnAreaSelected", start.x, start.y, end.x, end.y);
    };

    // Keeps the page from scrolling while the rectangle is drawn; must not be passive.
    const onTouchMove = (e) => {
        if (state.active) {
            e.preventDefault();
        }
    };

    const onClick = (e) => {
        if (state.suppressClick) {
            state.suppressClick = false;
            e.stopPropagation();
            e.preventDefault();
        }
    };

    const onContextMenu = (e) => e.preventDefault();

    const listeners = [
        ["pointerdown", onDown, false],
        ["pointermove", onMove, false],
        ["pointerup", onUp, false],
        ["pointercancel", cancel, false],
        ["touchmove", onTouchMove, { passive: false }],
        ["click", onClick, true],
        ["contextmenu", onContextMenu, false],
    ];
    for (const [type, handler, options] of listeners) {
        svg.addEventListener(type, handler, options);
    }

    maps.set(svg, () => {
        cancel();
        for (const [type, handler, options] of listeners) {
            svg.removeEventListener(type, handler, options);
        }
    });
}

const REVEAL_GAP = 16;
const TOP_MARGIN = 16;

function scrollerOf(element) {
    for (let node = element.parentElement; node; node = node.parentElement) {
        const overflow = getComputedStyle(node).overflowY;
        if ((overflow === "auto" || overflow === "scroll") && node.scrollHeight > node.clientHeight) {
            return node;
        }
    }

    return document.scrollingElement;
}

// Scrolls just far enough that the chosen regions lie above the editor, which sticks to the bottom of the screen.
// One region counts by its lower edge, several by their common middle. The top of the regions stays on the screen.
export function reveal(svg, regionIds) {
    const editor = svg?.closest(".card")?.querySelector(".pain-editor");
    const boxes = regionIds
        .map((id) => svg?.querySelector(`.body-map__hit[data-region="${id}"]`))
        .filter(Boolean)
        .map((hit) => hit.getBoundingClientRect());
    if (!editor || boxes.length === 0) {
        return;
    }

    const top = Math.min(...boxes.map((b) => b.top));
    const bottom = Math.max(...boxes.map((b) => b.bottom));
    const focus = boxes.length === 1 ? bottom : (top + bottom) / 2;
    const safeTop = parseFloat(getComputedStyle(document.documentElement).getPropertyValue("--safe-top")) || 0;
    const wanted = focus + REVEAL_GAP - editor.getBoundingClientRect().top;
    const distance = Math.min(wanted, top - safeTop - TOP_MARGIN);
    if (distance <= 0) {
        return;
    }

    const calm = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    scrollerOf(svg).scrollBy({ top: distance, behavior: calm ? "instant" : "smooth" });
}

export function detach(svg) {
    const remove = svg ? maps.get(svg) : null;
    if (remove) {
        remove();
        maps.delete(svg);
    }
}
