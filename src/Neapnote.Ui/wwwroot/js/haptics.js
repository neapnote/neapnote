// Haptic feedback for inputs, decided in one place. A tap gives feedback when it sets a value:
// choices (role=radio), switches and checkboxes, tags and body regions (aria-pressed). Sliders tick on every step.
// Touch on a slider lands on its [data-range-gesture] surface (rangegesture.js), which counts as the slider here.
// Minus and plus carry data-haptic="tick" and tick once per tap.
// Anything inside [data-haptic="off"] stays quiet (date and time fields, action buttons that toggle a mode).
// Other code asks for feedback with a "neapnote:haptic" event whose detail is "tap", "tick" or "confirm".
// The click listener runs in the bubble phase, so a click that the body map swallows after its rectangle gives none.
const TAP_SELECTOR = '[role="radio"], [aria-pressed], input[type="checkbox"]';

let dotnet = null;
let enabled = false;
let attached = false;
const lastValues = new WeakMap();
let tickedInGesture = false;

function perform(kind) {
    if (!enabled || !dotnet) {
        return;
    }

    dotnet.invokeMethodAsync("Perform", kind).catch(() => {
        // The circuit or the page is going away; feedback is not worth an error.
    });
}

function isQuiet(element) {
    return element.closest('[data-haptic="off"]') !== null
        || element.disabled === true
        || element.getAttribute("aria-disabled") === "true";
}

function rangeOf(target) {
    const range = target instanceof HTMLInputElement && target.type === "range"
        ? target
        : target.closest('[data-range-gesture]')?.querySelector('input[type="range"]');
    return range && !isQuiet(range) ? range : null;
}

function onClick(e) {
    if (!(e.target instanceof Element)) {
        return;
    }

    const range = rangeOf(e.target);
    if (range) {
        // A tap on the slider sets a value even where the thumb already was; it ticks once unless a step did.
        if (!tickedInGesture) {
            perform("tick");
        }

        tickedInGesture = false;
        return;
    }

    const step = e.target.closest('[data-haptic="tick"]');
    if (step) {
        if (!isQuiet(step)) {
            perform("tick");
        }

        return;
    }

    const control = e.target.closest(TAP_SELECTOR);
    if (control && !isQuiet(control)) {
        perform("tap");
    }
}

function onPointerDown(e) {
    const range = e.target instanceof Element ? rangeOf(e.target) : null;
    if (range) {
        tickedInGesture = false;
        lastValues.set(range, range.value);
    }
}

function onInput(e) {
    const range = rangeOf(e.target);
    if (!range || lastValues.get(range) === range.value) {
        return;
    }

    lastValues.set(range, range.value);
    tickedInGesture = true;
    perform("tick");
}

function onRequest(e) {
    if (e.detail === "tap" || e.detail === "tick" || e.detail === "confirm") {
        perform(e.detail);
    }
}

export function start(reference, on) {
    dotnet = reference;
    enabled = on;
    if (attached) {
        return;
    }

    document.addEventListener("click", onClick, false);
    document.addEventListener("pointerdown", onPointerDown, true);
    document.addEventListener("input", onInput, true);
    document.addEventListener("neapnote:haptic", onRequest, false);
    attached = true;
}

export function setEnabled(reference, on) {
    if (dotnet === reference) {
        enabled = on;
    }
}

// Only the host that started last may stop; a layout change may start the next one before the old one stops.
export function stop(reference) {
    if (dotnet === reference) {
        dotnet = null;
        enabled = false;
    }
}
