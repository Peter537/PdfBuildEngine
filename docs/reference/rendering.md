# Rendering, assets and diagnostics

[API reference index](README.md)

<a id="type-ipdfassetresolver"></a>

## IPdfAssetResolver

Provides caller-owned assets using logical identifiers.

Keep returned memory stable until the engine copies it following resolution. Calls may run concurrently if the resolver is shared by concurrent renders. Identifiers contain at most 128 ASCII letters, digits, periods, underscores or hyphens. They start with a letter or digit and exclude consecutive periods.

<a id="member-9bf4b8e9a0ba162b"></a>

### Resolve

Supplies bytes or null when the asset is missing.

<a id="member-2eac44f76e0e1bc1"></a>

### ResolveAsync

Supplies bytes or null when the asset is missing.

<details>
<summary>Public signatures</summary>

```text
Method System.Nullable`1[System.ReadOnlyMemory`1[System.Byte]] Resolve(System.String, System.Threading.CancellationToken)
Method System.Threading.Tasks.ValueTask`1[System.Nullable`1[System.ReadOnlyMemory`1[System.Byte]]] ResolveAsync(System.String, System.Threading.CancellationToken)
```

</details>

<a id="type-pdfassethash"></a>

## PdfAssetHash

An exact snapshot reference to a caller-managed asset.

- `Id` — The logical asset identifier.
- `Sha256` — The SHA-256 digest of the original asset bytes as uppercase hexadecimal.

<a id="member-ad8962846abc46b6"></a>

### constructor

An exact snapshot reference to a caller-managed asset.

- `Id` — The logical asset identifier.
- `Sha256` — The SHA-256 digest of the original asset bytes as uppercase hexadecimal.

<a id="member-6aea1586a8f2ec90"></a>

### Id

The logical asset identifier.

<a id="member-27f979d48ded6a67"></a>

### Sha256

The SHA-256 digest of the original asset bytes as uppercase hexadecimal.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.String)
Method Boolean Equals(PdfBuildEngine.PdfAssetHash)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfAssetHash, PdfBuildEngine.PdfAssetHash)
Method Boolean op_Inequality(PdfBuildEngine.PdfAssetHash, PdfBuildEngine.PdfAssetHash)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfAssetHash <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.String ByRef)
Property System.String Id
Property System.String Sha256
```

</details>

<a id="type-pdfdiagnostic"></a>

## PdfDiagnostic

A stable diagnostic with a content-free message and an optional structural path.

<a id="member-383f649f913a6d9d"></a>

### Id

The stable programmatic code.

<a id="member-fbcd85d31b41220b"></a>

### Message

A diagnostic message without document values.

<a id="member-2d412dc52aac30ec"></a>

### Path

An optional structural index path, such as pages[0].blocks[1].

<a id="member-75d84ee1df4b91e2"></a>

### Severity

The observation's severity.

<a id="member-2feb69ac596969c9"></a>

### Stage

The detection stage.

<details>
<summary>Public signatures</summary>

```text
Method Boolean Equals(PdfBuildEngine.PdfDiagnostic)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfDiagnostic, PdfBuildEngine.PdfDiagnostic)
Method Boolean op_Inequality(PdfBuildEngine.PdfDiagnostic, PdfBuildEngine.PdfDiagnostic)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfDiagnostic <Clone>$()
Method System.String ToString()
Property PdfBuildEngine.PdfDiagnosticSeverity Severity
Property PdfBuildEngine.PdfDiagnosticStage Stage
Property System.String Id
Property System.String Message
Property System.String Path
```

</details>

<a id="type-pdfdiagnosticseverity"></a>

## PdfDiagnosticSeverity

The significance of a validation observation.

<a id="member-980db6c7462111ae"></a>

### Error

Validation rejected the input.

<a id="member-b628b40b790e4dbf"></a>

### HumanReview

A judgment about the document requires human review.

<a id="member-7a3f7f1bc93e8de5"></a>

### Warning

Rendering can proceed.

<details>
<summary>Public signatures</summary>

```text
Error = 2
HumanReview = 1
Warning = 0
```

</details>

<a id="type-pdfdiagnosticstage"></a>

## PdfDiagnosticStage

The stage that detected an observation.

<a id="member-754be9ad1bb5fa9f"></a>

### Assets

Asset resolution or decoding.

<a id="member-fdad8e87aea4a82e"></a>

### Definition

The document definition.

<a id="member-326f15976c59facc"></a>

### Layout

Layout and pagination.

<a id="member-ef652653814e964c"></a>

### Output

PDF staging and serialization.

<a id="member-1cb6386a096840d2"></a>

### Persistence

JSON or template processing.

<a id="member-054ced6a0e24d56e"></a>

### Semantics

Structure and reading order.

<a id="member-52a472368de01ae5"></a>

### Typography

Text and fonts.

<details>
<summary>Public signatures</summary>

```text
Assets = 1
Definition = 0
Layout = 3
Output = 5
Persistence = 6
Semantics = 4
Typography = 2
```

</details>

<a id="type-pdfengine"></a>

## PdfEngine

Creates PDF documents with immutable settings and independent per-render state.

<a id="member-95cced0fb1b24d4a"></a>

### constructor

Creates a reusable renderer with the selected settings.

<a id="member-596d362263610827"></a>

### InspectLayout

Resolves physical pages and placed elements using the same layout as rendering.

<a id="member-6b8317ee05be1d76"></a>

### Render

Renders a tagged PDF to an empty destination and leaves the destination open.

<a id="member-bd51b49797f661de"></a>

### RenderAsync

Renders a tagged PDF using asynchronous asset resolution and destination writes.

<a id="member-e7b965160d561128"></a>

### RenderRecorded

Renders with the saved settings and records the exact input and output identities.

<a id="member-ffe8ed7e209ce56a"></a>

### RenderRecorded

Binds and renders a saved template, recording template and input identities separately.

<a id="member-44ef9a47b4c2eee5"></a>

### Reproduce

Writes the exact recorded PDF if the supplied document, assets, settings and runtime match.

<a id="member-c323e6e766648203"></a>

### Reproduce

Writes the exact recorded PDF if the template, supplied data, assets, settings and runtime match.

<a id="member-a03489ace3533fae"></a>

### Validate

Validates the definition, placement, assets and staged output.

<a id="member-2d29678fd327147b"></a>

### Options

The immutable configuration of this renderer.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfEngineOptions, PdfBuildEngine.IPdfAssetResolver)
Method PdfBuildEngine.PdfLayoutResult InspectLayout(PdfBuildEngine.PdfDocument, System.Threading.CancellationToken)
Method PdfBuildEngine.PdfRecordedRender RenderRecorded(PdfBuildEngine.PdfSavedDocument, System.IO.Stream, System.Threading.CancellationToken)
Method PdfBuildEngine.PdfRecordedRender RenderRecorded(PdfBuildEngine.PdfSavedTemplate, PdfBuildEngine.PdfTemplateData, System.IO.Stream, System.Threading.CancellationToken)
Method PdfBuildEngine.PdfRecordedRender Reproduce(PdfBuildEngine.PdfSavedDocument, PdfBuildEngine.PdfReproductionRecord, System.IO.Stream, System.Threading.CancellationToken)
Method PdfBuildEngine.PdfRecordedRender Reproduce(PdfBuildEngine.PdfSavedTemplate, PdfBuildEngine.PdfTemplateData, PdfBuildEngine.PdfReproductionRecord, System.IO.Stream, System.Threading.CancellationToken)
Method PdfBuildEngine.PdfRenderResult Render(PdfBuildEngine.PdfDocument, System.IO.Stream, System.Threading.CancellationToken)
Method System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfDiagnostic] Validate(PdfBuildEngine.PdfDocument, System.Threading.CancellationToken)
Method System.Threading.Tasks.ValueTask`1[PdfBuildEngine.PdfRenderResult] RenderAsync(PdfBuildEngine.PdfDocument, System.IO.Stream, System.Threading.CancellationToken)
Property PdfBuildEngine.PdfEngineOptions Options
```

</details>

<a id="type-pdfengineoptions"></a>

## PdfEngineOptions

Immutable output settings, limits and ordered fallback font identifiers.

<a id="member-cce3235d3468d876"></a>

### constructor

Creates settings and snapshots the supplied fallback sequence.

<a id="member-3c3020229740dca6"></a>

### CompressStreams

Whether to compress suitable streams.

<a id="member-b123ebda0540caa4"></a>

### DefaultStyle

Style properties that apply before document and element overrides.

<a id="member-b277bc137351e728"></a>

### FallbackFonts

Ordered fallback font asset identifiers.

<a id="member-7efb9b4a1e43aea3"></a>

### Limits

Configured per-operation limits.

<a id="member-96a62128076877b4"></a>

### Version

The file version to emit.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfVersion, Boolean, PdfBuildEngine.PdfLimits, System.Collections.Generic.IEnumerable`1[System.String], PdfBuildEngine.PdfStyle)
Property Boolean CompressStreams
Property PdfBuildEngine.PdfLimits Limits
Property PdfBuildEngine.PdfStyle DefaultStyle
Property PdfBuildEngine.PdfVersion Version
Property System.Collections.Immutable.ImmutableArray`1[System.String] FallbackFonts
```

</details>

<a id="type-pdfimageformat"></a>

## PdfImageFormat

The encoding of a caller-supplied image asset.

<a id="member-9b1cddcd960158bd"></a>

### Jpeg

An eight-bit baseline JPEG in grayscale or three-component color with dimensions in the frame header.

<a id="member-bf10a8debbe5a84e"></a>

### Png

A non-interlaced eight-bit RGB or RGBA PNG.

<a id="member-18561d82f3e7be62"></a>

### RawRgb

Packed RGB bytes, in top-to-bottom row order.

<a id="member-b656bf5f5901d15d"></a>

### RawRgba

Packed unassociated RGBA bytes, in top-to-bottom row order.

<details>
<summary>Public signatures</summary>

```text
Jpeg = 0
Png = 1
RawRgb = 2
RawRgba = 3
```

</details>

<a id="type-pdflayoutitem"></a>

## PdfLayoutItem

A resolved box within a physical page.

- `PageIndex` — Zero-based physical page index.
- `Bounds` — The allocated top-left-origin box.
- `Style` — The resolved style for this fragment.
- `DrawingOrder` — The fragment's order on the page.
- `ElementId` — The definition element shared across fragments.

<a id="member-dcafcffed00f9ed1"></a>

### constructor

A resolved box within a physical page.

- `PageIndex` — Zero-based physical page index.
- `Bounds` — The allocated top-left-origin box.
- `Style` — The resolved style for this fragment.
- `DrawingOrder` — The fragment's order on the page.
- `ElementId` — The definition element shared across fragments.

<a id="member-806a6472c995cab3"></a>

### Bounds

The allocated top-left-origin box.

<a id="member-d2779d224a9da48a"></a>

### DrawingOrder

The fragment's order on the page.

<a id="member-af018c4f9a43cc9d"></a>

### ElementId

The definition element shared across fragments.

<a id="member-b82da9ce6578b05a"></a>

### PageIndex

Zero-based physical page index.

<a id="member-81942909fe089b2f"></a>

### Style

The resolved style for this fragment.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(Int32, PdfBuildEngine.PdfBox, PdfBuildEngine.PdfStyle, Int32, System.String)
Method Boolean Equals(PdfBuildEngine.PdfLayoutItem)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfLayoutItem, PdfBuildEngine.PdfLayoutItem)
Method Boolean op_Inequality(PdfBuildEngine.PdfLayoutItem, PdfBuildEngine.PdfLayoutItem)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfLayoutItem <Clone>$()
Method System.String ToString()
Method Void Deconstruct(Int32 ByRef, PdfBuildEngine.PdfBox ByRef, PdfBuildEngine.PdfStyle ByRef, Int32 ByRef, System.String ByRef)
Property Int32 DrawingOrder
Property Int32 PageIndex
Property PdfBuildEngine.PdfBox Bounds
Property PdfBuildEngine.PdfStyle Style
Property System.String ElementId
```

</details>

<a id="type-pdflayoutresult"></a>

## PdfLayoutResult

The physical pages, placements and diagnostics produced during layout.

- `Pages` — Resolved physical page sizes in order.
- `Items` — Resolved placements and fragments.
- `Diagnostics` — Diagnostics including any overflow evidence.

<a id="member-cfa01dcaacdd822e"></a>

### constructor

The physical pages, placements and diagnostics produced during layout.

- `Pages` — Resolved physical page sizes in order.
- `Items` — Resolved placements and fragments.
- `Diagnostics` — Diagnostics including any overflow evidence.

<a id="member-cd693fe7fa31edcd"></a>

### Diagnostics

Diagnostics including any overflow evidence.

<a id="member-8aae9e2bbfac06ce"></a>

### Items

Resolved placements and fragments.

<a id="member-59d786af077a2cb2"></a>

### Pages

Resolved physical page sizes in order.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfPageSize], System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfLayoutItem], System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfDiagnostic])
Method Boolean Equals(PdfBuildEngine.PdfLayoutResult)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfLayoutResult, PdfBuildEngine.PdfLayoutResult)
Method Boolean op_Inequality(PdfBuildEngine.PdfLayoutResult, PdfBuildEngine.PdfLayoutResult)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfLayoutResult <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfPageSize] ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfLayoutItem] ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfDiagnostic] ByRef)
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfDiagnostic] Diagnostics
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfLayoutItem] Items
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfPageSize] Pages
```

</details>

<a id="type-pdflimits"></a>

## PdfLimits

Positive per-operation bounds for input and generated documents.

<a id="member-6fa2c7482f7f1efb"></a>

### MaxAssetBytes

Maximum encoded bytes per asset.

<a id="member-a80d88afdc371f73"></a>

### MaxDecodedImageBytes

Maximum aggregate decoded image bytes.

<a id="member-957fa012179ca633"></a>

### MaxDepth

Maximum authored block depth or JSON container depth. Values above 256 use 256.

Top-level blocks count as one. JSON counts its own containers independently.

<a id="member-54013f53b86363b7"></a>

### MaxJsonBytes

Maximum JSON bytes.

<a id="member-9b82a2189326114e"></a>

### MaxOperations

Maximum drawing operations and work in several rendering, layout and template passes.

<a id="member-77d2b4d385470499"></a>

### MaxPages

Maximum pages per document.

<a id="member-81d9f212dc3d00ff"></a>

### MaxPaginationPasses

Maximum page-count passes for each pagination strategy.

<a id="member-9baa400348169ca1"></a>

### MaxPdfBytes

Maximum bytes staged for an output PDF.

<a id="member-7bb996e93bbf2119"></a>

### MaxPixelsPerImage

Maximum pixels per image.

<a id="member-f5c3dac0f4a3e9cc"></a>

### MaxTotalAssetBytes

Maximum aggregate encoded bytes for a render.

<a id="member-55fd7c31ca900c76"></a>

### MaxVectorTerms

Maximum total path steps and dash lengths per rendered document.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor()
Method Boolean Equals(PdfBuildEngine.PdfLimits)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfLimits, PdfBuildEngine.PdfLimits)
Method Boolean op_Inequality(PdfBuildEngine.PdfLimits, PdfBuildEngine.PdfLimits)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfLimits <Clone>$()
Method System.String ToString()
Property Int32 MaxAssetBytes
Property Int32 MaxDecodedImageBytes
Property Int32 MaxDepth
Property Int32 MaxJsonBytes
Property Int32 MaxOperations
Property Int32 MaxPages
Property Int32 MaxPaginationPasses
Property Int32 MaxPdfBytes
Property Int32 MaxPixelsPerImage
Property Int32 MaxTotalAssetBytes
Property Int32 MaxVectorTerms
```

</details>

<a id="type-pdfrenderresult"></a>

## PdfRenderResult

The outcome of rendering into a caller's stream.

- `Succeeded` — Whether the PDF was written successfully.
- `PageCount` — The number of pages in a successful output.
- `BytesWritten` — The number of bytes in a successful output.
- `Diagnostics` — Structured observations made during rendering.

<a id="member-c979d55d2d241e71"></a>

### constructor

The outcome of rendering into a caller's stream.

- `Succeeded` — Whether the PDF was written successfully.
- `PageCount` — The number of pages in a successful output.
- `BytesWritten` — The number of bytes in a successful output.
- `Diagnostics` — Structured observations made during rendering.

<a id="member-532ccc4cf0db9cbe"></a>

### BytesWritten

The number of bytes in a successful output.

<a id="member-f4563f1aad2886be"></a>

### Diagnostics

Structured observations made during rendering.

<a id="member-68463fb4fa1e48f9"></a>

### PageCount

The number of pages in a successful output.

<a id="member-ea5b9b3d559fb3b3"></a>

### Succeeded

Whether the PDF was written successfully.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(Boolean, Int32, Int64, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfDiagnostic])
Method Boolean Equals(PdfBuildEngine.PdfRenderResult)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfRenderResult, PdfBuildEngine.PdfRenderResult)
Method Boolean op_Inequality(PdfBuildEngine.PdfRenderResult, PdfBuildEngine.PdfRenderResult)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfRenderResult <Clone>$()
Method System.String ToString()
Method Void Deconstruct(Boolean ByRef, Int32 ByRef, Int64 ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfDiagnostic] ByRef)
Property Boolean Succeeded
Property Int32 PageCount
Property Int64 BytesWritten
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfDiagnostic] Diagnostics
```

</details>

<a id="type-pdfversion"></a>

## PdfVersion

File versions supported by the PDF writer.

<a id="member-8455639f29398b2d"></a>

### Pdf17

PDF 1.7.

<a id="member-bc5bc0a7159a964e"></a>

### Pdf20

PDF 2.0.

<details>
<summary>Public signatures</summary>

```text
Pdf17 = 0
Pdf20 = 1
```

</details>
