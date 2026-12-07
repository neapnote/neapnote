// DevHost only: picks a picture with a file input, turns it upright, scales it in a canvas and returns a JPEG.
// Nothing touches the disk; the numbers come from WallpaperImage in Core.
export function pick(maxShort, maxLong, quality) {
    return new Promise((resolve, reject) => {
        const input = document.createElement("input");
        input.type = "file";
        input.accept = "image/*";
        input.addEventListener("cancel", () => resolve(null));
        input.addEventListener("change", async () => {
            const file = input.files?.[0];
            if (!file) {
                resolve(null);
                return;
            }

            try {
                const bitmap = await createImageBitmap(file, { imageOrientation: "from-image" });
                const scale = Math.min(1, maxShort / Math.min(bitmap.width, bitmap.height), maxLong / Math.max(bitmap.width, bitmap.height));
                const canvas = document.createElement("canvas");
                canvas.width = Math.max(1, Math.round(bitmap.width * scale));
                canvas.height = Math.max(1, Math.round(bitmap.height * scale));
                canvas.getContext("2d").drawImage(bitmap, 0, 0, canvas.width, canvas.height);
                bitmap.close();
                const blob = await new Promise((done) => canvas.toBlob(done, "image/jpeg", quality / 100));
                resolve(blob ? new Uint8Array(await blob.arrayBuffer()) : null);
            } catch {
                reject(new Error("unreadable"));
            }
        });
        input.click();
    });
}
