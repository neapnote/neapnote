// DevHost only: printing and saving the report in the browser. Printing prints the report document itself (the same
// static HTML as the preview) from a hidden frame, never the app page; the CSV is a download. Nothing is kept.
export function print(jobName, html) {
    return new Promise((resolve) => {
        const frame = document.createElement("iframe");
        frame.setAttribute("aria-hidden", "true");
        frame.style.cssText = "position:fixed;left:-10000px;top:0;width:794px;height:1123px;border:0;";
        const done = () => {
            const win = frame.contentWindow;
            win.document.title = jobName;
            win.addEventListener("afterprint", () => setTimeout(() => frame.remove(), 0), { once: true });
            win.focus();
            win.print();
            resolve();
        };
        frame.addEventListener("load", () => {
            if (frame.contentDocument.documentElement.dataset.paged) {
                done();
            } else {
                frame.contentWindow.addEventListener("reportpaged", done, { once: true });
            }
        }, { once: true });
        frame.srcdoc = html;
        document.body.appendChild(frame);
    });
}

export function saveCsv(fileName, bytes) {
    const url = URL.createObjectURL(new Blob([bytes], { type: "text/csv" }));
    const link = document.createElement("a");
    link.href = url;
    link.download = fileName;
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
    return true;
}
