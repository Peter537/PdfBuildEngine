const output = document.querySelector("#status");
const frames = new Map();
const retry = document.querySelector("#retry");
let polling = true;
let seen = new Map();
retry.addEventListener("click", () => {
    for (const frame of frames.values())
        frame.element.remove();
    frames.clear();
    fetch("/retry", { method: "POST" }).then(() => {
        seen.clear();
        if (!polling) {
            polling = true;
            refresh();
        }
    });
});

function addFrame(id) {
    const element = document.createElement("iframe");
    element.title = "PDF batch " + id;
    // Keep the frame in the viewport so its reader can schedule canvas rendering.
    element.style.cssText = "position:fixed;top:0;left:0;width:1px;height:1px;border:0;pointer-events:none";
    element.tabIndex = -1;
    element.setAttribute("aria-hidden", "true");
    element.src = "/batch/" + id;
    document.body.append(element);
    frames.set(id, { element, started: Date.now() });
    seen.set(id, (seen.get(id) ?? 0) + 1);
}

async function refresh() {
    try {
        const response = await fetch("/progress", { cache: "no-store" });
        if (!response.ok)
            throw new Error("Cannot read the corpus status.");
        const state = await response.json();
        document.querySelector("#error").textContent = "";
        const done = new Set(state.completed);
        for (const [id, frame] of frames) {
            if (done.has(id) || Date.now() - frame.started > 240000) {
                frame.element.remove();
                frames.delete(id);
            }
        }
        for (const id of state.batches) {
            if (frames.size >= 8)
                break;
            if (!done.has(id) && !frames.has(id) && (seen.get(id) ?? 0) < 3)
                addFrame(id);
        }
        output.textContent = state.files + " PDFs checked · " + state.pages + " pages rendered · " +
            state.completed.length + " of " + state.batches.length + " ready batches · " +
            state.failures.length + " unexpected results";
        output.dataset.state = JSON.stringify(state);
        const failures = document.querySelector("#failures");
        failures.replaceChildren(...state.failures.slice(0, 30).map(failure => {
            const row = document.createElement("li");
            const link = document.createElement("a");
            link.href = "/batch/" + failure.batch;
            link.textContent = "Batch " + failure.batch;
            row.append(link, " " + failure.key + " " + failure.findings.join(", "));
            return row;
        }));
        const pending = document.querySelector("#pending");
        pending.replaceChildren(...state.batches.filter(id => !done.has(id)).map(id => {
            const anchor = document.createElement("a");
            anchor.href = "/batch/" + id;
            anchor.textContent = "Batch " + id;
            return anchor;
        }));
    } catch (error) {
        document.querySelector("#error").textContent = String(error);
    }
    if (polling)
        setTimeout(refresh, 1700);
}

await refresh();
