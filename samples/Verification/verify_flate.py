"""Read every stored stream in a generated corpus and check raw Flate framing."""

import argparse
from collections import Counter
import io
import json
from pathlib import Path
import re
import zlib

from pypdf import PdfReader
from pypdf.generic import IndirectObject, StreamObject

from corpus import read, require
from verify_writer_isolation import flate_payload


def inspect_pdf(path, data):
    tail = re.search(rb"\nstartxref\n([0-9]+)\n%%EOF\n\Z", data)
    require(tail and data.startswith(b"xref\n", int(tail[1])), f"Unexpected startxref in {path}.")
    pdf = PdfReader(io.BytesIO(data), strict=True)
    contents = {page.raw_get("/Contents").idnum for page in pdf.pages}
    require(len(contents) == len(pdf.pages), f"Non-unique page streams in {path}.")
    counts = Counter(files=1, pages=len(contents), streams=0, flate=0, blankPages=0)
    for generation, offsets in pdf.xref.items():
        for number, offset in offsets.items():
            if number == 0:
                continue
            label = f"{path} object {number}"
            require(data.startswith(f"{number} {generation} obj\n".encode("ascii"), offset),
                    f"Invalid object offset in {label}.")
            stream = pdf.get_object(IndirectObject(number, generation, pdf))
            if not isinstance(stream, StreamObject):
                continue
            counts["streams"] += 1
            kind = stream.get("/Filter")
            if kind == "/FlateDecode":
                try:
                    payload = flate_payload(stream._data)
                except (ValueError, zlib.error) as error:
                    raise ValueError(f"{label}: {error}") from error
                counts["flate"] += 1
            else:
                require(kind in (None, "/DCTDecode"), f"Unknown stream filter in {label}.")
                payload = stream._data
            if number in contents and not payload:
                counts["blankPages"] += 1
    return counts


def inspect(run, expected_files, expected_pages):
    gate = read(run / "gate-inputs.json")
    counts = Counter()
    for path in sorted(run.rglob("*.pdf")):
        counts.update(inspect_pdf(path.relative_to(run), path.read_bytes()))
    require((counts["files"], counts["pages"]) == (expected_files, expected_pages),
            f"Corpus file or page count differs from the independent expectation: {counts}.")
    return {"runId": gate["runId"], "source": gate["source"], **counts}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", type=Path)
    parser.add_argument("files", type=int, help="Expected PDF count derived independently from the roster")
    parser.add_argument("pages", type=int, help="Expected physical page count reconciled to the roster")
    args = parser.parse_args()
    print(json.dumps(inspect(args.run, args.files, args.pages), indent=2))
