"""Serve freshly generated fixtures to a local PDF.js viewer and reconcile the receipts."""
import argparse
import hashlib
import html
import json
import math
import os
import re
import secrets
import shutil
import subprocess
import sys
import tempfile
import time
from collections import Counter
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from threading import Lock
from urllib.parse import parse_qs, urlsplit
from zipfile import ZipFile


SOURCE = Path(__file__).resolve().parent
REPO = SOURCE.parent.parent
KEY = re.compile(r"(?:[a-z0-9-]+/)?[a-z0-9-]+-pdf(?:17|20)\.pdf")
PUBLIC_CASES = {
    "fixed": "public-fixed", "flow": "public-flow",
    "media": "public-media", "getting-started": "getting-started",
}
GALLERY_CASES = (
    "intro-letter", "invoice", "receipt", "shipping-label", "annual-report", "field-manual",
    "photo-inspection", "catalogue", "event-programme", "landscape-schedule", "photo-caption-fault",
)
PACKAGE_CASES = (
    "package-consumer", "package-settlement", "package-settlement-sign-fault",
    "package-exposure-audit", "package-exposure-alpha-control",
    "package-tutorial", "package-localized-photo", "package-localized-photo-alpha-control",
    "package-workshop-recorded", "package-workshop-replayed",
)
PACKAGE_RUN = "generated-fixtures-with-package"
BASELINE_ROSTER = SOURCE / "baseline-roster.json"
DEFAULT_SUITES = ("organisation", "campaign", "default", "checks")
VERSIONS = (("1.7", "17"), ("2.0", "20"))
FIXTURE_CHECKER = "ledger-calibration"
GATE_BUILDS = (
    "src/PdfBuildEngine", "samples/PdfBuildEngine.Samples", "samples/PdfBuildEngine.GettingStarted",
    "samples/PdfBuildEngine.StressSamples", "tests/PdfBuildEngine.Tests", "benchmarks/PdfBuildEngine.Benchmarks",
)
GATE_PACKAGE = REPO / "src/PdfBuildEngine/bin/Release/PdfBuildEngine.0.1.0.nupkg"
GATE_LIBRARY = "src/PdfBuildEngine/bin/Release/net10.0/PdfBuildEngine.dll"
GATE_SYMBOLS = GATE_LIBRARY.removesuffix(".dll") + ".pdb"
RELEASE_REPOSITORY_URL = "https://github.com/Peter537/PdfBuildEngine"
BROWSER_CONTROLS = {
    "record": "record", "paint": "visible-ink", "occlusion": "visible-ink",
    "clip": "visible-ink", "destination": "destination",
    "precision": "destination", "signed-text": "exact-page-text", "middle-text": "exact-page-text",
    "locale-text": "exact-page-text", "valve-record": "exact-page-text", "valve-destination": "destination",
    "valve-row-order": "exact-page-text",
    "blank-ink": "unexpected-ink", "hit-area": "hit-area", "quad": "annotation-quad",
    "header-contrast": "header-contrast",
}
STRUCTURAL_CONTROLS = {"unicode": "exact-unicode", "language": "cell-language"}


def require(valid, message):
    if not valid:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_bytes())


def save(path, data):
    temporary = path.with_name(path.name + ".tmp")
    try:
        temporary.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")
        for attempt in range(10):
            try:
                temporary.replace(path)
                break
            except PermissionError:
                if os.name != "nt" or attempt == 9:
                    raise
                time.sleep(0.05 * (attempt + 1))
    finally:
        temporary.unlink(missing_ok=True)


def file_identity(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def frozen_inputs(fonts):
    names = subprocess.check_output(
        ["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard"], cwd=REPO
    ).decode("utf-8").split("\0")
    source = hashlib.sha256()
    for name in sorted(set(filter(None, names))):
        source.update(name.encode("utf-8") + b"\0")
        file = REPO / name
        source.update(file_identity(file).encode("ascii") if file.is_file() else b"absent")
    binaries = {}
    for project in GATE_BUILDS:
        directory = REPO / project / "bin/Release/net10.0"
        require((directory / (Path(project).name + ".dll")).is_file(), "Build before freezing the corpus.")
        for binary in sorted(directory.rglob("*")):
            if binary.is_file() and (binary.suffix.lower() in {".dll", ".exe"}
                                     or binary.name.endswith((".deps.json", ".runtimeconfig.json"))):
                binaries[binary.relative_to(REPO).as_posix()] = file_identity(binary)
    require((REPO / GATE_SYMBOLS).is_file(), "Build the Release portable symbols before freezing the corpus.")
    binaries[GATE_SYMBOLS] = file_identity(REPO / GATE_SYMBOLS)
    return {
        "head": subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=REPO, text=True).strip(),
        "source": source.hexdigest(),
        "binaries": binaries,
        "fonts": [file_identity(Path(font)) for font in fonts],
    }


def freeze(output, fonts, candidate_package=None, candidate_sha256=None, source_commit=None):
    state = output / "gate-inputs.json"
    require(len(fonts) == 4 and not state.exists(), "Use a fresh run and exactly four verification fonts.")
    resolved = [str(font.resolve(strict=True)) for font in fonts]
    current = frozen_inputs(resolved)
    if any((candidate_package, candidate_sha256, source_commit)):
        require(candidate_package and re.fullmatch(r"[0-9a-f]{64}", candidate_sha256 or "")
                and re.fullmatch(r"[0-9a-f]{40}", source_commit or ""),
                "Supply the candidate file, expected SHA-256 and full commit together.")
        candidate = candidate_package.resolve(strict=True)
        require(file_identity(candidate) == candidate_sha256, "The supplied candidate SHA-256 differs.")
        current["candidate"] = {
            "path": str(candidate), "sha256": candidate_sha256,
            "repositoryUrl": RELEASE_REPOSITORY_URL, "sourceCommit": source_commit,
        }
        verify_candidate_checkout(current, current["candidate"])
    save(state, {"fontPaths": resolved, "runId": secrets.token_hex(16), **current})


def verify_candidate_checkout(current, candidate):
    status = subprocess.check_output(["git", "status", "--porcelain", "--untracked-files=all"], cwd=REPO)
    require(not status and current["head"] == candidate["sourceCommit"],
            "The committed candidate requires a clean checkout of the expected source commit.")


def package_path(state):
    candidate = state.get("candidate")
    return Path(candidate["path"]) if candidate else GATE_PACKAGE


def verify_inputs(output, *, seal=False):
    state = output / "gate-inputs.json"
    prior = read(state)
    current = frozen_inputs(prior["fontPaths"])
    require(all(prior[key] == value for key, value in current.items()),
            "The source, build or fonts changed during verification; use a fresh run.")
    candidate = prior.get("candidate")
    if candidate:
        verify_candidate_checkout(current, candidate)
    with package_path(prior).open("rb") as stream:
        package = hashlib.file_digest(stream, "sha256").hexdigest()
        if candidate:
            require(package == candidate["sha256"], "The frozen candidate SHA-256 differs.")
        if seal:
            require("package" not in prior, "The package is already sealed for this run.")
            stream.seek(0)
            with ZipFile(stream) as archive, archive.open("lib/net10.0/PdfBuildEngine.dll") as assembly:
                require(hashlib.file_digest(assembly, "sha256").hexdigest() == current["binaries"][GATE_LIBRARY],
                        "The packed library differs from the frozen Release assembly.")
    receipt, receipt_hash = verify_consumer_identity(
        output, prior["runId"], package, current["binaries"][GATE_LIBRARY], candidate)
    if seal:
        prior["package"] = package
        prior["packageConsumer"] = receipt_hash
        save(state, prior)
    else:
        require(prior.get("package") == package and prior.get("packageConsumer") == receipt_hash,
                "The sealed package or consumer identity differs; use a fresh run.")
    return {**current, "package": package, "candidate": candidate,
            "runId": prior["runId"], "packageConsumer": receipt}


def verify_consumer_identity(output, run_id, package, library, candidate=None):
    public = output / "public"
    payload = (public / "package-consumer-identity.json").read_bytes()
    receipt = json.loads(payload)
    require(receipt["runId"] == run_id and receipt["packageSha256"] == package == receipt["restoredPackageSha256"]
            and receipt["loadedLibrarySha256"] == library,
            "The isolated consumer did not use this run's exact package and Release library.")
    require((receipt.get("packageMode", "local"), receipt.get("repositoryUrl"), receipt.get("sourceCommit")) ==
            (("candidate", candidate["repositoryUrl"], candidate["sourceCommit"]) if candidate else ("local", None, None)),
            "The isolated consumer receipt does not match the frozen package provenance.")
    names = {f"{case}-pdf{suffix}.pdf" for case in PACKAGE_CASES for _, suffix in VERSIONS}
    rows = receipt["outputs"]
    require(len(rows) == len(names) and {row["file"] for row in rows} == names,
            "The isolated consumer did not report every required output exactly once.")
    for row in rows:
        path = public / row["file"]
        require(path.stat().st_size == row["bytes"] and file_identity(path) == row["sha256"]
                and file_identity(path.with_suffix(".pdf.json")) == row["sidecarSha256"],
                "An isolated consumer output differs from its completed run: " + row["file"])
    return receipt, hashlib.sha256(payload).hexdigest()


def matches_pdf(output, entry):
    path = (output / entry["key"]).resolve()
    if not path.is_relative_to(output) or not path.is_file() or path.stat().st_size != entry["bytes"]:
        return False
    with path.open("rb") as pdf:
        return hashlib.file_digest(pdf, "sha256").hexdigest() == entry["identity"]


def matches_expectation(output, entry):
    path = (output / (entry["key"] + ".json")).resolve()
    return path.is_relative_to(output) and path.is_file() and file_identity(path) == entry["expectation"]


def enroll_standalone(output, roster_path=BASELINE_ROSTER):
    roster = read(roster_path)
    require((output / ".corpus-run").read_text(encoding="ascii").strip() == PACKAGE_RUN
            and (output / "gate-inputs.json").is_file(), "Standalone intake requires a marked, frozen corpus run.")
    folder = (output / "standalone").resolve(strict=True)
    cases = roster["standalone"]
    require(folder.parent == output and 0 < len(cases) <= 64,
            "The standalone intake must contain a bounded set of rostered cases.")
    planned, results, files = [], [], set()
    for case, bounds in cases.items():
        lower, upper = page_bounds(bounds)
        for version, suffix in VERSIONS:
            name = f"{case}-pdf{suffix}.pdf"
            key = f"standalone/{name}"
            require(KEY.fullmatch(key), "Invalid standalone case path.")
            entry = read(folder / (name + ".json"))
            pages = len(entry["pages"])
            require(entry["file"] == name and entry["id"] == case and entry["version"] == version
                    and lower <= pages <= upper and matches_pdf(output, dict(entry, key=key)),
                    "Standalone output differs from the roster or expected bytes: " + key)
            row = dict(Id=case, Version=version, MinimumPages=lower, ExpectedDiagnostic=None)
            planned.append(row)
            results.append(dict(row, Status="Rendered", Pages=pages, File=name, Observations=[], Diagnostics=[]))
            files.add(name)
    require({path.name for path in folder.glob("*.pdf")} == files,
            "Standalone output contains an unrostered PDF.")
    for name, rows in (("run-inventory.json", planned), ("run-results.json", results)):
        path = folder / name
        if path.exists():
            require(read(path) == rows, "An enrolled standalone record has changed.")
        else:
            save(path, rows)


class Run:
    def __init__(self, output, checker=FIXTURE_CHECKER):
        self.output = output
        self.checker = checker
        frozen = output / "gate-inputs.json"
        self.run_id = read(frozen)["runId"] if frozen.is_file() else None
        self.ledger = output / "browser-batches"
        self.ledger.mkdir(exist_ok=True)
        self.entries = {}
        self.batches = {}
        self.receipts = {}
        self.ordinal = 0
        self.waiting = []
        self.waiting_pages = 0
        self.flush_at = 0
        self.last_scan = 0
        self.lock = Lock()
        self.index = self.ledger / "index.json"
        if self.index.is_file():
            index = read(self.index)
            require(index.get("checker") == checker, "The Browser checker or reader changed; use a fresh run.")
            require(index.get("runId") == self.run_id, "The Browser index belongs to a different run.")
            for batch, members in index["batches"].items():
                self.batches[batch] = [self.load_entry(row["key"], row["identity"], row["expectation"]) for row in members]
                self.restore_receipt(batch)
            self.ordinal = len(self.batches)

    def load_entry(self, key, identity=None, expected_digest=None):
        require(KEY.fullmatch(key) and key not in self.entries, "Invalid or repeated PDF key.")
        path = (self.output / (key + ".json")).resolve(strict=True)
        require(path.is_relative_to(self.output), "An expectation escaped the run directory.")
        contents = path.read_bytes()
        entry = json.loads(contents)
        expected = hashlib.sha256(contents).hexdigest()
        require(entry["file"] == path.name[:-5] and entry["pages"], "Invalid PDF expectation.")
        require(identity is None or identity == entry["identity"], "Stored Browser input was replaced.")
        require(expected_digest is None or expected_digest == expected, "Stored Browser expectations were replaced.")
        entry["key"] = key
        entry["expectation"] = expected
        entry["runId"] = self.run_id
        self.entries[key] = entry
        return entry

    def restore_receipt(self, key):
        path = self.ledger / (key + ".json")
        if path.is_file():
            try:
                receipt = read(path)
                if self.matches(key, receipt) and all(matches_pdf(self.output, entry) for entry in self.batches[key]):
                    self.receipts[key] = receipt
                    return
            except (OSError, ValueError, TypeError):
                pass
            path.unlink()

    def flush(self):
        if self.waiting:
            key = str(self.ordinal)
            self.batches[key] = self.waiting
            self.ordinal += 1
            self.waiting = []
            self.waiting_pages = 0
            save(self.index, {"checker": self.checker, "runId": self.run_id, "batches": {
                batch: [{key: row[key] for key in ("key", "identity", "expectation")} for row in entries]
                for batch, entries in self.batches.items()
            }})

    def discover(self):
        now = time.monotonic()
        if now - self.last_scan >= 3:
            self.last_scan = now
            paths = sorted(self.output.glob("*/*.pdf.json")) + sorted(self.output.glob("*.pdf.json"))
            for path in paths:
                key = path.relative_to(self.output).as_posix()[:-5]
                if not KEY.fullmatch(key) or key in self.entries:
                    continue
                entry = self.load_entry(key)
                page_count = len(entry["pages"])
                if len(self.waiting) >= 48 or self.waiting_pages + page_count > 240:
                    self.flush()
                self.waiting.append(entry)
                self.waiting_pages += page_count
                self.flush_at = now + 3
                if self.waiting_pages >= 240:
                    self.flush()
        if self.waiting and now >= self.flush_at:
            self.flush()

    def matches(self, batch, receipt):
        items = self.batches.get(batch)
        if items is None or not isinstance(receipt, list) or len(items) != len(receipt):
            return False
        return all(
            isinstance(actual, dict) and actual.get("key") == expected["key"]
            and actual.get("id") == expected["id"] and actual.get("version") == expected["version"]
            and actual.get("runId") == self.run_id
            and "identity" in actual and (actual["identity"] == expected["identity"]
                                         or actual["identity"] is None and actual.get("passed") is False)
            and type(actual.get("passed")) is bool
            and all(type(actual.get(field)) is int and actual[field] >= 0
                    for field in ("pageCount", "checkedPages", "bookmarks", "links"))
            and (not actual["passed"] or valid_coverage(actual, expected))
            for expected, actual in zip(items, receipt)
        )

    def accept(self, batch, receipt):
        require(self.matches(batch, receipt), "The Browser receipt does not match its batch.")
        require(all(not actual["passed"] or matches_pdf(self.output, expected)
                    and matches_expectation(self.output, expected)
                    for expected, actual in zip(self.batches[batch], receipt)),
                "A PDF or expectation changed before its Browser receipt.")
        save(self.ledger / (batch + ".json"), receipt)
        self.receipts[batch] = receipt

    def revalidate_receipts(self, *, retry_failures=False):
        for batch, rows in list(self.receipts.items()):
            if (retry_failures and any(not row["passed"] for row in rows)) or not all(
                    matches_pdf(self.output, entry) and matches_expectation(self.output, entry)
                    for entry in self.batches[batch]):
                self.receipts.pop(batch)
                (self.ledger / (batch + ".json")).unlink(missing_ok=True)

    def retry(self):
        self.revalidate_receipts(retry_failures=True)

    def progress(self):
        checked = [(n, r) for n, batch in self.receipts.items() for r in batch]
        return {
            "batches": list(self.batches), "completed": list(self.receipts),
            "readyFiles": len(self.entries), "files": len(checked),
            "pages": sum(row["checkedPages"] for _, row in checked),
            "bookmarks": sum(row["bookmarks"] for _, row in checked),
            "links": sum(row["links"] for _, row in checked),
            "failures": [dict(row, batch=n) for n, row in checked if not row["passed"]],
        }


def page_bounds(expectation):
    if type(expectation) is int:
        return expectation, expectation
    require(isinstance(expectation, list) and len(expectation) == 2
            and all(type(value) is int and value > 0 for value in expectation)
            and expectation[0] <= expectation[1], "Invalid roster page range.")
    return tuple(expectation)


def covers_pages(receipt, pages):
    observed = receipt.get("renderedPages")
    return (type(receipt.get("pageCount")) is int and type(receipt.get("checkedPages")) is int
            and receipt["pageCount"] == receipt["checkedPages"] == pages
            and isinstance(observed, list) and all(type(page) is int for page in observed)
            and observed == list(range(1, pages + 1)))


def verify_coverage(row, entry):
    key = row["key"]
    require(all(type(row.get(field)) is int and 0 <= row[field] <= len(entry["pages"])
                for field in ("sourcePages", "inkPages", "authoredTextPages", "registrationPages", "tiledPages"))
            and all(type(row.get(field)) is int and row[field] >= 0
                    for field in ("rasterSamples", "links", "bookmarks")),
            "Incomplete detailed Browser coverage: " + key)
    control = (entry.get("probe") or {}).get("fault")
    require(control is None or control in BROWSER_CONTROLS or control in STRUCTURAL_CONTROLS,
            "Unknown verification control: " + key)
    fault = BROWSER_CONTROLS.get(control)
    require(covers_pages(row, len(entry["pages"])) and row["passed"] is True
            and "expectedFault" in row and row["expectedFault"] == fault
            and row.get("findings") == ([fault] if fault else []),
            "Incomplete or unexpected Browser result: " + key)
    source = sum(bool(page.get("sourceMarkers")) for page in entry["pages"])
    ink = sum(bool(page.get("hasInk")) for page in entry["pages"])
    require(source == row.get("sourcePages", 0) and ink <= row.get("inkPages", 0),
            "Incomplete source or ink coverage: " + key)
    if all("width" in page and "height" in page for page in entry["pages"]):
        dimensions = [(round(page["width"], 6), round(page["height"], 6)) for page in entry["pages"]]
        tiles = sum(max(width, height) > 2000 or max(width, height) > 8 * min(width, height)
                    for width, height in dimensions)
        require(tiles == row["tiledPages"], "Incomplete tiled-page coverage: " + key)
    require(sum(page.get("textSequence") is not None for page in entry["pages"]) == row.get("authoredTextPages", 0)
            and sum(page.get("mark") is not None for page in entry["pages"]) == row.get("registrationPages", 0),
            "Incomplete authored page or registration coverage: " + key)
    require(len(entry.get("rasterSamples") or []) == row.get("rasterSamples", 0),
            "Incomplete raster color sample coverage: " + key)
    require(type(row.get("inkRegions", 0)) is int and len(entry.get("inkRegions") or []) == row.get("inkRegions", 0),
            "Incomplete raster ink region coverage: " + key)
    contrast = (entry.get("probe") or {}).get("contrast")
    require(type(row.get("contrastRegions", 0)) is int and row.get("contrastRegions", 0) == int(contrast is not None),
            "Incomplete header contrast coverage: " + key)
    require(len(entry["links"]) == row["links"] and len(entry["outlines"]) == row["bookmarks"],
            "Incomplete navigation coverage: " + key)
    if control in STRUCTURAL_CONTROLS:
        detector = STRUCTURAL_CONTROLS[control]
        checks = [check for check in entry.get("independentChecks") or [] if check.get("id") == detector]
        require(checks == [{"id": detector, "passed": False}], "Missing structural control result: " + key)
    return control, source, ink


def valid_coverage(row, entry):
    try:
        verify_coverage(row, entry)
    except (ValueError, KeyError, TypeError, AttributeError):
        return False
    return True


def verify_manifests(output, roster_path=None):
    expected_files = {}
    negative_outcomes = []
    roster = read(roster_path) if roster_path is not None else {}
    suites = dict.fromkeys(DEFAULT_SUITES, "base")
    for suite, variant in roster.get("variants", {}).items():
        require(suite not in suites and re.fullmatch(r"[a-z0-9-]+", suite)
                and re.fullmatch(r"[a-z0-9-]+", variant), "Invalid supplemental suite or variant.")
        suites[suite] = variant
    require({path.parent.relative_to(output).as_posix() for path in output.rglob("run-inventory.json")} == set(suites)
            and {path.parent.relative_to(output).as_posix() for path in output.rglob("run-results.json")} == set(suites),
            "The run inventory and result directories differ from the independent suites.")
    case_keys = set()
    for suite, variant in suites.items():
        folder = output / suite
        planned = read(folder / "run-inventory.json")
        generated = read(folder / "run-results.json")
        ids = {(row["Id"], row["Version"]): row for row in planned}
        require(len(ids) == len(generated) == len(planned), "A case is missing from the completed inventory.")
        require(all((case, "1.7") in ids and (case, "2.0") in ids for case, _ in ids)
                and all(version in ("1.7", "2.0") for _, version in ids),
                "The inventory omits a PDF version.")
        registered = roster.get(suite)
        if registered is not None:
            require({case for case, _ in ids} == set(registered),
                    f"The {suite} inventory differs from the independent roster.")
        for final in generated:
            key = final["Id"], final["Version"]
            case_key = (*key, variant)
            require(case_key not in case_keys, "A case variant was generated through multiple modes.")
            case_keys.add(case_key)
            expect = ids.pop(key)
            registered_value = registered[key[0]] if registered is not None else (
                expect["ExpectedDiagnostic"] or [expect["MinimumPages"], 2**31 - 1])
            diagnostic = registered_value if isinstance(registered_value, str) else None
            require(type(final["Pages"]) is int and type(expect["MinimumPages"]) is int,
                    "Invalid page count type: " + key[0])
            require(expect["ExpectedDiagnostic"] == diagnostic,
                    "The declared diagnostic differs from the independent roster: " + key[0])
            require(not final["Observations"] or final["Status"] == "Expected rejection",
                    "A corpus case has unresolved observations: " + key[0])
            if diagnostic is not None:
                require(final["Status"] == "Expected rejection" and final["File"] is None
                        and final["Pages"] == 0 and final["ExpectedDiagnostic"] == diagnostic
                        and final.get("Diagnostics") == [{"Id": diagnostic, "Severity": "Error"}]
                        and len(final["Observations"]) == 1
                        and final["Observations"][0].startswith(diagnostic + " "),
                        "Expected rejection differs: " + key[0])
                negative_outcomes.append(dict(id=key[0], version=key[1], diagnostic=diagnostic, severity="Error"))
            else:
                lower, upper = page_bounds(registered_value)
                require(final["Status"] == "Rendered" and "ExpectedDiagnostic" in final
                        and final["ExpectedDiagnostic"] is None and final.get("Diagnostics") == []
                        and lower <= final["Pages"] <= upper and final["Pages"] >= expect["MinimumPages"],
                        "A positive case failed: " + key[0])
                suffix = dict(VERSIONS)[key[1]]
                name = f"{key[0]}-pdf{suffix}.pdf"
                relative = f"{suite}/{name}"
                require(KEY.fullmatch(relative) and final["File"] == name,
                        "A generated file differs from its roster path: " + key[0])
                file = folder / name
                evidence = read(file.with_name(file.name + ".json"))
                require(evidence["id"] == key[0] and evidence["version"] == key[1]
                        and len(evidence["pages"]) == final["Pages"], "Expectation differs from the corpus result.")
                require(relative not in expected_files, "Multiple cases assigned one emitted file.")
                expected_files[relative] = lower, upper, variant
        require(not ids, "The completed corpus has missing cases.")
    public = dict(PUBLIC_CASES)
    marker = output / ".corpus-run"
    if "package-consumer" in roster.get("public", {}) or marker.is_file() and marker.read_text(encoding="ascii").strip() == PACKAGE_RUN:
        public["package-consumer"] = "package-consumer"
    public.update({case: case for case in PACKAGE_CASES[1:] if case in roster.get("public", {})})
    if "intro-letter" in roster.get("public", {}):
        public.update({case: case for case in GALLERY_CASES})
    if "public" in roster:
        require(set(public) == set(roster["public"]), "The public examples differ from the independent roster.")
    for basename, case in public.items():
        for version, suffix in VERSIONS:
            key = f"public/{basename}-pdf{suffix}.pdf"
            evidence = read(output / (key + ".json"))
            value = roster.get("public", {}).get(basename, [1, 2**31 - 1])
            lower, upper = page_bounds(value)
            require(evidence["id"] == case and evidence["version"] == version,
                    "A public example has the wrong identity.")
            require(lower <= len(evidence["pages"]) <= upper,
                    "A public example differs from its roster page count: " + key)
            expected_files[key] = lower, upper, "base"
    if "recipeRejection" in roster:
        case, diagnostic = roster["recipeRejection"]
        receipt = read(output / "public/package-consumer-identity.json")
        observed = receipt["recipe"]["rejections"]
        negative_outcomes.extend(verify_recipe_rejections(case, diagnostic, observed))
    require({file.relative_to(output).as_posix() for file in output.rglob("*.pdf")} == set(expected_files),
            "Emitted PDF files differ from the declared corpus.")
    require({file.relative_to(output).as_posix() for file in output.rglob("*.pdf.json")}
            == {f"{name}.json" for name in expected_files},
            "Emitted PDF sidecars differ from the declared corpus.")
    for primary, alternative in roster.get("distinctVariants", []):
        for _, suffix in VERSIONS:
            pair = [f"{case}-pdf{suffix}.pdf" for case in (primary, alternative)]
            require(all(key in expected_files for key in pair)
                    and file_identity(output / pair[0]) != file_identity(output / pair[1]),
                    "Distinct authored variants must emit different bytes: " + alternative)
    return expected_files, negative_outcomes


def verify_recipe_rejections(case, diagnostic, observed):
    expected = [dict(version=version, diagnostic=diagnostic, severity="Error", destinationBytes=0)
                for version, _ in VERSIONS]
    require(observed == expected and all(type(row["destinationBytes"]) is int for row in observed),
            "The recipe must reject changed data before output in both editions.")
    return [dict(id=case, version=row["version"], diagnostic=diagnostic, severity=row["severity"]) for row in expected]


def reconcile(output, report=None, *, checker=FIXTURE_CHECKER, roster_path=None):
    run_id = verify_inputs(output)["runId"] if roster_path == BASELINE_ROSTER else None
    manifest, rejected = verify_manifests(output, roster_path)
    roster = read(roster_path) if roster_path is not None else {}
    ledger = output / "browser-batches"
    index = read(ledger / "index.json")
    require(index.get("checker") == checker, "The Browser checker or reader changed; use a fresh run.")
    require(index.get("runId") == run_id, "The Browser index belongs to a different run.")
    require(all(batch.isascii() and batch.isdecimal() and members for batch, members in index["batches"].items()),
            "The Browser index contains an invalid or empty batch.")
    planned = {member["key"]: (batch, member) for batch, members in index["batches"].items() for member in members}
    require(len(planned) == sum(map(len, index["batches"].values())) and set(planned) == set(manifest),
            "The Browser batch index differs from the manifest.")
    receipt_paths = sorted(path for path in ledger.glob("*.json") if path.name != "index.json")
    require({path.name for path in receipt_paths} == {batch + ".json" for batch in index["batches"]},
            "Browser receipt paths do not match the batch index.")
    receipts = []
    for path in receipt_paths:
        rows = read(path)
        require(all(planned.get(row["key"], (None,))[0] == path.stem for row in rows),
                "A Browser result is assigned to a different batch.")
        require(all(row.get("runId") == run_id for row in rows), "A Browser result belongs to a different run.")
        receipts.extend(rows)
    require(len({row["key"] for row in receipts}) == len(receipts), "Duplicate Browser results.")
    require({row["key"] for row in receipts} == set(manifest), "Browser results do not cover exactly the manifest.")
    observed_controls = set()
    observed_witnesses = set()
    witnesses = roster.get("browserWitnesses", {})
    for row in receipts:
        expected_bytes = (output / (row["key"] + ".json")).read_bytes()
        member = planned[row["key"]][1]
        require(hashlib.sha256(expected_bytes).hexdigest() == member["expectation"],
                "PDF expectations changed after the Browser batch: " + row["key"])
        entry = json.loads(expected_bytes)
        require(entry["id"] == row["id"] and entry["version"] == row["version"]
                and entry["identity"] == row["identity"] == member["identity"],
                "The Browser result differs from the declared file: " + row["key"])
        control, source, ink = verify_coverage(row, entry)
        case = f"{Path(row['key']).parent.as_posix()}/{entry['id']}"
        if "controls" in roster:
            require(control == roster["controls"].get(case), "The control differs from the independent roster: " + case)
            if control is not None:
                observed_controls.add(case)
        if case in witnesses:
            expected_witnesses = witnesses[case]
            require(expected_witnesses and all(field in ("authoredTextPages", "rasterSamples", "inkRegions", "contrastRegions")
                    and type(count) is int and count > 0 and row.get(field) == count
                    for field, count in expected_witnesses.items()), "Required Browser witnesses are missing: " + case)
            observed_witnesses.add(case)
        require(matches_pdf(output, dict(entry, key=row["key"])),
                "PDF changed after its Browser receipt: " + row["key"])
        if control:
            row["control"] = control
        row["minimumPages"], row["maximumPages"], row["variant"] = manifest[row["key"]]
        row["sourcePagesExpected"], row["inkPagesExpected"] = source, ink
        if entry.get("independentChecks"):
            row["independentChecks"] = entry["independentChecks"]
    require(observed_controls == set(roster.get("controls", {})), "The control roster contains an unobserved case.")
    require(observed_witnesses == set(witnesses), "The Browser witness roster contains an unobserved case.")
    verify_live(output, roster.get("live", {}), checker, receipts, run_id=run_id,
                landings=roster.get("liveLandings", {}), geometry=roster.get("liveGeometry", {}))
    focused = verify_focused_navigation(output, roster.get("focusedNavigation", {}), checker, receipts, run_id)
    proof = {
        "files": len(receipts), "pages": sum(row["checkedPages"] for row in receipts),
        "links": sum(row["links"] for row in receipts), "bookmarks": sum(row["bookmarks"] for row in receipts),
        "expectedRejections": len(rejected), "rejections": rejected,
        "cases": [{key: value for key, value in row.items() if key not in ("identity", "runId")} for row in receipts],
    }
    if focused is not None:
        proof["focusedNavigation"] = focused
    if report is not None:
        require(report.parent.resolve().is_relative_to(SOURCE / "bin"), "The report must be in verification build output.")
        report.parent.mkdir(parents=True, exist_ok=True)
        save(report, proof)
    print(json.dumps({key: value for key, value in proof.items() if key not in ("cases", "rejections")}))
    return proof


def verify_live(output, expected, checker, receipts, *, run_id=None, landings=None, geometry=None):
    if not expected:
        return
    live = read(output / "live-observations.json")
    require(live.get("checker") == checker, "The live observations reference a different checker.")
    require(run_id is None or live.get("runId") == run_id, "The live observations belong to another run.")
    wanted = {f"{case}-pdf{suffix}.pdf": actions for case, actions in expected.items() for _, suffix in VERSIONS}
    seen = {row["file"]: row for row in live["observations"]}
    require(len(seen) == len(live["observations"]) and set(wanted) == set(seen),
            "The live observations do not cover the required roster.")
    byte_ids = {row["key"]: row["identity"] for row in receipts}
    for file, actions in wanted.items():
        actual = seen[file]
        require(actual["identity"] == byte_ids[file]
                and json.dumps(actual["actions"], sort_keys=True) == json.dumps(actions, sort_keys=True),
                "The live actions or file identity differ: " + file)
        case = file.removesuffix("-pdf17.pdf").removesuffix("-pdf20.pdf")
        sequences = set()
        positions = (geometry or {}).get(case, {})
        markers = (landings or {}).get(case, {})
        require(set(positions) <= set(markers), "A live geometry case has no authored landing: " + file)
        for action, marker in markers.items():
            landed = actual.get("landings", {}).get(action, {})
            require(json.dumps(landed.get("point")) == json.dumps(actions[action])
                    and landed.get("marker") == marker
                    and landed.get("passed") is True
                    and type(landed.get("sequence")) is int and landed["sequence"] > 1,
                    "A live activation lacks its visible target: " + file + " " + action)
            recorded_event = actions.get("returnActivation" if action == "back" else action + "Activation")
            if recorded_event is not None:
                expected_activation = {**recorded_event, "sequence": landed["sequence"]}
                source = "return-link" if action == "back" else action
                require(landed.get("activation") == expected_activation,
                        f"The {source} landing lacks its observed input event: " + file)
            require(landed["sequence"] not in sequences, "Live activations reuse a landing: " + file)
            sequences.add(landed["sequence"])
            def pixel_pair(field):
                values = landed.get(field)
                require(isinstance(values, list) and len(values) == 2
                        and all(type(value) is int and value >= 0 for value in values),
                        "A live activation lacks its measured " + field + ": " + file + " " + action)
                return values
            position, viewport = pixel_pair("markerCss"), pixel_pair("viewportCss")
            pixel_pair("scrollCss")
            require(all(value < limit for value, limit in zip(position, viewport)),
                    "A live activation marker is outside its measured viewport: " + file + " " + action)
            if action in positions:
                verify_landing_geometry(landed, *positions[action], context=file + " " + action)


def verify_focused_navigation(output, cases, checker, receipts, run_id):
    if not cases:
        return
    path = output / "navigation-observations.json"
    require(path.is_file(), "The required focused navigation observations are missing.")
    ledger = read(path)
    require(ledger.get("checker") == checker and ledger.get("runId") == run_id,
            "The focused navigation observations reference another checker or run.")
    wanted = {f"{case}-pdf{suffix}.pdf": markers for case, markers in cases.items() for _, suffix in VERSIONS}
    seen = {row["file"]: row for row in ledger["observations"]}
    require(len(seen) == len(ledger["observations"]) and set(seen) == set(wanted),
            "The focused navigation observations do not cover the required roster.")
    identities = {row["key"]: row["identity"] for row in receipts}
    for file, observed in seen.items():
        require(observed.get("runId") == run_id and observed["identity"] == identities.get(file),
                "A focused navigation observation references another PDF or run: " + file)
        expected = read(output / (file + ".json"))
        verify_focused_visits(file, observed, expected, wanted[file])
    return {"documents": len(seen), "links": sum(len(row["links"]) for row in seen.values()),
            "bookmarks": sum(len(row["outlines"]) for row in seen.values()),
            "uris": sum(len(row["uris"]) for row in seen.values())}


def verify_focused_visits(file, observed, expected, authored_markers):
    def point(target):
        return target["page"], target["x"], target["y"]

    def source_key(visit):
        return visit["source"], visit["label"], tuple(visit["point"])

    def link_key(link):
        return link["page"], link["label"], point(link["target"])

    def label_text(value):
        return " ".join(value.split())

    internal = [link for link in expected["links"] if not link.get("uri")]
    external = [link for link in expected["links"] if link.get("uri")]
    require(Counter(map(source_key, observed["links"])) == Counter(map(link_key, internal)),
            "Focused link targets differ from the expected page, label or position: " + file)
    require([(visit["depth"], visit["label"], tuple(visit["point"])) for visit in observed["outlines"]] ==
            [(outline["depth"], outline["title"], point(outline["target"])) for outline in expected["outlines"]],
            "Focused bookmarks differ from the expected hierarchy or position: " + file)
    require(Counter((visit["source"], visit["label"], visit["uri"]) for visit in observed["uris"]) ==
            Counter((link["page"], link["label"], link["uri"]) for link in external),
            "Focused external links differ from the expected label or URI: " + file)
    for visit in observed["uris"]:
        require(len(visit["area"]) == 2 and
                all(type(value) in (int, float) and math.isfinite(value) and value > 0 for value in visit["area"]),
                "A focused external link lacks its measured hit area: " + file)

    markers = {link_key(link): link.get("landingMarker") for link in internal}
    named_links = authored_markers.get("links", {})
    named_outlines = authored_markers.get("outlines", {})
    require(set(named_links) <= {link["label"] for link in internal} and
            set(named_outlines) <= {str(index) for index in range(len(expected["outlines"]))},
            "A named focused marker has no matching visit: " + file)
    sequences = set()
    for kind, visits in (("link", observed["links"]), ("outline", observed["outlines"])):
        for index, visit in enumerate(visits):
            sequence = visit["sequence"]
            page_number, x, y = visit["point"]
            event = {"sourcePage": visit["source"], "label": visit["label"], "input": "pointer", "sequence": sequence}
            if kind == "outline":
                event["kind"] = "outline"
            context = file + " " + visit["label"]
            page_count = len(expected["pages"])
            require(type(sequence) is int and sequence > 1 and sequence not in sequences and
                    type(visit["source"]) is int and 1 <= visit["source"] <= page_count and
                    type(page_number) is int and 1 <= page_number <= page_count and
                    all(type(value) in (int, float) and math.isfinite(value) for value in (x, y)) and
                    visit["kind"] == kind and visit["activation"] == event,
                    "A focused activation lacks its own observed pointer event: " + context)
            sequences.add(sequence)
            viewport = visit["viewport"]
            require(len(viewport) == 2 and all(type(value) is int and value > 0 for value in viewport),
                    "A focused activation lacks its measured viewport: " + context)
            marker = (named_outlines.get(str(index), visit["label"]) if kind == "outline"
                      else named_links.get(visit["label"], markers[source_key(visit)]))
            require(isinstance(marker, str) and label_text(marker),
                    "A focused activation has no authored target marker: " + context)
            require(any(label_text(marker) in label_text(witness["t"]) and focused_witness_in_view(witness, viewport)
                        for witness in visit["markers"]["nearest"]),
                    "A focused activation lacks its visible authored target marker: " + context)
            zoom = visit["zoom"]
            require(type(zoom) is int and zoom > 0, "A focused activation lacks its measured zoom: " + context)
            verify_landing_geometry(visit, expected["pages"][page_number - 1]["height"], zoom, context=context)


def focused_witness_in_view(witness, viewport):
    bounds = witness.get("bounds", [])
    point = witness.get("p", [])
    if len(bounds) != 4 or len(point) != 2 or not all(
            type(value) in (int, float) and math.isfinite(value) for value in [*bounds, *point]):
        return False
    for axis, limit in enumerate(viewport):
        first = max(0, bounds[axis])
        last = min(limit, bounds[axis + 2])
        if first >= last or not 0 <= point[axis] < limit or abs(point[axis] - (first + last) / 2) > 0.02:
            return False
    return True


def store_observations(path, rows, entries, run_id, checker, *, navigation=False):
    require(isinstance(rows, list) and 0 < len(rows) <= 128,
            "Submit a bounded list of live Browser observations.")
    ledger = read(path) if path.is_file() else dict(checker=checker, runId=run_id, observations=[])
    require(ledger["checker"] == checker and ledger["runId"] == run_id,
            "The live ledger references another checker or run.")
    observations = {row["file"]: row for row in ledger["observations"]}
    submitted = set()
    for row in rows:
        file = row["file"]
        entry = entries[file]
        require(file not in submitted and row["runId"] == run_id and row["identity"] == entry["identity"],
                "A live observation is duplicate or references another PDF or run.")
        submitted.add(file)
        if navigation:
            fields = ("links", "outlines", "uris")
            require(set(row) == {"file", "identity", "runId", *fields}
                    and all(isinstance(row.get(field), list) for field in fields)
                    and any(row[field] for field in fields), "Invalid navigation observation.")
            external = sum(bool(link.get("uri")) for link in entry["links"])
            require(len(row["uris"]) == external and len(row["links"]) == len(entry["links"]) - external
                    and len(row["outlines"]) == len(entry["outlines"]), "Incomplete navigation observation.")
            observations[file] = row
        else:
            actions = row.get("actions")
            require(isinstance(actions, dict) and actions, "A live observation requires its complete action record.")
            if file in observations:
                previous = observations[file]
                require(previous.keys() <= row.keys() and previous["actions"].keys() <= actions.keys(),
                        "A live observation cannot discard previously recorded actions or evidence.")
            observations[file] = {key: value for key, value in row.items() if key != "runId"}
    ledger["observations"] = list(observations.values())
    save(path, ledger)


def verify_landing_geometry(landing, height, zoom_percent, *, context):
    observed = landing.get("geometry")
    require(isinstance(observed, dict), "A live activation lacks destination geometry: " + context)

    def pair(key):
        values = observed.get(key)
        require(isinstance(values, list) and len(values) == 2 and
                all(type(value) in (int, float) and math.isfinite(value) for value in values),
                "A live activation has invalid geometry for " + key + ": " + context)
        return values

    def within_pixel(left, right):
        return all(abs(a - b) <= 1 for a, b in zip(left, right))

    scale = zoom_percent / 75
    measured_scale = observed.get("scale")
    require(type(measured_scale) in (int, float) and math.isclose(measured_scale, scale, rel_tol=0, abs_tol=1e-12),
            "The live destination zoom differs: " + context)
    _, x, y = landing["point"]
    px, py = pair("pageCss")
    destination = [px + x * scale, py + (height - y) * scale]
    requested = [max(value - 16, 0) for value in destination]
    limit = pair("maximumScrollCss")
    scroll = pair("actualScrollCss")
    expected_scroll = [min(value, maximum) for value, maximum in zip(requested, limit)]
    require(all(value >= 0 for value in limit + scroll) and
            within_pixel(pair("requestedScrollCss"), requested) and
            within_pixel(scroll, expected_scroll) and within_pixel(scroll, landing["scrollCss"]) and
            within_pixel(pair("destinationCss"), [value - shift for value, shift in zip(destination, scroll)]),
            "The live destination does not match the measured viewport and scroll clamp: " + context)


def remove_run(output):
    require(output.parent == SOURCE / "bin" / "Release" and output.resolve(strict=True) == output
            and (output / ".corpus-run").read_text(encoding="ascii").strip() in ("generated-fixtures", PACKAGE_RUN),
            "Cleanup requires a marked corpus directory directly under the Release directory.")
    require(all(path.resolve().is_relative_to(output) and path.resolve() == path
                for path in output.rglob("*")), "A run item redirects outside its verified location.")
    shutil.rmtree(output)
    require(not output.exists(), "The task-owned run remains after cleanup.")


def public_observations(value):
    if isinstance(value, dict):
        return {key: public_observations(item) for key, item in value.items()
                if key not in ("checker", "identity", "runId", "settlementGeometry")}
    if isinstance(value, list):
        return [public_observations(item) for item in value]
    return value


def archive(output, report, *, checker=FIXTURE_CHECKER, roster_path=None):
    release = SOURCE / "bin" / "Release"
    require(report.name == "evidence.json", "Use evidence.json for the archive report.")
    require(report.parent.parent == release
            and report.parent.name.startswith("verified-") and not report.parent.exists(),
            "Choose a new verified evidence directory under the Release directory.")
    if roster_path == BASELINE_ROSTER:
        summary = output / "baseline-observations.json"
        require(summary.is_file() and isinstance(read(summary), dict),
                "Record the verification results and review decision in baseline-observations.json before archiving.")
    proof = reconcile(output, checker=checker, roster_path=roster_path)
    stress_release = SOURCE.parent / "PdfBuildEngine.StressSamples" / "bin" / "Release"
    sources = [
        stress_release / name
        for name in ("organisation-language-complete", "navigation-stress",
                     "stress-campaign-final", "stress-pdfs-tight-strokes")
    ]
    sources.extend(folder / "pdfs" for folder in release.iterdir()
                   if folder.is_dir() and folder.name.startswith("verified-"))
    prior = {}
    for source in sources:
        for file in source.rglob("*.pdf"):
            prior.setdefault(file.name, []).append(file)
    with tempfile.TemporaryDirectory(prefix=".archive-", dir=release) as stage:
        staged = Path(stage)
        retained = 0
        identities = {}
        batch_index = read(output / "browser-batches" / "index.json")
        expected_hashes = {member["key"]: member["expectation"]
                           for batch in batch_index["batches"].values() for member in batch}
        for case in proof["cases"]:
            fresh = output / case["key"]
            expected = read(fresh.with_name(fresh.name + ".json"))
            target = None
            for candidate in prior.get(fresh.name, []):
                if candidate.stat().st_size != expected["bytes"]:
                    continue
                with candidate.open("rb") as stream:
                    if hashlib.file_digest(stream, "sha256").hexdigest() == expected["identity"]:
                        target = candidate
                        break
            if target is None:
                relative = Path("pdfs") / case["key"]
                copy = staged / relative
                copy.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(fresh, copy)
                with copy.open("rb") as stream:
                    require(hashlib.file_digest(stream, "sha256").hexdigest() == expected["identity"],
                            "Retained PDF differs from the verified file.")
                retained += copy.stat().st_size
                target = report.parent / relative
            case["pdf"] = Path(os.path.relpath(target, report.parent)).as_posix()
            identities[case["key"]] = {"sha256": expected["identity"], "bytes": expected["bytes"],
                                        "expectationSha256": expected_hashes[case["key"]]}
        proof["newRetainedBytes"] = retained
        save(staged / report.name, proof)
        local = {"checker": checker, "files": identities}
        if roster_path == BASELINE_ROSTER:
            local["inputs"] = verify_inputs(output)
        save(staged / "local-provenance.json", local)
        observations = {
            "live-observations.json": "Live Browser observations",
            "navigation-observations.json": "Focused Browser navigation measurements",
            "baseline-observations.json": "Independent baseline observations",
            "dependency-observations.json": "Development dependency versions and licenses",
        }
        linked_observations = []
        for name, label in observations.items():
            source = output / name
            if source.is_file():
                observations = read(source)
                provenance_key = None
                if name in ("live-observations.json", "navigation-observations.json") and "checker" in observations:
                    provenance_key = "live" if name == "live-observations.json" else "navigation"
                    local[provenance_key] = {"sha256": file_identity(source), "files": [
                        dict(file=row["file"], sha256=row["identity"]) for row in observations["observations"]
                    ]}
                    observations = {"observations": public_observations(observations["observations"])}
                save(staged / name, observations)
                if provenance_key is not None:
                    local[provenance_key]["publicSha256"] = file_identity(staged / name)
                    save(staged / "local-provenance.json", local)
                linked_observations.append(f"- [{label}]({name})")
        screenshots = output / "browser-images"
        if screenshots.is_dir():
            images = staged / screenshots.name
            images.mkdir()
            for source in sorted(screenshots.iterdir()):
                require(source.resolve().is_relative_to(output) and source.is_file()
                        and re.fullmatch(r"[a-z0-9-]+\.(?:jpg|png)", source.name),
                        "A Browser screenshot does not belong to this run.")
                shutil.copyfile(source, images / source.name)
                linked_observations.append(f"- [Browser screenshot {source.stem}]({images.name}/{source.name})")
        entries = [
            f'| {case["key"]} | {case["version"]} | {case["pageCount"]} | [Open]({case["pdf"]}) |'
            for case in sorted(proof["cases"], key=lambda item: item["key"])
        ]
        (staged / "Index.md").write_text("\n".join([
            "# Verified corpus", "",
            f'The browser checked {proof["files"]:,} PDFs and rendered {proof["pages"]:,} pages.', "",
            f'New retained copies occupy {retained:,} bytes. Keep them for inspection and comparison on the next corpus run.', "",
            f'- [Verification evidence]({report.name})', *linked_observations, "",
            "| Case | PDF version | Pages | PDF |", "| --- | --- | ---: | --- |", *entries, "",
        ]), encoding="utf-8")
        for attempt in range(5):
            try:
                staged.rename(report.parent)
                break
            except PermissionError as error:
                if (os.name != "nt" or error.winerror not in (5, 32, 33) or attempt == 4
                        or report.parent.exists() or not staged.is_dir()):
                    raise
                time.sleep(0.05 * (attempt + 1))
    remove_run(output)


def reader_asset_names(library):
    names = {"build/pdf.mjs", "build/pdf.worker.mjs"}
    for directory in ("cmaps", "standard_fonts", "iccs", "wasm"):
        names.update(asset.relative_to(library).as_posix()
                     for asset in (library / directory).rglob("*")
                     if asset.is_file() and asset.resolve().is_relative_to(library))
    return names


def fingerprint_reader(checker, library):
    for name in sorted(reader_asset_names(library)):
        checker.update(name.encode("utf-8") + b"\0")
        path = (library / name).resolve(strict=True)
        require(path.is_relative_to(library), "A reader asset resolves outside the installed bundle.")
        with path.open("rb") as asset:
            checker.update(hashlib.file_digest(asset, "sha256").digest())


def checker_identity(library, browser_files=None, viewer=None):
    if browser_files is None:
        browser_files = read_browser_files()
    if viewer is None:
        viewer = (SOURCE / "viewer.html").read_bytes()
    checker = hashlib.sha256()
    for asset in (*browser_files.values(), viewer, Path(__file__).read_bytes()):
        checker.update(hashlib.sha256(asset).digest())
    fingerprint_reader(checker, library)
    return checker.hexdigest()


def read_browser_files():
    return {"/" + name: (SOURCE / name).read_bytes() for name in ("driver.mjs", "batch.mjs", "inspect.mjs", "live.mjs")}


def serve(output, library):
    token = secrets.token_urlsafe(18)
    browser_files = read_browser_files()
    viewer_bytes = (SOURCE / "viewer.html").read_bytes()
    viewer = viewer_bytes.decode("utf-8")
    reader_assets = reader_asset_names(library)
    run = Run(output, checker_identity(library, browser_files, viewer_bytes))

    class Handler(BaseHTTPRequestHandler):
        protocol_version = "HTTP/1.1"
        timeout = 30

        def log_message(self, *_):
            pass

        def begin(self, size, kind):
            self.send_response(200)
            self.send_header("Content-Type", kind)
            self.send_header("Content-Length", str(size))
            self.send_header("Cache-Control", "no-store")
            self.send_header("X-Content-Type-Options", "nosniff")
            self.send_header("Content-Security-Policy",
                             "default-src 'none'; script-src 'self' 'wasm-unsafe-eval'; worker-src 'self'; "
                             "connect-src 'self'; frame-src 'self'; style-src 'self' 'unsafe-inline'; "
                             "img-src 'self' data: blob:; font-src 'self' data: blob:; "
                             "base-uri 'none'; form-action 'self'; object-src 'none'")
            if self.close_connection:
                self.send_header("Connection", "close")
            self.end_headers()

        def respond(self, data, kind="text/html; charset=utf-8"):
            if isinstance(data, str):
                data = data.encode()
            self.begin(len(data), kind)
            try:
                self.wfile.write(data)
            except (BrokenPipeError, ConnectionAbortedError, ConnectionResetError):
                pass

        def send_asset(self, asset):
            if not asset.is_file():
                return self.send_error(404)
            mime = {
                ".mjs": "application/javascript; charset=utf-8",
                ".js": "application/javascript; charset=utf-8",
                ".wasm": "application/wasm",
                ".pdf": "application/pdf",
            }.get(asset.suffix.lower(), "application/octet-stream")
            self.begin(asset.stat().st_size, mime)
            try:
                with asset.open("rb") as source:
                    shutil.copyfileobj(source, self.wfile)
            except (BrokenPipeError, ConnectionAbortedError, ConnectionResetError):
                pass

        def do_GET(self):
            path = urlsplit(self.path).path
            if path in browser_files:
                return self.respond(browser_files[path], "application/javascript; charset=utf-8")
            if path.startswith("/reader/"):
                name = path[8:]
                if name not in reader_assets:
                    return self.send_error(404)
                asset = (library / name).resolve()
                if not asset.is_relative_to(library):
                    return self.send_error(404)
                return self.send_asset(asset)
            if path == "/driver":
                with run.lock:
                    run.revalidate_receipts()
                return self.respond('<!doctype html><meta charset="utf-8"><h1>Integrated PDF verification</h1>'
                    '<p id="status">Starting</p><button id="retry">Retry unsuccessful batches</button>'
                    '<p id="error"></p><ul id="failures"></ul><div id="pending"></div>'
                    '<script type="module" src="/driver.mjs"></script>')
            if path in ("/observations", "/navigation-observations") and run.run_id:
                heading = "Live Browser observations" if path == "/observations" else "Focused Browser navigation observations"
                return self.respond(f'<!doctype html><meta charset="utf-8"><h1>{heading}</h1>'
                    f'<form method="post" action="{path}/{token}">'
                    '<label>Measured observations <textarea name="rows" rows="12" cols="100" required></textarea></label>'
                    '<button>Save observations</button></form>')
            with run.lock:
                run.discover()
                if path == "/progress":
                    return self.respond(json.dumps(run.progress()), "application/json")
                if path == "/":
                    links = "".join(f'<li><a href="/live/{html.escape(k)}">{html.escape(k)}</a></li>'
                                    for k in run.entries if "nav-" in k or k.startswith(("checks/", "public/", "supplemental/", "standalone/",
                                        "campaign/field-anthology", "campaign/wide-wayfinding",
                                        "campaign/engineering-plate", "default/exact-fit-")))
                    return self.respond('<!doctype html><meta charset="utf-8"><h1>PDF corpus</h1>'
                        '<p><a href="/driver">Run browser checks</a></p><ul>' + links + '</ul>')
                if path.startswith("/batch/"):
                    batch = path[7:]
                    entries = run.batches.get(batch)
                    if entries is None:
                        return self.send_error(404)
                    data = json.dumps(entries, ensure_ascii=True).replace("<", r"\u003c")
                    return self.respond(f'<!doctype html><meta charset="utf-8"><h1>PDF batch {batch}</h1>'
                        f'<p id="status" data-endpoint="/result/{token}/{batch}">Starting</p>'
                        f'<script type="application/json" id="expected">{data}</script>'
                        '<script type="module" src="/batch.mjs"></script>')
                route, _, key = path[1:].partition("/")
                entry = run.entries.get(key)
                if entry is None or route not in ("pdf", "live"):
                    return self.send_error(404)
            if route == "live":
                data = json.dumps(entry, ensure_ascii=True).replace("<", r"\u003c")
                return self.respond(viewer.replace("__EXPECTATION__", data))
            asset = (output / key).resolve()
            if not asset.is_relative_to(output):
                return self.send_error(404)
            return self.send_asset(asset)

        def do_POST(self):
            if self.path == "/stop/" + token:
                from threading import Thread
                self.close_connection = True
                self.respond("Stopped", "text/plain")
                Thread(target=self.server.shutdown, daemon=True).start()
                return
            if self.path == "/retry":
                self.close_connection = True
                with run.lock:
                    run.retry()
                return self.respond("Ready", "text/plain")
            route, _, route_token = self.path.rpartition("/")
            if route in ("/observations", "/navigation-observations") and route_token == token and run.run_id:
                size = int(self.headers.get("Content-Length", "0"))
                if not 0 < size <= 524288:
                    return self.send_error(400)
                try:
                    rows = json.loads(parse_qs(self.rfile.read(size).decode(), strict_parsing=True)["rows"][0])
                    with run.lock:
                        navigation = route == "/navigation-observations"
                        path = output / ("navigation-observations.json" if navigation else "live-observations.json")
                        store_observations(path, rows, run.entries, run.run_id, run.checker, navigation=navigation)
                except (ValueError, KeyError, TypeError, AttributeError):
                    return self.send_error(400, "Invalid live Browser observations.")
                return self.respond(f'<!doctype html><meta charset="utf-8"><p id="status">Saved {len(rows)} live observations.</p>'
                    f'<p><a href="{route}">Enter more observations</a></p>')
            match = re.fullmatch("/result/" + re.escape(token) + r"/(\d+)", self.path)
            if match is None:
                return self.send_error(404)
            size = int(self.headers.get("Content-Length", "0"))
            if not 0 < size <= 262144:
                return self.send_error(400)
            try:
                value = json.loads(self.rfile.read(size))
                with run.lock:
                    run.accept(match[1], value)
            except (ValueError, TypeError, KeyError, AttributeError):
                return self.send_error(400)
            self.respond("Saved", "text/plain")

    class Server(ThreadingHTTPServer):
        request_queue_size = 64

    with Server(("127.0.0.1", 0), Handler) as server:
        print(json.dumps({"port": server.server_port, "stop": token}), flush=True)
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            pass


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("serve", "check", "archive", "discard", "freeze", "seal", "enroll"))
    parser.add_argument("output", type=Path)
    parser.add_argument("argument", type=Path, nargs="?", help="Existing browser reader assets or a report output path")
    parser.add_argument("--reader-assets", type=Path, help="Reader used for the Browser receipts (for check and archive)")
    parser.add_argument("--fonts", type=Path, nargs=4, help="Body, display, italic and identifier fonts (for freeze)")
    parser.add_argument("--candidate-package", type=Path, help="Existing exact release artifact (for freeze)")
    parser.add_argument("--candidate-sha256", help="Independently expected artifact digest (for freeze)")
    parser.add_argument("--source-commit", help="Independently approved full SHA (for freeze)")
    args = parser.parse_args()
    output = args.output.resolve(strict=True)
    if args.action in ("archive", "discard"):
        require(args.output.absolute() == output, "Use the direct path to the managed run for cleanup.")
    require(output.is_relative_to(SOURCE / "bin") and output != SOURCE / "bin",
            "Use a dedicated run directory under the verification build output.")
    if args.action == "freeze":
        require(args.fonts, "Supply the four installed fonts with --fonts.")
        freeze(output, args.fonts, args.candidate_package, args.candidate_sha256, args.source_commit)
        return
    require(not any((args.candidate_package, args.candidate_sha256, args.source_commit)),
            "The candidate inputs must be supplied at freeze.")
    if args.action == "seal":
        verify_inputs(output, seal=True)
        return
    if args.action == "enroll":
        enroll_standalone(output)
        return
    if args.action == "discard":
        require(args.argument is None, "Discard accepts only the run directory.")
        remove_run(output)
        return
    require(args.argument is not None, "Supply a reader-assets or report path.")
    if args.action == "serve":
        require((output / "gate-inputs.json").is_file(), "Wait for gate-inputs.json before starting the server.")
        serve(output, args.argument.resolve(strict=True))
    else:
        require(args.reader_assets is not None, "Supply the installed reader with --reader-assets.")
        library = args.reader_assets.resolve(strict=True)
        verify = archive if args.action == "archive" else reconcile
        verify(output, args.argument.resolve(), checker=checker_identity(library), roster_path=BASELINE_ROSTER)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, KeyError) as error:
        sys.exit(str(error))
