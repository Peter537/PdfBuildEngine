"""Verify that archived editions and replay preserve their authored content."""

import argparse
from decimal import Decimal
from hashlib import sha256
import json
from pathlib import Path
import re

from PIL import ImageChops
from pypdf import PdfReader

from verify_navigation import object_id, parent_entries
from verify_raster import raster_png


RENEWALS = {
    "zero": (0, 1, False),
    "one": (1, 1, False),
    "one-english": (1, 1, True),
    "long-note": (1, 3, False),
    "many": (64, 5, False),
}
CLOSING = "Closing check R-99 / dispositions recorded."
PROMPT_MARKER = bytes([43, 80, 254, 247, 183, 31])
DEPOT_MARKERS = bytes([43, 109, 199, 234, 173, 64, 20, 118, 95, 147, 63, 117])


def children(node):
    kids = node.get("/K", [])
    for ref in kids if isinstance(kids, list) else [kids]:
        child = ref.get_object()
        if isinstance(child, dict) and "/S" in child:
            yield child


def structure(node):
    for child in children(node):
        yield child
        yield from structure(child)


def tags(pdf):
    return list(structure(pdf.trailer["/Root"]["/StructTreeRoot"]))


def images(pdf):
    for page in pdf.pages:
        resources = page["/Resources"].get("/XObject")
        if resources is None:
            continue
        for resource in resources.get_object().values():
            image = resource.get_object()
            if image["/Subtype"] == "/Image":
                yield image


def check_renewals(pdf, edition):
    count, pages, english = RENEWALS[edition]
    contents = [page.extract_text() for page in pdf.pages]
    text = "\n".join(contents)
    assert len(contents) == pages and CLOSING in contents[-1], edition
    assert text.count("No renewals in this edition.") == (1 if count == 0 else 0), edition
    assert ("Review date: 17 September 2026" if english else "Review date: 17 september 2026") in text, edition
    assert ("Current balance: -1,234.50" if english else "Current balance: -1.234,50") in text, edition
    terms = re.findall(r"^REN-(\d{3}) ([^\r\n]+) (-?\d+[,.]\d{2})$", text, flags=re.MULTILINE)
    wanted = []
    for row in range(1, count + 1):
        odd = row % 2 == 1
        amount = format(Decimal(row) * (Decimal("-1.25") if odd else Decimal("1.25")), ".2f")
        wanted.append((f"{row:03}", "Prêt à vérifier" if odd else "Bekræftet", amount if english else amount.replace(".", ",")))
    assert terms == wanted, edition
    nodes = tags(pdf)
    tables = [node for node in nodes if node["/S"] == "/Table"]
    assert len(tables) == 1, edition
    table_rows = list(children(tables[0]))
    assert len(table_rows) == count + 1 and all(row["/S"] == "/TR" for row in table_rows), edition
    assert [cell["/S"] for cell in children(table_rows[0])] == ["/TH"] * 3, edition
    for index, row in enumerate(table_rows[1:], 1):
        cells = list(children(row))
        assert [cell["/S"] for cell in cells] == ["/TD"] * 3, edition
        assert cells[1]["/Lang"] == ("fr-FR" if index % 2 else "da-DK"), edition
    languages = {node.get("/Lang") for node in nodes if node["/S"] == "/Span"}
    assert {"fr-FR", "da-DK"} <= languages
    result = {"pages": pages, "rows": count}
    if edition == "long-note":
        sections = [[line for line in page.splitlines() if re.match(r"^(?:Révision|Fornyelse) \d{2}", line)]
                    for page in contents]
        expected = [f"Révision {index:02} : la date de renouvellement reste à confirmer." if index % 2
                    else f"Fornyelse {index:02}: datoen afventer bekræftelse." for index in range(1, 57)]
        assert [line for section in sections for line in section] == expected, edition
        assert [len(section) for section in sections] == [25, 27, 4], edition
        assert all("Révision " in page and "Fornyelse " in page for page in contents)
        assert all("Renewal ID" not in page for page in contents[:-1]) and "REN-001" in contents[-1]
        result["boundLinesPerPage"] = [len(section) for section in sections]
    return result


def verify_prompt(pdf, crew):
    first, second = pdf.pages
    text = first.extract_text() + "\n" + second.extract_text()
    assert len(pdf.pages) == 2 and "Entrée après la cloche." in text and "Scene instructions" in text
    figures = [node for node in tags(pdf) if node["/S"] == "/Figure"]
    paint = list(images(pdf))
    expected = 1 if crew else 0
    assert len(figures) == len(paint) == expected
    assert ("Crew cue sequence" in text) == ("Cue color reference" in text) == crew
    if crew:
        assert figures[0]["/Alt"] == "Blue and gold crew cue swatch."
        assert (paint[0]["/Width"], paint[0]["/Height"], paint[0].get_data()) == (2, 1, PROMPT_MARKER)
        links = [page["/Annots"][0].get_object() for page in pdf.pages]
        assert [annotation["/Contents"] for annotation in links] == [
            "Open the crew cue sequence", "Return to the prompt book index",
        ]
        points = [annotation["/A"]["/D"] for annotation in links]
        assert [dest[0].idnum for dest in points] == [second.indirect_reference.idnum, first.indirect_reference.idnum]
        assert [(dest[1], *(Decimal(str(n)) for n in dest[2:])) for dest in points] == [
            ("/XYZ", 31, Decimal("342.52"), 0), ("/XYZ", 31, Decimal("317.8"), 0),
        ]
    else:
        assert all(not page.get("/Annots") for page in pdf.pages)
    return {"pages": 2, "images": expected}


def raster_pixels(path, rasterizer, page, colors):
    image = raster_png(path, page, rasterizer)
    population = {rgb: count for count, rgb in image.getcolors(image.width * image.height)}
    hits = [population.get(rgb, 0) for rgb in colors]
    assert all(count > 10 for count in hits), path.name
    return hits


def localized_ledger(path, version, *, changed_sign):
    reader = PdfReader(path, strict=True)
    catalog = reader.trailer["/Root"]
    assert reader.pdf_header == "%PDF-" + version and len(reader.pages) == 1
    assert catalog["/Lang"] == "fr-FR"
    tree = catalog["/StructTreeRoot"]
    document, = children(tree)
    table, = children(document)
    rows = list(children(table))
    assert [document["/S"], table["/S"], *(row["/S"] for row in rows)] == [
        "/Document", "/Table", "/TR", "/TR", "/TR",
    ]
    for owner in (tree, document, table, *rows):
        for node in children(owner):
            assert object_id(node.raw_get("/P")) == object_id(owner.indirect_reference), "Wrong structural parent for ledger node"
    assert all("/Lang" not in node for node in (document, table, *rows))
    page = reader.pages[0]
    parents = dict(parent_entries(tree["/ParentTree"]))[page["/StructParents"]].get_object()
    fonts = page["/Resources"]["/Font"]
    maps = {}
    for name in fonts:
        cm = fonts[name]["/ToUnicode"].get_data()
        groups = re.findall(rb"beginbfchar(.*?)endbfchar", cm, re.S)
        maps[name] = {bytes.fromhex(code.decode()): bytes.fromhex(text.decode()).decode("utf-16-be")
                      for group in groups for code, text in re.findall(rb"<([\dA-Fa-f]{4})>\s+<([\dA-Fa-f]+)>", group)}
        assert maps[name]
    stack, marked_text = [], {}
    font = None
    for values, command in page.get_contents().operations:
        if command in (b"BDC", b"BMC"):
            stack.append(values[1].get("/MCID") if len(values) == 2 and isinstance(values[1], dict) else None)
        elif command == b"EMC":
            stack.pop()
        elif command == b"Tf":
            font = values[0]
        elif command == b"Tj":
            marks = [mark for mark in stack if mark is not None]
            assert len(marks) == 1 and font in maps
            data = values[0].original_bytes
            assert len(data) % 2 == 0
            marked_text.setdefault(marks[0], []).extend(maps[font][data[i:i + 2]] for i in range(0, len(data), 2))
    assert not stack
    texts, local_languages, used = [], [], set()
    for index, row in enumerate(rows):
        rendered, languages = [], []
        cells = list(children(row))
        assert [cell["/S"] for cell in cells] == ["/TH" if index == 0 else "/TD"] * 2
        for cell in cells:
            if index == 0:
                assert cell["/A"]["/Scope"] == "/Column"
            items = cell["/K"]
            marks = []
            for item in items if isinstance(items, list) else [items]:
                mcr = item.get_object()
                if isinstance(mcr, dict):
                    assert mcr["/Type"] == "/MCR" and mcr.raw_get("/Pg").idnum == page.indirect_reference.idnum
                    mcr = mcr["/MCID"]
                assert isinstance(mcr, int) and mcr not in used
                assert object_id(parents[mcr]) == object_id(cell.indirect_reference), "Wrong ParentTree owner for ledger cell"
                used.add(mcr)
                marks.extend(marked_text[mcr])
            rendered.append("".join(marks))
            languages.append(cell.get("/Lang"))
        texts.append(rendered)
        local_languages.append(languages)
    assert used == set(marked_text) == set(range(len(parents)))
    assert local_languages == [[None, None], ["da-DK", None], [None, None]]
    expected = [["Note", "Montant"], ["Efterregulering", "-1.234,50"], ["Crédit", "1.234,50"]]
    mismatches = [(row, column) for row in range(3) for column in range(2) if texts[row][column] != expected[row][column]]
    assert mismatches == ([(1, 1)] if changed_sign else [])
    if changed_sign:
        assert texts[1][1] == "1.234,50"
    return {"sha256": sha256(path.read_bytes()).hexdigest(), "pages": 1, "catalogLanguage": "fr-FR",
            "cells": texts, "localLanguages": local_languages, "mismatches": mismatches}


def inspect(run, rasterizer):
    checks = run / "checks"
    results = {}
    cases = [*(f"archive-renewals-{item}" for item in RENEWALS), "archive-prompt-cast", "archive-prompt-crew"]
    for edition, header in (("17", "%PDF-1.7"), ("20", "%PDF-2.0")):
        for case in cases:
            path = checks / f"{case}-pdf{edition}.pdf"
            replay = checks / f"{case}-replay-pdf{edition}.pdf"
            original = path.read_bytes()
            assert replay.read_bytes() == original, case
            reader = PdfReader(path, strict=True)
            assert reader.pdf_header == header
            if case.startswith("archive-renewals-"):
                result = check_renewals(reader, case.removeprefix("archive-renewals-"))
            else:
                crew = case.endswith("-crew")
                result = verify_prompt(reader, crew)
                if crew:
                    result["paint"] = raster_pixels(path, rasterizer, 2, [(43, 80, 254), (247, 183, 31)])
            results[path.name] = {"sha256": sha256(original).hexdigest(), "replay": replay.name, **result}

        consumer = run / "public" / f"package-consumer-pdf{edition}.pdf"
        reader = PdfReader(consumer, strict=True)
        assert reader.pdf_header == header and reader.page_labels == ["Summary", "Record"]
        assert "Recorded variance: -1,234.50" in reader.pages[0].extract_text()
        assert "Status: Vérifié" in reader.pages[1].extract_text()
        paint, = images(reader)
        assert (paint["/Width"], paint["/Height"], paint.get_data()) == (2, 2, DEPOT_MARKERS)
        hits = raster_pixels(consumer, rasterizer, 1, [tuple(DEPOT_MARKERS[i:i + 3]) for i in range(0, 12, 3)])
        results[consumer.name] = {"sha256": sha256(consumer.read_bytes()).hexdigest(), "pages": 2, "paint": hits}
        for case in ("package-settlement", "package-settlement-sign-fault"):
            path = consumer.with_name(f"{case}-pdf{edition}.pdf")
            results[path.name] = localized_ledger(path, header.removeprefix("%PDF-"), changed_sign=case.endswith("-fault"))
        results.update(check_exposure_pair(consumer.parent, edition, header, rasterizer))

    manifest = json.loads((checks / "run-results.json").read_bytes())
    pruned = [row for row in manifest if row["Id"] == "archive-prompt-pruned-target"]
    assert len(pruned) == 2 and {row["Version"] for row in pruned} == {"1.7", "2.0"}
    assert all(row["Status"] == "Expected rejection" and row["File"] is None and row["Pages"] == 0
               and row["Diagnostics"] == [{"Id": "DEF007", "Severity": "Error"}] for row in pruned)
    assert not list(checks.glob("archive-prompt-pruned-target*.pdf"))
    return results


def check_exposure_pair(public, edition, header, rasterizer):
    results, renders = {}, []
    raw = bytes([17, 107, 199, 255, 17, 107, 199, 0, 234, 170, 59, 255])
    strip = bytes([17, 107, 199, 17, 107, 199, 234, 170, 59])
    samples = {
        (54, 82): (17, 107, 199), (90, 82): (255, 17, 107),
        (54, 118): (199, 0, 234), (90, 118): (170, 59, 255),
        (174, 82): (17, 107, 199), (246, 82): (234, 170, 59),
    }
    for changed, case in enumerate(("package-exposure-audit", "package-exposure-alpha-control")):
        path = public / f"{case}-pdf{edition}.pdf"
        reader = PdfReader(path, strict=True)
        assert reader.pdf_header == header and reader.page_labels == ["Reference", "Decision"]
        first, second = reader.pages
        image, exposure = images(reader)
        assert (image["/Width"], image["/Height"], image.get_data()) == (2, 2, raw) and "/SMask" not in image
        assert (exposure["/Width"], exposure["/Height"], exposure.get_data()) == (3, 1, strip)
        mask = exposure["/SMask"]
        assert (mask["/Width"], mask["/Height"], mask.get_data()) == (3, 1, bytes([255, 255 * changed, 255]))
        captions = [node for node in tags(reader) if node["/S"] == "/Figure"]
        assert [node["/Alt"] for node in captions] == ["Unmasked reference colors.", "Left and right positions are exposed."]
        assert [[child["/S"] for child in children(figure)] for figure in captions] == [["/Caption"], ["/Caption"]]
        assert "RGB colors" in first.extract_text() and "Exposure strip" in first.extract_text()
        assert "Released L-15" in second.extract_text()
        destination = [next(iter(page["/Annots"])).get_object()["/A"]["/D"] for page in reader.pages]
        assert [object_id(d[0]) for d in destination] == [object_id(second.indirect_reference), object_id(first.indirect_reference)]
        assert [tuple(d[1:]) for d in destination] == [("/XYZ", 36, 756, 0), ("/XYZ", 36, 772, 0)]
        assert [(item.title, reader.get_destination_page_number(item)) for item in (reader.outline[0], reader.outline[1][0])] == [
            ("Exposure audit", 0), ("Exposure decision", 1),
        ]
        raster = raster_png(path, 1, rasterizer)
        center = (17, 107, 199) if changed else (255, 255, 255)
        assert raster.getpixel((210, 82)) == center
        assert all(raster.getpixel(point) == rgb for point, rgb in samples.items())
        renders.append(raster)
        results[path.name] = {"sha256": sha256(path.read_bytes()).hexdigest(), "pages": 2, "center": center,
                              "unchangedSamples": len(samples), "mask": list(mask.get_data())}
    delta = ImageChops.difference(*renders).getbbox()
    assert delta is not None and 191 <= delta[0] < delta[2] <= 229 and 63 <= delta[1] < delta[3] <= 101
    results[f"exposure-difference-pdf{edition}"] = {"rasterDelta": delta}
    return results


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", type=Path)
    parser.add_argument("--rasterizer", default="pdftoppm")
    args = parser.parse_args()
    gate = json.loads((args.run / "gate-inputs.json").read_bytes())
    print(json.dumps({"runId": gate["runId"], "source": gate["source"],
                      "producer": sha256(Path(__file__).read_bytes()).hexdigest(),
                      "pdfs": inspect(args.run, args.rasterizer)}, indent=2))
