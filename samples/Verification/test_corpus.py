"""Calibrate the corpus and Browser ledger independently of the engine."""
import hashlib
import os
import shutil
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from corpus import (
    PACKAGE_CASES, PACKAGE_RUN, PUBLIC_CASES, SOURCE, VERSIONS, Run, archive, enroll_standalone, fingerprint_reader,
    main, read, reader_asset_names, reconcile, remove_run, save, store_observations, verify_consumer_identity, verify_live, verify_manifests,
    verify_recipe_rejections,
)
from generate_reference import generate, verify_nuget_readme, verify_package_links
from verify_corpus_archive import read_browser_identity


class ArchiveIdentityTests(unittest.TestCase):
    def test_reads_current_and_prefixed_archive_reports(self):
        with tempfile.TemporaryDirectory() as temporary:
            proof = Path(temporary)
            current = proof / "browser-identity.json"
            expected = {"runId": "example"}
            save(current, expected)
            self.assertEqual(read_browser_identity(proof), expected)
            current.rename(proof / "previous-browser-identity.json")
            self.assertEqual(read_browser_identity(proof), expected)

    def test_missing_or_competing_reports_cannot_identify_the_run(self):
        with tempfile.TemporaryDirectory() as temporary:
            proof = Path(temporary)
            save(proof / "other-identity.json", {})
            with self.assertRaisesRegex(ValueError, "exactly one"):
                read_browser_identity(proof)
            save(proof / "previous-browser-identity.json", {"runId": "a"})
            save(proof / "browser-identity.json", {"runId": "b"})
            with self.assertRaisesRegex(ValueError, "exactly one"):
                read_browser_identity(proof)


@unittest.skipUnless(os.name == "nt", "Windows sharing violations")
class AtomicSaveTests(unittest.TestCase):
    def test_saves_after_five_transient_sharing_violations(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary) / "ledger.json"
            original_replace = Path.replace
            attempts = 0

            def replace(source, target):
                nonlocal attempts
                attempts += 1
                if attempts < 6:
                    raise PermissionError("Temporary reader lock")
                return original_replace(source, target)

            with patch.object(Path, "replace", replace), patch("corpus.time.sleep"):
                save(path, {"complete": True})
            self.assertEqual(read(path), {"complete": True})
            self.assertEqual(attempts, 6)
            self.assertEqual(list(path.parent.iterdir()), [path])

    def test_preserves_an_existing_file_when_replacement_stays_blocked(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary) / "ledger.json"
            save(path, {"original": True})
            with (patch.object(Path, "replace", side_effect=PermissionError("Persistent reader lock")) as replace,
                  patch("corpus.time.sleep")):
                with self.assertRaises(PermissionError):
                    save(path, {"changed": True})
            self.assertEqual(replace.call_count, 10)
            self.assertEqual(read(path), {"original": True})
            self.assertEqual(list(path.parent.iterdir()), [path])


class PackageDocumentationTests(unittest.TestCase):
    def test_gallery_readme_rejects_a_relative_link_to_an_existing_package_member(self):
        entries = {"README.md": b"[Guide](https://github.com/Peter537/PdfBuildEngine/blob/main/docs/usage.md#examples)",
                   "docs/usage.md": b"## Examples\n"}
        verify_nuget_readme(entries)
        changed = {**entries, "README.md": b"[Guide](docs/usage.md#examples)"}
        verify_package_links(changed)
        with self.assertRaisesRegex(ValueError, "canonical repository link"):
            verify_nuget_readme(changed)
        verify_nuget_readme(entries)

    def test_detects_a_missing_packaged_document_or_anchor(self):
        entries = {
            "README.md": b"[Recipes](docs/usage.md#example-documents) [MIT](LICENSE)",
            "docs/usage.md": b"## Example documents\n[Reference](reference/api.md#type-engine)",
            "docs/reference/api.md": b'<a id="type-engine"></a>\n## PdfEngine\n',
            "LICENSE": b"License",
        }
        verify_package_links(entries)
        with self.assertRaisesRegex(ValueError, "missing package link"):
            verify_package_links({**entries, "README.md": b"[Recipes](samples/README.md)"})
        with self.assertRaisesRegex(ValueError, "missing package anchor"):
            verify_package_links({**entries, "docs/usage.md": b"## Sample documents"})

    def test_preserves_type_remarks_and_links_to_their_references(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary)
            api = path / "api.txt"
            api.write_text("PdfBuildEngine.PdfEngine\n  public class PdfEngine\n")
            xml = path / "comments.xml"
            xml.write_text(
                '<doc><members><member name="T:PdfBuildEngine.PdfEngine">'
                '<summary>Render PDFs.</summary><remarks>Hold caller-owned memory for '
                '<see cref="T:PdfBuildEngine.PdfEngine"/>.</remarks></member></members></doc>')
            self.assertIn("Hold caller-owned memory for [`PdfEngine`](rendering.md#type-pdfengine).",
                          generate(xml, api)["rendering.md"])


class RecipeRejectionTests(unittest.TestCase):
    def test_requires_zero_destination_bytes_for_each_edition(self):
        observations = [dict(version=version, diagnostic="REP001", severity="Error", destinationBytes=0)
                        for version, _ in VERSIONS]
        self.assertEqual(len(verify_recipe_rejections("workshop-changed-data", "REP001", observations)), 2)
        observations[1]["destinationBytes"] = 1
        with self.assertRaisesRegex(ValueError, "before output in both editions"):
            verify_recipe_rejections("workshop-changed-data", "REP001", observations)
        observations[1]["destinationBytes"] = 0
        self.assertEqual(len(verify_recipe_rejections("workshop-changed-data", "REP001", observations)), 2)


class InventoryTests(unittest.TestCase):
    def setUp(self):
        build = SOURCE / "bin"
        build.mkdir(exist_ok=True)
        temporary = tempfile.TemporaryDirectory(dir=build)
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.receipts = []
        for suite in ("organisation", "campaign", "default", "checks"):
            folder = self.root / suite
            folder.mkdir()
            planned = []
            results = []
            for version, suffix in (("1.7", "17"), ("2.0", "20")):
                name = f"{suite}-pdf{suffix}.pdf"
                planned.append(dict(Id=suite, Version=version, MinimumPages=1, ExpectedDiagnostic=None))
                results.append(dict(Id=suite, Version=version, Status="Rendered", Pages=1,
                                    File=name, Observations=[], ExpectedDiagnostic=None, Diagnostics=[]))
                self.fixture(suite, name, suite, version)
            save(folder / "run-inventory.json", planned)
            save(folder / "run-results.json", results)
        (self.root / "public").mkdir()
        for name, case in PUBLIC_CASES.items():
            for version, suffix in (("1.7", "17"), ("2.0", "20")):
                self.fixture("public", f"{name}-pdf{suffix}.pdf", case, version)
        (self.root / "browser-batches").mkdir()
        self.batch = self.root / "browser-batches" / "0.json"
        self.report = self.root / "report.json"
        save(self.batch, self.receipts)
        self.index = self.batch.with_name("index.json")
        self.save_index()

    def save_index(self):
        save(self.index, {"checker": "ledger-calibration", "batches": {"0": [
            {"key": row["key"], "identity": row["identity"],
             "expectation": hashlib.sha256((self.root / (row["key"] + ".json")).read_bytes()).hexdigest()}
            for row in self.receipts
        ]}})

    def fixture(self, suite, name, case, version):
        key = f"{suite}/{name}"
        mock = f"Inventory control {key}".encode()
        identity = hashlib.sha256(mock).hexdigest()
        (self.root / key).write_bytes(mock)
        save(self.root / (key + ".json"),
             dict(id=case, file=name, version=version, pages=[{}], identity=identity, bytes=len(mock), links=[], outlines=[]))
        self.receipts.append(dict(key=key, id=case, version=version, pageCount=1, checkedPages=1,
                                  identity=identity, passed=True, links=0, bookmarks=0,
                                  sourcePages=0, inkPages=0, authoredTextPages=0, registrationPages=0,
                                  tiledPages=0, rasterSamples=0,
                                  renderedPages=[1], expectedFault=None, findings=[]))

    def test_accepts_a_complete_browser_ledger(self):
        reconcile(self.root, self.report)
        self.assertEqual(len(self.receipts), read(self.report)["files"])
        self.assertNotIn("identity", read(self.report)["cases"][0])

    def test_isolated_consumer_identity_rejects_another_archive_or_edition_digest(self):
        public = self.root / "public"
        outputs = []
        for case in PACKAGE_CASES:
            for version, suffix in (("1.7", "17"), ("2.0", "20")):
                file = f"{case}-pdf{suffix}.pdf"
                self.fixture("public", file, case, version)
                pdf = public / file
                outputs.append(dict(file=file, bytes=pdf.stat().st_size, sha256=hashlib.sha256(pdf.read_bytes()).hexdigest(),
                                    sidecarSha256=hashlib.sha256(pdf.with_suffix(".pdf.json").read_bytes()).hexdigest()))
        path = public / "package-consumer-identity.json"
        receipt = dict(runId="one-run", packageSha256="archive", restoredPackageSha256="archive",
                       loadedLibrarySha256="same-library", outputs=outputs)
        save(path, receipt)
        self.assertEqual(verify_consumer_identity(self.root, "one-run", "archive", "same-library")[0], receipt)
        with self.assertRaisesRegex(ValueError, "exact package"):
            verify_consumer_identity(self.root, "one-run", "repacked-archive", "same-library")
        outputs[0]["sha256"] = outputs[1]["sha256"]
        save(path, receipt)
        with self.assertRaisesRegex(ValueError, "output differs.*package-consumer-pdf17"):
            verify_consumer_identity(self.root, "one-run", "archive", "same-library")

    def test_requires_an_independently_rostered_raster_witness(self):
        roster = self.root / "roster.json"
        save(roster, {"browserWitnesses": {"checks/checks": {"rasterSamples": 1}}})
        for receipt in self.receipts:
            if receipt["key"].startswith("checks/"):
                sidecar = self.root / (receipt["key"] + ".json")
                save(sidecar, dict(read(sidecar), rasterSamples=[{"page": 1, "x": 20, "y": 20}]))
                receipt["rasterSamples"] = 1
        save(self.batch, self.receipts)
        self.save_index()
        self.assertEqual(len(self.receipts), reconcile(self.root, roster_path=roster)["files"])

        receipt = next(row for row in self.receipts if row["key"] == "checks/checks-pdf17.pdf")
        sidecar = self.root / (receipt["key"] + ".json")
        expected = read(sidecar)
        del expected["rasterSamples"]
        save(sidecar, expected)
        receipt["rasterSamples"] = 0
        save(self.batch, self.receipts)
        self.save_index()
        with self.assertRaisesRegex(ValueError, "Required Browser witnesses are missing: checks/checks"):
            reconcile(self.root, roster_path=roster)

    def test_requires_an_explicit_empty_diagnostic_record_for_a_rendered_case(self):
        manifest = self.root / "checks" / "run-results.json"
        original = read(manifest)
        for field in ("ExpectedDiagnostic", "Diagnostics"):
            with self.subTest(field=field):
                result = dict(original[0])
                del result[field]
                save(manifest, [result, original[1]])
                with self.assertRaisesRegex(ValueError, "A positive case failed: checks"):
                    reconcile(self.root)
        save(manifest, [dict(original[0], ExpectedDiagnostic="INVENTED"), original[1]])
        with self.assertRaisesRegex(ValueError, "A positive case failed: checks"):
            reconcile(self.root)
        save(manifest, original)
        self.assertEqual(len(self.receipts), reconcile(self.root)["files"])

    def test_requires_focused_navigation_and_its_authored_marker(self):
        roster = self.root / "roster.json"
        authority = "C-14 / Ramp reserved."
        save(roster, {"focusedNavigation": {"checks/checks": {"links": {"Open finding": authority}}}})
        observations = []
        for receipt in self.receipts:
            file = receipt["key"]
            if not file.startswith("checks/"):
                continue
            sidecar = self.root / (file + ".json")
            expected = read(sidecar)
            expected["pages"][0]["height"] = 100
            expected["links"] = [dict(page=1, label="Open finding", target=dict(page=1, x=20, y=20),
                                      landingMarker="Finding")]
            save(sidecar, expected)
            receipt["links"] = 1
            observed = dict(kind="link", source=1, label="Open finding", point=[1, 20, 20],
                            sequence=2, activation=dict(sourcePage=1, label="Open finding", input="pointer", sequence=2),
                            geometry=dict(scale=1, pageCss=[0, 0], maximumScrollCss=[0, 0], actualScrollCss=[0, 0],
                                          requestedScrollCss=[4, 64], destinationCss=[20, 80]),
                            viewport=[100, 100], zoom=75, scrollCss=[0, 0],
                            markers={"nearest": [dict(t=authority, p=[20, 80], bounds=[10, 78, 30, 82])]})
            observations.append(dict(file=file, identity=receipt["identity"], runId=None,
                                     links=[observed], outlines=[], uris=[]))
        save(self.batch, self.receipts)
        self.save_index()

        with self.assertRaisesRegex(ValueError, "focused navigation observations are missing"):
            reconcile(self.root, roster_path=roster)
        path = self.root / "navigation-observations.json"
        ledger = dict(checker="ledger-calibration", runId=None, observations=observations)
        save(path, ledger)
        proof = reconcile(self.root, roster_path=roster)
        self.assertEqual({"documents": 2, "links": 2, "bookmarks": 0, "uris": 0}, proof["focusedNavigation"])

        witness = observations[0]["links"][0]["markers"]["nearest"][0]
        witness["t"] = "Finding"
        save(path, ledger)
        with self.assertRaisesRegex(ValueError, "visible authored target marker"):
            reconcile(self.root, roster_path=roster)
        witness["t"] = authority
        witness["p"] = [0, 0]
        save(path, ledger)
        with self.assertRaisesRegex(ValueError, "visible authored target marker"):
            reconcile(self.root, roster_path=roster)

    def test_partial_navigation_upload_cannot_replace_live_tasks(self):
        file = "checks/checks-pdf17.pdf"
        identity = "sample-identity"
        entries = {file: {"identity": identity, "links": [{"uri": None}], "outlines": [{}]}}
        core = self.root / "live-observations.json"
        navigation = self.root / "navigation-observations.json"
        metadata = dict(file=file, identity=identity, runId="run")
        original = dict(metadata, actions={"choice": 1, "bookmark": 2}, landings={"bookmark": "Marker"})
        store_observations(core, [original], entries, "run", "checker")
        snapshot = core.read_bytes()
        for incomplete in ({}, {"choice": 1}):
            with self.assertRaises(ValueError):
                store_observations(core, [dict(metadata, actions=incomplete)], entries, "run", "checker")
        self.assertEqual(snapshot, core.read_bytes())

        audit = dict(metadata, links=[{"target": [1, 4, 5]}], outlines=[{"target": [2, 4, 5]}], uris=[])
        with self.assertRaisesRegex(ValueError, "Incomplete navigation"):
            store_observations(navigation, [dict(audit, outlines=[])], entries, "run", "checker", navigation=True)
        self.assertFalse(navigation.exists())
        store_observations(navigation, [audit], entries, "run", "checker", navigation=True)
        self.assertEqual([audit], read(navigation)["observations"])
        self.assertEqual(snapshot, core.read_bytes())

    def test_refuses_a_receipt_replayed_from_another_run(self):
        paths = [self.index, self.batch]
        for path in paths:
            with self.subTest(path=path.name):
                original = read(path)
                if path == self.index:
                    save(path, dict(original, runId="older"))
                else:
                    save(path, [dict(original[0], runId="older"), *original[1:]])
                with self.assertRaisesRegex(ValueError, "belongs to a different run"):
                    reconcile(self.root, self.report)
                save(path, original)

    def test_detects_missing_file(self):
        (self.root / self.receipts[0]["key"]).unlink()
        with self.assertRaisesRegex(ValueError, "Emitted PDF files differ"):
            verify_manifests(self.root)

    def test_detects_an_orphan_sidecar(self):
        baseline = reconcile(self.root)
        name = "orphan-pdf17.pdf"
        orphan = self.root / "checks" / (name + ".json")
        example = read(self.root / "checks/checks-pdf17.pdf.json")
        save(orphan, dict(example, id="orphan", file=name))
        with self.assertRaisesRegex(ValueError, "Emitted PDF sidecars differ"):
            reconcile(self.root)
        orphan.unlink()
        self.assertEqual(reconcile(self.root), baseline)

    def test_detects_a_missing_sidecar_with_its_pdf_intact(self):
        baseline = reconcile(self.root)
        sidecar = self.root / (self.receipts[0]["key"] + ".json")
        original = sidecar.read_bytes()
        sidecar.unlink()
        with self.assertRaises(FileNotFoundError) as failure:
            reconcile(self.root)
        self.assertEqual(Path(failure.exception.filename), sidecar)
        sidecar.write_bytes(original)
        self.assertEqual(reconcile(self.root), baseline)

    def test_detects_an_unexpected_pdf_without_a_sidecar(self):
        baseline = reconcile(self.root)
        extra = self.root / "checks/unexpected-pdf17.pdf"
        extra.write_bytes((self.root / self.receipts[0]["key"]).read_bytes())
        with self.assertRaisesRegex(ValueError, "Emitted PDF files differ"):
            reconcile(self.root)
        extra.unlink()
        self.assertEqual(reconcile(self.root), baseline)

    def test_server_waits_for_the_frozen_run_identity(self):
        with patch("sys.argv", ["corpus.py", "serve", str(self.root), str(self.root)]), patch("corpus.serve") as serve:
            with self.assertRaisesRegex(ValueError, "gate-inputs"):
                main()
            serve.assert_not_called()
            save(self.root / "gate-inputs.json", {"runId": "test-run"})
            main()
            serve.assert_called_once_with(self.root.resolve(), self.root.resolve())

    def test_requires_both_package_outputs_for_a_new_run(self):
        (self.root / ".corpus-run").write_text(PACKAGE_RUN, encoding="ascii")
        for version, suffix in (("1.7", "17"), ("2.0", "20")):
            with self.assertRaises(FileNotFoundError):
                verify_manifests(self.root)
            self.fixture("public", f"package-consumer-pdf{suffix}.pdf", "package-consumer", version)
        manifest, _ = verify_manifests(self.root)
        self.assertIn("public/package-consumer-pdf17.pdf", manifest)
        self.assertIn("public/package-consumer-pdf20.pdf", manifest)

    def test_detects_omitted_version_in_both_manifests(self):
        suite = self.root / "organisation"
        for name in ("run-inventory.json", "run-results.json"):
            path = suite / name
            save(path, read(path)[:1])
        with self.assertRaisesRegex(ValueError, "omits a PDF version"):
            verify_manifests(self.root)

    def test_rejects_non_integer_page_counts_in_either_manifest(self):
        suite = self.root / "organisation"
        for manifest, field in (("run-inventory.json", "MinimumPages"), ("run-results.json", "Pages")):
            path = suite / manifest
            original = read(path)
            for value in (True, 1.0):
                with self.subTest(field=field, value=value):
                    mutated = [dict(original[0], **{field: value}), *original[1:]]
                    save(path, mutated)
                    with self.assertRaisesRegex(ValueError, "Invalid page count type"):
                        verify_manifests(self.root)
            save(path, original)

    def test_enrollment_requires_both_standalone_outputs_and_their_exact_bytes(self):
        roster = self.root / "roster.json"
        save(roster, {"variants": {"standalone": "display-font"},
                      "standalone": {"explicit-font-start": 1}})
        (self.root / ".corpus-run").write_text(PACKAGE_RUN, encoding="ascii")
        save(self.root / "gate-inputs.json", {"runId": "test-run"})
        for version, suffix in (("1.7", "17"), ("2.0", "20")):
            self.fixture("public", f"package-consumer-pdf{suffix}.pdf", "package-consumer", version)
        folder = self.root / "standalone"
        folder.mkdir()
        self.fixture("standalone", "explicit-font-start-pdf17.pdf", "explicit-font-start", "1.7")
        with self.assertRaises(FileNotFoundError):
            enroll_standalone(self.root, roster)
        self.assertFalse((folder / "run-inventory.json").exists())
        self.fixture("standalone", "explicit-font-start-pdf20.pdf", "explicit-font-start", "2.0")
        last = folder / "explicit-font-start-pdf20.pdf"
        expected = last.read_bytes()
        last.write_bytes(b"Changed PDF")
        with self.assertRaisesRegex(ValueError, "expected bytes"):
            enroll_standalone(self.root, roster)
        last.write_bytes(expected)
        enroll_standalone(self.root, roster)
        manifest, _ = verify_manifests(self.root, roster)
        self.assertEqual((1, 1, "display-font"), manifest["standalone/explicit-font-start-pdf17.pdf"])

    def test_detects_omitted_case_pair_even_when_generated_records_agree(self):
        roster = self.root / "roster.json"
        save(roster, {"organisation": {"organisation": 1}})
        for name in ("run-inventory.json", "run-results.json"):
            save(self.root / "organisation" / name, [])
        for row in self.receipts[:2]:
            (self.root / row["key"]).unlink()
            (self.root / (row["key"] + ".json")).unlink()
        del self.receipts[:2]
        save(self.batch, self.receipts)
        self.save_index()
        with self.assertRaisesRegex(ValueError, "independent roster"):
            verify_manifests(self.root, roster)

    def test_detects_observed_rejection_disagreeing_with_declared_diagnostic(self):
        suite = self.root / "organisation"
        for name in ("run-inventory.json", "run-results.json"):
            path = suite / name
            rows = read(path)
            for version in ("1.7", "2.0"):
                row = dict(Id="no-output", Version=version, MinimumPages=1, ExpectedDiagnostic="LAY002")
                if name == "run-results.json":
                    row.update(Status="Expected rejection", Pages=0, File=None,
                               Observations=["AST002 [Error]"], Diagnostics=[dict(Id="AST002", Severity="Error")])
                rows.append(row)
            save(path, rows)
        with self.assertRaisesRegex(ValueError, "Expected rejection differs"):
            verify_manifests(self.root)

    def test_detects_unexpected_page_count(self):
        self.receipts[0]["pageCount"] = 2
        save(self.batch, self.receipts)
        with self.assertRaisesRegex(ValueError, "Incomplete or unexpected"):
            reconcile(self.root, self.report)

    def test_detects_partial_browser_coverage(self):
        save(self.batch, self.receipts[1:])
        with self.assertRaisesRegex(ValueError, "do not cover exactly"):
            reconcile(self.root, self.report)

    def test_rejects_noninteger_page_totals_when_reconciling_offline(self):
        for field in ("pageCount", "checkedPages"):
            for value in (True, 1.0):
                with self.subTest(field=field, value=value):
                    save(self.batch, [{**self.receipts[0], field: value}, *self.receipts[1:]])
                    with self.assertRaisesRegex(ValueError, "Incomplete or unexpected"):
                        reconcile(self.root, self.report)

    def test_detects_a_duplicate_or_wrong_batch_row(self):
        save(self.batch, self.receipts + [self.receipts[0]])
        with self.assertRaisesRegex(ValueError, "Duplicate"):
            reconcile(self.root, self.report)
        index = read(self.index)
        index["batches"]["1"] = [index["batches"]["0"].pop()]
        save(self.index, index)
        save(self.batch, self.receipts[1:])
        save(self.batch.with_name("1.json"), self.receipts[:1])
        with self.assertRaisesRegex(ValueError, "different batch"):
            reconcile(self.root, self.report)

    def test_rejects_an_unrostered_run_even_if_it_emits_nothing(self):
        extra = self.root / "unregistered"
        extra.mkdir()
        save(extra / "run-inventory.json", [])
        save(extra / "run-results.json", [])
        with self.assertRaisesRegex(ValueError, "independent suites"):
            verify_manifests(self.root)

    def test_rostered_package_is_required_by_a_legacy_marker(self):
        (self.root / ".corpus-run").write_text("generated-fixtures", encoding="ascii")
        roster = self.root / "roster.json"
        save(roster, {"public": {**dict.fromkeys(PUBLIC_CASES, 1), "package-consumer": 1}})
        with self.assertRaises(FileNotFoundError):
            verify_manifests(self.root, roster)

    def test_detects_a_missing_rendered_page_despite_matching_totals(self):
        self.receipts[0]["renderedPages"] = []
        save(self.batch, self.receipts)
        with self.assertRaisesRegex(ValueError, "Incomplete or unexpected"):
            reconcile(self.root, self.report)

    def test_detects_a_boolean_page_number_and_an_omitted_tiled_page(self):
        self.receipts[0]["renderedPages"] = [True]
        save(self.batch, self.receipts)
        with self.assertRaisesRegex(ValueError, "Incomplete or unexpected"):
            reconcile(self.root, self.report)
        self.receipts[0]["renderedPages"] = [1]
        path = self.root / (self.receipts[0]["key"] + ".json")
        entry = read(path)
        entry["pages"][0].update(width=3370, height=2384)
        save(path, entry)
        self.save_index()
        save(self.batch, self.receipts)
        with self.assertRaisesRegex(ValueError, "Incomplete tiled-page coverage"):
            reconcile(self.root, self.report)

    def test_detects_incomplete_navigation_coverage(self):
        path = self.root / (self.receipts[0]["key"] + ".json")
        entry = read(path)
        for field in ("links", "outlines"):
            with self.subTest(field=field):
                save(path, {**entry, field: [{}]})
                self.save_index()
                with self.assertRaisesRegex(ValueError, "Incomplete navigation coverage"):
                    reconcile(self.root, self.report)

    def test_detects_stale_pdf_bytes(self):
        (self.root / self.receipts[0]["key"]).write_bytes(b"Changed after verification")
        with self.assertRaisesRegex(ValueError, "changed after its Browser receipt"):
            reconcile(self.root, self.report)

    def test_retry_invalidates_a_completed_batch_with_changed_pdf_bytes(self):
        run = Run(self.root)
        self.assertEqual(len(self.receipts), run.progress()["files"])
        (self.root / self.receipts[0]["key"]).write_bytes(b"Changed after verification")
        run.retry()
        self.assertEqual(0, run.progress()["files"])
        self.assertFalse(self.batch.exists())

    def test_resume_invalidates_completed_receipts_whose_expectation_changed(self):
        run = Run(self.root)
        path = self.root / (self.receipts[0]["key"] + ".json")
        save(path, {**read(path), "changed": True})
        run.revalidate_receipts()
        self.assertEqual(0, run.progress()["files"])
        self.assertFalse(self.batch.exists())

    def test_detects_unobserved_expected_fault_even_when_record_marked_passed(self):
        path = self.root / (self.receipts[0]["key"] + ".json")
        entry = read(path)
        entry["probe"] = {"fault": "clip"}
        save(path, entry)
        self.save_index()
        with self.assertRaisesRegex(ValueError, "Incomplete or unexpected"):
            reconcile(self.root, self.report)

    def test_detects_unknown_control_even_on_a_passing_receipt(self):
        path = self.root / (self.receipts[0]["key"] + ".json")
        entry = read(path)
        entry["probe"] = {"fault": "destinaton"}
        save(path, entry)
        self.save_index()
        with self.assertRaisesRegex(ValueError, "Unknown verification control"):
            reconcile(self.root, self.report)

    def test_requires_executed_contrast_check_for_a_passing_header(self):
        row = self.receipts[0]
        path = self.root / (row["key"] + ".json")
        entry = read(path)
        entry["probe"] = {"contrast": {"page": 1}}
        save(path, entry)
        self.save_index()
        with self.assertRaisesRegex(ValueError, "Incomplete header contrast coverage"):
            reconcile(self.root, self.report)
        row["contrastRegions"] = 1
        save(self.batch, self.receipts)
        reconcile(self.root, self.report)

    def test_rejects_substituted_checker_during_offline_reconciliation(self):
        index = read(self.index)
        index["checker"] = "some-other-checker"
        save(self.index, index)
        with self.assertRaisesRegex(ValueError, "checker or reader changed"):
            reconcile(self.root, self.report)

    def test_incomplete_receipt_is_not_restored_as_complete(self):
        self.receipts[0].pop("identity")
        save(self.batch, self.receipts)
        run = Run(self.root)
        self.assertEqual(0, run.progress()["files"])
        self.assertFalse(self.batch.exists())

    def test_incomplete_pass_coverage_is_not_restored(self):
        self.receipts[0].pop("findings")
        save(self.batch, self.receipts)
        self.assertEqual(0, Run(self.root).progress()["files"])
        self.assertFalse(self.batch.exists())

    def test_incomplete_or_noninteger_detail_is_not_restored(self):
        for value in (None, False, 0.0):
            with self.subTest(value=value):
                row = self.receipts[0].copy()
                if value is None:
                    row.pop("inkPages")
                else:
                    row["inkPages"] = value
                save(self.batch, [row, *self.receipts[1:]])
                self.assertEqual(0, Run(self.root).progress()["files"])
                self.assertFalse(self.batch.exists())

    def test_requires_independent_result_for_a_structural_fault(self):
        path = self.root / (self.receipts[0]["key"] + ".json")
        entry = read(path)
        entry["probe"] = {"fault": "unicode"}
        save(path, entry)
        self.save_index()
        with self.assertRaisesRegex(ValueError, "Missing structural control result"):
            reconcile(self.root, self.report)

    def test_requires_each_live_action_and_validates_identity(self):
        expected = {"organisation/organisation": {"keyboard": [1, 20, 25]}}
        observations = [
            {"file": row["key"], "identity": row["identity"], "actions": expected["organisation/organisation"]}
            for row in self.receipts[:2]
        ]
        path = self.root / "live-observations.json"
        save(path, {"checker": "ledger-calibration", "observations": observations})
        verify_live(self.root, expected, "ledger-calibration", self.receipts)
        save(path, {"checker": "ledger-calibration", "observations": observations[1:]})
        with self.assertRaisesRegex(ValueError, "required roster"):
            verify_live(self.root, expected, "ledger-calibration", self.receipts)
        observations[0]["identity"] = "stale"
        save(path, {"checker": "ledger-calibration", "observations": observations})
        with self.assertRaisesRegex(ValueError, "actions or file identity differ"):
            verify_live(self.root, expected, "ledger-calibration", self.receipts)

    def test_rejects_live_observations_from_a_different_run(self):
        save(self.root / "live-observations.json", {"checker": "ledger-calibration", "runId": "older"})
        with self.assertRaisesRegex(ValueError, "belong to another run"):
            verify_live(self.root, {"organisation/organisation": {}}, "ledger-calibration", self.receipts,
                        run_id="fresh")

    def test_rejects_noninteger_spellings_for_live_page_and_coordinate(self):
        case = "organisation/organisation"
        expected = {case: {"keyboard": [1, 25, 30]}}
        path = self.root / "live-observations.json"
        for action in ([True, 25, 30], [1, 25.0, 30]):
            with self.subTest(action=action):
                rows = [{"file": row["key"], "identity": row["identity"], "actions": {"keyboard": action}}
                        for row in self.receipts[:2]]
                save(path, {"checker": "ledger-calibration", "observations": rows})
                with self.assertRaisesRegex(ValueError, "actions or file identity differ"):
                    verify_live(self.root, expected, "ledger-calibration", self.receipts)

    def test_rejects_correct_operands_with_an_outside_viewport_marker(self):
        case = "organisation/organisation"
        actions = {"pointer": [1, 20, 25]}
        visit = dict(point=actions["pointer"], marker="Correct section", sequence=2, passed=True,
                     viewportCss=[450, 300], markerCss=[200, 30], scrollCss=[30, 70])
        rows = [dict(file=row["key"], identity=row["identity"], actions=actions,
                     landings={"pointer": dict(visit)}) for row in self.receipts[:2]]
        path = self.root / "live-observations.json"
        save(path, dict(checker="ledger-calibration", observations=rows))
        markers = {case: {"pointer": "Correct section"}}
        verify_live(self.root, {case: actions}, "ledger-calibration", self.receipts, landings=markers)
        rows[1]["landings"]["pointer"]["markerCss"] = [450, 30]
        save(path, dict(checker="ledger-calibration", observations=rows))
        with self.assertRaisesRegex(ValueError, "outside its measured viewport"):
            verify_live(self.root, {case: actions}, "ledger-calibration", self.receipts, landings=markers)

    def test_requires_observed_keyboard_input_on_its_own_landing(self):
        case = "organisation/organisation"
        event = dict(sourcePage=1, label="Open section", input="keyboard")
        actions = {"keyboard": [1, 25, 30], "keyboardActivation": event}
        markers = {case: {"keyboard": "Correct section"}}
        visit = dict(point=actions["keyboard"], marker="Correct section", sequence=2, passed=True,
                     viewportCss=[450, 300], markerCss=[200, 30], scrollCss=[30, 70],
                     activation=dict(event, sequence=2))
        rows = [dict(file=row["key"], identity=row["identity"], actions=actions,
                     landings={"keyboard": dict(visit)}) for row in self.receipts[:2]]
        path = self.root / "live-observations.json"
        ledger = dict(checker="ledger-calibration", observations=rows)
        save(path, ledger)
        verify_live(self.root, {case: actions}, "ledger-calibration", self.receipts, landings=markers)
        rows[0]["landings"]["keyboard"]["activation"] = dict(event, sequence=3)
        save(path, ledger)
        with self.assertRaisesRegex(ValueError, "keyboard landing lacks its observed input event"):
            verify_live(self.root, {case: actions}, "ledger-calibration", self.receipts, landings=markers)

    def test_rejects_correct_operands_with_a_wrong_scroll_clamp(self):
        case = "organisation/organisation"
        actions = {"pointer": [1, 20, 45]}
        markers = {case: {"pointer": "Correct section"}}
        geometry = {case: {"pointer": [100, 100]}}
        details = dict(scale=100 / 75, pageCss=[10, 12], requestedScrollCss=[20.667, 69.333],
                       maximumScrollCss=[0, 50], actualScrollCss=[0, 50], destinationCss=[36.667, 35.333])
        visit = dict(point=actions["pointer"], marker="Correct section", sequence=2, passed=True,
                     viewportCss=[64, 80], markerCss=[38, 38], scrollCss=[0, 50], geometry=details)
        rows = [dict(file=row["key"], identity=row["identity"], actions=actions,
                     landings={"pointer": dict(visit, geometry=details.copy())}) for row in self.receipts[:2]]
        path = self.root / "live-observations.json"
        ledger = dict(checker="ledger-calibration", observations=rows)
        save(path, ledger)
        verify_live(self.root, {case: actions}, "ledger-calibration", self.receipts, landings=markers, geometry=geometry)
        rows[0]["landings"]["pointer"]["geometry"]["actualScrollCss"] = [0, 47]
        save(path, ledger)
        with self.assertRaisesRegex(ValueError, "measured viewport and scroll clamp"):
            verify_live(self.root, {case: actions}, "ledger-calibration", self.receipts, landings=markers, geometry=geometry)

    def test_rejects_duplicate_sequences_for_distinct_live_activations(self):
        case = "organisation/organisation"
        actions = {"first": [1, 20, 25], "second": [1, 55, 25]}
        markers = {case: {"first": "First section", "second": "Second section"}}
        landings = {action: dict(point=point, marker=markers[case][action], sequence=sequence, passed=True,
                                 viewportCss=[450, 300], markerCss=[200, 30], scrollCss=[30, 70])
                    for sequence, (action, point) in enumerate(actions.items(), 2)}
        rows = [dict(file=row["key"], identity=row["identity"], actions=actions,
                     landings={name: landing.copy() for name, landing in landings.items()}) for row in self.receipts[:2]]
        path = self.root / "live-observations.json"
        save(path, dict(checker="ledger-calibration", observations=rows))
        verify_live(self.root, {case: actions}, "ledger-calibration", self.receipts, landings=markers)
        rows[1]["landings"]["second"]["sequence"] = rows[1]["landings"]["first"]["sequence"]
        save(path, dict(checker="ledger-calibration", observations=rows))
        with self.assertRaisesRegex(ValueError, "reuse a landing"):
            verify_live(self.root, {case: actions}, "ledger-calibration", self.receipts, landings=markers)

    def test_rejects_receipt_paths_outside_the_batch_index(self):
        for name in ("old.json", "999.json"):
            with self.subTest(name=name):
                path = self.index.parent / name
                save(path, [])
                try:
                    with self.assertRaisesRegex(ValueError, "receipt paths"):
                        reconcile(self.root, self.report)
                finally:
                    path.unlink()

    def test_rejects_an_indexed_empty_batch_even_with_a_matching_empty_receipt(self):
        index = read(self.index)
        index["batches"]["999"] = []
        save(self.index, index)
        save(self.index.parent / "999.json", [])
        with self.assertRaisesRegex(ValueError, "invalid or empty batch"):
            reconcile(self.root, self.report)

    def test_detects_changed_expectation_during_final_reconciliation(self):
        path = self.root / (self.receipts[0]["key"] + ".json")
        entry = read(path)
        entry["pages"][0]["label"] = "Changed after Browser rendering"
        save(path, entry)
        with self.assertRaisesRegex(ValueError, "expectations changed"):
            reconcile(self.root, self.report)

    def test_restores_browser_batches_by_exact_identity(self):
        self.batch.unlink()
        self.index.unlink()
        run = Run(self.root)
        run.discover()
        run.flush()
        receipt_by_key = {row["key"]: row for row in self.receipts}
        for batch, entries in run.batches.items():
            run.accept(batch, [receipt_by_key[entry["key"]] for entry in entries])
        restored = Run(self.root)
        self.assertEqual(restored.progress(), run.progress())
        path = self.root / (self.receipts[0]["key"] + ".json")
        entry = read(path)
        entry["identity"] = "Different file"
        save(path, entry)
        with self.assertRaisesRegex(ValueError, "Stored Browser input was replaced"):
            Run(self.root)

    def test_rejects_resume_after_verifier_or_expectation_changes(self):
        self.batch.unlink()
        self.index.unlink()
        run = Run(self.root, "same-checker")
        run.discover()
        run.flush()
        with self.assertRaisesRegex(ValueError, "checker or reader changed"):
            Run(self.root, "changed-checker")
        path = self.root / (self.receipts[0]["key"] + ".json")
        entry = read(path)
        entry["pages"][0]["label"] = "Different expected label"
        save(path, entry)
        with self.assertRaisesRegex(ValueError, "expectations were replaced"):
            Run(self.root, "same-checker")

    def test_reader_fingerprint_detects_changed_browser_assets(self):
        reader = self.root / "reader"
        scripts = ("build/pdf.mjs", "build/pdf.worker.mjs")
        assets = ("cmaps/map.bcmap", "standard_fonts/faces.ttf", "iccs/rgb.icc", "wasm/decoder.wasm")
        for name in scripts + assets:
            path = reader / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(b"Original")

        def digest():
            checker = hashlib.sha256()
            fingerprint_reader(checker, reader)
            return checker.hexdigest()

        expected = digest()
        for name in assets:
            with self.subTest(asset=name):
                path = reader / name
                path.write_bytes(b"Replaced")
                self.assertNotEqual(expected, digest())
                path.write_bytes(b"Original")
                self.assertEqual(expected, digest())

    def test_reader_allowlist_excludes_viewer_and_scripting_sandbox(self):
        reader = self.root / "reader"
        allowed = {"build/pdf.mjs", "build/pdf.worker.mjs", "wasm/decoder.wasm"}
        for name in allowed | {"web/viewer.mjs", "build/pdf.sandbox.mjs", "package.json"}:
            path = reader / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(b"Fixture")
        self.assertEqual(reader_asset_names(reader), allowed)

    def test_refuses_archive_report_names_that_lose_the_evidence(self):
        target = SOURCE / "bin" / "Release" / ("verified-" + self.root.name)
        for name in ("local-provenance.json", "live-observations.json", "custom.json"):
            with self.subTest(name=name), patch("corpus.reconcile", side_effect=AssertionError("too late")):
                with self.assertRaisesRegex(ValueError, "evidence[.]json"):
                    archive(self.root, target / name)
                self.assertFalse(target.exists())

    def test_cleanup_rejects_a_run_path_that_resolves_to_another_directory(self):
        alias = self.root.with_name("alias-" + self.root.name)
        for action in ("archive", "discard"):
            with self.subTest(action=action), patch("sys.argv", ["corpus.py", action, str(alias)]), \
                    patch.object(Path, "resolve", return_value=self.root), patch("corpus.remove_run") as remove:
                with self.assertRaisesRegex(ValueError, "direct path"):
                    main()
                remove.assert_not_called()

    def test_archive_publishes_to_a_fresh_directory_before_removing_marked_scratch(self):
        release = SOURCE / "bin" / "Release"
        release.mkdir(exist_ok=True)
        run = release / ("calibration-" + self.root.name)
        self.root.rename(run)
        (run / ".corpus-run").write_text("generated-fixtures", encoding="ascii")
        self.addCleanup(lambda: remove_run(run) if run.exists() else None)
        retained = release / ("verified-calibration-" + self.root.name)
        retained.mkdir()
        self.addCleanup(lambda: shutil.rmtree(retained) if retained.is_dir() else None)
        report = retained / "evidence.json"
        report.write_text("original evidence", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "new verified evidence directory"):
            archive(run, report)
        self.assertEqual("original evidence", report.read_text(encoding="utf-8"))
        self.assertTrue(run.exists())
        report.unlink()
        retained.rmdir()
        observed = {"checker": "reader-hash", "runId": "run-token", "observations": [{
            "file": self.receipts[0]["key"], "identity": "pdf-hash", "runId": "run-token",
            "actions": {"link": [1, 25, 30]},
            "repeatedDestination": {"first": {"runId": "run-token", "identity": "pdf-hash", "point": [1, 25, 30]}},
            "wrongSlipAtCloseZoom": [{"runId": "run-token", "identity": "pdf-hash", "zoom": 185}],
        }]}
        save(run / "live-observations.json", observed)
        save(run / "navigation-observations.json", observed)
        original_observation_hash = hashlib.sha256((run / "live-observations.json").read_bytes()).hexdigest()
        archive(run, report)
        self.assertFalse(run.exists())
        self.assertTrue((retained / "Index.md").is_file())
        results = read(report)
        self.assertEqual(len(self.receipts), results["files"])
        self.assertTrue(all((retained / row["pdf"]).is_file() for row in results["cases"]))
        for name in ("live-observations.json", "navigation-observations.json"):
            self.assertEqual({"observations": [{"file": self.receipts[0]["key"], "actions": {"link": [1, 25, 30]},
                "repeatedDestination": {"first": {"point": [1, 25, 30]}},
                "wrongSlipAtCloseZoom": [{"zoom": 185}],
            }]}, read(retained / name))
        private = read(retained / "local-provenance.json")
        self.assertEqual(original_observation_hash, private["live"]["sha256"])
        self.assertEqual("pdf-hash", private["live"]["files"][0]["sha256"])


if __name__ == "__main__":
    unittest.main()
