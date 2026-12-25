"""Verify authored navigation against raw objects and independent page paint."""

import argparse
from decimal import Decimal
from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path

from PIL import ImageChops
from pypdf import PdfReader

from corpus import BASELINE_ROSTER, focused_witness_in_view, verify_landing_geometry
from verify_raster import raster_png


DISPATCH = {
    (1, "Open the release slip"): (2, 18, 408, "/H2", 18, 394),
    (1, "Open the hold slip"): (2, 18, 186, "/H2", 18, 172),
    (2, "Return to the dispatch order from release"): (1, 18, 302, "/H1", 18, 282),
    (2, "Return to the dispatch order from hold"): (1, 18, 302, "/H1", 18, 282),
}
BULLETIN = {
    (1, "Open the reading table from the revised bulletin index"): (2, 33, 538, "/Table", 36, 525),
    (1, "Go to the index footnote"): (1, 340, 122, "/H2", 340, 108),
    (1, "Return to the bulletin index"): (1, 38, 427, "/H1", 38, 407),
    (2, "Jump to lower marker B-57"): (2, 33, 115, "/H3", 33, 104),
    (2, "Return to the bulletin index"): (1, 38, 427, "/H1", 38, 407),
}
PADDED = {(1, "Second Entry"): (1, 36, 636, "/H2", 44, 618)}
DISPATCH_OUTLINE = [
    (0, "Dispatch order D-024", 1, 18, 302),
    (1, "Release slip", 2, 18, 408),
    (1, "Hold slip", 2, 18, 186),
]
BULLETIN_OUTLINE = [
    (0, "Reader bulletin <A>", 1, 38, 427),
    (1, "Footnote marker F-140", 1, 340, 122),
    (1, "Reading sheet", 2, 33, 606),
    (2, "Lower marker B-57", 2, 33, 115),
]
PADDED_OUTLINE = [
    (0, "Inspection proof", 1, 36, 762),
    (1, "Entry", 1, 36, 692),
    (1, "Entry", 1, 44, 628),
]
def object_id(ref):
    return ref.idnum, ref.generation


def parent_entries(tree):
    nums = tree.get("/Nums", [])
    for index in range(0, len(nums), 2):
        yield nums[index], nums[index + 1]
    for child in tree.get("/Kids", []):
        yield from parent_entries(child.get_object())


def page_annotations(pdf):
    parent_tree = dict(parent_entries(pdf.trailer["/Root"]["/StructTreeRoot"]["/ParentTree"]))
    result = {}
    for number, page in enumerate(pdf.pages, 1):
        for ref in page.get("/Annots", []):
            ann = ref.get_object()
            label = number, " ".join(ann["/Contents"].split())
            assert ann["/Subtype"] == "/Link" and label not in result, label
            assert object_id(ann.raw_get("/P")) == object_id(page.indirect_reference), label
            parent = parent_tree[ann["/StructParent"]].get_object()
            assert parent["/S"] == "/Link", label
            marks = [item.get_object() for item in parent["/K"]]
            assert any(mark.get("/Type") == "/OBJR" and object_id(mark.raw_get("/Obj")) == object_id(ref)
                       and object_id(mark.raw_get("/Pg")) == object_id(page.indirect_reference)
                       for mark in marks), label
            result[label] = ann
    return result


def first_mark(node):
    child = node["/K"][0].get_object()
    return child if child["/Type"] == "/MCR" else first_mark(child)


def painted_origins(page):
    scopes, origins = [], {}
    for args, op in page.get_contents().operations:
        if op in (b"BDC", b"BMC"):
            scopes.append(args[1].get("/MCID") if len(args) > 1 and isinstance(args[1], dict) else None)
        elif op == b"EMC":
            scopes.pop()
        elif op == b"Tm" and scopes and scopes[-1] is not None:
            origins.setdefault(scopes[-1], tuple(args[4:]))
    return origins


def outline(pdf, branch, depth=0):
    for entry in branch:
        if isinstance(entry, list):
            yield from outline(pdf, entry, depth + 1)
        else:
            assert entry.typ == "/XYZ" and entry.zoom == 0, entry.title
            yield depth, entry.title, pdf.get_destination_page_number(entry) + 1, entry.left, entry.top


def inspect_jump(action, expected, pages, origins, edition):
    page, x, y, role, text_x, text_y = expected
    dest = action["/D"]
    assert action["/S"] == "/GoTo" and (pages[object_id(dest[0])], *dest[1:]) == (page, "/XYZ", x, y, 0), "destination"
    if edition == "17":
        assert "/SD" not in action, "unexpected structured destination"
        return
    structural = action["/SD"]
    assert list(structural[1:]) == list(dest[1:]), "structured coordinates"
    owner = structural[0].get_object()
    assert owner["/Type"] == "/StructElem" and owner["/S"] == role, "structured role"
    mark = first_mark(owner)
    target_page = pages[object_id(mark.raw_get("/Pg"))]
    assert target_page == page and origins[target_page][mark["/MCID"]] == (text_x, text_y), "structured owner"


def require_fault(check, reason):
    try:
        check()
    except AssertionError as fault:
        assert fault.args == (reason,), fault
    else:
        raise AssertionError(f"Accepted the {reason} control")


def inspect_cut_sheet(pdf):
    cover, cut = pdf.pages
    assert pdf.page_labels == ["Order D-024", "Cut sheet"]
    assert tuple(cover.mediabox) == (0, 0, 420, 320)
    assert tuple(cut.mediabox) == (0, 0, 288, 432)
    cover_text, slip_text = cover.extract_text(), cut.extract_text()
    assert "Dispatch order for 24 pieces." in cover_text and "Release 22 pieces. Hold 2 pieces." in cover_text
    release, hold = slip_text.split("Hold slip")
    assert "Release 22 pieces" in release and "Sealed case K71: 12 pieces" in release and "Loose K72: 10 pieces" in release
    assert "Hold 2 pieces of K72" in hold and "Do not release the held pieces." in hold
    # The trim lies between the two slips in the bottom-left coordinate system.
    operations = cut.get_contents().operations
    trim_start = operations.index(([0, 1], b"m"))
    assert ([1, 0, 0, -1, 0, 432], b"cm") in operations[:trim_start]
    assert ([1, 0, 0, 1, 12, 215], b"cm") in operations[:trim_start]
    assert operations[trim_start + 1:trim_start + 3] == [([264, 1], b"l"), ([], b"S")]
    assert operations[trim_start - 1][1] == b"d" and operations[trim_start - 1][0][0]


def inspect_quads(ann, broadened):
    assert tuple(map(lambda n: Decimal(str(n)), ann["/Rect"])) == tuple(map(Decimal, ("38", "357.6", "170.84668", "382")))
    first_right = "159.743165" if broadened else "139.743165"
    authored = f"38 369.8 {first_right} 369.8 {first_right} 382 38 382 38 357.6 170.84668 357.6 170.84668 369.8 38 369.8"
    assert tuple(Decimal(str(number)) for number in ann["/QuadPoints"]) == tuple(map(Decimal, authored.split())), "quad"


def inspect_compound(path, pdf, annotations, rasterizer):
    assert set(annotations) == {(1, "A")}
    ann = annotations[(1, "A")]
    assert tuple(ann["/Rect"]) == (0, 7, 6, 20)
    assert ann["/A"]["/S"] == "/URI" and ann["/A"]["/URI"] == "https://example.org/" and "/SD" not in ann["/A"]
    assert pdf.pages[0].extract_text() == "A"
    image = raster_png(path, 1, rasterizer, dpi=288)
    assert image.size == (80, 80)
    ink = [(x, y) for y in range(image.height) for x in range(image.width)
           if max(image.getpixel((x, y))) - min(image.getpixel((x, y))) > 35]
    assert ink and all(0 <= x < 24 and 0 <= y < 52 for x, y in ink), "clipped glyph"
    return len(ink)


SITE_AUDIT_LANDINGS = {
    2: ("Review", (1, 36, 281), "SA-17-G / The lower hinge needs a new retaining pin.", 103),
    3: ("Evidence", (1, 36, 208), "SA-17-G / The lower hinge needs a new retaining pin.", 30),
    5: ("Review", (1, 391, 281), "SA-17-B / The isolation relay passed the reset test.", 103),
    6: ("Evidence", (1, 391, 208), "SA-17-B / The isolation relay passed the reset test.", 30),
    8: ("Review", (1, 746, 281), "SA-17-R / The upper latch closed without play.", 103),
    9: ("Evidence", (1, 746, 208), "SA-17-R / The upper latch closed without play.", 30),
}
SERVICE_DECISION_LANDINGS = {
    3: ("Evidence", (2, 32, 578.1), "N-07E / Twelve delayed bookings cleared in the morning shift.", 21),
    8: ("Evidence", (2, 32, 408.04), "S-12E / Four bookings moved to the afternoon shift.", 21),
}


def anchor_witness(visit, witness, text, offset_y):
    if witness["t"] != text or not focused_witness_in_view(witness, visit["viewport"]):
        return False
    geometry = visit["geometry"]
    left, top = witness["bounds"][:2]
    x, y = geometry["destinationCss"]
    scale = geometry["scale"]
    return abs((left - x) / scale) <= 1 and abs((top - y) / scale - offset_y) <= 2


def anchored_outline(visit, title, point, text, offset_y):
    assert visit["label"] == title and tuple(visit["point"]) == point
    nearest = visit["markers"]["nearest"]
    return (any(anchor_witness(visit, w, title, 2.5) for w in nearest)
            and any(anchor_witness(visit, w, text, offset_y) for w in nearest))


def inspect_column_landings(run):
    records = json.loads((run / "navigation-observations.json").read_bytes())["observations"]
    visits = controls = 0
    cases = (("nav-site-audit", SITE_AUDIT_LANDINGS), ("nav-service-decisions", SERVICE_DECISION_LANDINGS))
    for case, targets in cases:
        for version in (17, 20):
            row = next(row for row in records if row["file"] == f"organisation/{case}-pdf{version}.pdf")
            for index, expectation in targets.items():
                visit = row["outlines"][index]
                assert anchored_outline(visit, *expectation), (row["file"], index)
                visits += 1
            # The wrong section still contains a visible heading with the same title.
            index = 3
            visit = row["outlines"][index]
            title = targets[index][0]
            kept = [w for w in visit["markers"]["nearest"] if not anchor_witness(visit, w, title, 2.5)]
            assert len(kept) == len(visit["markers"]["nearest"]) - 1
            assert any(w["t"] == title and focused_witness_in_view(w, visit["viewport"]) for w in kept)
            fault = dict(visit, markers={"nearest": kept})
            assert not anchored_outline(fault, *targets[index])
            controls += 1
    return {"boundLandings": visits, "rejectedControls": controls}


def inspect_repeated_header(run, rasterizer):
    authored = ("ITEM ACTION\nA-01 OPEN\nA-02 PASS", "ITEM ACTION\nA-03 HOLD\nA-04 WAIT")
    # Pixel coordinates at 288 dpi for the authored top-left rectangles in points.
    crop = (236, 56, 400, 100)
    gutter = (536, 44, 648, 256)
    checks = {}
    for edition in ("17", "20"):
        variants, binaries = [], []
        for suffix in ("", "-hidden"):
            path = run / "checks" / f"verification-repeated-header{suffix}-pdf{edition}.pdf"
            binaries.append(path.read_bytes())
            pdf = PdfReader(BytesIO(binaries[-1]), strict=True)
            assert len(pdf.pages) == 2 and pdf.pdf_header == ("%PDF-1.7" if edition == "17" else "%PDF-2.0")
            for page, text in zip(pdf.pages, authored):
                assert tuple(page.mediabox) == (0, 0, 176, 76)
                assert [line.strip() for line in page.extract_text().strip().splitlines()] == text.splitlines()
                operations = page.get_contents().operations
                assert {operands[5] for operands, opcode in operations if opcode == b"Tm"} == {52, 34, 16}
                assert sorted(tuple(operands) for operands, opcode in operations if opcode == b"re") == [
                    (12, 12, 44, 18), (12, 30, 44, 18), (12, 48, 44, 18),
                    (56, 12, 76, 18), (56, 30, 76, 18), (56, 48, 76, 18),
                ]
            rendered = []
            for page_number in ("1", "2"):
                rendered.append(raster_png(path, page_number, rasterizer, dpi=288))
            variants.append(rendered)
        assert len(binaries[0]) == len(binaries[1]) and sum(a != b for a, b in zip(*binaries)) == 3
        reference, hidden = variants
        first_title, repeated_title = (image.crop(crop) for image in reference)
        hidden_title = hidden[1].crop(crop)
        assert first_title.tobytes() == repeated_title.tobytes(), "repeated title differs from its original printing"
        samples = len(repeated_title.tobytes()) // 3
        colors = repeated_title.getcolors(repeated_title.width * repeated_title.height)
        hidden_colors = hidden_title.getcolors(hidden_title.width * hidden_title.height)
        bright = sum(count for count, pixel in colors if min(pixel) >= 240)
        dark = sum(count for count, pixel in colors if max(pixel) <= 10)
        hidden_bright = sum(count for count, pixel in hidden_colors if min(pixel) >= 240)
        assert bright * 100 >= 2 * samples and dark * 100 >= 60 * samples and hidden_bright == 0
        assert reference[0].tobytes() == hidden[0].tobytes()
        assert reference[1].crop(gutter).getextrema() == hidden[1].crop(gutter).getextrema() == ((255, 255),) * 3
        bounds = ImageChops.difference(reference[1], hidden[1]).getbbox()
        assert bounds is not None and crop[0] <= bounds[0] < bounds[2] <= crop[2] and crop[1] <= bounds[1] < bounds[3] <= crop[3]
        checks[edition] = dict(pixels=samples, light=bright, dark=dark, hiddenLight=hidden_bright)
    return checks


def inspect_table_edge_paint(run, rasterizer):
    root = run / "checks"
    unit = Decimal("0.000001")
    cases = {}

    def rectangles(page):
        return [tuple(Decimal(str(value)) for value in operands)
                for operands, opcode in page.get_contents().operations if opcode == b"re"]

    def contained(width, height, paint):
        return all(x >= 0 and y >= 0 and w > 0 and h > 0 and x + w <= width and y + h <= height
                   for x, y, w, h in paint)

    def render(path, number):
        return raster_png(path, number, rasterizer)

    for edition in ("17", "20"):
        path = root / f"pagination-table-page-edges-pdf{edition}.pdf"
        pdf = PdfReader(path, strict=True)
        assert len(pdf.pages) == 11
        assert [Decimal(str(page.mediabox.width)) for page in pdf.pages[2:8]] == [unit, 4*unit, 4*unit, 4*unit, 20, unit]
        for page in pdf.pages:
            width, height = (Decimal(str(value)) for value in (page.mediabox.width, page.mediabox.height))
            assert contained(width, height, rectangles(page))
        narrow = [(0, 22, unit, 18), (unit, 22, 2*unit, 18), (3*unit, 22, unit, 18)]
        assert rectangles(pdf.pages[2]) == [(0, 22, unit, 18)]
        def exact_grid(paint):
            return contained(4*unit, 40, paint) and paint == narrow

        for page in pdf.pages[3:6]:
            assert exact_grid(rectangles(page))
        assert rectangles(pdf.pages[7]) == [
            (0, 22, unit, 18), (0, 40-2*unit, unit, 2*unit), (0, 22, unit, 2*unit),
            (0, 22, unit, 18), (0, 22, unit, 18),
        ]
        measured = rectangles(pdf.pages[3])
        x, y, width, height = measured[-1]
        overflow = [*measured[:-1], (x, y, width+unit, height)]
        assert not contained(4*unit, 40, overflow) and not exact_grid(overflow)
        x, y, width, height = measured[1]
        gap = [measured[0], (x, y, width-unit, height), measured[2]]
        assert contained(4*unit, 40, gap) and not exact_grid(gap)

        observed = {}
        for number in (7, 9, 10, 11):
            page = pdf.pages[number-1]
            assert page.extract_text().strip() == ""
            paint = rectangles(page)
            assert len(paint) == (3 if number == 7 else 7)
            assert all(x == 0 and width == 20 and height in (18, 18+unit) for x, _, width, height in paint)
            assert paint[0][1] + paint[0][3] == page.mediabox.height
            assert all(upper[1] == lower[1] + lower[3] for upper, lower in zip(paint, paint[1:]))
            assert paint[-1][1] == Decimal("5.999999" if number == 7 else "173.999995")
            image = render(path, number)
            painted = (9, 27, 45) if number == 7 else (9, 27, 45, 63, 81, 99, 117)
            clear = 58 if number == 7 else 150
            assert image.size == (20, 60 if number == 7 else 300)
            assert [image.getpixel((10, y)) for y in painted] == [(0, 0, 0)] * len(painted)
            assert image.getpixel((10, clear)) == (255, 255, 255)
            observed[number] = {"paintedCenters": list(painted), "clearCenter": clear}

        reference = root / f"verification-edge-table-paint-pdf{edition}.pdf"
        control = root / f"verification-edge-table-paint-hidden-pdf{edition}.pdf"
        control_hashes = []
        for hidden, file in enumerate((reference, control)):
            raw = PdfReader(file, strict=True)
            page, = raw.pages
            assert tuple(page.mediabox) == (0, 0, 20, 60) and page.extract_text().strip() == ""
            assert rectangles(page) == rectangles(pdf.pages[6])
            colors = [tuple(args) for args, op in page.get_contents().operations if op == b"rg"]
            assert colors == [(0, 0, 0), (hidden, hidden, hidden), (hidden, hidden, hidden)]
            control_hashes.append(sha256(file.read_bytes()).hexdigest())
        positive, hidden = (render(file, 1) for file in (reference, control))
        assert positive.tobytes() == render(path, 7).tobytes()
        assert hidden.getpixel((10, 9)) == (0, 0, 0)
        assert hidden.getpixel((10, 58)) == (255, 255, 255)
        delta = ImageChops.difference(positive, hidden).getbbox()
        assert delta == (0, 18, 20, 54)
        cases[edition] = {"pdfSha256":sha256(path.read_bytes()).hexdigest(), "visiblePages":observed,
                          "microOverflowRejected":True, "microGapDetected":True, "paintPair":control_hashes, "rasterDelta":delta}
    return cases


def verify(run, rasterizer):
    results = {}
    for case, expected, bookmarks in (
        ("dispatch-cut-sheet", DISPATCH, DISPATCH_OUTLINE),
        ("dispatch-wrong-slip-fault", DISPATCH, DISPATCH_OUTLINE),
        ("nav-reader-bulletin", BULLETIN, BULLETIN_OUTLINE),
        ("nav-reader-bulletin-quad-fault", BULLETIN, BULLETIN_OUTLINE),
        ("verification-padded-anchor", PADDED, PADDED_OUTLINE),
        ("compound-link-visible", {}, []),
    ):
        for edition in ("17", "20"):
            suite = "organisation" if case == "nav-reader-bulletin" else "checks"
            path = run / suite / f"{case}-pdf{edition}.pdf"
            pdf = PdfReader(path, strict=True)
            annotations = page_annotations(pdf)
            pages = {object_id(page.indirect_reference): number for number, page in enumerate(pdf.pages, 1)}
            origins = {number: painted_origins(page) for number, page in enumerate(pdf.pages, 1)}
            assert list(outline(pdf, pdf.outline)) == bookmarks, case
            row = {"sha256": sha256(path.read_bytes()).hexdigest(),
                   "annotations": len(annotations), "bookmarks": len(bookmarks), "controls": []}
            if case == "compound-link-visible":
                row["visibleInkPixels"] = inspect_compound(path, pdf, annotations, rasterizer)
            else:
                assert set(annotations) == set(expected), case
            for label, jump in expected.items():
                action = annotations[label]["/A"]
                if case == "dispatch-wrong-slip-fault" and label == (1, "Open the release slip"):
                    require_fault(lambda: inspect_jump(action, jump, pages, origins, edition), "destination")
                    row["controls"].append("destination")
                    jump = expected[1, "Open the hold slip"]
                inspect_jump(action, jump, pages, origins, edition)
            if case.startswith("dispatch"):
                inspect_cut_sheet(pdf)
            if case == "dispatch-cut-sheet" and edition == "20":
                release = annotations[1, "Open the release slip"]["/A"]
                hold = annotations[1, "Open the hold slip"]["/A"]
                mutated = dict(release)
                mutated["/SD"] = [hold["/SD"][0], *release["/SD"][1:]]
                assert mutated["/D"] == release["/D"]
                require_fault(lambda: inspect_jump(mutated, expected[1, "Open the release slip"], pages, origins, edition),
                              "structured owner")
                row["controls"].append("structured owner")
            if case.startswith("nav-reader-bulletin"):
                wrapped = annotations[1, "Open the reading table from the revised bulletin index"]
                broadened = case.endswith("-fault")
                if broadened:
                    require_fault(lambda: inspect_quads(wrapped, False), "quad")
                    row["controls"].append("quad")
                inspect_quads(wrapped, broadened)
            results[path.name] = row

    checks = run / "checks"
    manifest = json.loads((checks / "run-results.json").read_bytes())
    rejects = [row for row in manifest if row["Id"] == "compound-link-no-ink"]
    assert {row["Version"] for row in rejects} == {"1.7", "2.0"} and len(rejects) == 2
    for row in rejects:
        assert row["Status"] == "Expected rejection" and row["File"] is None and row["Pages"] == 0
        assert row["ExpectedDiagnostic"] == "DEF007" and row["Diagnostics"] == [{"Id": "DEF007", "Severity": "Error"}]
    assert not list(checks.glob("compound-link-no-ink*.pdf"))
    return results


def verify_live_navigation(run, run_id):
    observed = json.loads((run / "live-observations.json").read_bytes())
    assert observed["runId"] == run_id
    dispatch = [row for row in observed["observations"] if row["file"].startswith("checks/dispatch-cut-sheet-")]
    assert len(dispatch) == 2
    separate = run / "navigation-observations.json"
    if separate.is_file():
        navigation = json.loads(separate.read_bytes())
        assert navigation["runId"] == run_id and navigation["checker"] == observed["checker"]
        entries = navigation["observations"]
    else:
        entries = [entry for row in dispatch for entry in row["navigationAudit"]]
    roster = json.loads(BASELINE_ROSTER.read_bytes())["focusedNavigation"]
    wanted = {f"{case}-pdf{edition}.pdf": markers for case, markers in roster.items() for edition in ("17", "20")}
    assert len(entries) == len(wanted) and {entry["file"] for entry in entries} == set(wanted)
    for row in dispatch:
        history = row["history"]
        landed = row["landings"]
        assert history["back"]["point"] == landed["hold"]["point"]
        assert history["forward"]["point"] == landed["returnFromHold"]["point"]
        assert history["back"]["sequence"] == landed["returnFromHold"]["sequence"] + 1
        assert history["forward"]["sequence"] == history["back"]["sequence"] + 1
        assert [history[action]["sequence"] for action in ("back", "forward")] == row["actions"]["historySequence"]

    totals = {"documents": len(entries), "links": 0, "bookmarks": 0, "uris": 0}
    for entry in entries:
        path = run / entry["file"]
        assert entry["identity"] == sha256(path.read_bytes()).hexdigest() and entry["runId"] == run_id, path
        pdf = PdfReader(path, strict=True)
        physical = {object_id(page.indirect_reference): number for number, page in enumerate(pdf.pages, 1)}
        actual_links, actual_uris = [], []
        for (page, label), ann in page_annotations(pdf).items():
            action = ann["/A"]
            if action["/S"] == "/URI":
                actual_uris.append((page, label, action["/URI"]))
                continue
            point = action["/D"]
            assert action["/S"] == "/GoTo" and point[1] == "/XYZ" and point[4] == 0, path
            actual_links.append((page, label, (physical[object_id(point[0])], *point[2:4])))
        links = [(row["source"], " ".join(row["label"].split()), tuple(row["point"])) for row in entry["links"]]
        assert sorted(links) == sorted(actual_links), path
        uris = [(row["source"], " ".join(row["label"].split()), row["uri"]) for row in entry["uris"]]
        assert sorted(uris) == sorted(actual_uris) and all(min(row["area"]) > 0 for row in entry["uris"]), path
        outlines = [(row["depth"] - 1, row["label"], *row["point"]) for row in entry["outlines"]]
        assert outlines == list(outline(pdf, pdf.outline)), path
        visits = entry["links"] + entry["outlines"]
        assert len({row["sequence"] for row in visits}) == len(visits), path
        authored = wanted[entry["file"]]
        sidecar = json.loads(path.with_name(path.name + ".json").read_bytes())
        expected_markers = {(link["page"], link["label"], link["target"]["page"], link["target"]["x"], link["target"]["y"]):
                            link["landingMarker"] for link in sidecar["links"] if not link.get("uri")}
        for index, visit in enumerate(visits):
            event = visit["activation"]
            assert (event["sequence"], event["sourcePage"], event["label"], event["input"]) == (
                visit["sequence"], visit["source"], visit["label"], "pointer"
            ), path
            assert event.get("kind") == ("outline" if visit["kind"] == "outline" else None), path
            if visit["kind"] == "outline":
                marker = authored.get("outlines", {}).get(str(index - len(entry["links"])), visit["label"])
            else:
                marker = authored.get("links", {}).get(visit["label"],
                                                       expected_markers[visit["source"], visit["label"], *visit["point"]])
            assert marker and marker.strip(), path
            witness_text = " ".join(marker.split())
            assert any(all(0 <= coordinate < limit for coordinate, limit in zip(witness["p"], visit["viewport"]))
                       and witness_text in " ".join(witness["t"].split())
                       for witness in visit["markers"]["nearest"]), path
            page_number = visit["point"][0]
            verify_landing_geometry(visit, float(pdf.pages[page_number - 1].mediabox.height), visit["zoom"],
                                    context=f"{entry['file']} {visit['label']}")
        totals["links"] += len(links)
        totals["bookmarks"] += len(outlines)
        totals["uris"] += len(uris)
    return totals


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", type=Path)
    parser.add_argument("--rasterizer", default="pdftoppm")
    parser.add_argument("--live", action="store_true", help="Also reconcile the complete focused activation audit.")
    args = parser.parse_args()
    gate = json.loads((args.run / "gate-inputs.json").read_bytes())
    result = {"runId": gate["runId"], "source": gate["source"],
              "producer": sha256(Path(__file__).read_bytes()).hexdigest(), "pdfs": verify(args.run, args.rasterizer)}
    result["repeatedHeader"] = inspect_repeated_header(args.run, args.rasterizer)
    result["tableEdgePaint"] = inspect_table_edge_paint(args.run, args.rasterizer)
    if args.live:
        result["liveNavigation"] = verify_live_navigation(args.run, gate["runId"])
        result["readerColumnLandings"] = inspect_column_landings(args.run)
    print(json.dumps(result, indent=2))
