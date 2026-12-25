# PDF corpus verification

Use PowerShell 7. Before running any SDK command, set `$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'`. Dot-source `./samples/Verification/VerificationHost.ps1` once per session and run each build or verification command through `Invoke-VerificationCommand` with an argument array. For example, use `Invoke-VerificationCommand dotnet @('build', 'PdfBuildEngine.slnx', '-c', 'Release', '--no-restore')` after locked restore. The corpus and package scripts use the same guard for child processes. Run `./samples/Verification/Test-VerificationHost.ps1` for the environment and failure controls.

On Windows the guard compares both saved PATH values and registry types before and after each command, including failures. Stop if a comparison fails, a temporary registration appears, or interruption prevents the final check. Check against the original baseline before any retry. Never log the values or repair user settings automatically. Use a disposable account or VM for deliberate registration tests. A temporary CLI home still shares the account.

See the [distribution inventory](release-inventory.md) for the source, package and generated files. Build the solution in Release. Supply licensed static TrueType files for body and display text, the italic specimen and the identifiers in the A6 register. Use a new run label.

```powershell
./samples/Verification/New-Corpus.ps1 -RunName sample-run -BodyFont <body.ttf> -DisplayFont <display.ttf> -ItalicFont <italic.ttf> -IdentifierFont <identifiers.ttf>
```

The sample entry points write PDF 1.7 and PDF 2.0 outputs. The independent baseline roster pins case variants, page counts or bounds, and expected rejection diagnostics. Stress suites record their planned outcomes and observed diagnostics separately. The runner enrolls a standalone Getting Started pair using the display font in the same frozen run as the public Getting Started pair using the body font. The package is the sole dependency for the isolated consumer, tutorial and recipe, all exercised in both editions. The runner freezes source, Release binaries and font inputs before generation, then seals the package and consumer outputs.

`New-Corpus.ps1 -PackageMode Local` (the default) packs the locally built library. For release clearance, run in a clean checkout of the approved commit with matching Release binaries and add `-PackageMode Candidate -CandidatePackage <file> -CandidateSha256 <dry-run-package-sha256> -SourceCommit <approved-full-sha>`. Keep the artifact outside the source checkout or under an ignored build directory. This path copies the supplied bytes to an isolated one-package feed, verifies the nuspec repository and commit, and checks that the restored archive and loaded DLL match at seal and reconciliation. The expected commit and digest come from the clearance inputs and dry-run summary.

For the [manual release workflow](../../.github/workflows/release-nuget.yml), tag the approved commit on `main` as `v0.1.0`. Run the workflow from `main` in `dry-run` mode with the full commit SHA in `source_commit`. Leave publication inputs unset and confirmation unchecked. The dry run uses SDK 10.0.405, restores from NuGet.org alone with locked mode and transitive advisory checks, and needs no NuGet publishing credentials. To verify the candidate locally, match the runner’s SDK, build settings and checkout line endings. The package check compares the actual assembly and document bytes.

Keep the repository private through dry-run artifact review. Record the run and attempt, immutable artifact ID, archive SHA-256 and package SHA-256 from the job summary. After clearance, publish mode requires those values, the approved commit, the explicit confirmation input and a patched SDK on the hosted runner. Keep the approved artifact available until publication. The workflow currently ships one `.nupkg`. Run `python -B samples/Verification/test_release_candidate.py` for the offline release identity controls.

Wait for `<run>/gate-inputs.json` to appear. Generation can continue while you serve the run directory and an installed PDF.js distribution (`pdfjs-dist`) using the following command. Open the loopback catalogue in a browser and choose **Run browser checks**.

```text
python samples/Verification/corpus.py serve samples/Verification/bin/Release/sample-run <reader-assets-dir>
```

The Browser verifies fresh file identity, checks authored text markers, examines painted pixels, and tiles large or unusually shaped pages. Both canvases use the reader's print rendering intent so that background tabs can finish rendering. The live viewer renders the selected page and its immediate continuation for cross-page selection. It exposes the reader's tagged structure, text, destinations and bookmarks for focused interactive checks. The batch also checks expected link and bookmark coordinates, the relationship between a link label and its hit area, and designated image regions in the calibration cases. Reader assets stay in their installed location. Verification skips the targets of external links.

Use the verifier with PDFs from the managed run and the checked-in gallery. The loopback server serves the fingerprinted PDF.js API, worker and reader assets and restricts scripts to its own origin. The generic PDF.js viewer and scripting sandbox are outside its served routes. Use Python 3.11 or later and supply the root of the PDF.js distribution containing `build/pdf.mjs` and `build/pdf.worker.mjs`. Record the exact tool versions and hashes with the results. Run the independent Python readbacks on bytes matched to the audited corpus, or audit new bytes against the active reader's advisory conditions before decoding them. The readbacks use strict PDF parsing. The raster checks send local PDF paths to Poppler and decode its PNG output only.

Collect the live observations for every entry under `live` in the independent roster. Record the observed actions for both versions, the verified bytes and run ID from the viewer's status, and the checker identity for the run. For each action under `liveLandings`, record its destination, sequence, visible marker and measured marker position, scroll and viewport in CSS pixels. The report requires these observations and binds them to the Browser receipts. The archive keeps file identities in local provenance and omits the run and file identifiers from the linked reader observations.

For the French collection appointment, the raw PDF and tagged text checks require the narrow no-break space (U+202F) in `1 234,50`. The installed Browser reader returns a regular space (U+0020) in its selection and clipboard. The live roster records those returned strings as observed.

Save the focused navigation audit through `/navigation-observations` so it cannot overwrite the reader task ledger. Run `python -B samples/Verification/verify_navigation.py <run> --live` afterward. It compares real Browser activations with strict PDF object readback and checks the authored dispatch, bulletin, padded-anchor and clipped-glyph specimens. It uses the installed pypdf, Pillow and Poppler tools.

For the independent blank-space, annotation quadrilateral, zoom and repeated-activation controls, run `python -B samples/Verification/verify_live_controls.py <run> <repeat-observations.json>`. In each edition of `checks/dispatch-cut-sheet`, activate **Release slip** from page 1 at 185% and activate it again from page 2. Record both actual observations with the file, `first` and `second` keys, including the complete event, run and PDF identity, point, page, zoom, sequence, scroll, destination and marker. Supply the two records as a JSON list. The checker validates the raw annotation geometry and tests both a stale activation and a single wrong visible marker without changing run evidence.

Run `python -B samples/Verification/verify_writer_isolation.py <run>` to check the concurrent specimens. The generator releases all four renders from a shared font-resolution barrier, compares each with a serial run, and emits the successful concurrent bytes. The independent reader checks the fonts, images, rack rows, and exact destinations in both versions. It also checks that reserved blank pages contain no operations and that any Flate-compressed page stream has a complete zlib payload.

Run `python -B samples/Verification/verify_archive.py <run>` to check archive and package replay. It checks localized renewal rows, conditional links and image data, and visible marker colors independently of byte equality between saved and replayed PDFs.

Run `python -B samples/Verification/verify_gallery.py <run>` for independent gallery readback. It checks page boxes, record order, visible continuation headers, exact internal destinations, logo reuse, image alpha and the caption-only paint control. Compare the PDF 1.7 files to the published gallery previews.

Run `python -B samples/Verification/generate_reference.py --check` after a Release build to check the Markdown reference against the XML and repository API fixture. Run `python -B samples/Verification/verify_release_package.py <run>` for independent readback of the package tutorial, [workshop replay recipe](../../docs/record-and-replay.md) and localized photo report. It checks the exact guide source, font and assembly identities, the workshop table and replay parity, and a single-opacity-sample change in the photo PDFs.

Run `python -B samples/Verification/verify_flate.py <run> <expected-pdfs> <expected-pages>` with totals independently derived and reconciled to the roster. It reads every stored PDF stream and checks complete zlib framing. After reconciliation, use `verify_corpus_archive.py parity <run> <accepted-archive>` to rehash unchanged PDFs and sidecars against the accepted archive. Pass `--added <relative-pdf>` or `--changed <relative-pdf>` for each independently justified difference. After managed archival, use `verify_corpus_archive.py archive <archive> <removed-run> --retained-root <retained-root>` to rehash every index link and verify the archived evidence. Repeat `--retained-root` for each explicitly retained sibling root used by archive links.

A new Browser tab or restarted local server can resume saved batches when the PDF bytes, expectations, checker, and reader match. Retry transient failures against the same inputs. After a change to the verifier or fixtures, regenerate into a new run directory. Write the reconciled per-file report only after generation and Browser coverage finish.

To replay the placement check on existing output, use the same sample arguments and replace `--evidence` with `--verify-placements`. The check opens each PDF and compares it with a deterministic in-memory render and fresh layout, with any declared verification fault reapplied. Stress replay also checks the physical page count recorded by the selected run.

```text
python samples/Verification/corpus.py check samples/Verification/bin/Release/sample-run samples/Verification/bin/Release/sample-report.json --reader-assets <reader-assets-dir>
python -B samples/Verification/test_corpus.py
```

Stop the local server through its printed stop endpoint once the Browser checks finish. Before archiving, save the verification results and review decision as a JSON object in `<run>/baseline-observations.json`. The archive command requires this file for the full corpus. It removes the original run on success, so first save the following independent checks outside the run directory.

- Keep an exact copy of `<run>/public/package-consumer-identity.json`.
- Save `browser-identity.json` with the verified `runId`, `checker`, numeric `files`, `pages` and `unexpected` counts, and `liveSha256` and `navigationSha256` calculated from the original bytes of the two observation ledgers. Reconcile the counts against the browser batches and require zero unexpected results.

Archive into a new directory named `verified-<label>` under `samples/Verification/bin/Release`. Use the required report name `evidence.json`. Place both saved files in its `independent-proofs/` subdirectory before running `verify_corpus_archive.py archive`. The archive links exact matches from known retained corpora, keeps new verified PDFs, and removes the marked run directory after publishing the index and report. To discard an interrupted run, close its processes and confirm the exact directory, run ID and marker first. Use the direct path under `samples/Verification/bin/Release` without symlinks or junctions. Keep a failed run while its saved batches or diagnostics are needed.

~~~text
python samples/Verification/corpus.py archive samples/Verification/bin/Release/sample-run samples/Verification/bin/Release/verified-sample/evidence.json --reader-assets <reader-assets-dir>
python samples/Verification/corpus.py discard samples/Verification/bin/Release/abandoned-run
~~~
