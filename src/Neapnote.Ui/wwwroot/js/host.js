// Bridge to the host window (Android edge-to-edge). Loaded on demand by HostBridge.

// The host reports the system bar and cutout insets in CSS pixels; the stylesheet reads them as --safe-*.
export function setInsets(top, right, bottom, left) {
    const style = document.documentElement.style;
    style.setProperty("--safe-top", `${top}px`);
    style.setProperty("--safe-right", `${right}px`);
    style.setProperty("--safe-bottom", `${bottom}px`);
    style.setProperty("--safe-left", `${left}px`);
}

let stop = null;

// Tells the host whether the UI is dark (data-theme, or the system scheme for "system"), now and on every change.
export function watchScheme(dotNetRef) {
    unwatchScheme();
    const root = document.documentElement;
    const query = window.matchMedia("(prefers-color-scheme: dark)");
    const report = () => {
        const theme = root.dataset.theme;
        const dark = theme === "dark" || (theme !== "light" && query.matches);
        dotNetRef.invokeMethodAsync("OnSchemeChanged", dark).catch(() => { });
    };
    const observer = new MutationObserver(report);
    observer.observe(root, { attributes: true, attributeFilter: ["data-theme"] });
    query.addEventListener("change", report);
    stop = () => {
        observer.disconnect();
        query.removeEventListener("change", report);
    };
    report();
}

export function unwatchScheme() {
    if (stop) {
        stop();
        stop = null;
    }
}
