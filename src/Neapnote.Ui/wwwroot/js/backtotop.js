// "Back to top": shows when the reader scrolls back up on a long page (about two screens down or more) and takes it
// back up with one tap. Scrolling down hides it again, so it never stays over the rows being read. While hidden it is
// inert: not tappable, not focusable, not announced. It fades out as soon as it is tapped, then the heading gets the
// focus. Smooth scrolling and the fades only without "reduce motion" (the fades live in the CSS).
const SHOW_AFTER_SCREENS = 2;
// Upward travel that shows the button; a small jitter while reading does not.
const SHOW_AFTER_UP_PX = 48;
// Downward travel that hides it again; a few pixels of bounce do not.
const HIDE_AFTER_DOWN_PX = 8;

const buttons = new WeakMap();

const calm = () => window.matchMedia("(prefers-reduced-motion: reduce)").matches;

export function attach(button, headingId) {
    if (!button || buttons.has(button)) {
        return;
    }

    let frame = 0;
    let returning = false;
    let lastY = window.scrollY;
    let up = 0;
    let down = 0;

    const setShown = (shown) => {
        button.classList.toggle("back-to-top--shown", shown);
        button.inert = !shown;
        button.tabIndex = shown ? 0 : -1;
        button.setAttribute("aria-hidden", shown ? "false" : "true");
    };

    const update = () => {
        frame = 0;
        const y = window.scrollY;
        const delta = y - lastY;
        lastY = y;
        if (returning) {
            return;
        }

        if (delta < 0) {
            up -= delta;
            down = 0;
        } else if (delta > 0) {
            down += delta;
            up = 0;
        }

        if (y <= window.innerHeight * SHOW_AFTER_SCREENS) {
            setShown(false);
        } else if (up >= SHOW_AFTER_UP_PX) {
            setShown(true);
        } else if (down >= HIDE_AFTER_DOWN_PX) {
            setShown(false);
        }
    };

    const onScroll = () => {
        if (frame === 0) {
            frame = requestAnimationFrame(update);
        }
    };

    const arrive = () => {
        if (!returning) {
            return;
        }

        returning = false;
        window.removeEventListener("scrollend", arrive);
        document.getElementById(headingId)?.focus({ preventScroll: true });
        lastY = window.scrollY;
        up = 0;
        down = 0;
        update();
    };

    const onClick = () => {
        returning = true;
        setShown(false);
        const smooth = !calm();
        window.addEventListener("scrollend", arrive);
        window.scrollTo({ top: 0, behavior: smooth ? "smooth" : "auto" });
        // Without a scrollend event (already at the top, or an older WebView) the arrival still happens.
        setTimeout(arrive, smooth ? 1200 : 50);
    };

    setShown(false);
    window.addEventListener("scroll", onScroll, { passive: true });
    button.addEventListener("click", onClick);
    // Marks the button as wired up (the prerendered markup already carries inert); the browser tests wait for it.
    button.dataset.attached = "";

    buttons.set(button, () => {
        cancelAnimationFrame(frame);
        window.removeEventListener("scroll", onScroll);
        window.removeEventListener("scrollend", arrive);
        button.removeEventListener("click", onClick);
        delete button.dataset.attached;
    });
}

export function detach(button) {
    const dispose = buttons.get(button);
    if (dispose) {
        dispose();
        buttons.delete(button);
    }
}
