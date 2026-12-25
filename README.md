# PdfBuildEngine

PdfBuildEngine is a managed C# library for creating tagged PDF documents. Version **0.1.0** targets **.NET 10** and is licensed under MIT. It uses its own writer and caller-supplied assets, so reports can render locally without runtime packages or installed fonts.

## Write your first PDF

The [package-first tutorial](https://github.com/Peter537/PdfBuildEngine/blob/main/docs/getting-started.md) starts with a clean .NET 10 console project and finishes with a tagged A4 letter. It includes a complete program, licensed TrueType font setup, and commands for both PDF editions.

## Build the local package

Build the package from this checkout.

```shell
dotnet restore PdfBuildEngine.slnx
dotnet build PdfBuildEngine.slnx -c Release --no-restore
dotnet pack src/PdfBuildEngine/PdfBuildEngine.csproj -c Release --no-build
```

Use `src/PdfBuildEngine/bin/Release` from this checkout as your local NuGet source when following the tutorial. The package includes the library, XML comments, Markdown guides and member reference, and the MIT notice.

## Create a document

Run the following examples from the source checkout. The getting-started program writes a one-page A4 letter. The gallery includes a licensed static TrueType sample font. The sample reports diagnostic codes and leaves the requested output name available after a rejected render.

```shell
dotnet run --project samples/PdfBuildEngine.GettingStarted -- samples/PdfBuildEngine.Samples/Assets/LiberationSans-Regular.ttf letter.pdf
```

Add `--pdf20` to select PDF 2.0. The default output is tagged PDF 1.7. Browse the [ten document recipes](https://github.com/Peter537/PdfBuildEngine/blob/main/docs/usage.md#example-documents) to pick an example.

```shell
dotnet run --project samples/PdfBuildEngine.Samples -- report.pdf samples/PdfBuildEngine.Samples/Assets/LiberationSans-Regular.ttf --sample annual-report
```

## What version 0.1.0 supports

| Area | Supported subset |
| --- | --- |
| Composition | Immutable definitions, fluent builders, absolute boxes, vertical flow, fixed and weighted rows, simple tables and layout inspection |
| Text | Static TrueType outlines, explicit fallback, supported Latin characters, simple kerning, searchable text and language overrides |
| Graphics | Vector paths, native raster XObjects, alpha and categorical bar and line charts |
| Accessibility | Tagged headings, paragraphs, lists, tables, figures, captions and links, explicit reading order, artifact marking and chart data tables |
| Persistence | Versioned JSON, typed templates, caller-managed asset hashes and reproducibility records |

This preview generates tagged documents and omits conformance identifiers. The fixture suite checks selected accessibility rules. General PDF/UA conformance requires independent validation and human accessibility evidence.

[API member reference](https://github.com/Peter537/PdfBuildEngine/blob/main/docs/reference/README.md) · [Composition and rendering](https://github.com/Peter537/PdfBuildEngine/blob/main/docs/usage.md) · [JSON and reproduction](https://github.com/Peter537/PdfBuildEngine/blob/main/docs/persistence.md) · [Verification and platform results](https://github.com/Peter537/PdfBuildEngine/blob/main/docs/verification.md) · [MIT license](https://github.com/Peter537/PdfBuildEngine/blob/main/LICENSE)
