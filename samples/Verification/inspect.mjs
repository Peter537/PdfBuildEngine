import * as reader from "/reader/build/pdf.mjs";

reader.GlobalWorkerOptions.workerSrc = "/reader/build/pdf.worker.mjs";
export const readerOptions = {
    stopAtErrors: true,
    isEvalSupported: false,
    useSystemFonts: false,
    cMapUrl: "/reader/cmaps/",
    cMapPacked: true,
    standardFontDataUrl: "/reader/standard_fonts/",
    wasmUrl: "/reader/wasm/",
};

const near = (a, b) => Number.isFinite(a) && Math.abs(a - b) <= 0.000001;
export const compact = value => value.normalize("NFKC").replace(/[^\p{L}\p{N}]/gu, "");
const noWhitespace = value => value.replace(/\s/gu, "");
const matchPoint = (a, b) => a === null ? b === null : b !== null &&
    a.page === b.page && a.x === b.x && a.y === b.y;

export async function readPoint(pdf, destination) {
    if (!Array.isArray(destination) || destination.length !== 5 || destination[1]?.name !== "XYZ" || destination[4] !== 0)
        throw new Error("Unexpected local destination operands.");
    const reference = destination[0];
    return {
        page: (Number.isInteger(reference) ? reference : await pdf.getPageIndex(reference)) + 1,
        x: destination[2],
        y: destination[3],
    };
}

export async function freshPdfBytes(entry) {
    const response = await fetch("/pdf/" + entry.key, { cache: "no-store" });
    if (!response.ok)
        throw new Error("PDF transport returned " + response.status);
    const data = new Uint8Array(await response.arrayBuffer());
    const digest = await crypto.subtle.digest("SHA-256", data);
    const identity = Array.from(new Uint8Array(digest), value => value.toString(16).padStart(2, "0")).join("");
    if (identity !== entry.identity || data.length !== entry.bytes)
        throw new Error("Fresh PDF byte identity differs.");
    return data;
}

async function readOutline(pdf, entries, depth, output) {
    for (const entry of entries) {
        output.push({ depth, title: entry.title, target: await readPoint(pdf, entry.dest) });
        await readOutline(pdf, entry.items, depth + 1, output);
    }
}

async function render(page, scale, region = null, darkInk = false, sample = null, lightOnDark = false) {
    const canvas = document.createElement("canvas");
    const viewport = page.getViewport({ scale });
    canvas.width = Math.max(1, Math.ceil(region ? region.width * scale : viewport.width));
    canvas.height = Math.max(1, Math.ceil(region ? region.height * scale : viewport.height));
    const context = canvas.getContext("2d", { willReadFrequently: true });
    try {
        await page.render({
            canvasContext: context,
            viewport,
            annotationMode: reader.AnnotationMode.DISABLE,
            // In the installed reader, print intent can finish canvas work without display refresh callbacks.
            intent: "print",
            transform: region ? [1, 0, 0, 1, -region.x * scale, -region.y * scale] : undefined,
        }).promise;
        const data = context.getImageData(0, 0, canvas.width, canvas.height).data;
        if (sample) {
            const { red, green, blue } = sample.color;
            const center = 4 * (Math.floor(canvas.height / 2) * canvas.width + Math.floor(canvas.width / 2));
            return [red, green, blue].every((value, channel) => Math.abs(data[center + channel] - value) <= sample.tolerance);
        }
        if (lightOnDark) {
            let light = 0, dark = 0;
            for (let index = 0; index < data.length; index += 4) {
                if (Math.min(data[index], data[index + 1], data[index + 2]) >= 240)
                    light++;
                if (Math.max(data[index], data[index + 1], data[index + 2]) <= 10)
                    dark++;
            }
            const pixels = data.length / 4;
            return light * 100 >= 2 * pixels && dark * 100 >= 60 * pixels;
        }
        for (let index = 0; index < data.length; index += 4) {
            if (darkInk && data[index] < 110 && data[index + 1] < 130 && data[index + 2] < 150)
                return true;
            if (!darkInk && (data[index] < 249 || data[index + 1] < 249 || data[index + 2] < 249))
                return true;
        }
        return false;
    } finally {
        canvas.width = 0;
        canvas.height = 0;
    }
}

const needsTiles = (width, height) => Math.max(width, height) > 2000 ||
    Math.max(width, height) > 8 * Math.min(width, height);

async function renderWholePage(page, width, height) {
    const shortSide = Math.min(width, height);
    const longSide = Math.max(width, height);
    if (!needsTiles(width, height))
        return await render(page, Math.min(0.5, 160 / longSide));
    const scale = Math.min(0.5, 160 / shortSide);
    const extent = 480 / scale;
    let hasInk = false;
    for (let y = 0; y < height; y += extent) {
        for (let x = 0; x < width; x += extent) {
            const tile = { x, y, width: Math.min(extent, width - x), height: Math.min(extent, height - y) };
            if (await render(page, scale, tile))
                hasInk = true;
        }
    }
    return hasInk;
}

function textAtTarget(text, { x, y }, anchored) {
    if (anchored) {
        const starts = text.filter(item => item.str && Math.abs(item.transform[4] - x) <= 3 &&
            Math.abs(item.transform[5] + Math.max(item.height, Math.abs(item.transform[3])) - y) <= 3);
        return compact(starts.map(item => item.str).join(""));
    }
    return compact(text.filter(item => item.str && item.transform[4] + item.width >= x - 3 &&
        item.transform[5] <= y + 3 &&
        (item.transform[5] >= y - 48 || Math.abs(item.transform[5] + Math.max(item.height, Math.abs(item.transform[3])) - y) <= 3))
        .map(item => item.str).join(""));
}

function labelInHitArea(text, label, rect, placement, page) {
    const [left, bottom, right, top] = rect;
    const tolerance = 2;
    if (rect.length !== 4 || !rect.every(Number.isFinite) || left >= right || bottom >= top ||
        left < -tolerance || right > page.width + tolerance || bottom < -tolerance || top > page.height + tolerance ||
        left > placement.x + placement.width || right < placement.x ||
        page.height - top > placement.y + placement.height || page.height - bottom < placement.y)
        return false;
    const available = text.filter(item => item.str &&
        item.transform[4] + item.width > left - tolerance && item.transform[4] < right + tolerance &&
        item.transform[5] >= bottom - tolerance && item.transform[5] <= top + tolerance)
        .map(item => item.str).join("");
    const marker = compact(label);
    return marker ? compact(available).includes(marker) : available.includes(label.replace(/\s/g, ""));
}

function matchesQuad(annotation, witness) {
    if (!annotation.quadPoints || annotation.quadPoints.length !== witness.points.length ||
        !annotation.rect.every((value, index) => value === witness.rect[index]))
        return false;
    for (let offset = 0; offset < witness.points.length; offset += 8) {
        const ordered = values => [0, 2, 4, 6].map(index => [
            Math.fround(values[offset + index]), Math.fround(values[offset + index + 1]),
        ]).sort(([x, y], [a, b]) => x - a || y - b);
        const actual = ordered(annotation.quadPoints);
        if (!ordered(witness.points).every(([x, y], index) => x === actual[index][0] && y === actual[index][1]))
            return false;
    }
    return true;
}

export async function inspect(entry) {
    const errors = [];
    let pageCount = 0;
    let checkedPages = 0;
    const renderedPages = [];
    let seenLinks = 0;
    let seenBookmarks = 0;
    let inkPages = 0;
    let tiledPages = 0;
    let sourcePages = 0;
    let authoredTextPages = 0;
    let registrationPages = 0;
    let rasterSamples = 0;
    let inkRegions = 0;
    let contrastRegions = 0;
    let task = null;
    let identity = null;
    function check(condition, message) {
        if (!condition)
            errors.push(message);
    }

    try {
        const data = await freshPdfBytes(entry);
        identity = entry.identity;
        check(new TextDecoder().decode(data.subarray(0, 8)) === "%PDF-" + entry.version, "header");
        task = reader.getDocument({ ...readerOptions, data });
        const pdf = await task.promise;
        pageCount = pdf.numPages;
        check(pageCount === entry.pages.length, "page-count");
        const labels = await pdf.getPageLabels();
        check(entry.pages.every((page, i) => page.label === (labels?.[i] ?? null)), "page-labels");
        const outlines = [];
        await readOutline(pdf, (await pdf.getOutline()) ?? [], 1, outlines);
        seenBookmarks = outlines.length;
        check(outlines.length === entry.outlines.length && outlines.every((o, i) =>
            o.depth === entry.outlines[i].depth && o.title === entry.outlines[i].title &&
            matchPoint(o.target, entry.outlines[i].target)), "outline");
        const sources = new Map();
        for (const link of entry.links) {
            if (!sources.has(link.page))
                sources.set(link.page, []);
            sources.get(link.page).push(link);
        }
        const headings = new Map();
        for (const heading of entry.outlines) {
            if (!headings.has(heading.target.page))
                headings.set(heading.target.page, []);
            headings.get(heading.target.page).push(heading);
        }
        const targets = new Map();
        for (const link of entry.links.filter(link => link.targetMarker)) {
            if (!targets.has(link.target.page))
                targets.set(link.target.page, new Map());
            targets.get(link.target.page).set(JSON.stringify(link.target), link);
        }
        for (let index = 0; index < pageCount; index++) {
            const number = index + 1;
            const expected = entry.pages[index];
            const page = await pdf.getPage(number);
            try {
                const view = page.view;
                const actualSize = page.getViewport({ scale: 1 });
                const matchesSize = (width, height) => expected?.textSequence == null
                    ? near(width, expected?.width) && near(height, expected?.height)
                    : width === expected.width && height === expected.height;
                check(Boolean(expected) && near(view[0], 0) && near(view[1], 0) &&
                    matchesSize(view[2], view[3]), "page-box:" + number);
                check(matchesSize(actualSize.width, actualSize.height), "actual-size:" + number);
                const text = (await page.getTextContent({ disableNormalization: true })).items;
                const raw = text.map(item => item.str).join("");
                const serialized = compact(raw);
                if (entry.probe?.pageText && number === entry.probe.textPage)
                    check(noWhitespace(raw).includes(noWhitespace(entry.probe.pageText)), "exact-page-text");
                check(expected?.extractionMarkers.every(marker => serialized.includes(marker)), "extraction-text:" + number);
                check(expected?.sourceMarkers.every(marker => serialized.includes(marker)), "source-text:" + number);
                if (expected?.textSequence != null) {
                    check(serialized === expected.textSequence, "page-text-sequence:" + number);
                    authoredTextPages++;
                }
                if (expected?.sourceMarkers.length)
                    sourcePages++;
                for (const { title, target } of headings.get(number) ?? [])
                    check(textAtTarget(text, target, entry.anchoredNavigation).includes(compact(title)),
                        "heading-text:" + number + ":" + title);
                for (const { target, targetMarker } of targets.get(number)?.values() ?? [])
                    check(textAtTarget(text, target, entry.anchoredNavigation).includes(targetMarker),
                        "target-section:" + number);
                const available = [...(sources.get(number) ?? [])];
                for (const a of (await page.getAnnotations({ intent: "display" })).filter(a => a.subtype === "Link")) {
                    seenLinks++;
                    const dest = a.dest ? await readPoint(pdf, a.dest) : null;
                    const uri = a.url ?? null;
                    const label = a.contentsObj?.str ?? a.contents ?? "";
                    const found = available.findIndex(link => link.label === label && link.uri === uri && matchPoint(link.target, dest));
                    check(found >= 0, "destination");
                    const placed = found >= 0 ? available.splice(found, 1)[0] :
                        entry.links.find(link => link.page === number && link.label === label);
                    check(Boolean(placed) && labelInHitArea(text, label, a.rect, placed.placement, expected),
                        "annotation-label-area:" + number);
                    if (entry.probe?.linkRight != null)
                        check(a.rect[2] === entry.probe.linkRight, "hit-area");
                    const quad = entry.probe?.quad;
                    if (quad?.page === number && quad.label === label)
                        check(matchesQuad(a, quad), "annotation-quad");
                }
                check(available.length === 0, "destination");

                const hasInk = await renderWholePage(page, view[2], view[3]);
                if (expected?.mark) {
                    const { x, y, width, height } = expected.mark;
                    check(await render(page, 2, { x: x + width / 2, y: y + height / 2, width: 1, height: 1 }, true),
                        "registration-mark:" + number);
                    check(!await render(page, 2, { x: x - 2, y: y + height / 2, width: 1, height: 1 }),
                        "registration-clear-area:" + number);
                    registrationPages++;
                }
                if (expected?.textSequence === "" && !expected.hasInk)
                    check(!hasInk, "blank-page:" + number);
                for (const sample of (entry.rasterSamples ?? []).filter(item => item.page === number)) {
                    const spot = { x: sample.x - .5, y: sample.y - .5, width: 1, height: 1 };
                    check(await render(page, 2, spot, false, sample), "raster-color:" + number + ":" + sample.x + ":" + sample.y);
                    rasterSamples++;
                }
                for (const region of (entry.inkRegions ?? []).filter(item => item.page === number)) {
                    check((await render(page, 3, region.bounds, true)) === region.hasInk,
                        "ink-region:" + number + ":" + region.bounds.x + ":" + region.bounds.y);
                    inkRegions++;
                }
                check(!expected?.hasInk || hasInk, "page-paint:" + number);
                if (hasInk)
                    inkPages++;
                if (needsTiles(view[2], view[3]))
                    tiledPages++;
                checkedPages++;
                renderedPages.push(number);
                if (entry.probe?.ink && number === (entry.probe.clipTextOrigin?.page ?? 1))
                    check(await render(page, 3, entry.probe.ink, true), "visible-ink");
                if (entry.probe?.contrast?.page === number) {
                    check(await render(page, 3, entry.probe.contrast.crop, false, null, true), "header-contrast");
                    contrastRegions++;
                }
                if (index === 0 && entry.probe) {
                    if (entry.probe.firstAmount && entry.probe.secondAmount) {
                        const first = serialized.indexOf(compact(entry.probe.firstAmount));
                        const second = serialized.indexOf(compact(entry.probe.secondAmount));
                        check(first >= 0 && second > first, "record");
                    }
                    if (entry.probe.clearArea)
                        check(!await render(page, 2, entry.probe.clearArea), "unexpected-ink");
                }
            } finally {
                page.cleanup();
            }
        }
    } catch (error) {
        errors.push(String(error));
    } finally {
        await task?.destroy();
    }

    const expectedFault = {
        record: "record", paint: "visible-ink", occlusion: "visible-ink", clip: "visible-ink", destination: "destination",
        precision: "destination", "signed-text": "exact-page-text", "middle-text": "exact-page-text",
        "locale-text": "exact-page-text", "valve-record": "exact-page-text", "valve-destination": "destination",
        "valve-row-order": "exact-page-text",
        "blank-ink": "unexpected-ink", "hit-area": "hit-area", quad: "annotation-quad",
        "header-contrast": "header-contrast",
    }[entry.probe?.fault] ?? null;
    const unique = Array.from(new Set(errors));
    const ok = expectedFault === null ? unique.length === 0 : unique.length === 1 && unique[0] === expectedFault;
    return {
        key: entry.key, id: entry.id, version: entry.version, runId: entry.runId, identity,
        pageCount, checkedPages, renderedPages,
        links: seenLinks, bookmarks: seenBookmarks, inkPages, tiledPages, sourcePages, authoredTextPages,
        registrationPages, rasterSamples, inkRegions, contrastRegions, expectedFault, findings: unique,
        passed: ok && identity === entry.identity && pageCount === entry.pages.length && checkedPages === pageCount,
    };
}
export { reader };
