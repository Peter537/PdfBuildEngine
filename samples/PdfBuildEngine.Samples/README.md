# Document gallery

These ten recipes use synthetic data. The previews were generated in PDF 1.7 with the bundled [Liberation Sans font](Assets/README.md). Each recipe also supports PDF 2.0 through `--pdf20`.

Run these commands from the repository root. Start with the one-page letter.

```powershell
dotnet run --project samples/PdfBuildEngine.GettingStarted -- samples/PdfBuildEngine.Samples/Assets/LiberationSans-Regular.ttf letter.pdf
dotnet run --project samples/PdfBuildEngine.Samples -- --list
dotnet run --project samples/PdfBuildEngine.Samples -- example.pdf samples/PdfBuildEngine.Samples/Assets/LiberationSans-Regular.ttf --sample annual-report
```

In the third command, substitute the recipe ID and a fresh output filename. The [gallery source](Gallery.cs) contains the nine named recipes. The [GettingStarted source](../PdfBuildEngine.GettingStarted/Program.cs) contains the letter. The `photo-inspection` recipe uses the [bundled JPEG and RGBA PNG assets](Assets/README.md). The separate `--media` example builds a four-color swatch in memory.

| Recipe | Paper and purpose | Preview |
| --- | --- | --- |
| GettingStarted | A4 introductory letter. Learn the simplest repeating text layout. | [Letter](Previews/intro-letter-pdf17.pdf) |
| `invoice` | A4 invoice with right-aligned currency values. | [Invoice](Previews/invoice-pdf17.pdf) |
| `receipt` | 80 mm receipt with compact payment details. | [Receipt](Previews/receipt-pdf17.pdf) |
| `shipping-label` | 100 × 150 mm fixed placements for a shipping label. | [Shipping label](Previews/shipping-label-pdf17.pdf) |
| `annual-report` | Seven portrait A4 pages of flowing prose and repeated table headers. | [Annual report](Previews/annual-report-pdf17.pdf) |
| `field-manual` | Seven portrait A4 pages with an inspection checklist, linked sections and folios. | [Field manual](Previews/field-manual-pdf17.pdf) |
| `photo-inspection` | Two A4 pages with JPEGs, transparency, a reused mark, captions and tagged icons. | [Photo inspection](Previews/photo-inspection-pdf17.pdf) |
| `catalogue` | A5 object catalogue with short editorial entries. | [Catalogue](Previews/catalogue-pdf17.pdf) |
| `event-programme` | US Letter event programme with a schedule and visitor information. | [Event programme](Previews/event-programme-pdf17.pdf) |
| `landscape-schedule` | Landscape A4 schedule with a wide table. | [Landscape schedule](Previews/landscape-schedule-pdf17.pdf) |

Use the [composition guide](../../docs/usage.md) for styling, font fallback, supported media and tag semantics.
