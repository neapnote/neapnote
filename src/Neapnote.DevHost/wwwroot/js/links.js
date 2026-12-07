// DevHost only: opens a project address in a new tab, without a reference back to the app's tab.
export function open(url) {
    window.open(url, "_blank", "noopener,noreferrer");
}
