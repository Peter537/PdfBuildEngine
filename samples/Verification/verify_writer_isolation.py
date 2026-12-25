"""Read back the writer isolation specimens with the installed independent reader."""

import argparse
from hashlib import sha256
import json
from pathlib import Path
import re
import zlib

from pypdf import PdfReader

from verify_archive import images, tags


BLANK_PAGES = {
    "pagination-crlf-limit-intact": (1,),
    "pagination-crlf-limit-split": (1,),
    "pagination-empty-inset-fit": (1, 2, 3),
    "pagination-physical-sizes": (16, 17),
}


def flate_payload(raw):
    decoder = zlib.decompressobj()
    content = decoder.decompress(raw)
    if not decoder.eof or decoder.unused_data or decoder.unconsumed_tail:
        raise ValueError("Exactly one complete zlib stream is required")
    return content


def inspect_blank_pages(path, pages):
    pdf = PdfReader(path, strict=True)
    for number in pages:
        stream = pdf.pages[number - 1]["/Contents"].get_object()
        try:
            decoded = flate_payload(stream._data) if stream.get("/Filter") == "/FlateDecode" else stream.get_data()
        except (ValueError, zlib.error) as error:
            raise ValueError(f"{path.name} page {number}: invalid page stream") from error
        assert not decoded and not pdf.pages[number - 1].extract_text(), (path, number)
    return {"sha256": sha256(path.read_bytes()).hexdigest(), "pages": pages}


def inspect(run):
    checks = run / "checks"
    outcomes = json.loads((checks / "run-results.json").read_bytes())
    proofs = {}
    blank_pages = {}
    assert flate_payload(zlib.compress(b"")) == b""
    try:
        flate_payload(b"")
    except ValueError:
        pass
    else:
        raise AssertionError("Accepted a zero-byte Flate payload")
    for version, edition in (("1.7", "17"), ("2.0", "20")):
        for case, pages in BLANK_PAGES.items():
            blank = checks / f"{case}-pdf{edition}.pdf"
            blank_pages[blank.name] = inspect_blank_pages(blank, pages)

        def candidate(kind):
            path = checks / f"writer-isolation-{kind}-pdf{edition}.pdf"
            content = path.read_bytes()
            pdf = PdfReader(path, strict=True)
            assert pdf.pdf_header == f"%PDF-{version}", path
            proofs[path.name] = {"sha256": sha256(content).hexdigest(), "pages": len(pdf.pages)}
            return pdf

        typography = candidate("type")
        assert len(typography.pages) == 1
        fonts = typography.pages[0]["/Resources"]["/Font"].get_object()
        assert len(fonts) == 2
        assert len({str(font.get_object()["/BaseFont"]) for font in fonts.values()}) == 2
        expected = [f"Line {i:02} / Blue department" for i in range(1, 13)]
        assert re.findall(r"^Line \d{2} / Blue department$", typography.pages[0].extract_text(), re.M) == expected

        media = candidate("media")
        assert len(media.pages) == 1
        rgb, overlay = sorted(images(media), key=lambda image: -image["/Width"])
        assert (rgb["/Width"], rgb["/Height"], rgb.get_data()) == (2, 1, bytes([43, 80, 254, 247, 183, 31]))
        assert (overlay["/Width"], overlay["/Height"], overlay.get_data()) == (1, 1, bytes([255, 0, 0]))
        assert overlay["/SMask"].get_object().get_data() == bytes([128])
        assert [node["/Alt"] for node in tags(media) if node["/S"] == "/Figure"] == [
            "Blue and gold warehouse indicator.", "Blue and gold warehouse indicator.", "Translucent stop indicator."]

        table = candidate("table")
        assert len(table.pages) == 2 and table.page_labels == ["Summary", "Ledger"]
        assert "Rack allocation summary" in table.pages[0].extract_text()
        content = table.pages[1].extract_text()
        assert "Rack allocation ledger" in content
        rows = re.findall(r"^RK-(\d{2}) (Hold|Ready)$", content, re.M)
        assert rows == [(f"{i:02}", "Ready" if i % 2 == 0 else "Hold") for i in range(1, 25)]
        structure = tags(table)
        assert sum(node["/S"] == "/TR" for node in structure) == 25
        page_ids = {page.indirect_reference.idnum: index for index, page in enumerate(table.pages, 1)}
        for page, to, label in ((0, 2, "Open the rack ledger"), (1, 1, "Return to the allocation summary")):
            ref, = table.pages[page]["/Annots"]
            link = ref.get_object()
            dest = link["/A"]["/D"]
            assert link["/Contents"] == label and (page_ids[dest[0].idnum], *dest[1:]) == (to, "/XYZ", 36, 756, 0)
        first, next_heading = table.outline
        heading, = next_heading
        assert [(d.title, table.get_destination_page_number(d) + 1, d.left, d.top) for d in (first, heading)] == [
            ("Rack allocation summary", 1, 36, 756), ("Rack allocation ledger", 2, 36, 756)]

        rejection, = [row for row in outcomes if (row["Id"], row["Version"]) == ("writer-isolation-invalid-image", version)]
        assert (rejection["Status"], rejection["Pages"], rejection["File"], rejection["Diagnostics"]) == (
            "Expected rejection", 0, None, [{"Id": "IMG001", "Severity": "Error"}])
        assert not (checks / f"writer-isolation-invalid-image-pdf{edition}.pdf").exists()
    gate = json.loads((run / "gate-inputs.json").read_bytes())
    return {"runId": gate["runId"], "source": gate["source"], "pdfs": proofs,
            "blankPages": blank_pages, "expectedRejections": 2}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", type=Path)
    print(json.dumps(inspect(parser.parse_args().run), indent=2))
