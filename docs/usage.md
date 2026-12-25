# Composition and rendering

Create a `PdfDocument` from typed records or with `PdfDocument.Create`. Supply its title, a BCP 47 document language and an asset ID for its primary TrueType font. The engine can serve multiple concurrent renders. Use one destination stream per render and make a shared resolver safe for concurrent calls.

## Layout

`PdfPageSize.A4` and `PdfPageSize.Letter` provide standard sizes. Use `PdfLength` to convert points, inches, centimetres or millimetres. `PdfBox` takes point coordinates measured from the upper-left corner. A page can contain fixed placements, a flowing body or both.

`PdfPageFlow` applies margins and carries paragraphs and tables across pages. Flow keeps two lines on each side of a paragraph break when room allows and prefers keeping short paragraphs together. Tables split on row boundaries and repeat visual headers, while the original headers remain in the logical table. Use `PdfPageBreak` for an explicit break. Header and footer text accepts `{page}` and `{pages}` and is marked as pagination artifacts. Page streams emit the header, flowing content and footer in reading sequence.

Use a `PdfStack` for a vertical group or a `PdfRow` for fixed and weighted cells. A `PdfSection` groups relative box placements. Allocate a box large enough for drawings, row groups or fixed tables. The engine rejects overlong unbreakable words, oversized cells and layouts that exhaust their progress or size limits.

Apply style properties through engine defaults, document theme, role defaults, named styles and element overrides. `InspectLayout` returns page sizes, resolved bounds, style, drawing order and element IDs before you create an output stream.

Set `PdfColumn.Alignment` to override the table style for a column's header and body cells. For example, `PdfColumn.Weight() with { Alignment = PdfTextAlignment.Right }` right-aligns an amount column. The override also applies to headers repeated on continuation pages.

Set `PdfTable.CellLanguages` to tag individual cells with BCP 47 language tags. Each `PdfTableCellLanguage` gives the row, zero-based column, and language. Row `0` is the header row and row `1` is the first data row. For example, `CellLanguages = [new(0, 0, "fr-FR"), new(2, 1, "da-DK")]` tags the first header and the second cell of the second data row. Each unlisted cell inherits the document language. The tag applies to all text in that cell. A repeated visual header remains an artifact on continuation pages.

## Fonts and assets

Supply licensed static TrueType-outline fonts through `IPdfAssetResolver`. The resolver finds bytes by a logical ID. An ID starts with an ASCII letter or digit, contains at most 128 letters, digits, periods, underscores or hyphens, and cannot contain consecutive periods. A render snapshots each resolved ID once and leaves the original bytes in the caller's ownership. When the font permits subsetting, the writer preserves the used glyph outlines and their composite components. Fonts that prohibit subsetting or carry embedded bitmap strikes or vertical metrics retain their full outline program.

The text subset supports printable ASCII, U+00A0–U+00FF except the soft hyphen, U+2013–U+2014, U+2018–U+2019, U+201C–U+201D, U+2022, U+2026, U+202F, U+20AC and U+2212. It accepts decomposed clusters that compose to one supported scalar and LF or CRLF line breaks. The engine uses legacy horizontal kerning and tries fallback fonts in caller order. Embedded outline and metric tables and Unicode mappings support searchable text. Font permissions are checked before embedding.

Images accept eight-bit baseline grayscale or three-component JPEG with frame dimensions, non-interlaced eight-bit RGB/RGBA PNG, and packed raw RGB/RGBA. PNG key transparency and RGBA samples become PDF soft masks. Layout fits images proportionally within their allocated boxes. The PDF writer rounds width and height separately to six decimal places in points. Near that precision, rounding can change the ratio in the stored drawing matrix. Vector paths take fill, stroke, width, dashes, opacity and optional clipping and transforms.

`PdfVectorPath.Transform` applies an affine matrix to local path coordinates. Its linear coefficients must remain invertible when written at six-decimal PDF operand precision. `Clip` is a rectangle in the same local coordinates and follows the transform. The placement box also limits paint. Flow layout measures the vertical ink extent of stroked lines and curves, accounting for dash gaps and joins. An explicit clip caps the measured height at its transformed lower edge. Figure and image captions can use explicit line breaks.

## Semantics

Keep reading order in a meaningful sequence. An explicit sibling order lists each semantic element in that group exactly once. Readers that extract raw page streams follow the placement list's drawing order. Headings produce a bookmark hierarchy in logical order. In tagged PDF 1.7, use headings starting at level 1 and advance one level at a time when nesting. In PDF 2.0, supply the heading level that matches the document's structure. Set `PdfPage.Label` or call the page builder's `Label` method to name the first physical page of a source page in the viewer. Unlabeled pages use their physical page numbers.

Use `PdfRun.Language` where the language changes within a paragraph. Keep each complete grapheme in one language run, including any combining marks. Supply an accurate language tag for the document and an alternative for every meaningful figure or image. Mark decorative drawings and images as artifacts. Use the declared list label scheme and put column headers in the table header row. Links accept existing document element IDs or absolute HTTPS URLs. Their hit areas follow the visible label. Link text uses a distinct default color and is underlined when the line spacing leaves room below the baseline.

Charts include a visual figure and a tagged data table. Give the figure an alternative that explains what the chart conveys. Set `Culture` to a specific culture available to .NET for the tick and data values. An unavailable or malformed name produces `CHT001`, including named cultures in globalization-invariant mode. To localize the category header, set `CategoryHeading = "Catégorie"` and `CategoryHeadingLanguage = "fr-FR"`. With no override, Danish document language uses `Kategori` and other languages use `Category`, tagged as English when the document uses another language. The release uses structured test fixtures and omits conformance metadata. Reader and assistive-technology behavior and full conformance require separate evidence.

## Render to a caller-owned stream

`Validate` checks the full staging path and returns diagnostics. `Render` and `RenderAsync` use the same validation and writing semantics. A seekable destination starts at position zero and has zero length. A forward-only destination starts at its beginning.

The engine leaves the destination open. Validation and staging failures, and cancellation before the first copy, leave the destination untouched. Cancellation and destination I/O exceptions propagate. A copy interrupted by either can leave partial bytes. Discard that destination and retry with a fresh stream.

Each diagnostic has an ID, severity, stage, message and optional structural path. Stable IDs group failures such as `AST` for asset resolution, `FNT` and `TXT` for typography, `LAY` for placement and progress, `IMG` for image data, `CHT` for charts, and `PST`, `TPL` and `REP` for saved definitions, binding and reproduction.

## Default limits

| Limit | Default |
| --- | ---: |
| Model and JSON nesting depth | 64 |
| Pages per render | 1,024 |
| Drawing operations | 1,000,000 |
| Vector path steps and dash lengths | 1,000,000 |
| Page-count passes per pagination strategy | 8 |
| JSON bytes | 16 MiB |
| Bytes per encoded asset | 32 MiB |
| Total encoded asset bytes | 128 MiB |
| Pixels per image | 16,000,000 |
| Total decoded image bytes | 128 MiB |
| Staged PDF bytes | 64 MiB |

`PdfLimits` can lower or raise these positive settings within the supported format bounds. `MaxDepth` accepts positive values up to an effective ceiling of 256. An authored top-level block counts as one. JSON counts its containers independently. Deeply nested renders and template binding can report a nesting diagnostic earlier when the calling thread has insufficient stack space. The drawing ceiling also bounds layout work such as glyphs, lines, visits and table cells. Page counts and layout advances have independent progress checks. Encoded and decoded asset limits are checked before allocating their snapshots and decoded buffers.

## Example documents

The source checkout includes the A4 introductory letter and nine gallery recipes. Use `invoice`, `receipt` or `shipping-label` for amounts, compact pages and fixed placements. Use `annual-report` or `field-manual` for longer A4 documents with repeating tables or linked sections. Use `photo-inspection` for photographs and transparency, `catalogue` for A5 entries, `event-programme` for a US Letter schedule, or `landscape-schedule` for a wide table.

Find the commands, source links and PDF previews in the [document gallery](https://github.com/Peter537/PdfBuildEngine/blob/main/samples/PdfBuildEngine.Samples/README.md). Every recipe supports PDF 1.7 and PDF 2.0.

[First PDF](getting-started.md) · [API member reference](reference/README.md) · [Saved definitions and reproduction](persistence.md) · [Verification and tested platforms](verification.md)
