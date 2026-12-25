# Document composition

[API reference index](README.md)

<a id="type-pdfartifact"></a>

## PdfArtifact

A decorative vector drawing omitted from logical reading order.

- `Id` — The identifier.
- `Path` — The vector drawing in local coordinates.

<a id="member-9f70e57623023a11"></a>

### constructor

A decorative vector drawing omitted from logical reading order.

- `Id` — The identifier.
- `Path` — The vector drawing in local coordinates.

<a id="member-6eddbff1f1dfce41"></a>

### Path

The vector drawing in local coordinates.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, PdfBuildEngine.PdfVectorPath)
Method Boolean Equals(PdfBuildEngine.PdfArtifact)
Method Boolean Equals(PdfBuildEngine.PdfBlock)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfArtifact, PdfBuildEngine.PdfArtifact)
Method Boolean op_Inequality(PdfBuildEngine.PdfArtifact, PdfBuildEngine.PdfArtifact)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfArtifact <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, PdfBuildEngine.PdfVectorPath ByRef)
Property PdfBuildEngine.PdfVectorPath Path
```

</details>

<a id="type-pdfblock"></a>

## PdfBlock

Content with a logical identifier for ordering and links.

- `Id` — An identifier unique throughout the document.

<a id="member-541067d6860b33b1"></a>

### constructor

Content with a logical identifier for ordering and links.

- `Id` — An identifier unique throughout the document.

<a id="member-e344dcc1ce6fb603"></a>

### Id

An identifier unique throughout the document.

<a id="member-75b1151b6b117cff"></a>

### Style

Properties which override the resolved style.

<a id="member-fef1713e00230e2e"></a>

### StyleName

An optional named style from the document theme.

<details>
<summary>Public signatures</summary>

```text
Method Boolean Equals(PdfBuildEngine.PdfBlock)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfBlock, PdfBuildEngine.PdfBlock)
Method Boolean op_Inequality(PdfBuildEngine.PdfBlock, PdfBuildEngine.PdfBlock)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfBlock <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef)
Property PdfBuildEngine.PdfStyle Style
Property System.String Id
Property System.String StyleName
```

</details>

<a id="type-pdfbox"></a>

## PdfBox

A top-left-origin rectangle in points.

- `X` — The horizontal position.
- `Y` — The vertical position.
- `Width` — The available width.
- `Height` — The available height.

<a id="member-3cc2bec4e475ac4d"></a>

### constructor

A top-left-origin rectangle in points.

- `X` — The horizontal position.
- `Y` — The vertical position.
- `Width` — The available width.
- `Height` — The available height.

<a id="member-14e00246349cc098"></a>

### Height

The available height.

<a id="member-fdbc02766f99667b"></a>

### Width

The available width.

<a id="member-e239315ae3e60a0b"></a>

### X

The horizontal position.

<a id="member-ed3e3ae2aa1f95f8"></a>

### Y

The vertical position.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(Double, Double, Double, Double)
Method Boolean Equals(PdfBuildEngine.PdfBox)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfBox, PdfBuildEngine.PdfBox)
Method Boolean op_Inequality(PdfBuildEngine.PdfBox, PdfBuildEngine.PdfBox)
Method Int32 GetHashCode()
Method System.String ToString()
Method Void Deconstruct(Double ByRef, Double ByRef, Double ByRef, Double ByRef)
Property Double Height
Property Double Width
Property Double X
Property Double Y
```

</details>

<a id="type-pdfchart"></a>

## PdfChart

A native vector chart with an associated tagged table.

- `Id` — A document element identifier.
- `Kind` — The type of chart.
- `Title` — A visible chart title.
- `Alternative` — A description that conveys the chart's purpose.
- `Categories` — The categories in display order.
- `Series` — The series and their values.
- `Unit` — An optional unit of measure.
- `Culture` — A runtime-supported specific culture for numeric formatting.
- `AxisMinimum` — An optional minimum for the linear scale.
- `AxisMaximum` — An optional maximum for the linear scale.
- `Caption` — An optional visible caption below the plot.
- `FlowHeight` — The figure height in points before allocating its table.

<a id="member-d5bef5201049c7d7"></a>

### constructor

A native vector chart with an associated tagged table.

- `Id` — A document element identifier.
- `Kind` — The type of chart.
- `Title` — A visible chart title.
- `Alternative` — A description that conveys the chart's purpose.
- `Categories` — The categories in display order.
- `Series` — The series and their values.
- `Unit` — An optional unit of measure.
- `Culture` — A runtime-supported specific culture for numeric formatting.
- `AxisMinimum` — An optional minimum for the linear scale.
- `AxisMaximum` — An optional maximum for the linear scale.
- `Caption` — An optional visible caption below the plot.
- `FlowHeight` — The figure height in points before allocating its table.

<a id="member-efcfbfd3dbc9c0c8"></a>

### Equals

Compares the chart definition and the exact readings used by its data table.

<a id="member-d671d8d366265ddd"></a>

### GetHashCode

See the inherited member contract.

<a id="member-afdbefae064dd3b2"></a>

### Alternative

A description that conveys the chart's purpose.

<a id="member-e2adb5cd653b7cc2"></a>

### AxisMaximum

An optional maximum for the linear scale.

<a id="member-b30626df87df369c"></a>

### AxisMinimum

An optional minimum for the linear scale.

<a id="member-faa797a149fe6ee4"></a>

### Caption

An optional visible caption below the plot.

<a id="member-281afbbc646e76af"></a>

### Categories

The categories in display order.

<a id="member-8c03e370c4c4301e"></a>

### CategoryHeading

Overrides the first column heading in the chart's associated table.

<a id="member-7786de2015fde317"></a>

### CategoryHeadingLanguage

Supplies a BCP 47 language tag for the custom category heading.

<a id="member-0052888bb4a625c3"></a>

### Culture

A runtime-supported specific culture for numeric formatting.

<a id="member-566ee9e6a91232b6"></a>

### FlowHeight

The figure height in points before allocating its table.

<a id="member-cb0c4355ff1c82e6"></a>

### Kind

The type of chart.

<a id="member-47f9b8bdbd720b2a"></a>

### Series

The series and their values.

<a id="member-381308201b299048"></a>

### Title

A visible chart title.

<a id="member-353315f9a444c885"></a>

### Unit

An optional unit of measure.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, PdfBuildEngine.PdfChartKind, System.String, System.String, System.Collections.Immutable.ImmutableArray`1[System.String], System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfChartSeries], System.String, System.String, System.Nullable`1[System.Double], System.Nullable`1[System.Double], System.String, Double)
Method Boolean Equals(PdfBuildEngine.PdfBlock)
Method Boolean Equals(PdfBuildEngine.PdfChart)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfChart, PdfBuildEngine.PdfChart)
Method Boolean op_Inequality(PdfBuildEngine.PdfChart, PdfBuildEngine.PdfChart)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfChart <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, PdfBuildEngine.PdfChartKind ByRef, System.String ByRef, System.String ByRef, System.Collections.Immutable.ImmutableArray`1[System.String] ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfChartSeries] ByRef, System.String ByRef, System.String ByRef, System.Nullable`1[System.Double] ByRef, System.Nullable`1[System.Double] ByRef, System.String ByRef, Double ByRef)
Property Double FlowHeight
Property PdfBuildEngine.PdfChartKind Kind
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfChartSeries] Series
Property System.Collections.Immutable.ImmutableArray`1[System.String] Categories
Property System.Nullable`1[System.Double] AxisMaximum
Property System.Nullable`1[System.Double] AxisMinimum
Property System.String Alternative
Property System.String Caption
Property System.String CategoryHeading
Property System.String CategoryHeadingLanguage
Property System.String Culture
Property System.String Title
Property System.String Unit
```

</details>

<a id="type-pdfchartkind"></a>

## PdfChartKind

A native categorical chart shape.

<a id="member-fb1f4a6227f9c422"></a>

### Bar

Grouped vertical bars.

<a id="member-e0b0867fa46e101f"></a>

### Line

Connected points in category order.

<details>
<summary>Public signatures</summary>

```text
Bar = 0
Line = 1
```

</details>

<a id="type-pdfchartseries"></a>

## PdfChartSeries

A named set of values, one for each category.

- `Name` — The visible series label.
- `Values` — Finite values in category order.

<a id="member-7f6fd7ae51e8ebae"></a>

### constructor

A named set of values, one for each category.

- `Name` — The visible series label.
- `Values` — Finite values in category order.

<a id="member-ed6340c961bea8a9"></a>

### Name

The visible series label.

<a id="member-76ec3413ef9df1fb"></a>

### Values

Finite values in category order.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.Collections.Immutable.ImmutableArray`1[System.Double])
Method Boolean Equals(PdfBuildEngine.PdfChartSeries)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfChartSeries, PdfBuildEngine.PdfChartSeries)
Method Boolean op_Inequality(PdfBuildEngine.PdfChartSeries, PdfBuildEngine.PdfChartSeries)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfChartSeries <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.Collections.Immutable.ImmutableArray`1[System.Double] ByRef)
Property System.Collections.Immutable.ImmutableArray`1[System.Double] Values
Property System.String Name
```

</details>

<a id="type-pdfcolor"></a>

## PdfColor

An eight-bit RGB color.

- `Red` — The red channel.
- `Green` — The green channel.
- `Blue` — The blue channel.

<a id="member-fc281ad3bfb10ef7"></a>

### constructor

An eight-bit RGB color.

- `Red` — The red channel.
- `Green` — The green channel.
- `Blue` — The blue channel.

<a id="member-6cdd46702f522b7f"></a>

### Blue

The blue channel.

<a id="member-6ca2c336ca67b47d"></a>

### Green

The green channel.

<a id="member-18a6f472c633faa5"></a>

### Red

The red channel.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(Byte, Byte, Byte)
Method Boolean Equals(PdfBuildEngine.PdfColor)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfColor, PdfBuildEngine.PdfColor)
Method Boolean op_Inequality(PdfBuildEngine.PdfColor, PdfBuildEngine.PdfColor)
Method Int32 GetHashCode()
Method System.String ToString()
Method Void Deconstruct(Byte ByRef, Byte ByRef, Byte ByRef)
Property Byte Blue
Property Byte Green
Property Byte Red
```

</details>

<a id="type-pdfcolumn"></a>

## PdfColumn

A relative or fixed horizontal allocation.

- `Value` — Positive points or an allocation weight.
- `IsProportional` — Whether the value is a weight.

<a id="member-ed5fdfd50578d84a"></a>

### constructor

A relative or fixed horizontal allocation.

- `Value` — Positive points or an allocation weight.
- `IsProportional` — Whether the value is a weight.

<a id="member-2e6c14816386dadc"></a>

### Fixed

Allocates an exact number of points.

<a id="member-17379eebb92fd196"></a>

### Weight

Allocates a proportion of the remaining width.

<a id="member-6d06ff72caf698b8"></a>

### Alignment

Alignment of this table column's header and cells. Inherits the table style when omitted.

<a id="member-b3884384fffa533d"></a>

### IsProportional

Whether the value is a weight.

<a id="member-078ed5f2e12bf171"></a>

### Value

Positive points or an allocation weight.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(Double, Boolean)
Method Boolean Equals(PdfBuildEngine.PdfColumn)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfColumn, PdfBuildEngine.PdfColumn)
Method Boolean op_Inequality(PdfBuildEngine.PdfColumn, PdfBuildEngine.PdfColumn)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfColumn Fixed(Double)
Method PdfBuildEngine.PdfColumn Weight(Double)
Method System.String ToString()
Method Void Deconstruct(Double ByRef, Boolean ByRef)
Property Boolean IsProportional
Property Double Value
Property System.Nullable`1[PdfBuildEngine.PdfTextAlignment] Alignment
```

</details>

<a id="type-pdfdocument"></a>

## PdfDocument

An immutable tagged document definition.

- `Title` — The document title.
- `Language` — The document language as a BCP 47 tag.
- `Font` — The logical identifier of the primary TrueType font.
- `Pages` — The source pages in file order.
- `Theme` — Optional document style defaults and named styles.

<a id="member-ae4d4353a6d3820a"></a>

### constructor

An immutable tagged document definition.

- `Title` — The document title.
- `Language` — The document language as a BCP 47 tag.
- `Font` — The logical identifier of the primary TrueType font.
- `Pages` — The source pages in file order.
- `Theme` — Optional document style defaults and named styles.

<a id="member-3b9620110454cf96"></a>

### Create

Builds an immutable document through the fluent API.

<a id="member-ed2c713679f2a858"></a>

### Font

The logical identifier of the primary TrueType font.

<a id="member-dd5b1ee751ec84ec"></a>

### Language

The document language as a BCP 47 tag.

<a id="member-489e3cb23878867d"></a>

### Pages

The source pages in file order.

<a id="member-b76233082a449504"></a>

### Theme

Optional document style defaults and named styles.

<a id="member-c041972c34fc032d"></a>

### Title

The document title.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.String, System.String, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfPage], PdfBuildEngine.PdfTheme)
Method Boolean Equals(PdfBuildEngine.PdfDocument)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfDocument, PdfBuildEngine.PdfDocument)
Method Boolean op_Inequality(PdfBuildEngine.PdfDocument, PdfBuildEngine.PdfDocument)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfDocument <Clone>$()
Method PdfBuildEngine.PdfDocument Create(System.String, System.String, System.String, System.Action`1[PdfBuildEngine.PdfDocumentBuilder])
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.String ByRef, System.String ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfPage] ByRef, PdfBuildEngine.PdfTheme ByRef)
Property PdfBuildEngine.PdfTheme Theme
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfPage] Pages
Property System.String Font
Property System.String Language
Property System.String Title
```

</details>

<a id="type-pdfdocumentbuilder"></a>

## PdfDocumentBuilder

Collects pages while constructing an immutable document.

<a id="member-0a0a37a6d82c71d5"></a>

### Page

Adds a fixed page.

<a id="member-628980546427bce3"></a>

### Theme

Sets the theme for the constructed document.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor()
Method PdfBuildEngine.PdfDocumentBuilder Page(PdfBuildEngine.PdfPageSize, System.Action`1[PdfBuildEngine.PdfPageBuilder])
Method PdfBuildEngine.PdfDocumentBuilder Theme(PdfBuildEngine.PdfTheme)
```

</details>

<a id="type-pdffigure"></a>

## PdfFigure

A meaningful vector figure.

- `Id` — The identifier.
- `Path` — The vector drawing in local coordinates.
- `Alternative` — Text describing the figure's purpose.
- `Caption` — An optional visible caption.

<a id="member-bdb9dadded61ceeb"></a>

### constructor

A meaningful vector figure.

- `Id` — The identifier.
- `Path` — The vector drawing in local coordinates.
- `Alternative` — Text describing the figure's purpose.
- `Caption` — An optional visible caption.

<a id="member-1a8965af67ad369f"></a>

### Alternative

Text describing the figure's purpose.

<a id="member-4b18c0a1b2fa368d"></a>

### Caption

An optional visible caption.

<a id="member-4991d045f234f31c"></a>

### Path

The vector drawing in local coordinates.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, PdfBuildEngine.PdfVectorPath, System.String, System.String)
Method Boolean Equals(PdfBuildEngine.PdfBlock)
Method Boolean Equals(PdfBuildEngine.PdfFigure)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfFigure, PdfBuildEngine.PdfFigure)
Method Boolean op_Inequality(PdfBuildEngine.PdfFigure, PdfBuildEngine.PdfFigure)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfFigure <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, PdfBuildEngine.PdfVectorPath ByRef, System.String ByRef, System.String ByRef)
Property PdfBuildEngine.PdfVectorPath Path
Property System.String Alternative
Property System.String Caption
```

</details>

<a id="type-pdfheading"></a>

## PdfHeading

A heading with an explicit logical level.

- `Id` — The identifier.
- `Level` — The heading level from 1 to 6.
- `Text` — The heading text.

<a id="member-38dc0a179a7358a7"></a>

### constructor

A heading with an explicit logical level.

- `Id` — The identifier.
- `Level` — The heading level from 1 to 6.
- `Text` — The heading text.

<a id="member-ef1c228de9a985c7"></a>

### Level

The heading level from 1 to 6.

<a id="member-917310d9b7e87cae"></a>

### Text

The visible heading text.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, Int32, System.String)
Method Boolean Equals(PdfBuildEngine.PdfBlock)
Method Boolean Equals(PdfBuildEngine.PdfHeading)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfHeading, PdfBuildEngine.PdfHeading)
Method Boolean op_Inequality(PdfBuildEngine.PdfHeading, PdfBuildEngine.PdfHeading)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfHeading <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, Int32 ByRef, System.String ByRef)
Property Int32 Level
Property System.String Text
```

</details>

<a id="type-pdfimage"></a>

## PdfImage

A figure with an image resolved from an explicitly supplied asset.

- `Id` — A document element identifier.
- `Asset` — The logical image asset identifier.
- `Format` — The source encoding.
- `Alternative` — Text conveying the meaningful information in the image.
- `Caption` — Optional visible text associated with the image.
- `Width` — The pixel width for raw images. Encoded images declare their own width.
- `Height` — The pixel height for raw images. Encoded images declare their own height.
- `FlowHeight` — The preferred height in points for the image in a flowing block.
- `IsDecorative` — Whether the image is purely decorative and excluded from reading order.

<a id="member-8e97f0790c2e5136"></a>

### constructor

A figure with an image resolved from an explicitly supplied asset.

- `Id` — A document element identifier.
- `Asset` — The logical image asset identifier.
- `Format` — The source encoding.
- `Alternative` — Text conveying the meaningful information in the image.
- `Caption` — Optional visible text associated with the image.
- `Width` — The pixel width for raw images. Encoded images declare their own width.
- `Height` — The pixel height for raw images. Encoded images declare their own height.
- `FlowHeight` — The preferred height in points for the image in a flowing block.
- `IsDecorative` — Whether the image is purely decorative and excluded from reading order.

<a id="member-72623ea4f08f2803"></a>

### Alternative

Text conveying the meaningful information in the image.

<a id="member-58b6fa8e4630c486"></a>

### Asset

The logical image asset identifier.

<a id="member-719697aee7576f1e"></a>

### Caption

Optional visible text associated with the image.

<a id="member-b0ea8bd0af7282d3"></a>

### FlowHeight

The preferred height in points for the image in a flowing block.

<a id="member-5bfca0804ab71f63"></a>

### Format

The source encoding.

<a id="member-f78496311cec0494"></a>

### Height

The pixel height for raw images. Encoded images declare their own height.

<a id="member-635f163a0b4170db"></a>

### IsDecorative

Whether the image is purely decorative and excluded from reading order.

<a id="member-49c62f03192bc3be"></a>

### Width

The pixel width for raw images. Encoded images declare their own width.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.String, PdfBuildEngine.PdfImageFormat, System.String, System.String, Int32, Int32, Double, Boolean)
Method Boolean Equals(PdfBuildEngine.PdfBlock)
Method Boolean Equals(PdfBuildEngine.PdfImage)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfImage, PdfBuildEngine.PdfImage)
Method Boolean op_Inequality(PdfBuildEngine.PdfImage, PdfBuildEngine.PdfImage)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfImage <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.String ByRef, PdfBuildEngine.PdfImageFormat ByRef, System.String ByRef, System.String ByRef, Int32 ByRef, Int32 ByRef, Double ByRef, Boolean ByRef)
Property Boolean IsDecorative
Property Double FlowHeight
Property Int32 Height
Property Int32 Width
Property PdfBuildEngine.PdfImageFormat Format
Property System.String Alternative
Property System.String Asset
Property System.String Caption
```

</details>

<a id="type-pdfinsets"></a>

## PdfInsets

Insets in points.

<a id="member-61ab09c79b8caf17"></a>

### constructor

Sets the same inset on all sides.

<a id="member-e6f00adf64d7b9b3"></a>

### constructor

Insets in points.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(Double)
Constructor Void .ctor(Double, Double, Double, Double)
Method Boolean Equals(PdfBuildEngine.PdfInsets)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfInsets, PdfBuildEngine.PdfInsets)
Method Boolean op_Inequality(PdfBuildEngine.PdfInsets, PdfBuildEngine.PdfInsets)
Method Int32 GetHashCode()
Method System.String ToString()
Method Void Deconstruct(Double ByRef, Double ByRef, Double ByRef, Double ByRef)
Property Double Bottom
Property Double Left
Property Double Right
Property Double Top
```

</details>

<a id="type-pdflength"></a>

## PdfLength

Measures a signed distance in PDF points, with the origin at the top left.

<a id="member-0a60918cce60c9d6"></a>

### FromCentimetres

Measures a distance in centimetres.

<a id="member-2754a16335248bbb"></a>

### FromInches

Measures a distance in inches.

<a id="member-7ae1067c10c6a51f"></a>

### FromMillimetres

Measures a distance in millimetres.

<a id="member-04ad8dfc4ba510ac"></a>

### FromPoints

Measures a distance in points.

<a id="member-d4b8b2c5ad5cc236"></a>

### Points

The distance in points, at 72 points per inch.

<details>
<summary>Public signatures</summary>

```text
Method Boolean Equals(PdfBuildEngine.PdfLength)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfLength, PdfBuildEngine.PdfLength)
Method Boolean op_Inequality(PdfBuildEngine.PdfLength, PdfBuildEngine.PdfLength)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfLength FromCentimetres(Double)
Method PdfBuildEngine.PdfLength FromInches(Double)
Method PdfBuildEngine.PdfLength FromMillimetres(Double)
Method PdfBuildEngine.PdfLength FromPoints(Double)
Method System.String ToString()
Property Double Points
```

</details>

<a id="type-pdflink"></a>

## PdfLink

A visible link with an element identifier or absolute HTTPS destination.

- `Id` — The identifier.
- `Text` — Visible link text.
- `Destination` — The target element identifier or HTTPS address.
- `IsExternal` — Whether the destination is an external address.

<a id="member-9a094f5097ae4faa"></a>

### constructor

A visible link with an element identifier or absolute HTTPS destination.

- `Id` — The identifier.
- `Text` — Visible link text.
- `Destination` — The target element identifier or HTTPS address.
- `IsExternal` — Whether the destination is an external address.

<a id="member-b3c7dd7c97519cb4"></a>

### Destination

The target element identifier or HTTPS address.

<a id="member-dadc49ec6487d2f7"></a>

### IsExternal

Whether the destination is an external address.

<a id="member-04066a2a823ac85b"></a>

### Text

Visible link text.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.String, System.String, Boolean)
Method Boolean Equals(PdfBuildEngine.PdfBlock)
Method Boolean Equals(PdfBuildEngine.PdfLink)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfLink, PdfBuildEngine.PdfLink)
Method Boolean op_Inequality(PdfBuildEngine.PdfLink, PdfBuildEngine.PdfLink)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfLink <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.String ByRef, System.String ByRef, Boolean ByRef)
Property Boolean IsExternal
Property System.String Destination
Property System.String Text
```

</details>

<a id="type-pdflist"></a>

## PdfList

A simple tagged list.

- `Id` — The identifier.
- `Items` — The items in order.
- `Numbering` — The scheme used by the visible labels.

<a id="member-697ff19aff9fd185"></a>

### constructor

A simple tagged list.

- `Id` — The identifier.
- `Items` — The items in order.
- `Numbering` — The scheme used by the visible labels.

<a id="member-1ca4e00ee81ac830"></a>

### Items

The items in order.

<a id="member-5558458f470cfdca"></a>

### Numbering

The scheme used by the visible labels.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfListItem], PdfBuildEngine.PdfListNumbering)
Method Boolean Equals(PdfBuildEngine.PdfBlock)
Method Boolean Equals(PdfBuildEngine.PdfList)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfList, PdfBuildEngine.PdfList)
Method Boolean op_Inequality(PdfBuildEngine.PdfList, PdfBuildEngine.PdfList)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfList <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfListItem] ByRef, PdfBuildEngine.PdfListNumbering ByRef)
Property PdfBuildEngine.PdfListNumbering Numbering
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfListItem] Items
```

</details>

<a id="type-pdflistitem"></a>

## PdfListItem

A list item with a visible label and body.

- `Label` — The visible marker or number.
- `Text` — The item body.

<a id="member-fea7edc1bfff0043"></a>

### constructor

A list item with a visible label and body.

- `Label` — The visible marker or number.
- `Text` — The item body.

<a id="member-31798ce80ce6ddd6"></a>

### Label

The visible marker or number.

<a id="member-269808f3ea77618c"></a>

### Text

The item body.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.String)
Method Boolean Equals(PdfBuildEngine.PdfListItem)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfListItem, PdfBuildEngine.PdfListItem)
Method Boolean op_Inequality(PdfBuildEngine.PdfListItem, PdfBuildEngine.PdfListItem)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfListItem <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.String ByRef)
Property System.String Label
Property System.String Text
```

</details>

<a id="type-pdflistnumbering"></a>

## PdfListNumbering

Numbering or marker schemes for tagged lists.

<a id="member-283d22e43b090996"></a>

### Circle

Unfilled circular markers.

<a id="member-1d954b2bef0331b3"></a>

### Decimal

Arabic numerals.

<a id="member-45fc720907c120b7"></a>

### Disc

Filled circular markers.

<a id="member-f8fc70ca83f23d9a"></a>

### LowerAlpha

Lowercase letters.

<a id="member-b32e50a990205d85"></a>

### LowerRoman

Lowercase Roman numerals.

<a id="member-0ef55bbfa22440d0"></a>

### Square

Square markers.

<a id="member-7b87521482043cc4"></a>

### UpperAlpha

Uppercase letters.

<a id="member-6382b17e8710a63f"></a>

### UpperRoman

Uppercase Roman numerals.

<details>
<summary>Public signatures</summary>

```text
Circle = 1
Decimal = 3
Disc = 0
LowerAlpha = 7
LowerRoman = 5
Square = 2
UpperAlpha = 6
UpperRoman = 4
```

</details>

<a id="type-pdfpage"></a>

## PdfPage

A page of positioned content.

- `Size` — The physical page size.
- `Content` — Content in painting order.
- `ReadingOrder` — An optional permutation of semantic sibling IDs from fixed and flowing content, including continuations.
- `Flow` — Optional content that may continue on new pages of this size.

<a id="member-0913a0c80764b22b"></a>

### constructor

A page of positioned content.

- `Size` — The physical page size.
- `Content` — Content in painting order.
- `ReadingOrder` — An optional permutation of semantic sibling IDs from fixed and flowing content, including continuations.
- `Flow` — Optional content that may continue on new pages of this size.

<a id="member-6ca67efce568ae04"></a>

### Content

Content in painting order.

<a id="member-0de550386797db6f"></a>

### Flow

Optional content that may continue on new pages of this size.

<a id="member-2fe6e7df762ddbe7"></a>

### Label

An optional viewer page label for the first physical page of this source page.

<a id="member-1f14ac47db568414"></a>

### ReadingOrder

An optional permutation of semantic sibling IDs from fixed and flowing content, including continuations.

<a id="member-49c9dd44ce4279ab"></a>

### Size

The physical page size.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfPageSize, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfPlacement], System.Collections.Immutable.ImmutableArray`1[System.String], PdfBuildEngine.PdfPageFlow)
Method Boolean Equals(PdfBuildEngine.PdfPage)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfPage, PdfBuildEngine.PdfPage)
Method Boolean op_Inequality(PdfBuildEngine.PdfPage, PdfBuildEngine.PdfPage)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfPage <Clone>$()
Method System.String ToString()
Method Void Deconstruct(PdfBuildEngine.PdfPageSize ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfPlacement] ByRef, System.Collections.Immutable.ImmutableArray`1[System.String] ByRef, PdfBuildEngine.PdfPageFlow ByRef)
Property PdfBuildEngine.PdfPageFlow Flow
Property PdfBuildEngine.PdfPageSize Size
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfPlacement] Content
Property System.Collections.Immutable.ImmutableArray`1[System.String] ReadingOrder
Property System.String Label
```

</details>

<a id="type-pdfpagebreak"></a>

## PdfPageBreak

Forces a new page in a flowing body.

- `Id` — The identifier.

<a id="member-24e8a0f2b6b72344"></a>

### constructor

Forces a new page in a flowing body.

- `Id` — The identifier.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String)
Method Boolean Equals(PdfBuildEngine.PdfBlock)
Method Boolean Equals(PdfBuildEngine.PdfPageBreak)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfPageBreak, PdfBuildEngine.PdfPageBreak)
Method Boolean op_Inequality(PdfBuildEngine.PdfPageBreak, PdfBuildEngine.PdfPageBreak)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfPageBreak <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef)
```

</details>

<a id="type-pdfpagebuilder"></a>

## PdfPageBuilder

Collects positioned blocks and a reading order.

<a id="member-6c0ded31d2b5c706"></a>

### Flow

Adds body content which continues on new pages when necessary.

<a id="member-86388a42b87c7138"></a>

### Label

Sets the viewer label for the first physical page.

<a id="member-7fda406a36e15822"></a>

### Place

Places a block and paints it after earlier placements.

<a id="member-b262e91200e3c36c"></a>

### ReadingOrder

Supplies the logical order of the page's semantic siblings.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor()
Method PdfBuildEngine.PdfPageBuilder Flow(PdfBuildEngine.PdfPageFlow)
Method PdfBuildEngine.PdfPageBuilder Label(System.String)
Method PdfBuildEngine.PdfPageBuilder Place(PdfBuildEngine.PdfBlock, PdfBuildEngine.PdfBox)
Method PdfBuildEngine.PdfPageBuilder ReadingOrder(System.String[])
```

</details>

<a id="type-pdfpageflow"></a>

## PdfPageFlow

Content and repeating decorations for a flowing page.

The repeating text supports {page} and {pages} for page numbering.

- `Content` — Body blocks in flow order.
- `Margins` — Page margins in points.
- `Header` — Optional artifact text displayed at the top.
- `Footer` — Optional artifact text displayed at the bottom.

<a id="member-212b7419e6f5c215"></a>

### constructor

Content and repeating decorations for a flowing page.

- `Content` — Body blocks in flow order.
- `Margins` — Page margins in points.
- `Header` — Optional artifact text displayed at the top.
- `Footer` — Optional artifact text displayed at the bottom.
The repeating text supports {page} and {pages} for page numbering.

<a id="member-a12b89c13132b373"></a>

### Content

Body blocks in flow order.

<a id="member-2c027990bed5007d"></a>

### Footer

Optional artifact text displayed at the bottom.

<a id="member-17cd64321b51fdac"></a>

### Header

Optional artifact text displayed at the top.

<a id="member-c5d2782f59f8a6ca"></a>

### Margins

Page margins in points.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfBlock], PdfBuildEngine.PdfInsets, System.String, System.String)
Method Boolean Equals(PdfBuildEngine.PdfPageFlow)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfPageFlow, PdfBuildEngine.PdfPageFlow)
Method Boolean op_Inequality(PdfBuildEngine.PdfPageFlow, PdfBuildEngine.PdfPageFlow)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfPageFlow <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfBlock] ByRef, PdfBuildEngine.PdfInsets ByRef, System.String ByRef, System.String ByRef)
Property PdfBuildEngine.PdfInsets Margins
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfBlock] Content
Property System.String Footer
Property System.String Header
```

</details>

<a id="type-pdfpagesize"></a>

## PdfPageSize

A document page size in points.

<a id="member-29eee571ea670e02"></a>

### constructor

Creates a page with positive width and height.

<a id="member-29800e19fa720bad"></a>

### Rotate

Swaps the width and height.

<a id="member-c95ba01261bd2692"></a>

### A4

A4, 210 mm by 297 mm.

<a id="member-919512e0250befc3"></a>

### Height

The height.

<a id="member-afcc994ec9a09f80"></a>

### Letter

US Letter, 8.5 in by 11 in.

<a id="member-b660a280d857e380"></a>

### Width

The width.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfLength, PdfBuildEngine.PdfLength)
Method Boolean Equals(PdfBuildEngine.PdfPageSize)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfPageSize, PdfBuildEngine.PdfPageSize)
Method Boolean op_Inequality(PdfBuildEngine.PdfPageSize, PdfBuildEngine.PdfPageSize)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfPageSize <Clone>$()
Method PdfBuildEngine.PdfPageSize Rotate()
Method System.String ToString()
Property PdfBuildEngine.PdfLength Height
Property PdfBuildEngine.PdfLength Width
Property PdfBuildEngine.PdfPageSize A4
Property PdfBuildEngine.PdfPageSize Letter
```

</details>

<a id="type-pdfparagraph"></a>

## PdfParagraph

A document paragraph.

- `Id` — The identifier.
- `Runs` — Runs in logical order.

<a id="member-26423f92ed942f48"></a>

### constructor

A document paragraph.

- `Id` — The identifier.
- `Runs` — Runs in logical order.

<a id="member-4fbefd8f49563e13"></a>

### constructor

Creates a paragraph with one text run.

<a id="member-c26e69da19cdf023"></a>

### Runs

Runs in logical order.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfRun])
Constructor Void .ctor(System.String, System.String)
Method Boolean Equals(PdfBuildEngine.PdfBlock)
Method Boolean Equals(PdfBuildEngine.PdfParagraph)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfParagraph, PdfBuildEngine.PdfParagraph)
Method Boolean op_Inequality(PdfBuildEngine.PdfParagraph, PdfBuildEngine.PdfParagraph)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfParagraph <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfRun] ByRef)
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfRun] Runs
```

</details>

<a id="type-pdfplacement"></a>

## PdfPlacement

Associates a block with a top-left-origin box in points.

- `Block` — The block to place.
- `Box` — The available bounds on the page.

<a id="member-226f184434d446b1"></a>

### constructor

Associates a block with a top-left-origin box in points.

- `Block` — The block to place.
- `Box` — The available bounds on the page.

<a id="member-df5a99d17556b958"></a>

### Block

The block to place.

<a id="member-103fc8603da1c625"></a>

### Box

The available bounds on the page.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfBlock, PdfBuildEngine.PdfBox)
Method Boolean Equals(PdfBuildEngine.PdfPlacement)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfPlacement, PdfBuildEngine.PdfPlacement)
Method Boolean op_Inequality(PdfBuildEngine.PdfPlacement, PdfBuildEngine.PdfPlacement)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfPlacement <Clone>$()
Method System.String ToString()
Method Void Deconstruct(PdfBuildEngine.PdfBlock ByRef, PdfBuildEngine.PdfBox ByRef)
Property PdfBuildEngine.PdfBlock Block
Property PdfBuildEngine.PdfBox Box
```

</details>

<a id="type-pdfpoint"></a>

## PdfPoint

A top-left-origin position in points.

- `X` — Horizontal coordinate.
- `Y` — Vertical coordinate.

<a id="member-2ebadb10dcd9673b"></a>

### constructor

A top-left-origin position in points.

- `X` — Horizontal coordinate.
- `Y` — Vertical coordinate.

<a id="member-e51bb5cf71277215"></a>

### X

Horizontal coordinate.

<a id="member-ad7c5f475f3c6e77"></a>

### Y

Vertical coordinate.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfLength, PdfBuildEngine.PdfLength)
Method Boolean Equals(PdfBuildEngine.PdfPoint)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfPoint, PdfBuildEngine.PdfPoint)
Method Boolean op_Inequality(PdfBuildEngine.PdfPoint, PdfBuildEngine.PdfPoint)
Method Int32 GetHashCode()
Method System.String ToString()
Method Void Deconstruct(PdfBuildEngine.PdfLength ByRef, PdfBuildEngine.PdfLength ByRef)
Property PdfBuildEngine.PdfLength X
Property PdfBuildEngine.PdfLength Y
```

</details>

<a id="type-pdfrow"></a>

## PdfRow

A horizontal row whose height is set by its largest cell.

- `Id` — The identifier.
- `Cells` — Cells in left-to-right order.

<a id="member-dff8225cd45fb489"></a>

### constructor

A horizontal row whose height is set by its largest cell.

- `Id` — The identifier.
- `Cells` — Cells in left-to-right order.

<a id="member-e5efae7b3c75c974"></a>

### Cells

Cells in left-to-right order.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfRowCell])
Method Boolean Equals(PdfBuildEngine.PdfBlock)
Method Boolean Equals(PdfBuildEngine.PdfRow)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfRow, PdfBuildEngine.PdfRow)
Method Boolean op_Inequality(PdfBuildEngine.PdfRow, PdfBuildEngine.PdfRow)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfRow <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfRowCell] ByRef)
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfRowCell] Cells
```

</details>

<a id="type-pdfrowcell"></a>

## PdfRowCell

One cell in a horizontal flow row.

- `Width` — The cell’s width allocation.
- `Content` — The child block.

<a id="member-3986b04e7286d137"></a>

### constructor

One cell in a horizontal flow row.

- `Width` — The cell’s width allocation.
- `Content` — The child block.

<a id="member-86db65aadc169faa"></a>

### Content

The child block.

<a id="member-4ceeb686799962c8"></a>

### Width

The cell’s width allocation.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfColumn, PdfBuildEngine.PdfBlock)
Method Boolean Equals(PdfBuildEngine.PdfRowCell)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfRowCell, PdfBuildEngine.PdfRowCell)
Method Boolean op_Inequality(PdfBuildEngine.PdfRowCell, PdfBuildEngine.PdfRowCell)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfRowCell <Clone>$()
Method System.String ToString()
Method Void Deconstruct(PdfBuildEngine.PdfColumn ByRef, PdfBuildEngine.PdfBlock ByRef)
Property PdfBuildEngine.PdfBlock Content
Property PdfBuildEngine.PdfColumn Width
```

</details>

<a id="type-pdfrun"></a>

## PdfRun

Text with an optional language override.

- `Text` — The original text sequence.
- `Language` — A BCP 47 language tag, or null to inherit.

<a id="member-aaf73bbb2f69ae54"></a>

### constructor

Text with an optional language override.

- `Text` — The original text sequence.
- `Language` — A BCP 47 language tag, or null to inherit.

<a id="member-3a19dfb364173de3"></a>

### Language

A BCP 47 language tag, or null to inherit.

<a id="member-9ccbda2064b6fd26"></a>

### Text

The original text sequence.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.String)
Method Boolean Equals(PdfBuildEngine.PdfRun)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfRun, PdfBuildEngine.PdfRun)
Method Boolean op_Inequality(PdfBuildEngine.PdfRun, PdfBuildEngine.PdfRun)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfRun <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.String ByRef)
Property System.String Language
Property System.String Text
```

</details>

<a id="type-pdfsection"></a>

## PdfSection

A semantic section with child placements relative to the section box.

- `Id` — The identifier.
- `Children` — The child placements in painting order.
- `ReadingOrder` — An optional permutation of semantic child identifiers.

<a id="member-77466ee3523e187f"></a>

### constructor

A semantic section with child placements relative to the section box.

- `Id` — The identifier.
- `Children` — The child placements in painting order.
- `ReadingOrder` — An optional permutation of semantic child identifiers.

<a id="member-7dc227c97865c3eb"></a>

### Children

The child placements in painting order.

<a id="member-1d18b9c193f74411"></a>

### ReadingOrder

An optional permutation of semantic child identifiers.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfPlacement], System.Collections.Immutable.ImmutableArray`1[System.String])
Method Boolean Equals(PdfBuildEngine.PdfBlock)
Method Boolean Equals(PdfBuildEngine.PdfSection)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfSection, PdfBuildEngine.PdfSection)
Method Boolean op_Inequality(PdfBuildEngine.PdfSection, PdfBuildEngine.PdfSection)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfSection <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfPlacement] ByRef, System.Collections.Immutable.ImmutableArray`1[System.String] ByRef)
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfPlacement] Children
Property System.Collections.Immutable.ImmutableArray`1[System.String] ReadingOrder
```

</details>

<a id="type-pdfstack"></a>

## PdfStack

A vertical stack that can be placed in an absolute box.

- `Id` — The identifier.
- `Content` — The children in flow order.
- `ReadingOrder` — An optional permutation of semantic siblings.

<a id="member-318c14ca001049f5"></a>

### constructor

A vertical stack that can be placed in an absolute box.

- `Id` — The identifier.
- `Content` — The children in flow order.
- `ReadingOrder` — An optional permutation of semantic siblings.

<a id="member-6ca53b5f10995ba9"></a>

### Content

The children in flow order.

<a id="member-1bc6807a9ea071db"></a>

### ReadingOrder

An optional permutation of semantic siblings.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfBlock], System.Collections.Immutable.ImmutableArray`1[System.String])
Method Boolean Equals(PdfBuildEngine.PdfBlock)
Method Boolean Equals(PdfBuildEngine.PdfStack)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfStack, PdfBuildEngine.PdfStack)
Method Boolean op_Inequality(PdfBuildEngine.PdfStack, PdfBuildEngine.PdfStack)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfStack <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfBlock] ByRef, System.Collections.Immutable.ImmutableArray`1[System.String] ByRef)
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfBlock] Content
Property System.Collections.Immutable.ImmutableArray`1[System.String] ReadingOrder
```

</details>

<a id="type-pdfstyle"></a>

## PdfStyle

Style properties that can be set independently at each precedence level.

<a id="member-cfe0bd9d72e5c91b"></a>

### Alignment

The alignment of each line.

<a id="member-58abcb48c529a88a"></a>

### BorderColor

Color of table borders.

<a id="member-1b0085063f269898"></a>

### BorderWidth

Table border thickness in points.

<a id="member-2885f3e19edb7814"></a>

### Font

The logical identifier of the primary font asset.

<a id="member-571035836b313931"></a>

### FontSize

The font size in points.

<a id="member-f18421427ce786e6"></a>

### LineSpacing

The ratio of line height to font size.

<a id="member-dc95f174769d6f21"></a>

### Padding

Insets inside the block or cell, in points.

<a id="member-2e745b921cd88849"></a>

### ParagraphSpacing

Vertical space after a flowing paragraph, in points.

<a id="member-9aa3829e1967a975"></a>

### TableFill

Solid table body-cell fill.

<a id="member-a4af798df13262e2"></a>

### TableHeaderFill

Solid table column-header fill.

<a id="member-484397f14209340e"></a>

### TextColor

The color of visible text.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor()
Method Boolean Equals(PdfBuildEngine.PdfStyle)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfStyle, PdfBuildEngine.PdfStyle)
Method Boolean op_Inequality(PdfBuildEngine.PdfStyle, PdfBuildEngine.PdfStyle)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfStyle <Clone>$()
Method System.String ToString()
Property System.Nullable`1[PdfBuildEngine.PdfColor] BorderColor
Property System.Nullable`1[PdfBuildEngine.PdfColor] TableFill
Property System.Nullable`1[PdfBuildEngine.PdfColor] TableHeaderFill
Property System.Nullable`1[PdfBuildEngine.PdfColor] TextColor
Property System.Nullable`1[PdfBuildEngine.PdfInsets] Padding
Property System.Nullable`1[PdfBuildEngine.PdfTextAlignment] Alignment
Property System.Nullable`1[System.Double] BorderWidth
Property System.Nullable`1[System.Double] FontSize
Property System.Nullable`1[System.Double] LineSpacing
Property System.Nullable`1[System.Double] ParagraphSpacing
Property System.String Font
```

</details>

<a id="type-pdftable"></a>

## PdfTable

A simple table with a single column-header row.

- `Id` — The identifier.
- `Headers` — Column headers in order.
- `Rows` — Data rows, each with one value per header.
- `Columns` — Optional column allocations, one per header.

<a id="member-83c92eb70877ae6d"></a>

### constructor

A simple table with a single column-header row.

- `Id` — The identifier.
- `Headers` — Column headers in order.
- `Rows` — Data rows, each with one value per header.
- `Columns` — Optional column allocations, one per header.

<a id="member-43eccddae4497073"></a>

### CellLanguages

Optional language overrides. Each cell can appear once. Unlisted cells inherit the document language.

<a id="member-87ce371f19160984"></a>

### Columns

Optional column allocations, one per header.

<a id="member-5a7ada61b25290d8"></a>

### Headers

Column headers in order.

<a id="member-040e5315a33a3f0c"></a>

### Rows

Data rows, each with one value per header.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.Collections.Immutable.ImmutableArray`1[System.String], System.Collections.Immutable.ImmutableArray`1[System.Collections.Immutable.ImmutableArray`1[System.String]], System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfColumn])
Method Boolean Equals(PdfBuildEngine.PdfBlock)
Method Boolean Equals(PdfBuildEngine.PdfTable)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTable, PdfBuildEngine.PdfTable)
Method Boolean op_Inequality(PdfBuildEngine.PdfTable, PdfBuildEngine.PdfTable)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTable <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.Collections.Immutable.ImmutableArray`1[System.String] ByRef, System.Collections.Immutable.ImmutableArray`1[System.Collections.Immutable.ImmutableArray`1[System.String]] ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfColumn] ByRef)
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfColumn] Columns
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfTableCellLanguage] CellLanguages
Property System.Collections.Immutable.ImmutableArray`1[System.Collections.Immutable.ImmutableArray`1[System.String]] Rows
Property System.Collections.Immutable.ImmutableArray`1[System.String] Headers
```

</details>

<a id="type-pdftablecelllanguage"></a>

## PdfTableCellLanguage

Assigns a language to a table cell for assistive technology.

- `Row` — Zero for the header row, one for the first data row, and so on.
- `Column` — The zero-based column index.
- `Language` — A well-formed BCP 47 language tag.

<a id="member-46e32e4873fdfe77"></a>

### constructor

Assigns a language to a table cell for assistive technology.

- `Row` — Zero for the header row, one for the first data row, and so on.
- `Column` — The zero-based column index.
- `Language` — A well-formed BCP 47 language tag.

<a id="member-c401cb976cc2c623"></a>

### Column

The zero-based column index.

<a id="member-17bd1ea751231780"></a>

### Language

A well-formed BCP 47 language tag.

<a id="member-76485f666b41fc7c"></a>

### Row

Zero for the header row, one for the first data row, and so on.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(Int32, Int32, System.String)
Method Boolean Equals(PdfBuildEngine.PdfTableCellLanguage)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTableCellLanguage, PdfBuildEngine.PdfTableCellLanguage)
Method Boolean op_Inequality(PdfBuildEngine.PdfTableCellLanguage, PdfBuildEngine.PdfTableCellLanguage)
Method Int32 GetHashCode()
Method System.String ToString()
Method Void Deconstruct(Int32 ByRef, Int32 ByRef, System.String ByRef)
Property Int32 Column
Property Int32 Row
Property System.String Language
```

</details>

<a id="type-pdftextalignment"></a>

## PdfTextAlignment

Alignment of a line within its available width.

<a id="member-60b95c25d6fd8a25"></a>

### Center

Centers the line.

<a id="member-0f4247f914dcaf6d"></a>

### Left

Aligns the line with the left edge.

<a id="member-1b2dc2a0bd01c9ff"></a>

### Right

Aligns the line with the right edge.

<details>
<summary>Public signatures</summary>

```text
Center = 1
Left = 0
Right = 2
```

</details>

<a id="type-pdftheme"></a>

## PdfTheme

Immutable defaults and role and named style maps.

<a id="member-57399e86b95fb4d6"></a>

### Defaults

Base properties within this document.

<a id="member-a89af9a21c669d04"></a>

### Named

Named styles selected by blocks.

<a id="member-b3686881e9393881"></a>

### Roles

Overrides keyed by standard structure role.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor()
Method Boolean Equals(PdfBuildEngine.PdfTheme)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTheme, PdfBuildEngine.PdfTheme)
Method Boolean op_Inequality(PdfBuildEngine.PdfTheme, PdfBuildEngine.PdfTheme)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTheme <Clone>$()
Method System.String ToString()
Property PdfBuildEngine.PdfStyle Defaults
Property System.Collections.Immutable.ImmutableDictionary`2[System.String,PdfBuildEngine.PdfStyle] Named
Property System.Collections.Immutable.ImmutableDictionary`2[System.String,PdfBuildEngine.PdfStyle] Roles
```

</details>

<a id="type-pdftransform"></a>

## PdfTransform

An affine transform in the path's top-left-origin coordinate system.

- `A` — The horizontal contribution to the transformed horizontal coordinate.
- `B` — The horizontal contribution to the transformed vertical coordinate.
- `C` — The vertical contribution to the transformed horizontal coordinate.
- `D` — The vertical contribution to the transformed vertical coordinate.
- `X` — The horizontal translation in points.
- `Y` — The vertical translation in points.

<a id="member-11a31e1ba9c8ab96"></a>

### constructor

An affine transform in the path's top-left-origin coordinate system.

- `A` — The horizontal contribution to the transformed horizontal coordinate.
- `B` — The horizontal contribution to the transformed vertical coordinate.
- `C` — The vertical contribution to the transformed horizontal coordinate.
- `D` — The vertical contribution to the transformed vertical coordinate.
- `X` — The horizontal translation in points.
- `Y` — The vertical translation in points.

<a id="member-f01980c059585806"></a>

### A

The horizontal contribution to the transformed horizontal coordinate.

<a id="member-3163a945be2a3fed"></a>

### B

The horizontal contribution to the transformed vertical coordinate.

<a id="member-45ae5413941ce9ee"></a>

### C

The vertical contribution to the transformed horizontal coordinate.

<a id="member-23eff058e583b7db"></a>

### D

The vertical contribution to the transformed vertical coordinate.

<a id="member-cae416673cc23505"></a>

### Identity

The identity transform.

<a id="member-f49fa392186c4baa"></a>

### X

The horizontal translation in points.

<a id="member-910cd2c80fa02659"></a>

### Y

The vertical translation in points.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(Double, Double, Double, Double, Double, Double)
Method Boolean Equals(PdfBuildEngine.PdfTransform)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTransform, PdfBuildEngine.PdfTransform)
Method Boolean op_Inequality(PdfBuildEngine.PdfTransform, PdfBuildEngine.PdfTransform)
Method Int32 GetHashCode()
Method System.String ToString()
Method Void Deconstruct(Double ByRef, Double ByRef, Double ByRef, Double ByRef, Double ByRef, Double ByRef)
Property Double A
Property Double B
Property Double C
Property Double D
Property Double X
Property Double Y
Property PdfBuildEngine.PdfTransform Identity
```

</details>

<a id="type-pdfvectoroperator"></a>

## PdfVectorOperator

A vector path operator.

<a id="member-495efe1e4d7db701"></a>

### Close

Closes the current subpath.

<a id="member-5e1d34c4fe7b2ced"></a>

### Cubic

Draws a cubic curve.

<a id="member-511e0700790e2e69"></a>

### Line

Draws a line.

<a id="member-992aeee472bc4433"></a>

### Move

Starts a subpath.

<details>
<summary>Public signatures</summary>

```text
Close = 3
Cubic = 2
Line = 1
Move = 0
```

</details>

<a id="type-pdfvectorpath"></a>

## PdfVectorPath

A vector path with a fill, a stroke, or both.

- `Steps` — The drawing commands in order.
- `Fill` — The optional fill color.
- `Stroke` — The optional stroke color.
- `StrokeWidth` — Stroke width in points.
- `Dashes` — Optional dash lengths in points.
- `Opacity` — Opacity from zero through one.
- `Transform` — An optional local transform applied inside the placement box.
- `Clip` — An optional rectangle in the path's untransformed coordinates.

<a id="member-cc8255bb62416405"></a>

### constructor

A vector path with a fill, a stroke, or both.

- `Steps` — The drawing commands in order.
- `Fill` — The optional fill color.
- `Stroke` — The optional stroke color.
- `StrokeWidth` — Stroke width in points.
- `Dashes` — Optional dash lengths in points.
- `Opacity` — Opacity from zero through one.
- `Transform` — An optional local transform applied inside the placement box.
- `Clip` — An optional rectangle in the path's untransformed coordinates.

<a id="member-4ed0435a26114bd9"></a>

### Clip

An optional rectangle in the path's untransformed coordinates.

<a id="member-476d206af3717bd2"></a>

### Dashes

Optional dash lengths in points.

<a id="member-6852167eed24b53f"></a>

### Fill

The optional fill color.

<a id="member-b889c9f26136daad"></a>

### Opacity

Opacity from zero through one.

<a id="member-3c511258150d7ab9"></a>

### Steps

The drawing commands in order.

<a id="member-3d53bbe96646b4e8"></a>

### Stroke

The optional stroke color.

<a id="member-b359be0ae7fc07c8"></a>

### StrokeWidth

Stroke width in points.

<a id="member-d5f0be64dc5c5239"></a>

### Transform

An optional local transform applied inside the placement box.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfVectorStep], System.Nullable`1[PdfBuildEngine.PdfColor], System.Nullable`1[PdfBuildEngine.PdfColor], Double, System.Collections.Immutable.ImmutableArray`1[System.Double], Double, System.Nullable`1[PdfBuildEngine.PdfTransform], System.Nullable`1[PdfBuildEngine.PdfBox])
Method Boolean Equals(PdfBuildEngine.PdfVectorPath)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfVectorPath, PdfBuildEngine.PdfVectorPath)
Method Boolean op_Inequality(PdfBuildEngine.PdfVectorPath, PdfBuildEngine.PdfVectorPath)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfVectorPath <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfVectorStep] ByRef, System.Nullable`1[PdfBuildEngine.PdfColor] ByRef, System.Nullable`1[PdfBuildEngine.PdfColor] ByRef, Double ByRef, System.Collections.Immutable.ImmutableArray`1[System.Double] ByRef, Double ByRef, System.Nullable`1[PdfBuildEngine.PdfTransform] ByRef, System.Nullable`1[PdfBuildEngine.PdfBox] ByRef)
Property Double Opacity
Property Double StrokeWidth
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfVectorStep] Steps
Property System.Collections.Immutable.ImmutableArray`1[System.Double] Dashes
Property System.Nullable`1[PdfBuildEngine.PdfBox] Clip
Property System.Nullable`1[PdfBuildEngine.PdfColor] Fill
Property System.Nullable`1[PdfBuildEngine.PdfColor] Stroke
Property System.Nullable`1[PdfBuildEngine.PdfTransform] Transform
```

</details>

<a id="type-pdfvectorstep"></a>

## PdfVectorStep

A path command in top-left-origin local coordinates.

- `Operator` — The path operator.
- `X` — The first horizontal coordinate.
- `Y` — The first vertical coordinate.
- `X2` — The second control point's horizontal coordinate for a cubic.
- `Y2` — The second control point's vertical coordinate for a cubic.
- `X3` — The end point's horizontal coordinate for a cubic.
- `Y3` — The end point's vertical coordinate for a cubic.

<a id="member-95b2a1d0d2975c5e"></a>

### constructor

A path command in top-left-origin local coordinates.

- `Operator` — The path operator.
- `X` — The first horizontal coordinate.
- `Y` — The first vertical coordinate.
- `X2` — The second control point's horizontal coordinate for a cubic.
- `Y2` — The second control point's vertical coordinate for a cubic.
- `X3` — The end point's horizontal coordinate for a cubic.
- `Y3` — The end point's vertical coordinate for a cubic.

<a id="member-bc0817200af5414f"></a>

### Close

Closes the current subpath.

<a id="member-b406948c9463f8c9"></a>

### Cubic

Draws a cubic curve using two control points and an end point.

<a id="member-bb75a40ccdd75eed"></a>

### Line

Draws a line to the specified point.

<a id="member-ff668d1a745a2184"></a>

### Move

Starts a new subpath.

<a id="member-591614c986ec9627"></a>

### Operator

The path operator.

<a id="member-f1bdb1d976c88e42"></a>

### X

The first horizontal coordinate.

<a id="member-0a097c1e6c1dc37b"></a>

### X2

The second control point's horizontal coordinate for a cubic.

<a id="member-689a37138899cd08"></a>

### X3

The end point's horizontal coordinate for a cubic.

<a id="member-004e5a79eaa065a2"></a>

### Y

The first vertical coordinate.

<a id="member-a2a3162c2ca94552"></a>

### Y2

The second control point's vertical coordinate for a cubic.

<a id="member-e50ea03dbf294865"></a>

### Y3

The end point's vertical coordinate for a cubic.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfVectorOperator, Double, Double, Double, Double, Double, Double)
Method Boolean Equals(PdfBuildEngine.PdfVectorStep)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfVectorStep, PdfBuildEngine.PdfVectorStep)
Method Boolean op_Inequality(PdfBuildEngine.PdfVectorStep, PdfBuildEngine.PdfVectorStep)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfVectorStep Close()
Method PdfBuildEngine.PdfVectorStep Cubic(Double, Double, Double, Double, Double, Double)
Method PdfBuildEngine.PdfVectorStep Line(Double, Double)
Method PdfBuildEngine.PdfVectorStep Move(Double, Double)
Method System.String ToString()
Method Void Deconstruct(PdfBuildEngine.PdfVectorOperator ByRef, Double ByRef, Double ByRef, Double ByRef, Double ByRef, Double ByRef, Double ByRef)
Property Double X
Property Double X2
Property Double X3
Property Double Y
Property Double Y2
Property Double Y3
Property PdfBuildEngine.PdfVectorOperator Operator
```

</details>
