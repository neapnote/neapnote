// The day ruler of the history cards. Touching (or hovering over) a day in any chart of a card draws a thin line at that
// day in every chart of the card and shows that day's values in a small popup at the finger. Everything is read from
// data attributes at the moment of the event, so a Blazor re-render (another range, another language) needs no re-attach.
// Nothing here changes what Blazor renders: the lines and the popup are empty elements Blazor leaves alone.
const handlers = new WeakMap();

export function attach(root) {
    if (!root || handlers.has(root)) {
        return;
    }

    let current = null;
    let touching = false;

    const popup = () => root.querySelector(".ruler-pop");

    function indexAt(box, clientX, days) {
        const rect = box.getBoundingClientRect();
        const fraction = rect.width > 0 ? (clientX - rect.left) / rect.width : 0;
        return Math.min(days - 1, Math.max(0, Math.floor(fraction * days)));
    }

    function hide() {
        current = null;
        const pop = popup();
        if (pop) {
            pop.hidden = true;
        }
        for (const line of root.querySelectorAll(".ruler")) {
            line.hidden = true;
        }
    }

    function show(clientX, clientY) {
        if (!current) {
            return;
        }

        const days = parseInt(root.dataset.rulerDays, 10);
        if (!(days > 0)) {
            return;
        }

        const index = indexAt(current, clientX, days);
        const left = `${((index + 0.5) / days) * 100}%`;
        for (const box of root.querySelectorAll("[data-ruler-plot]")) {
            const line = box.querySelector(".ruler");
            if (line) {
                line.style.left = left;
                line.hidden = false;
            }
        }

        const pop = popup();
        if (!pop) {
            return;
        }

        fill(pop, index, days);
        pop.hidden = false;
        place(pop, clientX, clientY);
    }

    /** At most one decimal like the app, rounded half away from zero, with the culture's separators. */
    function formatNumber(value, decimal, group) {
        const [whole, fraction] = (Math.round(Math.abs(value) * 10) / 10).toFixed(1).split(".");
        const grouped = whole.replace(/\B(?=(\d{3})+(?!\d))/g, group);
        const sign = value < 0 && (whole !== "0" || fraction !== "0") ? "-" : "";
        return sign + grouped + (fraction === "0" ? "" : decimal + fraction);
    }

    function fill(pop, index, days) {
        // Day and numbers come formatted from the app's culture, not from the WebView's locale data (it may lack a
        // language, e.g. bs): the day labels, the decimal and the group separator.
        const heading = (root.dataset.rulerDates || "").split("|")[index] || "";
        const number = { format: (value) => formatNumber(value, root.dataset.rulerDecimal || ".", root.dataset.rulerGroup || "") };
        const crash = (root.dataset.rulerCrash || "").split(",").includes(String(index));

        const rows = [];
        for (const figure of root.querySelectorAll("figure[data-ruler-values]")) {
            const raw = figure.dataset.rulerValues.split(",")[index];
            if (raw === undefined || raw === "") {
                continue;
            }

            const unit = figure.dataset.rulerUnit ? ` ${figure.dataset.rulerUnit}` : "";
            const notes = figure.dataset.rulerNotes ? JSON.parse(figure.dataset.rulerNotes) : null;
            rows.push({ label: figure.dataset.rulerLabel, value: number.format(Number(raw)) + unit, note: notes?.[index] || "" });
        }

        const marked = [];
        for (const row of root.querySelectorAll("[data-ruler-marks]")) {
            const mark = row.dataset.rulerMarks[index];
            if (mark === "1" && row.dataset.rulerYesno) {
                rows.push({ label: row.dataset.rulerLabel, value: root.dataset.rulerYes, note: "" });
            } else if (mark === "2") {
                rows.push({ label: row.dataset.rulerLabel, value: root.dataset.rulerNo, note: "" });
            } else if (mark === "1" && row.dataset.rulerNotes) {
                // A note: its label, and the beginning of its text below.
                const notes = JSON.parse(row.dataset.rulerNotes);
                rows.push({ label: row.dataset.rulerLabel, value: "", note: notes[index] || "" });
            } else if (mark === "1") {
                marked.push(row.dataset.rulerLabel);
            }
        }

        pop.replaceChildren();
        const head = document.createElement("div");
        head.className = "ruler-pop__head";
        head.textContent = heading;
        if (crash) {
            const tag = document.createElement("span");
            tag.className = "ruler-pop__crash";
            tag.textContent = root.dataset.rulerCrashText;
            head.append(tag);
        }
        pop.append(head);

        for (const row of rows) {
            const line = document.createElement("div");
            line.className = "ruler-pop__row";
            const label = document.createElement("span");
            label.textContent = row.label;
            const value = document.createElement("strong");
            value.textContent = row.value;
            line.append(label, value);
            pop.append(line);
            if (row.note) {
                const note = document.createElement("div");
                note.className = "ruler-pop__note";
                note.textContent = row.note;
                pop.append(note);
            }
        }

        if (marked.length > 0) {
            const list = document.createElement("div");
            list.className = "ruler-pop__marked";
            list.textContent = marked.join(" · ");
            pop.append(list);
        }

        if (rows.length === 0 && marked.length === 0) {
            const empty = document.createElement("div");
            empty.className = "ruler-pop__note";
            empty.textContent = root.dataset.rulerEmptyText;
            pop.append(empty);
        }
    }

    // Above the finger when there is room (a finger would cover it otherwise), else below; always inside the card.
    function place(pop, clientX, clientY) {
        const card = root.getBoundingClientRect();
        // Measured at the left edge: the popup has no fixed width, so measured at its last place it would only get the
        // room right of that place, be pushed further left, get more room and grow with every small finger movement.
        pop.style.left = "0px";
        const width = pop.offsetWidth;
        const height = pop.offsetHeight;
        const x = clientX - card.left;
        const y = clientY - card.top;
        pop.style.left = `${Math.min(Math.max(x - width / 2, 4), Math.max(4, card.width - width - 4))}px`;
        const above = y - height - 28;
        pop.style.top = `${above >= 4 ? above : y + 36}px`;
    }

    const plotOf = (target) => (target instanceof Element ? target.closest("[data-ruler-plot]") : null);

    function onDown(e) {
        const box = plotOf(e.target);
        if (!box || (e.pointerType === "mouse" && e.button !== 0)) {
            return;
        }

        current = box;
        touching = e.pointerType !== "mouse";
        show(e.clientX, e.clientY);
    }

    function onMove(e) {
        if (e.pointerType === "mouse" && e.buttons === 0) {
            const box = plotOf(e.target);
            if (!box) {
                hide();
                return;
            }

            current = box;
            show(e.clientX, e.clientY);
        } else if (current) {
            show(e.clientX, e.clientY);
        }
    }

    function onUp(e) {
        if (touching || e.type === "pointercancel") {
            touching = false;
            hide();
        }
    }

    function onLeave(e) {
        if (e.pointerType === "mouse") {
            hide();
        }
    }

    // A long press on a chart must not open the system menu.
    function onContextMenu(e) {
        if (plotOf(e.target)) {
            e.preventDefault();
        }
    }

    const listeners = [
        ["pointerdown", onDown],
        ["pointermove", onMove],
        ["pointerup", onUp],
        ["pointercancel", onUp],
        ["pointerleave", onLeave],
        ["contextmenu", onContextMenu],
    ];
    for (const [type, handler] of listeners) {
        root.addEventListener(type, handler);
    }

    handlers.set(root, { listeners });
}

export function detach(root) {
    const entry = root && handlers.get(root);
    if (!entry) {
        return;
    }

    for (const [type, handler] of entry.listeners) {
        root.removeEventListener(type, handler);
    }

    handlers.delete(root);
}
