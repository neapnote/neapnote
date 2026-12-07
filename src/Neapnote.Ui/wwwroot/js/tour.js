// Places the ring and the card of the guided tour and runs the change between two steps as one closed sequence:
// leave() fades out, TourHost changes the step, show() waits out the loading behind it and brings the step in.
// The screen below may still be loading or move, so the target is looked up again on every layout change.
const WAIT_MS = 1500;
const CARD_GAP = 12;
const RING_GAP = 8;
const RING_MIN = 40;
const EDGE = 3;
const LEAVE_MS = 180;
const CURTAIN_MS = 280;
const LIFT_DELAY_MS = 200;
const LIFT_MS = 450;
const ARRIVE_MS = 340;
const CARD_LEAD_MS = 120;
const SETTLE_MS = 120;
const SCROLL_SETTLE_MS = 320;
const COVER_GAP = 16;

let current = null;
let lastTarget = null;

// The end that is lifting its curtain; a new start in the meantime takes the dialog over.
let closing = null;

const calm = () => window.matchMedia("(prefers-reduced-motion: reduce)").matches;

const wait = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

/**
 * Fades out what the step shows. A new screen goes behind a curtain in the color of the dimmed screen; on the same
 * screen only the card goes and the ring stays on its target until the next one is in view.
 */
export async function leave(dialog, sameScreen, forward) {
    if (!dialog) {
        return;
    }

    dialog.dataset.direction = forward === false ? "back" : "forward";
    dialog.dataset.phase = sameScreen ? "gliding" : "curtain";
    if (!calm()) {
        // A new screen is loaded only behind the closed curtain.
        await wait(sameScreen ? LEAVE_MS : CURTAIN_MS);
    }
}

/**
 * Opens the tour behind a curtain that fades in over the screen as it is. TourHost calls it before it goes to the
 * first screen, so the change of screen at the start is hidden like every other one.
 */
export async function begin(dialog) {
    if (!dialog || (dialog.open && !closing)) {
        return;
    }

    lastTarget = null;
    closing = null;
    if (!dialog.open) {
        dialog.dataset.phase = "opening";
        dialog.showModal();
    }

    // The open dialog gets its transparent start first, so the curtain fades in instead of appearing.
    dialog.getBoundingClientRect();
    dialog.dataset.phase = "curtain";
    if (!calm()) {
        await wait(CURTAIN_MS);
    }
}

/** Shows a step. Resolves when the screen has settled and the step is coming in. */
export async function show(dialog, selector) {
    if (!dialog) {
        return;
    }

    // The text element stays the same over all steps: a step begins at its top, also after a scrolled one.
    const text = dialog.querySelector(".tour__text");
    if (text) {
        text.scrollTop = 0;
    }

    // A start that did not go through begin() (the end of the onboarding) still comes out of the curtain.
    await begin(dialog);

    stop();
    return new Promise((resolve) => {
        const state = {
            dialog,
            selector,
            resolve,
            settling: true,
            from: dialog.dataset.phase === "gliding" ? lastTarget : null,
            deadline: Date.now() + WAIT_MS,
            scrolledTo: null,
            frame: 0,
            settle: 0,
        };
        current = state;
        state.timer = setTimeout(() => finish(state), WAIT_MS);
        state.mutations = new MutationObserver(onLayout);
        state.mutations.observe(document.body, { childList: true, subtree: true });
        state.sizes = new ResizeObserver(onLayout);
        state.sizes.observe(document.body);
        state.sizes.observe(dialog.querySelector(".tour__card"));
        window.addEventListener("resize", onLayout);
        document.addEventListener("scroll", onLayout, { capture: true, passive: true });
        onLayout();
    });
}

/**
 * The end mirrors the start: the curtain closes over the last screen, TourHost goes back to Today behind it, and
 * hide() lifts it.
 */
export async function fadeOut(dialog) {
    if (!dialog?.open) {
        return;
    }

    dialog.dataset.phase = "closing";
    if (!calm()) {
        await wait(CURTAIN_MS);
    }
}

/** Ends the tour. Behind a closed curtain Today loads first, then the curtain lifts slowly before the dialog goes. */
export async function hide(dialog) {
    stop();
    lastTarget = null;
    if (!dialog) {
        return;
    }

    const behindCurtain = dialog.open && (dialog.dataset.phase === "closing" || dialog.dataset.phase === "curtain");
    if (behindCurtain && !calm()) {
        const run = (closing = {});
        await wait(LIFT_DELAY_MS);
        if (closing !== run) {
            return;
        }

        dialog.dataset.phase = "lifting";
        await wait(LIFT_MS);
        if (closing !== run || dialog.dataset.phase !== "lifting") {
            return;
        }
    }

    closing = null;
    delete dialog.dataset.phase;
    delete dialog.dataset.direction;
    if (dialog.open) {
        dialog.close();
    }
}

/** The nearest element that scrolls the target, the page, or none for a target that stays put (the navigation). */
function scrollParent(target) {
    for (let node = target; node && node !== document.body; node = node.parentElement) {
        const style = getComputedStyle(node);
        if (style.position === "fixed") {
            return null;
        }

        const overflow = style.overflowY;
        if ((overflow === "auto" || overflow === "scroll") && node.scrollHeight > node.clientHeight) {
            return node;
        }
    }

    return document.scrollingElement;
}

function stop() {
    if (!current) {
        return;
    }

    clearTimeout(current.timer);
    clearTimeout(current.settle);
    cancelAnimationFrame(current.frame);
    current.mutations.disconnect();
    current.sizes.disconnect();
    window.removeEventListener("resize", onLayout);
    document.removeEventListener("scroll", onLayout, { capture: true });
    current.resolve();
    current = null;
}

function onLayout() {
    if (!current) {
        return;
    }

    schedule();
    if (current.settling) {
        const state = current;
        const quiet = state.from && !calm() ? SCROLL_SETTLE_MS : SETTLE_MS;
        clearTimeout(state.settle);
        state.settle = setTimeout(() => {
            if (document.querySelector(state.selector)) {
                finish(state);
            }
        }, quiet);
    }
}

// The screen is quiet, or has taken too long: the ring moves over from the last target, then the card comes in.
async function finish(state) {
    if (state !== current || !state.settling) {
        return;
    }

    state.settling = false;
    clearTimeout(state.timer);
    clearTimeout(state.settle);
    const { dialog } = state;
    const moving = state.from && !calm();
    if (moving) {
        dialog.dataset.phase = "arriving";
    }

    place();
    if (moving) {
        await wait(ARRIVE_MS - CARD_LEAD_MS);
        if (state !== current) {
            return;
        }
    }

    // The card comes in from the side the person is heading to: the jump to its start runs without transition.
    dialog.dataset.phase = "entering";
    dialog.querySelector(".tour__card")?.getBoundingClientRect();
    delete dialog.dataset.phase;
    lastTarget = document.querySelector(state.selector);

    // Every step lights up once; without motion allowed the stylesheet defines no animation to restart.
    for (const glow of dialog.querySelector(".tour__ring").getAnimations({ subtree: true })) {
        glow.cancel();
        glow.play();
    }

    state.resolve();
}

function schedule() {
    if (current && !current.frame) {
        current.frame = requestAnimationFrame(() => {
            if (current) {
                current.frame = 0;
                place();
            }
        });
    }
}

/**
 * The bottom edge of what stays on top of the page while it scrolls (the crash banner carries data-tour-cover), unless
 * the target is in it. The page below the modal tour is inert, so it cannot be found by hit testing.
 */
function coverBottom(target) {
    let bottom = 0;
    for (const cover of document.querySelectorAll("[data-tour-cover]")) {
        const rect = cover.getBoundingClientRect();
        if (!cover.contains(target) && rect.height > 0 && rect.top <= 1) {
            bottom = Math.max(bottom, rect.bottom);
        }
    }

    return bottom;
}

function place() {
    const { dialog, selector } = current;
    const ring = dialog.querySelector(".tour__ring");
    const card = dialog.querySelector(".tour__card");
    if (!ring || !card) {
        return;
    }

    const target = document.querySelector(selector);
    if (!target) {
        // Without its target a step still shows its text, so the tour cannot get stuck.
        dialog.dataset.target = Date.now() < current.deadline ? "pending" : "none";
        return;
    }

    const cover = coverBottom(target);
    if (current.scrolledTo !== target) {
        current.scrolledTo = target;

        // Up to the top, below the crash banner, so the card fits below it. Scrolled by hand: a smooth
        // scrollIntoView does not keep a scroll margin set only for it.
        const safeTop = parseFloat(getComputedStyle(document.documentElement).getPropertyValue("--safe-top")) || 0;
        const wanted = cover > 0 ? cover + COVER_GAP : safeTop + 24;
        const scroller = scrollParent(target);
        if (scroller) {
            const offset = target.getBoundingClientRect().top - wanted;
            scroller.scrollBy({ top: offset, behavior: current.from && !calm() ? "smooth" : "instant" });
        }
    }

    // While the page scrolls to the next target, the ring holds on to the last one and travels with it.
    const holding = current.settling && current.from && current.from.isConnected;
    const rect = (holding ? current.from : target).getBoundingClientRect();
    const roof = Math.max(EDGE, cover > 0 ? cover + 2 : 0);

    // Room around the target, but the ring stays on the screen and below the banner.
    const left = Math.max(EDGE, rect.left - RING_GAP);
    const right = Math.min(window.innerWidth - EDGE, rect.right + RING_GAP);
    let top = Math.max(roof, rect.top - RING_GAP);
    let bottom = Math.min(window.innerHeight - EDGE, rect.bottom + RING_GAP);
    bottom = Math.max(bottom, top);

    if (!holding) {
        // The card goes to the side with more room, right next to the target when it fits.
        const below = window.innerHeight - bottom;
        const height = card.offsetHeight;
        const side = below >= top ? "below" : "above";
        dialog.dataset.side = side;
        if (side === "below") {
            card.style.top = below >= height + CARD_GAP * 2 ? `${bottom + CARD_GAP}px` : "";
        } else {
            card.style.top = top - roof >= height + CARD_GAP * 2 ? `${top - CARD_GAP - height}px` : "";
        }

        // A target too tall to share the screen with the card: the ring ends at the card instead of running under it.
        const box = card.getBoundingClientRect();
        if (side === "below" && box.top < bottom && box.top - CARD_GAP - top >= RING_MIN) {
            bottom = box.top - CARD_GAP;
        } else if (side === "above" && box.bottom > top && bottom - box.bottom - CARD_GAP >= RING_MIN) {
            top = box.bottom + CARD_GAP;
        }
    }

    ring.style.left = `${left}px`;
    ring.style.top = `${top}px`;
    ring.style.width = `${right - left}px`;
    ring.style.height = `${bottom - top}px`;
    dialog.dataset.target = "found";
}
