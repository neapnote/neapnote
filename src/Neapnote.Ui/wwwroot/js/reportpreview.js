// The preview on /report: the report document sits in an iframe (srcdoc), A4 wide, scaled down to the width of
// the page and as tall as its sheets, so the page scrolls and the frame never does. When the document's page script is
// done (<html data-paged>), the number of sheets goes back to the page. Only layout; nothing is read beyond that number.
const A4_WIDTH_PX = 794;

const frames = new WeakMap();

export function attach(frame, page) {
    if (frames.has(frame)) {
        return;
    }
    const box = frame.parentElement;
    const paged = () => frame.contentDocument?.documentElement?.dataset.paged;
    const fit = () => {
        const doc = frame.contentDocument;
        if (!paged()) {
            return;
        }
        const scale = box.clientWidth / A4_WIDTH_PX;
        const height = doc.documentElement.scrollHeight;
        frame.style.width = A4_WIDTH_PX + "px";
        frame.style.height = height + "px";
        frame.style.transform = `scale(${scale})`;
        box.style.height = Math.ceil(height * scale) + "px";
    };
    const done = () => {
        fit();
        const pages = Number(paged());
        page.invokeMethodAsync("OnPaged", pages).catch(() => { });
    };
    // Each new document (a new srcdoc) loads again; the frame and this listener stay.
    const onLoad = () => {
        const win = frame.contentWindow;
        if (!win || !frame.contentDocument?.documentElement) {
            return;
        }
        if (paged()) {
            done();
        } else {
            win.addEventListener("reportpaged", done, { once: true });
        }
    };
    const observer = new ResizeObserver(fit);
    observer.observe(box);
    frame.addEventListener("load", onLoad);
    frames.set(frame, { observer, onLoad });
    if (frame.contentDocument && frame.contentDocument.readyState === "complete" && frame.srcdoc) {
        onLoad();
    }
}

export function detach(frame) {
    const state = frames.get(frame);
    if (state) {
        state.observer.disconnect();
        frame.removeEventListener("load", state.onLoad);
        frames.delete(frame);
    }
}
