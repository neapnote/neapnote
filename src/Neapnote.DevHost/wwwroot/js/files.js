// DevHost only: save, share and pick backup files in the browser. Content stays in memory (Blob URLs are revoked).
export function save(fileName, bytes) {
    const url = URL.createObjectURL(new Blob([bytes], { type: "application/octet-stream" }));
    const link = document.createElement("a");
    link.href = url;
    link.download = fileName;
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
    return true;
}

export async function share(fileName, bytes) {
    const file = new File([bytes], fileName, { type: "application/octet-stream" });
    if (navigator.canShare?.({ files: [file] })) {
        try {
            await navigator.share({ files: [file] });
        } catch {
            // Cancelled or refused: nothing to do.
        }
        return;
    }

    save(fileName, bytes);
}

// The picked file waits here for read(): its bytes go to .NET as a stream, because a single interop message over
// the Blazor Server connection may be at most 32 KB and a backup is usually larger.
let picked = null;

export function pick(accept) {
    picked = null;
    return new Promise((resolve) => {
        const input = document.createElement("input");
        input.type = "file";
        input.accept = accept;
        input.addEventListener("cancel", () => resolve(null));
        input.addEventListener("change", () => {
            picked = input.files?.[0] ?? null;
            resolve(picked ? picked.name : null);
        });
        input.click();
    });
}

export async function read() {
    const file = picked;
    picked = null;
    return new Uint8Array(await file.arrayBuffer());
}
