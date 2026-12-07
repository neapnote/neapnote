// Applies theme, font and language to the root element. Loaded on demand by ThemeHost.
export function apply(theme, font, largeText, lang, wallpaper) {
    const root = document.documentElement;
    root.dataset.theme = theme;
    root.dataset.font = font;
    root.dataset.wallpaper = wallpaper;
    root.toggleAttribute("data-large-text", largeText);
    root.lang = lang;
}

// The own wallpaper: the JPEG bytes become a blob URL that lives in memory only. It feeds the layer
// behind every page and the thumbnail in the settings (--wallpaper-picture); data-has-picture tells the stylesheet.
// null removes the picture. Called only when the picture changes; the dimming has its own call.
let pictureUrl = null;

export function setPicture(bytes) {
    const root = document.documentElement;
    let layer = document.getElementById("wallpaper-photo");
    if (pictureUrl) {
        URL.revokeObjectURL(pictureUrl);
        pictureUrl = null;
    }

    if (!bytes) {
        layer?.remove();
        root.style.removeProperty("--wallpaper-picture");
        root.removeAttribute("data-has-picture");
        return;
    }

    if (!layer) {
        layer = document.createElement("div");
        layer.id = "wallpaper-photo";
        layer.className = "wallpaper-photo";
        layer.setAttribute("aria-hidden", "true");
        document.body.prepend(layer);
    }

    pictureUrl = URL.createObjectURL(new Blob([bytes], { type: "image/jpeg" }));
    root.style.setProperty("--wallpaper-picture", `url("${pictureUrl}")`);
    root.setAttribute("data-has-picture", "");
}

// How far the picture is toned down towards the theme's background, in percent.
export function setPictureDim(percent) {
    document.documentElement.style.setProperty("--wallpaper-dim", String(percent / 100));
}

// Opens the native picker of a date input; browsers only do this on their own for the small icon.
export function showPicker(input) {
    if (input && typeof input.showPicker === "function") {
        try {
            input.showPicker();
        } catch {
            // Not allowed without a user gesture or already open; the input keeps working for typing.
        }
    }
}
