"""Verify authored localization results against PDF objects and extracted text."""

import argparse
from hashlib import sha256
import json
from pathlib import Path
import re

from pypdf import PdfReader

from verify_gallery import links, structure


CASES = {
    "en": ("en-GB", ".", "15 March 2026", "yes", "no", "Category", None),
    "da": ("da-DK", ",", "15 marts 2026", "ja", "nej", "Kategori", None),
    "fr": ("en-GB", ",", "15 mars 2026", "Validé", "À revoir", "Catégorie", "fr-FR"),
}
DESTINATIONS = [(1, (2, 36, 752)), (2, (1, 36, 758))]
REJECTIONS = {"release-locale-invalid-template": "TPL001", "release-locale-invalid-chart": "CHT001"}


def verify(run):
    root = run / "checks"
    ledger = json.loads((root / "run-results.json").read_bytes())
    report = {}
    for locale, (language, separator, date, yes, no, header, override) in CASES.items():
        for edition, version in (("17", "1.7"), ("20", "2.0")):
            path = root / f"release-locale-{locale}-pdf{edition}.pdf"
            pdf = PdfReader(path, strict=True)
            assert pdf.pdf_header == "%PDF-" + version and len(pdf.pages) == 2, path
            assert pdf.trailer["/Root"]["/Lang"] == language, path
            assert pdf.page_labels == ["Summary", "Calibration"], path
            assert all(tuple(map(float, page.mediabox)) == (0, 0, 612, 792) for page in pdf.pages), path
            cover, calibration = [page.extract_text() for page in pdf.pages]
            cover = " ".join(cover.split())
            expected_amounts = [f"-12{separator}50", f"9{separator}25"]
            required_rows = [f"{value} {label} {label} {label}" for value, label in zip(expected_amounts, [yes, no], strict=True)]
            assert all(text in cover for text in [f"Date: {date}", f"Review: {yes}", *required_rows]), (path, cover)
            found = re.findall(r"(?<!\w)-?\d+(?:[.,]\d+)?(?!\w)", calibration)
            ticks = [f"-2{separator}5", f"-1{separator}25", "0", f"1{separator}25", f"2{separator}5"]
            assert found[:5] == ticks and found[5:] == [ticks[1], ticks[3]], (path, calibration, found)
            assert header in calibration, (path, calibration)
            tree = list(structure(pdf.trailer["/Root"]["/StructTreeRoot"]))
            ledger_table, chart_table = [item for item in tree if item.get("/S") == "/Table"]
            chart_header = next(item for item in structure(chart_table) if item.get("/S") == "/TH")
            assert chart_header.get("/Lang") == override, path
            cells = [item.get("/Lang") for item in structure(ledger_table) if item.get("/S") == "/TD"]
            assert cells == [None, override, "fr-CA", None] * 2, (path, cells)
            spans = [item.get("/Lang") for item in tree if item.get("/S") == "/Span"]
            assert spans == ([override, override] if override else []), (path, spans)
            assert links(pdf) == DESTINATIONS, path
            summary, (review, details) = pdf.outline
            assert summary.title == "Monthly inspection" and details.title == "Calibration record"
            assert review.title == f"Review: {yes}"
            assert (pdf.get_destination_page_number(summary), float(summary.left), float(summary.top)) == (0, 36, 758)
            assert (pdf.get_destination_page_number(review), float(review.left), float(review.top)) == (0, 36, 684)
            assert (pdf.get_destination_page_number(details), float(details.left), float(details.top)) == (1, 36, 752)
            tagged_heading = [item for item in tree if item.get("/S") == "/H2"][0]
            assert tagged_heading.get("/Lang") is None
            heading_spans = [item.get("/Lang") for item in structure(tagged_heading) if item.get("/S") == "/Span"]
            assert heading_spans == ([override] if override else []), (path, heading_spans)
            report[path.name] = {"sha256": sha256(path.read_bytes()).hexdigest(), "ticks": ticks,
                                 "rows": required_rows, "date": date, "chartLanguage": override, "cellLanguages": cells}
    for case, diagnostic in REJECTIONS.items():
        attempts = [row for row in ledger if row["Id"] == case]
        assert {row["Version"] for row in attempts} == {"1.7", "2.0"} and len(attempts) == 2
        assert all(row["Status"] == "Expected rejection" and row["File"] is None and
                   row["Diagnostics"] == [{"Id": diagnostic, "Severity": "Error"}] for row in attempts)
        assert not list(root.glob(case + "-pdf*"))
    return {"pdfs": report, "rejections": REJECTIONS}


if __name__ == "__main__":
    argument = argparse.ArgumentParser(description=__doc__)
    argument.add_argument("run", type=Path)
    print(json.dumps(verify(argument.parse_args().run), ensure_ascii=False, indent=2))
