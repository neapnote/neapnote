// Touch handling for sliders, so that scrolling over them never sets or changes a value.
// A surface marked [data-range-gesture] holds a native <input type="range">; app.css gives the surface
// touch-action: pan-y and takes pointer events away from the input, which stays for the keyboard and TalkBack.
// Known gap: TalkBack's double tap arrives as a simulated finger at the centre and sets the middle value (not solved yet).
// The value is measured on [data-range-scale] inside the surface, or on the surface itself less data-range-inset.
// A value is set only
//  - by a tap: a click with detail >= 1 that follows a pointer-down on the same surface without a gesture direction
//    (the browser sends no click for a tap that only stopped a fling), or
//  - by a horizontal drag: the direction is decided once after DECIDE_PX and never changes within the gesture.
// A vertical start belongs to the page: the browser scrolls and cancels the pointer. Clicks without a preceding
// pointer-down on the surface (detail 0, e.g. the keyboard) are swallowed.
// The value reaches the component as an ordinary "input" event, so Blazor and haptics.js see it like before.
const SURFACE = "[data-range-gesture]";
const DECIDE_PX = 10;
const CLICK_WINDOW_MS = 1000;

let started = false;
let gesture = null;
let lastPress = null;

function rangeIn(surface) {
    const input = surface.querySelector('input[type="range"]');
    return input && !input.disabled ? input : null;
}

function valueAt(surface, input, clientX) {
    const min = Number(input.min);
    const max = Number(input.max);
    const step = Number(input.step) || 1;
    const scale = surface.querySelector("[data-range-scale]");
    const inset = scale ? 0 : Number(surface.dataset.rangeInset) || 0;
    const rect = (scale ?? surface).getBoundingClientRect();
    const width = rect.width - 2 * inset;
    const fraction = width > 0 ? Math.min(Math.max((clientX - rect.left - inset) / width, 0), 1) : 0;
    const value = min + Math.round(fraction * (max - min) / step) * step;
    return Math.min(Math.max(value, min), max);
}

// "force" also sends an unchanged value: the first value of a gesture may equal the empty slider's minimum.
function setValue(input, value, force) {
    const text = String(value);
    if (!force && input.value === text) {
        return;
    }

    input.value = text;
    input.dispatchEvent(new Event("input", { bubbles: true }));
}

function onPointerDown(e) {
    lastPress = null;
    if (!e.isPrimary || e.button !== 0 || !(e.target instanceof Element)) {
        gesture = null;
        return;
    }

    const surface = e.target.closest(SURFACE);
    const input = surface ? rangeIn(surface) : null;
    gesture = input
        ? { id: e.pointerId, surface, input, x: e.clientX, y: e.clientY, direction: null, sent: false }
        : null;
}

function onPointerMove(e) {
    if (!gesture || e.pointerId !== gesture.id) {
        return;
    }

    if (gesture.direction === null) {
        const dx = e.clientX - gesture.x;
        const dy = e.clientY - gesture.y;
        if (Math.hypot(dx, dy) < DECIDE_PX) {
            return;
        }

        gesture.direction = Math.abs(dx) > Math.abs(dy) ? "horizontal" : "vertical";
        if (gesture.direction === "horizontal") {
            try {
                gesture.surface.setPointerCapture(e.pointerId);
            } catch {
                // Touch pointers are captured implicitly; a lost pointer only ends the drag early.
            }
        }
    }

    if (gesture.direction === "horizontal") {
        setValue(gesture.input, valueAt(gesture.surface, gesture.input, e.clientX), !gesture.sent);
        gesture.sent = true;
    }
}

function onPointerUp(e) {
    if (!gesture || e.pointerId !== gesture.id) {
        return;
    }

    lastPress = { surface: gesture.surface, moved: gesture.direction !== null, at: e.timeStamp };
    gesture = null;
}

function onPointerCancel(e) {
    if (gesture && e.pointerId === gesture.id) {
        gesture = null;
        lastPress = null;
    }
}

// Capture phase on the document: runs before haptics.js (bubble phase), so a swallowed click gives no feedback.
function onClick(e) {
    const surface = e.target instanceof Element ? e.target.closest(SURFACE) : null;
    if (!surface) {
        return;
    }

    const press = lastPress;
    lastPress = null;
    const input = rangeIn(surface);
    const isTap = e.detail >= 1
        && press !== null
        && press.surface === surface
        && !press.moved
        && e.timeStamp - press.at <= CLICK_WINDOW_MS;
    if (!input || !isTap) {
        e.stopPropagation();
        return;
    }

    setValue(input, valueAt(surface, input, e.clientX), true);
}

export function start() {
    if (started) {
        return;
    }

    document.addEventListener("pointerdown", onPointerDown, true);
    document.addEventListener("pointermove", onPointerMove, true);
    document.addEventListener("pointerup", onPointerUp, true);
    document.addEventListener("pointercancel", onPointerCancel, true);
    document.addEventListener("click", onClick, true);
    started = true;
}
