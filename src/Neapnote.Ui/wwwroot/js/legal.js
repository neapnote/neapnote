// Brings a section of a legal text to the top at once, without an animation.
export function showSection(id) {
    const heading = document.getElementById(id);
    if (heading) {
        heading.scrollIntoView({ block: "start", behavior: "auto" });
    }
}
