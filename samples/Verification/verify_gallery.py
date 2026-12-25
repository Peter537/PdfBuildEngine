"""Verify the public gallery against authored document facts and independent raster output."""

import argparse
from hashlib import sha256
import json
from pathlib import Path
import re

from PIL import ImageChops
from pypdf import PdfReader

from corpus import REPO
from verify_raster import raster_png as raster


A4 = (595.275591, 841.889764)
GALLERY = {
    "intro-letter": (A4, "Welcome to Harbour Workshop", "The Harbour Workshop team"),
    "invoice": (A4, "Invoice HW-104", "Amount due: EUR 150.00"),
    "receipt": ((226.771654, 411.023622), "Workshop receipt", "Paid EUR 10.50"),
    "shipping-label": ((283.464567, 425.19685), "Parcel HW-614", "Route B4 | Box 1 of 1 | 2.4 kg"),
    "annual-report": (A4, "Harbour Workshop annual report", "Review and approval"),
    "field-manual": (A4, "Field manual", "Handover complete"),
    "photo-inspection": (A4, "Condition inspection R-17", "South housing - lower seam"),
    "catalogue": ((419.527559, 595.275591), "Small objects catalogue", "Copper shim"),
    "event-programme": ((612.0, 792.0), "Winter repair fair", "Repair demonstration"),
    "landscape-schedule": (A4[::-1], "Workshop shift schedule", "Closing check"),
}
ROW_ENDS = (21, 58, 95, 132, 169, 206, 225)
CAPTION = "North housing - upper access plate"
GALLERY_ROOT = REPO / "samples/PdfBuildEngine.Samples"


def structure(node):
    node = node.get_object()
    if not hasattr(node, "get"):
        return
    yield node
    children = node.get("/K", [])
    for child in children if isinstance(children, list) else [children]:
        yield from structure(child)


def target(pdf, dest):
    return (pdf.get_page_number(dest[0].get_object()) + 1, float(dest[2]), float(dest[3]))


def links(pdf):
    return [
        (page, target(pdf, entry["/A"]["/D"]))
        for page, sheet in enumerate(pdf.pages, start=1)
        for reference in sheet.get("/Annots", [])
        if (entry := reference.get_object())["/Subtype"] == "/Link"
    ]


def verify_flow(pdf, name):
    report = name == "annual-report"
    prefix, heading = ("AR", "Reference") if report else ("FM", "Checkpoint")
    start = 1
    for number, (page, end) in enumerate(zip(pdf.pages, ROW_ENDS, strict=True), start=1):
        body = page.extract_text()
        assert re.findall(rf"\b{prefix}-\d{{3}}\b", body) == [f"{prefix}-{i:03d}" for i in range(start, end + 1)], (name, number)
        assert body.count(heading) == 1 and f"Page {number} of 7" in body, (name, number)
        start = end + 1
    assert links(pdf) == [(1, (1, 52.0, 529.639764)), (7, (1, 52.0, 791.889764))]
    assert pdf.get_destination_page_number(pdf.outline[1][-1]) == 6


def verify_photo(root, pdf, path, edition, rasterizer):
    cover, details = (page["/Resources"]["/XObject"] for page in pdf.pages)
    logo = cover.raw_get("/Im1")
    assert logo.idnum == details.raw_get("/Im1").idnum
    assert logo.get_object()["/SMask"].get_data().count(0) > 0
    for resources, name in [(cover, "upper-housing.jpg"), (details, "lower-housing.jpg")]:
        photo = resources["/Im2"]
        assert photo["/Filter"] == "/DCTDecode"
        assert photo.get_data() == (GALLERY_ROOT / "Assets" / name).read_bytes()
    alpha = details["/Im3"]["/SMask"].get_data()
    assert {0, 109, 255} <= set(alpha)
    assert links(pdf) == [(1, (2, 44.0, 793.889764)), (2, (1, 44.0, 797.889764))]
    assert pdf.get_destination_page_number(pdf.outline[1][-1]) == 1
    tree = list(structure(pdf.trailer["/Root"]["/StructTreeRoot"]))
    expected_alts = ["A brass nameplate beside the upper housing seam.", "Inspection signed off.",
                     "The lower housing seam beside two dark fasteners.",
                     "A transparent diagram highlighting the two fastener positions."]
    assert [str(x["/Alt"]) for x in tree if x.get("/S") == "/Figure"] == expected_alts
    assert sum(x.get("/S") == "/Caption" for x in tree) == 3

    fault = root / f"photo-caption-fault-pdf{edition}.pdf"
    control = PdfReader(fault, strict=True)
    assert [page.extract_text() for page in control.pages] == [page.extract_text() for page in pdf.pages]
    assert CAPTION in pdf.pages[0].extract_text() and links(control) == links(pdf)
    positive = raster(path, 1, rasterizer)
    hidden = raster(fault, 1, rasterizer)
    change = ImageChops.difference(positive, hidden).getbbox()
    assert change == (44, 435, 199, 446)
    picture = raster(path, 2, rasterizer)
    assert ImageChops.difference(picture, raster(fault, 2, rasterizer)).getbbox() is None
    assert positive.getpixel((200, 290)) == (190, 160, 98)
    assert picture.getpixel((80, 510)) == (156, 200, 200)
    assert positive.getpixel((505, 45)) == picture.getpixel((505, 45)) == (20, 99, 100)
    return {"captionOnlyChangedPixels": change, "logoReuse": True, "figureAlternatives": expected_alts}


def verify(run, rasterizer):
    root = run / "public"
    results = {}
    for edition, version in (("17", "1.7"), ("20", "2.0")):
        for name, (size, head, end) in GALLERY.items():
            path = root / f"{name}-pdf{edition}.pdf"
            original = path.read_bytes()
            pdf = PdfReader(path, strict=True)
            assert pdf.pdf_header == "%PDF-" + version
            assert all(tuple(map(float, page.mediabox))[2:] == size for page in pdf.pages), path
            assert head in pdf.pages[0].extract_text() and end in pdf.pages[-1].extract_text(), path
            row = {"pages": len(pdf.pages), "sha256": sha256(original).hexdigest()}
            if edition == "17":
                assert (GALLERY_ROOT / "Previews" / path.name).read_bytes() == original, path
            if name in ("annual-report", "field-manual"):
                verify_flow(pdf, name)
                row["sequence"] = [1, *ROW_ENDS]
            elif name == "photo-inspection":
                row.update(verify_photo(root, pdf, path, edition, rasterizer))
            else:
                assert len(pdf.pages) == 1, path
            results[path.name] = row
    return results


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", type=Path)
    parser.add_argument("--rasterizer", default="pdftoppm")
    args = parser.parse_args()
    print(json.dumps(verify(args.run, args.rasterizer), indent=2))
