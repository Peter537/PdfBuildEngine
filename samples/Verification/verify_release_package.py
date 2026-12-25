"""Verify the isolated package tutorial, workshop replay and localized photo control."""

import argparse
from hashlib import sha256
import json
from pathlib import Path
import re
from xml.etree import ElementTree
from zipfile import ZipFile

from PIL import ImageChops
from pypdf import PdfReader

from corpus import GATE_LIBRARY, REPO, VERSIONS, file_identity, package_path, verify_recipe_rejections
from generate_reference import verify_nuget_readme
from verify_gallery import links, raster, structure
from verify_navigation import outline


ASSETS = REPO / "samples/PdfBuildEngine.Samples/Assets"
PACKAGE_ENTRIES = {
    "[Content_Types].xml", "_rels/.rels", "PdfBuildEngine.nuspec", "LICENSE", "README.md",
    "docs/api-0.1.0.txt", "docs/getting-started.md", "docs/usage.md", "docs/persistence.md",
    "docs/record-and-replay.md", "docs/verification.md", "docs/reference/README.md",
    "docs/reference/composition.md", "docs/reference/persistence.md", "docs/reference/rendering.md",
    "lib/net10.0/PdfBuildEngine.dll", "lib/net10.0/PdfBuildEngine.xml",
}


def digest(data):
    return sha256(data).hexdigest()


def verify_guide(receipt, name, filename):
    proof = receipt[name]
    guide = (REPO / "docs" / filename).read_bytes()
    snippet, = re.findall(rb"(?s)\x60\x60\x60csharp\r?\n(.+?)\r?\n\x60\x60\x60", guide)
    assert proof["guideSha256"] == digest(guide)
    assert proof["librarySha256"] == receipt["loadedLibrarySha256"]
    assert proof["packageSha256"] == receipt["packageSha256"]
    assert len(proof["commands"]) == 5 and all(command.encode() in guide for command in proof["commands"])
    assert proof["compiledSourceSha256"] == digest(snippet)
    assert proof["fontSha256"] == digest((ASSETS / "LiberationSans-Regular.ttf").read_bytes())
    return proof


def verify_workshop(root, edition, version):
    recorded = (root / f"package-workshop-recorded-pdf{edition}.pdf").read_bytes()
    assert recorded == (root / f"package-workshop-replayed-pdf{edition}.pdf").read_bytes()
    pdf = PdfReader(root / f"package-workshop-recorded-pdf{edition}.pdf", strict=True)
    assert pdf.pdf_header == "%PDF-" + version and len(pdf.pages) == 1
    assert pdf.root_object["/Lang"] == "en-GB"
    page = pdf.pages[0]
    assert tuple(map(float, page.mediabox)) == (0, 0, 612, 792)
    assert list(outline(pdf, pdf.outline)) == [(0, "Workshop report", 1, 48, 744)]
    assert [node["/S"] for node in structure(pdf.root_object["/StructTreeRoot"]) if "/S" in node] == [
        "/Document", "/H1", "/P", "/Table", "/TR", "/TH", "/TH",
        "/TR", "/TD", "/TD", "/TR", "/TD", "/TD",
    ]
    lines = [line for line in page.extract_text(extraction_mode="layout").splitlines() if line.strip()]
    assert lines[:2] == ["Workshop report", "Workshop: Bicycle repair"]
    cells = [re.fullmatch(r"(\S.*?) {2,}(\S+)", line) for line in lines[2:]]
    assert all(cells) and [cell.groups() for cell in cells] == [
        ("Item", "Cost"), ("Brake cable", "8.50"), ("Inner tube", "5.25"),
    ]
    assert len({cell.start(2) for cell in cells}) == 1, "The cost column drifted across workshop rows."
    return dict(sha256=digest(recorded), pages=1, rows=[cell.groups() for cell in cells])


def verify_package(run, receipt):
    state = json.loads((run / "gate-inputs.json").read_bytes())
    path = package_path(state)
    observed = file_identity(path)
    candidate = state.get("candidate")
    assert observed == state["package"] == receipt["packageSha256"] == receipt["restoredPackageSha256"], (
        "The package digest differs from the frozen and restored inputs."
    )
    with ZipFile(path) as package:
        names = package.namelist()
        properties, = (name for name in names if re.fullmatch(
            r"package/services/metadata/core-properties/(nuget|[0-9a-f]{32})\.psmdcp", name))
        assert len(names) == len(PACKAGE_ENTRIES) + 1 and set(names) == PACKAGE_ENTRIES | {properties}, (
            "The package has an unexpected or missing entry."
        )
        metadata = ElementTree.fromstring(package.read("PdfBuildEngine.nuspec")).find("{*}metadata")
        repository = metadata.findall("{*}repository")
        assert metadata.findtext("{*}id") == "PdfBuildEngine" and metadata.findtext("{*}version") == "0.1.0"
        license_metadata = metadata.find("{*}license")
        assert license_metadata.attrib == {"type": "expression"} and license_metadata.text == "MIT"
        assert metadata.findtext("{*}readme") == "README.md"
        group, = metadata.findall("{*}dependencies/{*}group")
        assert group.attrib == {"targetFramework": "net10.0"}
        assert not metadata.findall(".//{*}dependency")
        if candidate:
            assert observed == candidate["sha256"]
            assert len(repository) == 1 and repository[0].attrib == {
                "type": "git", "url": candidate["repositoryUrl"], "commit": candidate["sourceCommit"],
            }, "The nuspec repository and commit differ from the approved provenance."
            assert (receipt["packageMode"], receipt["repositoryUrl"], receipt["sourceCommit"]) == (
                "candidate", candidate["repositoryUrl"], candidate["sourceCommit"])
        else:
            assert not repository and (receipt.get("packageMode", "local"), receipt.get("repositoryUrl"),
                                       receipt.get("sourceCommit")) == ("local", None, None)
        build = (REPO / GATE_LIBRARY).parent
        assert (digest(package.read("lib/net10.0/PdfBuildEngine.dll")) == file_identity(REPO / GATE_LIBRARY)
                == state["binaries"][GATE_LIBRARY] == receipt["loadedLibrarySha256"])
        assert package.read("lib/net10.0/PdfBuildEngine.xml") == (build / "PdfBuildEngine.xml").read_bytes()
        for path in (REPO / "docs/reference").glob("*.md"):
            assert package.read("docs/reference/" + path.name) == path.read_bytes()
        api_fixture = package.read("docs/api-0.1.0.txt")
        assert api_fixture == (REPO / "docs/api-0.1.0.txt").read_bytes()
        entries = {name: package.read(name) for name in package.namelist()
                   if name.endswith((".md", ".txt")) or name == "LICENSE"}
        verify_nuget_readme(entries)
    return {"packageSha256": observed, "entryCount": len(names), "license": license_metadata.text,
            "apiFixtureSha256": digest(api_fixture),
            "candidate": {key: candidate[key] for key in ("repositoryUrl", "sourceCommit")} if candidate else None}


def readback(run, rasterizer):
    root = run / "public"
    receipt = json.loads((root / "package-consumer-identity.json").read_bytes())
    package_proof = verify_package(run, receipt)
    tutorial_proof = verify_guide(receipt, "tutorial", "getting-started.md")
    recipe_proof = verify_guide(receipt, "recipe", "record-and-replay.md")
    verify_recipe_rejections("package-workshop-changed-data", "REP001", recipe_proof["rejections"])
    kinds = {"template.json": "template", "data.json": "templateData", "document.json": "document",
             "reproduction.json": "reproduction"}
    snapshots = recipe_proof["snapshots"]
    assert set(snapshots) == {version for version, _ in VERSIONS}
    for edition in snapshots.values():
        assert {name: snapshot["kind"] for name, snapshot in edition.items()} == kinds
        assert all(snapshot["schemaVersion"] == 1 and re.fullmatch(r"[0-9a-f]{64}", snapshot["sha256"])
                   for snapshot in edition.values())

    versions = {}
    for version, edition in VERSIONS:
        tutorial = PdfReader(root / f"package-tutorial-pdf{edition}.pdf", strict=True)
        assert tutorial.pdf_header == "%PDF-" + version and len(tutorial.pages) == 1
        assert tutorial.trailer["/Root"]["/Lang"] == "en-GB"
        assert tuple(map(float, tutorial.pages[0].mediabox)) == (0, 0, 595.275591, 841.889764)
        assert " ".join(tutorial.pages[0].extract_text().split()) == "Welcome to the workshop Bring the item you want to repair."
        assert list(outline(tutorial, tutorial.outline)) == [(0, "Welcome to the workshop", 1, 60, 781.889764)]
        assert [node["/S"] for node in structure(tutorial.trailer["/Root"]["/StructTreeRoot"]) if "/S" in node] == ["/Document", "/H1", "/P"]

        paths = [root / f"package-localized-photo{variant}-pdf{edition}.pdf" for variant in ("", "-alpha-control")]
        normal, fault = [PdfReader(path, strict=True) for path in paths]
        assert normal.pdf_header == fault.pdf_header == "%PDF-" + version
        assert normal.page_labels == fault.page_labels == ["Résumé", "Joint"]
        assert normal.trailer["/Root"]["/Lang"] == fault.trailer["/Root"]["/Lang"] == "fr-FR"
        normal_text = [" ".join(page.extract_text().split()) for page in normal.pages]
        assert normal_text == [" ".join(page.extract_text().split()) for page in fault.pages]
        assert "Écart mesuré : -12,50 Statut : Validé" in normal_text[0]
        assert "Repères du joint" in normal_text[0] and "Joint inférieur D-17" in normal_text[1]
        assert links(normal) == links(fault) == [(1, (2, 36, 754)), (2, (1, 36, 760))]
        expected_outline = [
            (0, "Inspection photographique D-17", 1, 36, 760),
            (1, "Joint inférieur D-17", 2, 36, 754),
        ]
        strips = []
        for document in (normal, fault):
            assert list(outline(document, document.outline)) == expected_outline
            roles = list(structure(document.trailer["/Root"]["/StructTreeRoot"]))
            assert [node["/Alt"] for node in roles if node.get("/S") == "/Figure"] == [
                "La plaque de la porte près du joint.", "Deux repères encadrent la zone libre."
            ]
            pictures = [entry.get_object() for entry in document.pages[0]["/Resources"]["/XObject"].values()]
            jpeg, = [entry for entry in pictures if entry["/Filter"] == "/DCTDecode"]
            strips.append(next(entry for entry in pictures if "/SMask" in entry))
            assert jpeg.get_data() == (ASSETS / "upper-housing.jpg").read_bytes()
        positive, negative = strips
        assert positive.get_data() == negative.get_data() == bytes([38, 91, 147, 38, 91, 147, 214, 137, 68])
        assert positive["/SMask"].get_data() == bytes([255, 0, 192])
        assert negative["/SMask"].get_data() == bytes([255, 255, 192])
        assert ImageChops.difference(*(raster(path, 2, rasterizer) for path in paths)).getbbox() is None
        bounds = ImageChops.difference(*(raster(path, 1, rasterizer) for path in paths)).getbbox()
        assert bounds == (366, 147, 402, 184), bounds
        versions[version] = dict(tutorialPageCount=1, unchangedPage=2, changedPage=1, changedInkBounds=bounds,
                                 localizedPhotoText=normal_text, workshop=verify_workshop(root, edition, version))
    return dict(runId=receipt["runId"], package=package_proof,
                tutorial=tutorial_proof, recipe=recipe_proof, versions=versions)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", type=Path)
    parser.add_argument("--rasterizer", default="pdftoppm")
    args = parser.parse_args()
    print(json.dumps(readback(args.run, args.rasterizer), ensure_ascii=False, indent=2))
