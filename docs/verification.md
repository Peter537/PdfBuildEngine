# Verification

## Run the tests

Run these commands from the repository root with the .NET 10 SDK. On Windows, use the saved-environment checks in the [verification runner guide](https://github.com/Peter537/PdfBuildEngine/blob/main/samples/Verification/README.md).

```powershell
dotnet restore PdfBuildEngine.slnx --locked-mode
dotnet build PdfBuildEngine.slnx -c Release --no-restore
dotnet test PdfBuildEngine.slnx -c Release --no-build
```

The xUnit suite covers geometry, invalid inputs, rounding under Danish and English cultures, options snapshots and diagnostic redaction. Rounding tests include exact ties and values on either side of a midpoint.

The runtime restore graph has zero NuGet package dependencies. The development-only test packages are pinned in the lockfile. Dependency verification compares resolved versions and package integrity values against the lockfile and inspects the package manifests and licenses.

The [architecture walkthrough](https://github.com/Peter537/PdfBuildEngine/blob/main/docs/architecture.md) traces validation, placement, semantic order and stream ownership through a document that mixes flowing and positioned content.

## PDF writer and output lifecycle

For both PDF 1.7 and PDF 2.0, the writer tests inspect compressed and uncompressed output. The inspector checks headers, object offsets, cross-reference entries, trailers, page trees, stream lengths, shared opacity state and decoded drawing operations. Malformed fixtures change one of these properties at a time. Metadata tests check strict UTF-8 and exact title line breaks in XMP.

The stream tests cover forward-only destinations, concurrent renders, cancellation and synchronous and asynchronous I/O failures. Rejection before the copy must leave the destination untouched. A write failure during the copy can leave partial output. The caller retains ownership and can retry with a fresh destination. Tests also check the output limit at the exact encoded byte count and one byte below it.

Run the optional benchmark with `dotnet run -c Release --project benchmarks/PdfBuildEngine.Benchmarks`.

## Typography, vectors and tagging

The TrueType fixtures are original MIT-licensed source built in memory. The simplified outlines establish glyph indices and metrics, including 600/550 advances and −80 pair kerning for A/V.

| Artifact | Compared rules | Evidence for the implemented subset |
| --- | --- | --- |
| PDF 1.7 and PDF/UA-1 | ISO 32000-1 §§9.7, 9.9, 9.10, 14.7 and 14.8. ISO 14289-1:2014 §7.1 covers real content, roles and title, §7.2 covers text and language, and §7.21.3.2 covers CID font mapping. | The PDF 1.7 fixture checks standard Document and P roles, marked real content, artifacts, exact XMP title and the viewer title preference (§7.1), text extraction and default and local language (§7.2), and the explicit CID-to-GID stream (§7.21.3.2). In the fixture that forbids subsetting, the Type 2 CID font retains all outlines and metrics and omits the source character map. Separate fixtures check that subsetting removes unused outlines when permissions allow it. |
| PDF 2.0 and PDF/UA-2 | ISO 32000-2 §§9.10.3 and 14.8.6 and Annex L, ISO/TS 32005:2023 namespace inclusion, and ISO 14289-2:2024 §§8.2, 8.3, 8.4.2, 8.4.4, 8.4.5.3.2, 8.4.5.8 and 8.11. | The PDF 2.0 fixture checks namespace registration and Document-to-P containment (§8.2), explicit artifact and marked content with both directions of each MCID link (§§8.2–8.3), ToUnicode destinations for the exercised glyphs (§9.10.3 and §8.4.5.8), default and local language (§8.4.4), the CID-to-GID stream (§8.4.5.3.2), and XMP title and viewer preference (§8.11). The fixture uses one namespace. Its supported repertoire excludes private-use characters, whose use is separately constrained by §8.4.2. |

The calibration fixtures include invalid roles and containment, unmarked or repeated paint, orphaned marks and wrong-page associations. Independent tests read tagged text in logical order when the paint order is reversed. They also check an unmapped text code, font embedding permissions, malformed outline and character-map bounds, graphics state, clipping, dashes and matrix operands.

Font tests check embedding permissions, outline and character-map bounds, kerning records and composite glyph expansion. The reader distinguishes composed and decomposed text even when the sequences share a glyph. Other fixtures cover line endings, glyph limits and malformed attachments.

Vector tests reject empty paths, invalid operators, opacity and stroke widths outside their limits, invalid clips and dash arrays that round to all zeros at PDF operand precision. The tests also exercise path and dash budgets with compression enabled.

Review decorative artifacts, language labels and text alternatives against the intended meaning of the document. These decisions require human judgment.

The output is tagged. It carries no PDF/UA conformance identifier. The tests exercise selected requirements and do not establish full conformance.

Sources for the comparison include [the sponsored PDF and PDF/UA standards](https://pdfa.org/sponsored-standards/), [the PDF/UA-1 Matterhorn Protocol](https://pdfa.org/resource/the-matterhorn-protocol/), [the PDF/UA-2 edition and preview](https://www.iso.org/standard/82278.html), [PDF 2.0 Annex L errata](https://pdf-issues.pdfa.org/32000-2-2020/clauseAnnexL.html) and [Well-Tagged PDF](https://pdfa.org/wtpdf/).

## Composition and navigation

Run the sample with `dotnet run -c Release --no-build --project samples/PdfBuildEngine.Samples -- <new-file.pdf> --demo-font`. Add `--pdf20` to exercise PDF 2.0. The sample compares synchronous typed and asynchronous fluent output bytes. The independent inspector checks the scripted sequence of heading, paragraph and Danish span, numbered list, table, figure and caption, and two links.

The inspector checks each exercised annotation's page, structure parent, ParentTree, object reference and link content. Hand-authored positives for both formats and one-fault changes isolate missing object references, wrong reference pages, wrong ParentTree owners and an annotation moved to a page without the link content. Public fixtures verify a link to a mixed-orientation second page, a link whose position in the structure differs from its paint position, explicit tab order and the PDF 2.0 structure destination. Internationalized HTTPS host names are emitted as ASCII and escaped paths preserve the intended address. Unsupported addresses, schemes and credentials produce a stable diagnostic.

The PDF 1.7 tests apply sequential explicit headings from ISO 14289-1 §7.4 to logical order, including a nested section. PDF 2.0 retains the author-supplied heading level and follows the distinct rule in ISO 14289-2 §8.2.5.12. Ordered list numbering, table column scope, captions and link associations were checked against the relevant features in ISO 14289-1 §§7.5, 7.6 and 7.18 and the corresponding PDF 2.0 structure and annotation guidance. PDF 2.0 intra-document links include the normal page destination and the structure destination from ISO 32000-2 §12.3.2.3. [Matterhorn checks](https://taggedpdfschool.pdfa.org/matterhorn) · [PDF 2.0 navigation errata](https://pdf-issues.pdfa.org/32000-2-2020/clause12.html) · [Well-Tagged PDF §§8.2, 8.8 and 8.9](https://pdfa.org/wtpdf/)

The mixed-language example marks the Danish phrase “På lager” within an English paragraph. When reviewing a document, check whether link labels explain their destinations and whether figure alternatives convey the information a reader needs.

Boundary tests compare diagnostics from validation and both rendering entry points. They cover invalid metadata, nesting, reading order, identifiers, language tags and links. Shared-engine tests render the same input to independent streams and compare the resulting bytes.

## Flow layout and pagination

Geometry assertions use independent positions for margins, weighted and fixed widths, nested stacks, conversion from Letter dimensions and the top-left to PDF coordinate transform. A page edge was exercised at the boundary and 0.000001 point either side. Tests include default, theme, role, named and element style precedence. Changing font size changes measured height and the emitted text matrix. Recoloring changes the `rg` operand with identical bounds and structure.

The layout fixtures check consecutive headings kept with the next element, paragraph and language spans shared across physical pages, table row splits, explicit breaks and mixed orientations. They read the continuation header text through the emitted font mapping and count a single set of semantic headers. Footer and header numbering remain pagination artifacts. Separate fixtures cover convergence across a digit boundary, a 9–10 oscillation, recovery from a provisional count that cannot fit or exceeds a shared limit, and flow following positioned content. [PDF/UA-1 pagination artifact checks](https://taggedpdfschool.pdfa.org/matterhorn)

The seeded layout test uses seed `70301`. Sample 9 must fit five short lines on a 133 × 113 point page with 10 point margins. At least one other case must be rejected. Successful cases check page counts, placement bounds and repeatable output. Rejected cases check diagnostic consistency and an empty destination.

Additional fixtures cover exact fits with fractional padding, heading splits, repeated shaping, row and column limits, and cancellation during text measurement.

Add `--flow` to the sample command to exercise the three-page flow document. Check the 12 shelf labels in order, the single logical header row, the repeated visual headers and the numbered footers.

## Images and charts

Pixel tests compare original independent RGB and alpha samples, all five PNG filters in RGBA and a separate truecolor keyed-transparency fixture. They count one shared XObject for equivalent decoded images on different pages and compare the untouched JPEG stream bytes for grayscale and three-component sources.

PNG checks cover chunk ordering, checksums and decoded scanline lengths. The JPEG parser checks the baseline frame, scan selection, sampling and Huffman-coded block counts. JPEGs that defer height to a DNL marker are outside this subset. [PNG specification](https://www.w3.org/TR/png/) · [JPEG specification](https://www.itu.int/rec/T-REC-T.81-199209-I/en) · [PDF image and soft-mask errata](https://pdf-issues.pdfa.org/32000-2-2020/clause08.html)

Asset tests check per-source and aggregate byte limits, one lookup per ID and per-render snapshots. They exercise cancellation during lookup and decoding, before the writer starts copying output.

The chart tests check bar and line geometry, all five tick coordinates, signed values, the zero baseline, category order and English and Danish decimal formatting. The tagged table preserves original values and units. Tests check matching plot and legend markers and distinct vector edges for eight coincident series. Additional fixtures measure small-font stroke scaling and the space between the lowest marker and the category ascender. Numeric formatting leaves the chart's natural language inherited from the document. The generated header is localized for English and Danish, with an explicit language for the English fallback. The fixtures use descriptive alternative text and associated data tables to convey observable values. Whether the alternative conveys the intended conclusion depends on the author's purpose. [W3C guidance on complex image alternatives](https://www.w3.org/WAI/tutorials/images/complex/)

Add `--media` to the sample command to render a page with an image and a chart. The inspector checks the image placement, RGB samples and alpha values, tagged figures, native bars and the ordered chart table.

## Saved definitions and templates

The documented hand-authored JSON loads as schema version 1 and renders a tagged paragraph. Tests compare canonical UTF-8 serialization, semantic order, layout inspection and output bytes from a typed definition and its reloaded archive. The archive covers model kinds and render settings, checks exact enum names and required fields, and accepts any JSON member order. It rejects duplicate fields, unknown kinds or versions, non-finite values, missing typed payloads and values above the JSON byte or depth limit. Loader and saver cancellation are tested. The schema's allowlisted types contain no runtime service objects, and template bindings neither execute expressions nor resolve paths and URLs.

Additional checks reject null or missing fields, invalid typed defaults and unpaired UTF-16 surrogates. Valid supplementary text survives a canonical save, load and resave.

Template tests cover required and optional inputs, typed defaults, scalar and repeated fields, asset and chart bindings, and formatted dates and decimals in Danish and English. Conditional pruning updates reading order and skips unused asset claims. A dormant static image claim can coexist with an active bound image of a different digest. Showing both conflicting images produces `REP002` and zero output bytes. A four-row expansion succeeds at 24 operations and fails at 23. Undeclared fields and unsupported formats are rejected even with zero rows.

The [record and replay recipe](record-and-replay.md) changes the workshop name after recording. Reproduction must return `REP001` without writing any PDF bytes. A separate persistence test changes an unused value and records the result again. The input hash changes while the PDF bytes remain identical. Invalid records and changed or missing assets must fail before the copy begins.

## Package verification

The package contains the managed `net10.0` assembly, its XML comments, the Markdown member reference, the MIT license, the README and the guides. It declares an empty NuGet dependency group. The package check reflects the installed assembly against the repository's API fixture and compares the shipped documentation and API fixture with their source files.

The compatibility tests cover localized chart headings and template boolean labels, the original positional signatures and schema version 1 defaults. After a Release build, run `python -B samples/Verification/generate_reference.py --check` to validate the Markdown reference and links. Omit `--check` to regenerate the reference.

### Fresh package consumer

The isolated consumer restores from a one-package source with a fresh cache. It compares the restored package bytes and loaded assembly with the candidate and checks the assembly against [the API fixture](api-0.1.0.txt). It compiles the [tutorial](getting-started.md) and [workshop recipe](record-and-replay.md) directly from their Markdown and exercises both PDF editions.

### Reader checks and limits

The local PDF.js viewer renders every page of the generated corpus. It checks text, page geometry, paint and navigation. Focused examples exercise search, selection, copy, zoom, links and bookmarks. Independent object and raster checks verify the French photo report, including a control that changes one opacity sample while preserving text, navigation and color data.

The package and reader checks have been exercised on Windows. Linux, macOS, native print dialogs, screen readers and interoperability across PDF viewers remain unverified.
### Reliability and privacy

Seeds `19717` and `19720` exercise malformed PDF framing, truncated fonts, excess raw pixels, chart ranges, geometry, JSON truncation and mistyped template data. The tests check diagnostic redaction, empty output on rejection and successful retry. Other tests check transform order after saving and loading a definition and reject matrices that become singular at PDF operand precision.

Only the supplied resolver performs asset lookups. The sample application owns the font and destination paths.

### Repository and package inspection

Inspect the package ID, version, framework, license and documentation. Verify the assembly’s CodeView entry against the matching portable PDB, and check its document names for machine-specific paths. Release candidates must record the repository URL and approved source commit. Remove disposable outputs after verification.
