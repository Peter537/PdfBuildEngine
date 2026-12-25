import { reader, readerOptions, readPoint, freshPdfBytes } from "/inspect.mjs";

const output = document.querySelector("#status");
const entry = JSON.parse(document.querySelector("#expected").textContent);
const container = document.querySelector("#container");
const viewer = document.querySelector("#viewer");
const landing = document.querySelector("#landing");
const pageInput = document.querySelector("#pages");
const pageLabel = document.querySelector("#page-label");
const zoom = document.querySelector("#zoom");
const back = document.querySelector("#history-back");
const forward = document.querySelector("#history-forward");
const matches = document.querySelector("#matches");
const query = document.querySelector("#query");
const cssPixelsPerPoint = 96 / 72;

function showError(error) {
    output.textContent = String(error);
    output.dataset.error = "true";
    delete output.dataset.ready;
}

function linkArea(link, annotation, viewport) {
    const [x1, y1, x2, y2] = viewport.convertToViewportRectangle(annotation.rect);
    const left = Math.min(x1, x2), top = Math.min(y1, y2);
    Object.assign(link.style, {
        left: left + "px", top: top + "px", width: Math.abs(x2 - x1) + "px", height: Math.abs(y2 - y1) + "px",
    });
    const quadrilaterals = annotation.quadPoints;
    if (!quadrilaterals?.length)
        return;
    const paths = [];
    for (let offset = 0; offset < quadrilaterals.length; offset += 8) {
        const [a, b, c, d, e, f, g, h] = quadrilaterals.slice(offset, offset + 8);
        const polygon = [[a, b], [c, d], [g, h], [e, f]].map(([x, y]) => {
            const [px, py] = viewport.convertToViewportPoint(x, y);
            return (px - left) + "," + (py - top);
        });
        paths.push("M" + polygon.join(" L") + " Z");
    }
    link.style.clipPath = 'path("' + paths.join(" ") + '")';
}

const folded = value => value.normalize("NFC").toLowerCase();
const structureRoles = {
    Document: "document", Sect: "group", P: "paragraph",
    Table: "table", TR: "row", TH: "columnheader", TD: "cell",
    L: "list", LI: "listitem", Figure: "figure", Caption: "caption",
};

function appendStructure(parent, item) {
    const node = document.createElement("span");
    parent.append(node);
    if (item.type) {
        node.setAttribute("aria-owns", item.id);
        return;
    }
    const heading = /^H([1-6])?$/u.exec(item.role);
    if (heading) {
        node.setAttribute("role", "heading");
        node.setAttribute("aria-level", heading[1] ?? "2");
    } else if (structureRoles[item.role]) {
        node.setAttribute("role", structureRoles[item.role]);
    }
    if (item.lang)
        node.lang = item.lang;
    if (item.alt)
        node.setAttribute("aria-label", item.alt);
    for (const child of item.children)
        appendStructure(node, child);
}

try {
    const data = await freshPdfBytes(entry);
    output.dataset.identity = entry.identity;
    if (entry.runId)
        output.dataset.runId = entry.runId;
    const task = reader.getDocument({ ...readerOptions, data });
    window.addEventListener("pagehide", () => { void task.destroy(); }, { once: true });
    const pdf = await task.promise;
    const labels = await pdf.getPageLabels();
    const history = [{ page: 1 }];
    let position = 0;
    let rendered = [];
    let operation = Promise.resolve();
    let search = "";
    let pendingPage = false;

    function enqueue(action) {
        operation = operation.then(action).catch(showError);
    }

    function bookmarkLink(node, title, rawDestination) {
        const link = document.createElement("a");
        link.title = title;
        link.setAttribute("aria-label", title);
        if (rawDestination) {
            link.href = "#" + encodeURIComponent(JSON.stringify(rawDestination));
            link.addEventListener("click", event => {
                event.preventDefault();
                const linkPage = node.closest(".page")?.dataset.page;
                const sourcePage = Number(linkPage ?? pageInput.value);
                const activation = !event.isTrusted || !Number.isInteger(sourcePage) || sourcePage < 1 ? null : {
                    sourcePage, label: title, input: event.detail > 0 ? "pointer" : "keyboard",
                    ...(linkPage === undefined ? { kind: "outline" } : {}),
                };
                enqueue(async () => {
                    const dest = typeof rawDestination === "string" ? await pdf.getDestination(rawDestination) : rawDestination;
                    await navigate(await readPoint(pdf, dest), activation);
                });
            });
        }
        node.append(link);
        return link;
    }

    function outline(list, items) {
        for (const item of items) {
            const li = document.createElement("li");
            bookmarkLink(li, item.title, item.dest).textContent = item.title;
            if (item.items.length) {
                const nested = document.createElement("ol");
                outline(nested, item.items);
                li.append(nested);
            }
            list.append(li);
        }
    }

    function textMatches(content, layer) {
        let text = "";
        const spans = [];
        for (const item of content.items) {
            if (item.str === undefined)
                continue;
            const start = text.length;
            text += folded(item.str);
            spans.push({ start, end: text.length, node: layer?.textDivs[spans.length] });
            if (item.hasEOL)
                text += " ";
        }
        for (const span of spans)
            span.node?.classList.remove("match");
        let count = 0;
        for (let index = search ? text.indexOf(search) : -1; index >= 0; index = text.indexOf(search, index + search.length)) {
            count++;
            if (layer)
                for (const span of spans)
                    if (span.start < index + search.length && span.end > index)
                        span.node?.classList.add("match");
        }
        return count;
    }

    function showPageLabel(number) {
        if (!pendingPage)
            pageInput.value = String(number);
        pageLabel.textContent = labels?.[number - 1] ?? String(number);
    }

    async function renderPage(page) {
        const full = page.getViewport({ scale: 1 });
        const scale = zoom.value === "page-fit"
            ? Math.min((container.clientWidth - 24) / full.width, (container.clientHeight - 24) / full.height)
            : Number(zoom.value) * cssPixelsPerPoint;
        const viewport = page.getViewport({ scale });
        const sheet = document.createElement("div");
        sheet.className = "page";
        const label = labels?.[page.pageNumber - 1] ?? String(page.pageNumber);
        sheet.dataset.page = String(page.pageNumber);
        sheet.setAttribute("role", "region");
        sheet.setAttribute("aria-label", "Page " + label);
        sheet.style.cssText = "width:" + viewport.width + "px;height:" + viewport.height +
            "px;--total-scale-factor:" + (scale * page.userUnit);
        const canvas = document.createElement("canvas");
        const density = Math.min(window.devicePixelRatio || 1, 2000 / Math.max(viewport.width, viewport.height));
        canvas.width = Math.max(1, Math.ceil(viewport.width * density));
        canvas.height = Math.max(1, Math.ceil(viewport.height * density));
        const text = document.createElement("div");
        text.className = "textLayer";
        const links = document.createElement("div");
        links.className = "annotationLayer";
        sheet.append(canvas, text, links);
        viewer.append(sheet);

        await page.render({
            canvasContext: canvas.getContext("2d"),
            viewport,
            transform: [density, 0, 0, density, 0, 0],
            annotationMode: reader.AnnotationMode.DISABLE,
            intent: "print",
        }).promise;
        if (entry.probe?.scaleMark?.page === page.pageNumber) {
            const { x, y, width, height } = entry.probe.scaleMark.search;
            // A partially covered edge can miss the ink threshold at screen resolution.
            // Supersample thin rulers only. Square body-paint probes must inspect the displayed canvas.
            const ruler = width > height && width * viewport.scale * 5 <= 4095
                && height * viewport.scale * 5 <= 63;
            const samplesPerPixel = ruler ? 5 : density;
            const factor = samplesPerPixel * viewport.scale;
            const left = Math.max(0, Math.floor(x * factor));
            const top = Math.max(0, Math.floor(y * factor));
            const span = Math.ceil(Math.min(viewport.width * samplesPerPixel, (x + width) * factor)) - left;
            const rows = Math.ceil(Math.min(viewport.height * samplesPerPixel, (y + height) * factor)) - top;
            if (span > 0 && rows > 0) {
                let context = canvas.getContext("2d");
                if (ruler) {
                    const strip = document.createElement("canvas");
                    strip.width = span;
                    strip.height = rows;
                    context = strip.getContext("2d", { willReadFrequently: true });
                    await page.render({
                        canvasContext: context,
                        viewport,
                        transform: [samplesPerPixel, 0, 0, samplesPerPixel, -left, -top],
                        annotationMode: reader.AnnotationMode.DISABLE,
                        intent: "print",
                    }).promise;
                }
                const pixels = context.getImageData(ruler ? 0 : left, ruler ? 0 : top, span, rows).data;
                let first = span;
                let last = -1;
                for (let row = 0; row < rows; row++)
                    for (let column = 0; column < span; column++) {
                        const pixel = (row * span + column) * 4;
                        if (Math.max(pixels[pixel], pixels[pixel + 1], pixels[pixel + 2]) <= 158) {
                            first = Math.min(first, column);
                            last = Math.max(last, column);
                        }
                    }
                if (last >= 0)
                    sheet.dataset.scaleMark = JSON.stringify([
                        Math.round((left + first) / samplesPerPixel), Math.round((left + last + 1) / samplesPerPixel),
                    ]);
            }
        }
        const content = await page.getTextContent({ includeMarkedContent: true });
        const layer = new reader.TextLayer({ textContentSource: content, container: text, viewport });
        await layer.render();
        textMatches(content, layer);
        for (const item of await page.getAnnotations({ intent: "display" })) {
            if (item.subtype !== "Link")
                continue;
            const link = bookmarkLink(links, item.contentsObj?.str ?? item.contents ?? "", item.dest);
            link.id = item.id;
            if (item.url)
                link.href = item.url;
            linkArea(link, item, viewport);
        }
        const tree = await page.getStructTree();
        if (tree) {
            const structure = document.createElement("div");
            structure.className = "structTree";
            appendStructure(structure, tree);
            sheet.append(structure);
        }
        return { page, sheet, viewport, content, layer };
    }

    async function show(target) {
        delete landing.dataset.activation;
        for (const { page, sheet } of rendered) {
            sheet.querySelector("canvas").width = 0;
            page.cleanup();
        }
        viewer.replaceChildren();
        const active = await renderPage(await pdf.getPage(target.page));
        rendered = [active];
        // Keep one following page available for selection through a physical page break.
        if (target.page < pdf.numPages)
            rendered.push(await renderPage(await pdf.getPage(target.page + 1)));

        const { sheet, viewport } = active;
        showPageLabel(target.page);
        const destination = target.x !== undefined;
        const [x, y] = destination ? viewport.convertToViewportPoint(target.x, target.y) : [0, 0];
        const requested = [x + sheet.offsetLeft - 16, y + sheet.offsetTop - 16].map(value => Math.max(0, value));
        container.scrollTo({ left: requested[0], top: requested[1] });
        landing.dataset.page = String(target.page);
        landing.dataset.sequence = String(Number(landing.dataset.sequence ?? 0) + 1);
        if (destination) {
            landing.dataset.x = String(target.x);
            landing.dataset.y = String(target.y);
            landing.textContent = "Destination on page " + target.page;
            const sheetRect = sheet.getBoundingClientRect();
            const containerRect = container.getBoundingClientRect();
            landing.dataset.geometry = JSON.stringify({
                scale: viewport.scale,
                pageCss: [sheet.offsetLeft, sheet.offsetTop],
                requestedScrollCss: requested,
                actualScrollCss: [container.scrollLeft, container.scrollTop],
                maximumScrollCss: [container.scrollWidth - container.clientWidth, container.scrollHeight - container.clientHeight],
                destinationCss: [x + sheetRect.left - containerRect.left, y + sheetRect.top - containerRect.top],
            });
        } else {
            delete landing.dataset.x;
            delete landing.dataset.y;
            delete landing.dataset.geometry;
            landing.textContent = "";
        }
        back.disabled = position === 0;
        forward.disabled = position + 1 === history.length;
    }

    async function navigate(target, activation = null) {
        history.splice(++position, history.length, target);
        await show(target);
        if (activation)
            landing.dataset.activation = JSON.stringify({ ...activation, sequence: Number(landing.dataset.sequence) });
    }

    outline(document.querySelector("#outline"), (await pdf.getOutline()) ?? []);
    pageInput.max = String(pdf.numPages);
    await show(history[0]);
    pageInput.disabled = false;
    document.querySelector("#page-selection button").disabled = false;
    output.textContent = entry.key + " · " + pdf.numPages + " pages";
    output.dataset.ready = "true";

    pageInput.addEventListener("input", () => { pendingPage = true; });
    document.querySelector("#page-selection").addEventListener("submit", event => {
        event.preventDefault();
        const page = Number(pageInput.value);
        pendingPage = false;
        enqueue(() => navigate({ page }));
    });
    zoom.addEventListener("change", () => enqueue(() => show(history[position])));
    back.addEventListener("click", () => enqueue(async () => {
        if (position > 0)
            await show(history[--position]);
    }));
    forward.addEventListener("click", () => enqueue(async () => {
        if (position + 1 < history.length)
            await show(history[++position]);
    }));
    container.addEventListener("scroll", () => {
        const next = rendered[1];
        if (next)
            showPageLabel(container.scrollTop + 1 >= next.sheet.offsetTop ? next.page.pageNumber : rendered[0].page.pageNumber);
    });
    document.querySelector("#search").addEventListener("submit", event => {
        event.preventDefault();
        const value = folded(query.value.trim());
        enqueue(async () => {
            search = value;
            let total = 0;
            let first = 0;
            for (let number = 1; search && number <= pdf.numPages; number++) {
                const visible = rendered.find(item => item.page.pageNumber === number);
                const page = visible?.page ?? await pdf.getPage(number);
                const count = textMatches(visible?.content ?? await page.getTextContent(), visible?.layer);
                if (count > 0 && !first)
                    first = number;
                total += count;
                if (!visible)
                    page.cleanup();
            }
            if (!search)
                for (const item of rendered)
                    textMatches(item.content, item.layer);
            matches.textContent = total + " matches";
            if (first && !rendered.some(item => item.page.pageNumber === first))
                await navigate({ page: first });
            viewer.querySelector(".match")?.scrollIntoView({ block: "nearest", inline: "nearest" });
        });
    });
} catch (error) {
    showError(error);
}
