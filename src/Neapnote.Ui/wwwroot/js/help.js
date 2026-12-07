// Long-press on any element with a data-help attribute asks .NET to show its explanation.
// One listener on the document serves every element, including the ones Blazor renders later.
const HOLD_MS = 500;
const MOVE_LIMIT = 10;

let dotnet = null;
let timer = null;
let startX = 0;
let startY = 0;
let suppressClick = false;

function clear() {
    if (timer !== null) {
        clearTimeout(timer);
        timer = null;
    }
}

function onDown(e) {
    suppressClick = false;
    clear();
    if (e.pointerType === "mouse" && e.button !== 0) {
        return;
    }

    const target = e.target instanceof Element ? e.target.closest("[data-help]") : null;
    if (!target || !dotnet) {
        return;
    }

    startX = e.clientX;
    startY = e.clientY;
    const help = target.getAttribute("data-help");
    timer = setTimeout(() => {
        timer = null;
        suppressClick = true;
        dotnet.invokeMethodAsync("OnLongPress", help);
    }, HOLD_MS);
}

function onMove(e) {
    if (timer !== null && Math.hypot(e.clientX - startX, e.clientY - startY) > MOVE_LIMIT) {
        clear();
    }
}

// The click that follows a long press must not toggle the tag that was just explained.
function onClick(e) {
    if (suppressClick) {
        suppressClick = false;
        e.stopPropagation();
        e.preventDefault();
    }
}

function onContextMenu(e) {
    if (e.target instanceof Element && e.target.closest("[data-help]")) {
        e.preventDefault();
    }
}

export function attach(reference) {
    detach();
    dotnet = reference;
    document.addEventListener("pointerdown", onDown, true);
    document.addEventListener("pointermove", onMove, true);
    document.addEventListener("pointerup", clear, true);
    document.addEventListener("pointercancel", clear, true);
    document.addEventListener("click", onClick, true);
    document.addEventListener("contextmenu", onContextMenu, true);
}

export function detach() {
    clear();
    dotnet = null;
    document.removeEventListener("pointerdown", onDown, true);
    document.removeEventListener("pointermove", onMove, true);
    document.removeEventListener("pointerup", clear, true);
    document.removeEventListener("pointercancel", clear, true);
    document.removeEventListener("click", onClick, true);
    document.removeEventListener("contextmenu", onContextMenu, true);
}

export function open(dialog) {
    if (dialog && !dialog.open) {
        dialog.showModal();
    }
}

export function close(dialog) {
    if (dialog && dialog.open) {
        dialog.close();
    }
}
