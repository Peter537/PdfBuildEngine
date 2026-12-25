import { inspect } from "/inspect.mjs";

const entries = JSON.parse(document.querySelector("#expected").textContent);
const output = document.querySelector("#status");
const results = [];
for (const entry of entries) {
    results.push(await inspect(entry));
    output.textContent = results.length + " of " + entries.length + " PDFs checked";
}
const saved = await fetch(output.dataset.endpoint, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(results),
});
if (!saved.ok)
    throw new Error("The result ledger rejected this batch.");
output.dataset.saved = "true";
output.textContent += " · " + results.filter(result => !result.passed).length + " unexpected results";
