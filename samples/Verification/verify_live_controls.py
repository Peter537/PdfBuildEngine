"""Reconcile Browser blank, focus, close-zoom and repeat-activation controls."""

import argparse
import copy
from decimal import Decimal
from hashlib import sha256
import json
from pathlib import Path
import re

from pypdf import PdfReader

from corpus import read


def identity(path):
    return sha256(path.read_bytes()).hexdigest()


def in_rectangle(point, rect):
    x, y = point
    left, bottom, right, top = rect
    return left <= x <= right and bottom <= y <= top


def to_pdf(point, sheet, page):
    x, y = point
    left, top, width, height = sheet
    return (x - left) * float(page.mediabox.width) / width, (top + height - y) * float(page.mediabox.height) / height


def wrapped_link(rects):
    return next(ann for ann in rects if ann["/Contents"].startswith("Open the reading table"))


def in_quadrilaterals(point, ann):
    values = ann["/QuadPoints"]
    for offset in range(0, len(values), 8):
        x, y = values[offset:offset + 8:2], values[offset + 1:offset + 8:2]
        if in_rectangle(point, (min(x), min(y), max(x), max(y))):
            return True
    return False


def verify_slip_control(close):
    released, held = close
    assert released["point"] == [2, 18, 408] and held["point"] == [2, 18, 186], "slip destination"
    assert released["zoom"] == held["zoom"] == 185 and held["scroll"][1] - released["scroll"][1] > 350
    assert all(released["text"][label]["visible"] and not held["text"][label]["visible"]
               for label in ("Release slip", "Release 22 pieces")), "release viewport"
    assert all(held["text"][label]["visible"] for label in ("Hold slip", "Hold 2 pieces of K72"))


def verify_repeat(first, second, sha, run_id, point):
    for event, source in ((first, 1), (second, 2)):
        assert event["identity"] == sha and event["runId"] == run_id and event["point"] == point
        assert event["page"] == point[0] and event["zoom"] == 185
        assert event["event"] == {"input": "pointer", "kind": "outline", "label": "Release slip",
                                  "sequence": event["sequence"], "sourcePage": source}
    assert second["sequence"] == first["sequence"] + 1, "stale activation"
    assert all(first[key] == second[key] for key in ("point", "scroll", "destination", "marker"))


def verify_consultations(run, audit, run_id, edition):
    # A running header occupies 12.2 pt. The first ministry heading occupies
    # 24.4 pt, followed by four lines at 12.2 pt and two 5 pt paragraph gaps.
    ministry_top = Decimal(482 - 32) - Decimal("12.2")
    ballots = ministry_top - Decimal("24.4") - 4 * Decimal("12.2") - 10
    wide_top = Decimal(600 - 25) - Decimal("12.2")
    proposals = ["Extend Saturday hours", "Offer paper reminders", "Add an evening counter"]
    cases = (
        ("org-ministry-consultation-001", [(0, "Public counter consultation", 1, 32, ministry_top),
            (1, "Disposition of proposals", 2, 32, ministry_top),
            *((2, label, 2, 32, ministry_top - Decimal("17.08") - i * Decimal("30.62"))
              for i, label in enumerate(proposals))],
            {"Read the ministry's decisions": ((2, 32, ministry_top), "Disposition of proposals"),
             "Return to the consultation results": ((1, 32, ballots), "Proposal")}),
        ("org-wide-consultation-register-001", [(0, "Public consultation response register", 1, 25, wide_top),
            (1, "Closing reconciliation", 55, 25, wide_top)],
            {"Open the closing reconciliation": ((55, 25, wide_top), "Closing reconciliation"),
             "Return to the register opening": ((1, 25, wide_top), "Public consultation response register")}),
    )
    counts = {}
    for case, outlines, links in cases:
        key = f"organisation/{case}-pdf{edition}.pdf"
        observed = next(row for row in audit if row["file"] == key)
        path = run / key
        assert observed["runId"] == run_id and observed["identity"] == identity(path)
        pdf = PdfReader(path, strict=True)
        page_ids = {page.indirect_reference.idnum: i for i, page in enumerate(pdf.pages, 1)}
        assert {visit["label"] for visit in observed["links"]} == set(links)
        for visit in observed["links"]:
            label = visit["label"]
            point, marker = links[label]
            annotation = next(ref.get_object() for ref in pdf.pages[visit["source"] - 1]["/Annots"]
                              if ref.get_object()["/Contents"] == label)
            dest = annotation["/A"]["/D"]
            assert (page_ids[dest[0].idnum], *(Decimal(str(n)) for n in dest[2:4])) == point
            assert tuple(Decimal(str(n)) for n in visit["point"]) == point
            assert marker in {witness["t"] for witness in visit["markers"]["nearest"]}
        assert [(visit["depth"] - 1, visit["label"], *(Decimal(str(n)) for n in visit["point"]))
                for visit in observed["outlines"]] == outlines
        assert all(visit["label"] in {witness["t"] for witness in visit["markers"]["nearest"]}
                   for visit in observed["outlines"])
        if case.startswith("org-wide"):
            assert len(pdf.pages) == 55
            records = [number for page in pdf.pages[:-1] for number in re.findall(r"CR-001-(\d{4})", page.extract_text())]
            assert list(map(int, records)) == list(range(1, 961))
            assert "Responses: 960. Evidence logged: 240; design review: 240; reply sent: 240; out of scope: 240." in pdf.pages[-1].extract_text()
        else:
            assert len(pdf.pages) == 2
            assert all(label in pdf.pages[0].extract_text() and label in pdf.pages[1].extract_text() for label in proposals)
        counts[case] = {"pages": len(pdf.pages), "links": len(links), "bookmarks": len(outlines)}
    return counts


def verify(run, repeat_file):
    gate = read(run / "gate-inputs.json")
    ledger = run / "live-observations.json"
    live = read(ledger)
    rows = {row["file"]: row for row in live["observations"]}
    repeats = {row["file"]: row for row in read(repeat_file)}
    navigation = read(run / "navigation-observations.json")
    assert navigation["runId"] == live["runId"] == gate["runId"] and navigation["checker"] == live["checker"]
    results = {}
    for edition in ("17", "20"):
        def row(case):
            name = f"{case}-pdf{edition}.pdf"
            observed = rows[name]
            assert observed["identity"] == identity(run / name), name
            return observed

        dispatch = row("checks/dispatch-cut-sheet")
        cover = PdfReader(run / dispatch["file"], strict=True).pages[0]
        blank = dispatch["blankAudit"]
        blank_pdf = to_pdf(blank["point"], blank["sheetCss"], cover)
        assert blank["point"] == dispatch["blankPoint"] and blank["belongsToSheet"] and not blank["isAnnotation"]
        assert blank["before"] == blank["after"] == [1, 2, None]
        assert not any(in_rectangle(blank_pdf, ref.get_object()["/Rect"]) for ref in cover["/Annots"])
        focus = dispatch["focusPaint"]
        assert [sample["label"] for sample in focus] == ["Open the hold slip", "Open the release slip"]
        assert all(sample["keyboard"] and sample["outline"] == ["solid", "1px", "rgb(33, 80, 126)"] for sample in focus)
        visual = dispatch["slipVisuals"]
        assert [(sample["scale"], sample["point"][2]) for sample in visual] == [(100, 408), (100, 186), (185, 408), (185, 186)]
        for sample in visual:
            width, height = sample["viewport"]
            assert sample["trim"]["shown"] and all(mark["inside"] and 0 <= mark["box"][0] < mark["box"][2] <= width
               and 0 <= mark["box"][1] < mark["box"][3] <= height for mark in sample["positions"])
        external = dispatch["externalFocus"]
        assert external["identity"] == identity(run / external["file"])
        assert external["label"] == "A" and external["href"] == "https://example.org/" and external["visible"]

        normal = row("organisation/nav-reader-bulletin")
        widened = row("checks/nav-reader-bulletin-quad-fault")
        pointer = widened["samePointer"]
        pages = [PdfReader(run / sample["file"], strict=True).pages[0] for sample in (normal, widened)]
        assert pages[0].mediabox == pages[1].mediabox
        quad_point = to_pdf(pointer["point"], pointer["pageCss"], pages[0])
        anns = [wrapped_link([ref.get_object() for ref in page["/Annots"]]) for page in pages]
        assert in_rectangle(quad_point, anns[0]["/Rect"]) and anns[0]["/Rect"] == anns[1]["/Rect"]
        assert not in_quadrilaterals(quad_point, anns[0]) and in_quadrilaterals(quad_point, anns[1])
        assert pointer["positiveHit"] is False and pointer["faultHit"] is True and not pointer["onLink"]
        assert pointer["positiveSequence"][0] == pointer["positiveSequence"][1] and pointer["positivePoints"] == [None, None]
        assert pointer["faultSequence"][1] == pointer["faultSequence"][0] + 1

        close = row("checks/dispatch-wrong-slip-fault")["wrongSlipAtCloseZoom"]
        assert all(sample["identity"] == identity(run / sample["file"]) for sample in close)
        verify_slip_control(close)
        changed = copy.deepcopy(close)
        changed[1]["text"]["Release slip"]["visible"] = True
        try:
            verify_slip_control(changed)
        except AssertionError as fault:
            assert fault.args == ("release viewport",), fault
        else:
            raise AssertionError("Wrong-slip viewport control escaped")
        repeated = repeats[dispatch["file"]]
        point = dispatch["landings"]["releaseOutline"]["point"]
        verify_repeat(repeated["first"], repeated["second"], dispatch["identity"], live["runId"], point)
        stale = copy.deepcopy(repeated["second"])
        stale["sequence"] = stale["event"]["sequence"] = repeated["first"]["sequence"]
        try:
            verify_repeat(repeated["first"], stale, dispatch["identity"], live["runId"], point)
        except AssertionError as fault:
            assert fault.args == ("stale activation",), fault
        else:
            raise AssertionError("Stale same-page activation escaped")
        results[edition] = {"blankPointPdf": blank_pdf, "quadGapPdf": quad_point, "layoutSamples": len(visual),
                            "wrongSlipScrollCss": [sample["scroll"] for sample in close], "viewportControl": True,
                            "sameDestinationSequence": [repeated["first"]["sequence"], repeated["second"]["sequence"]],
                            "consultations": verify_consultations(run, navigation["observations"], live["runId"], edition)}

    return {"runId": live["runId"], "source": gate["source"], "ledger": identity(ledger),
            "producer": identity(Path(__file__)), "repeat": identity(repeat_file), "versions": results}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", type=Path)
    parser.add_argument("repeat_observations", type=Path, help="Same-run repeat-activation observations")
    args = parser.parse_args()
    print(json.dumps(verify(args.run, args.repeat_observations), indent=2))
