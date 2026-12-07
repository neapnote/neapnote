// Opens and closes a native <dialog> as a modal; the browser traps focus and handles Escape.
// While the dialog holds an element with data-busy (an action that must finish, e.g. deleting the read values),
// "cancel" (Escape, the system back via WebViewHost) is prevented, so the dialog stays open.
const guarded = new WeakSet();

function keepWhileBusy(event) {
    if (event.currentTarget.querySelector("[data-busy]")) {
        event.preventDefault();
    }
}

export function open(dialog) {
    if (dialog && !guarded.has(dialog)) {
        dialog.addEventListener("cancel", keepWhileBusy);
        guarded.add(dialog);
    }

    if (dialog && !dialog.open) {
        dialog.showModal();
    }
}

export function close(dialog) {
    if (dialog && dialog.open) {
        dialog.close();
    }
}
