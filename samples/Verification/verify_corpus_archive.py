"""Rehash archived PDFs or compare a fresh Browser run with an older archive."""

import argparse
import json
from pathlib import Path
import re

from corpus import file_identity, read, require


def read_browser_identity(proof):
    # Older archives prefix the filename with a run label. Never guess between reports.
    matches = [path for path in proof.iterdir()
               if path.name == "browser-identity.json" or path.name.endswith("-browser-identity.json")]
    require(len(matches) == 1, "Expected exactly one browser identity report.")
    report = matches[0]
    require(report.is_file() and report.resolve().parent == proof.resolve(),
            "Invalid browser identity report path.")
    return read(report)


def verify_archive(archive, removed_run, allowed_roots):
    require(not removed_run.exists(), f"The managed working directory still exists: {removed_run}.")
    report = read(archive / "evidence.json")
    provenance = read(archive / "local-provenance.json")
    files = provenance["files"]
    expected = {row["key"]: (row["version"], row["pageCount"], row["pdf"]) for row in report["cases"]}
    links = {}
    index = (archive / "Index.md").read_text(encoding="utf-8")
    for label, target in re.findall(r"^- \[([^\]]+)\]\(([^)]+)\)$", index, re.MULTILINE):
        path = (archive / target).resolve(strict=True)
        require(path.is_relative_to(archive) and path.is_file(), f"Invalid archive evidence link: {label}.")
    for line in index.splitlines():
        match = re.fullmatch(r"\| (.+?\.pdf) \| (1\.7|2\.0) \| (\d+) \| \[Open\]\((.+)\) \|", line)
        require("[Open](" not in line or match, "Malformed PDF link in the archive index.")
        if match:
            name, version, pages, target = match.groups()
            require(name not in links, f"Duplicate archive index row: {name}.")
            links[name] = version, int(pages), target
    require(links == expected and set(files) == set(expected)
            and report["files"] == len(links) == len(report["cases"])
            and report["pages"] == sum(row[1] for row in links.values()), "Archive index and report differ.")
    total_bytes = 0
    for key, (_, _, name) in links.items():
        path = (archive / name).resolve(strict=True)
        require(any(path.is_relative_to(root) for root in (archive, *allowed_roots)),
                f"Archive link is outside the approved retained roots: {key}.")
        row = files[key]
        require(path.stat().st_size == row["bytes"] and file_identity(path) == row["sha256"],
                f"Archived PDF bytes differ: {key}.")
        total_bytes += row["bytes"]

    inputs = provenance["inputs"]
    proof = archive / "independent-proofs"
    consumer = read(proof / "package-consumer-identity.json")
    require(inputs["packageConsumer"] == consumer and consumer["runId"] == inputs["runId"]
            and consumer["packageSha256"] == consumer["restoredPackageSha256"] == inputs["package"],
            "Archived consumer identity differs from sealed inputs.")
    for row in consumer["outputs"]:
        record = files["public/" + row["file"]]
        require((record["sha256"], record["bytes"], record["expectationSha256"])
                == (row["sha256"], row["bytes"], row["sidecarSha256"]),
                f"Archived consumer output differs: {row['file']}.")
    browser = read_browser_identity(proof)
    require(browser["files"] == len(links) and browser["pages"] == report["pages"]
            and browser["runId"] == inputs["runId"] and browser["checker"] == provenance["checker"]
            and browser["unexpected"] == 0, "Archived Browser summary differs from sealed inputs.")
    for name in ("live", "navigation"):
        ledger = provenance[name]
        document = archive / f"{name}-observations.json"
        observations = read(document)["observations"]
        if "publicSha256" in ledger:
            require(file_identity(document) == ledger["publicSha256"], f"Archived {name} observation content differs.")
        require(browser[name + "Sha256"] == ledger["sha256"]
                and {row["file"] for row in ledger["files"]} == {row["file"] for row in observations}
                and all(files[row["file"]]["sha256"] == row["sha256"] for row in ledger["files"]),
                f"Archived {name} observations differ from sealed inputs.")
    return dict(filesVerified=len(links), pages=report["pages"], bytesVerified=total_bytes,
                newRetainedBytes=report["newRetainedBytes"], runId=inputs["runId"], rawRunRemoved=True)


def verify_parity(run, previous, added, changed=frozenset()):
    prior = read(previous / "local-provenance.json")["files"]
    index = read(run / "browser-batches/index.json")
    run_id = read(run / "gate-inputs.json")["runId"]
    require(index["runId"] == run_id, "The Browser inventory belongs to another run.")
    rows = [member for batch in index["batches"].values() for member in batch]
    current = {row["key"]: row for row in rows}
    require(len(current) == len(rows) and changed <= set(prior) <= set(current) and set(current) - set(prior) == added,
            "Browser inventory differs from the accepted archive and declared additions.")
    for key, old in prior.items():
        pdf = (run / key).resolve(strict=True)
        sidecar = pdf.with_suffix(".pdf.json").resolve(strict=True)
        row = current[key]
        require(pdf.is_relative_to(run) and sidecar.is_relative_to(run) and file_identity(pdf) == row["identity"]
                and file_identity(sidecar) == row["expectation"],
                f"Current PDF or sidecar differs from its Browser receipt: {key}.")
        unchanged = (row["identity"] == old["sha256"] and row["expectation"] == old["expectationSha256"]
                     and pdf.stat().st_size == old["bytes"])
        require(unchanged == (key not in changed),
                f"PDF or sidecar differs from the accepted archive: {key}.")
    return dict(gateMatches=len(prior) - len(changed), added=sorted(added), changed=sorted(changed), runId=run_id)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    actions = parser.add_subparsers(dest="action", required=True)
    archive = actions.add_parser("archive")
    archive.add_argument("archive", type=Path)
    archive.add_argument("removed_run", type=Path)
    archive.add_argument("--retained-root", action="append", type=Path, default=[])
    parity = actions.add_parser("parity")
    parity.add_argument("run", type=Path)
    parity.add_argument("previous", type=Path)
    parity.add_argument("--added", action="append", default=[])
    parity.add_argument("--changed", action="append", default=[])
    args = parser.parse_args()
    if args.action == "archive":
        result = verify_archive(args.archive.resolve(strict=True), args.removed_run.resolve(),
                                [root.resolve(strict=True) for root in args.retained_root])
    else:
        result = verify_parity(args.run.resolve(strict=True), args.previous.resolve(strict=True),
                               set(args.added), set(args.changed))
    print(json.dumps(result, indent=2))
