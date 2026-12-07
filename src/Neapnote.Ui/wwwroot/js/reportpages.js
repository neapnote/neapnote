// The sheets of the report. The report document holds a flow of blocks
// (.report-block); this script moves them onto fixed A4 sheets, so the preview, printing and the PDF for sharing all
// show the same pages, and writes header, footer and "Page n of m" itself (no CSS page-margin boxes needed).
// Rules: a block never breaks (one chart, one hint card, body map with table, one crash review); a heading block
// (--head) moves along with the block after it; --newpage starts a new sheet. A block taller than a sheet may break
// only where it allows it: between the items named by data-split-items (crash list, notes, marker rows), and a note
// longer than a sheet between its paragraphs and, for one very long paragraph, between words. Nothing runs over the
// edge of a sheet and nothing is lost. When done, <html data-paged="n"> and a "reportpaged" event tell whoever waits
// (the /report page, the WebView of the PDF for sharing). Only layout: the script reads and sends nothing.
(function () {
    "use strict";

    const report = document.querySelector(".report");
    if (!report) {
        return;
    }

    const fits = (body) => body.scrollHeight <= body.clientHeight + 1;
    let sheets = [];
    let body = null;

    function newSheet(first) {
        const sheet = document.createElement("section");
        sheet.className = "report-sheet";
        if (!first) {
            const head = document.createElement("header");
            head.className = "report-sheet__head";
            head.textContent = report.dataset.header || "";
            sheet.appendChild(head);
        }
        body = document.createElement("div");
        body.className = "report-sheet__body";
        sheet.appendChild(body);
        const foot = document.createElement("footer");
        foot.className = "report-sheet__foot";
        const text = document.createElement("span");
        text.textContent = report.dataset.footer || "";
        const number = document.createElement("span");
        number.className = "report-sheet__number";
        foot.append(text, number);
        sheet.appendChild(foot);
        report.appendChild(sheet);
        sheets.push(sheet);
    }

    // The rest of the block from node on (or from a text offset in it) becomes a block of its own; the original keeps
    // what came before. Ancestors that lie across the cut are copied, so a list stays a list on the next sheet.
    function splitBefore(block, node) {
        const range = document.createRange();
        range.setStartBefore(node);
        range.setEndAfter(block.lastChild);
        const rest = block.cloneNode(false);
        rest.classList.add("report-block--continued");
        rest.classList.remove("report-block--newpage");
        rest.appendChild(range.extractContents());
        return rest;
    }

    // Items the block may break between, in document order; for one item that is too tall, its paragraphs.
    function breakPoints(block) {
        const selector = block.dataset.splitItems;
        return selector ? Array.from(block.querySelectorAll(selector)) : [];
    }

    // The first point whose bottom lies below the sheet's body: the block breaks before it.
    function firstOutside(points) {
        const limit = body.getBoundingClientRect().bottom + 0.5;
        return points.findIndex((p) => p.getBoundingClientRect().bottom > limit);
    }

    // A paragraph too long for a whole sheet breaks between words: the longest start that still fits stays.
    function splitParagraph(block, paragraph) {
        const text = paragraph.textContent;
        let low = 0;
        let high = text.length;
        while (low < high) {
            const mid = Math.ceil((low + high) / 2);
            paragraph.textContent = text.slice(0, mid);
            if (fits(body)) {
                low = mid;
            } else {
                high = mid - 1;
            }
        }
        let cut = text.lastIndexOf(" ", low);
        if (cut <= 0) {
            cut = Math.max(low, 1);
        }
        paragraph.textContent = text.slice(0, cut).trimEnd();
        const marker = document.createElement("p");
        marker.textContent = text.slice(cut).trimStart();
        paragraph.after(marker);
        return splitBefore(block, marker);
    }

    // Places a block that does not fit on an empty sheet: it breaks where it may and returns the rest, or null.
    function breakOversized(block) {
        const points = breakPoints(block);
        const index = firstOutside(points);
        if (index > 0) {
            return splitBefore(block, points[index]);
        }
        // The first item alone is too tall (a long note): break between its paragraphs, else inside the paragraph.
        const item = index === 0 ? points[0] : block;
        const paragraphs = Array.from(item.querySelectorAll("p"));
        const inner = firstOutside(paragraphs);
        if (inner > 0) {
            return splitBefore(block, paragraphs[inner]);
        }
        if (inner === 0) {
            return splitParagraph(block, paragraphs[0]);
        }
        return null;
    }

    function place(block) {
        if (block.classList.contains("report-block--newpage") && body.children.length > 0) {
            newSheet(false);
        }
        body.appendChild(block);
        if (fits(body)) {
            return null;
        }
        const previous = block.previousElementSibling;
        // Only its heading above it (a heading that starts the sheet, like "Appendix: notes"): a new sheet would leave
        // the heading alone and give the block no more room. It breaks right here instead (seen on the test device).
        // Only for a block that may break (a list): one that may not still goes to a sheet of its own as before.
        const onlyHeading = body.children.length === 2 && previous !== null
            && previous.classList.contains("report-block--head") && Boolean(block.dataset.splitItems);
        if (body.children.length > 1 && !onlyHeading) {
            // A heading never stays alone at the foot of a sheet: it moves along with the block after it.
            const head = previous && previous.classList.contains("report-block--head") && body.children.length > 2 ? previous : null;
            newSheet(false);
            if (head) {
                body.appendChild(head);
            }
            body.appendChild(block);
            if (fits(body)) {
                return null;
            }
            // Still too tall: the heading (if any) leads, the block breaks below it.
        }
        return breakOversized(block);
    }

    function paginate() {
        const blocks = Array.from(report.children).filter((c) => c.classList.contains("report-block"));
        blocks.forEach((b) => b.remove());
        report.classList.add("report--paged");
        newSheet(true);
        const queue = blocks;
        let guard = 0;
        while (queue.length > 0 && guard++ < 100000) {
            const rest = place(queue.shift());
            if (rest) {
                newSheet(false);
                queue.unshift(rest);
            }
        }
        // An empty last sheet (a rest that turned out empty) would print a blank page.
        sheets = sheets.filter((s) => {
            const empty = s.querySelector(".report-sheet__body").children.length === 0 && sheets.length > 1;
            if (empty) {
                s.remove();
            }
            return !empty;
        });
        const format = report.dataset.page || "{0} / {1}";
        sheets.forEach((s, i) => {
            s.querySelector(".report-sheet__number").textContent =
                format.replace("{0}", String(i + 1)).replace("{1}", String(sheets.length));
        });
        document.documentElement.dataset.paged = String(sheets.length);
        window.dispatchEvent(new CustomEvent("reportpaged", { detail: { pages: sheets.length } }));
    }

    const start = () => (document.fonts && document.fonts.ready ? document.fonts.ready : Promise.resolve()).then(paginate);
    if (document.readyState === "complete") {
        start();
    } else {
        window.addEventListener("load", start, { once: true });
    }
})();
