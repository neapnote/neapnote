// DevHost only. copy: a public text that stays. copySensitive: copies a sensitive text and clears it after the given time, but only while it is still ours.
export async function copySensitive(text, clearAfterMs) {
    try {
        await navigator.clipboard.writeText(text);
    } catch {
        return false;
    }

    setTimeout(async () => {
        try {
            if (await navigator.clipboard.readText() === text) {
                await navigator.clipboard.writeText("");
            }
        } catch {
            // Reading refused (permission, focus): leave the clipboard alone rather than clear something else.
        }
    }, clearAfterMs);
    return true;
}

export async function copy(text) {
    try {
        await navigator.clipboard.writeText(text);
        return true;
    } catch {
        return false;
    }
}
