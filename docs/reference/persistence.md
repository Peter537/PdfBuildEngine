# Templates, archives and reproduction

[API reference index](README.md)

<a id="type-pdfarchive"></a>

## PdfArchive

Reads and writes the allowlisted version-one JSON representation.

<a id="member-bcbbf0bf7140a28d"></a>

### LoadDocument

Loads a versioned document definition and its render settings and asset manifest.

<a id="member-b3316ca2e6d134bd"></a>

### LoadReproduction

Loads the exact hashes, settings and runtime of a recorded render.

<a id="member-7e150c447e993fb8"></a>

### LoadTemplate

Loads a versioned template definition without evaluating its bindings.

<a id="member-6dce11bd5913366b"></a>

### LoadTemplateData

Loads versioned typed template input.

<a id="member-a9f150f3d4ec4219"></a>

### SaveDocument

Serializes a document, its render settings and its asset manifest to canonical UTF-8 JSON.

<a id="member-ee0280c10b69d3bd"></a>

### SaveReproduction

Saves a reproducibility record for later comparison with a render.

<a id="member-f3e9eea49d3f001d"></a>

### SaveTemplate

Serializes a template and its render settings and static assets to canonical UTF-8 JSON.

<a id="member-9641936d7b5d63c2"></a>

### SaveTemplateData

Serializes typed template input to canonical UTF-8 JSON.

<details>
<summary>Public signatures</summary>

```text
Method Byte[] SaveDocument(PdfBuildEngine.PdfSavedDocument, PdfBuildEngine.PdfLimits, System.Threading.CancellationToken)
Method Byte[] SaveReproduction(PdfBuildEngine.PdfReproductionRecord, PdfBuildEngine.PdfLimits, System.Threading.CancellationToken)
Method Byte[] SaveTemplate(PdfBuildEngine.PdfSavedTemplate, PdfBuildEngine.PdfLimits, System.Threading.CancellationToken)
Method Byte[] SaveTemplateData(PdfBuildEngine.PdfTemplateData, PdfBuildEngine.PdfLimits, System.Threading.CancellationToken)
Method PdfBuildEngine.PdfReproductionRecord LoadReproduction(System.ReadOnlyMemory`1[System.Byte], PdfBuildEngine.PdfLimits, System.Threading.CancellationToken)
Method PdfBuildEngine.PdfSavedDocument LoadDocument(System.ReadOnlyMemory`1[System.Byte], PdfBuildEngine.PdfLimits, System.Threading.CancellationToken)
Method PdfBuildEngine.PdfSavedTemplate LoadTemplate(System.ReadOnlyMemory`1[System.Byte], PdfBuildEngine.PdfLimits, System.Threading.CancellationToken)
Method PdfBuildEngine.PdfTemplateData LoadTemplateData(System.ReadOnlyMemory`1[System.Byte], PdfBuildEngine.PdfLimits, System.Threading.CancellationToken)
```

</details>

<a id="type-pdfbindchart"></a>

## PdfBindChart

Replaces chart categories and series values from a typed rows parameter.

<a id="member-d9387f4511593363"></a>

### constructor

Replaces chart categories and series values from a typed rows parameter.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.String, System.String, System.Collections.Immutable.ImmutableArray`1[System.String])
Method Boolean Equals(PdfBuildEngine.PdfBindChart)
Method Boolean Equals(PdfBuildEngine.PdfTemplateBinding)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfBindChart, PdfBuildEngine.PdfBindChart)
Method Boolean op_Inequality(PdfBuildEngine.PdfBindChart, PdfBuildEngine.PdfBindChart)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfBindChart <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.String ByRef, System.String ByRef, System.Collections.Immutable.ImmutableArray`1[System.String] ByRef)
Property System.Collections.Immutable.ImmutableArray`1[System.String] ValueFields
Property System.String CategoryField
```

</details>

<a id="type-pdfbindcondition"></a>

## PdfBindCondition

Includes a section or stack only when the Boolean parameter matches its condition.

<a id="member-3e8f59e3f3395b23"></a>

### constructor

Includes a section or stack only when the Boolean parameter matches its condition.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.String, Boolean)
Method Boolean Equals(PdfBuildEngine.PdfBindCondition)
Method Boolean Equals(PdfBuildEngine.PdfTemplateBinding)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfBindCondition, PdfBuildEngine.PdfBindCondition)
Method Boolean op_Inequality(PdfBuildEngine.PdfBindCondition, PdfBuildEngine.PdfBindCondition)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfBindCondition <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.String ByRef, Boolean ByRef)
Property Boolean IncludeWhen
```

</details>

<a id="type-pdfbindimage"></a>

## PdfBindImage

Replaces an image's logical asset identifier.

<a id="member-680cf676a6d6bb21"></a>

### constructor

Replaces an image's logical asset identifier.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.String)
Method Boolean Equals(PdfBuildEngine.PdfBindImage)
Method Boolean Equals(PdfBuildEngine.PdfTemplateBinding)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfBindImage, PdfBuildEngine.PdfBindImage)
Method Boolean op_Inequality(PdfBuildEngine.PdfBindImage, PdfBuildEngine.PdfBindImage)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfBindImage <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.String ByRef)
```

</details>

<a id="type-pdfbindrows"></a>

## PdfBindRows

Generates a table's data rows and their language tags from one typed rows parameter.

The table skeleton can specify language tags for header cells.

<a id="member-67abc531f66eba49"></a>

### constructor

Generates a table's data rows and their language tags from one typed rows parameter.

The table skeleton can specify language tags for header cells.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.String, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfTemplateColumn])
Method Boolean Equals(PdfBuildEngine.PdfBindRows)
Method Boolean Equals(PdfBuildEngine.PdfTemplateBinding)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfBindRows, PdfBuildEngine.PdfBindRows)
Method Boolean op_Inequality(PdfBuildEngine.PdfBindRows, PdfBuildEngine.PdfBindRows)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfBindRows <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.String ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfTemplateColumn] ByRef)
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfTemplateColumn] Columns
```

</details>

<a id="type-pdfbindtext"></a>

## PdfBindText

Replaces a paragraph or heading with safely formatted text.

<a id="member-ecf2463ed63d6dc6"></a>

### constructor

Replaces a paragraph or heading with safely formatted text.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.String, System.String, System.String, System.String)
Method Boolean Equals(PdfBuildEngine.PdfBindText)
Method Boolean Equals(PdfBuildEngine.PdfTemplateBinding)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfBindText, PdfBuildEngine.PdfBindText)
Method Boolean op_Inequality(PdfBuildEngine.PdfBindText, PdfBuildEngine.PdfBindText)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfBindText <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.String ByRef, System.String ByRef, System.String ByRef, System.String ByRef)
Property System.String Format
Property System.String Prefix
Property System.String Suffix
```

</details>

<a id="type-pdfboundtemplate"></a>

## PdfBoundTemplate

A bound definition and verified declarations for any assets selected by the template.

<a id="member-569f42b1d9d2777d"></a>

### constructor

A bound definition and verified declarations for any assets selected by the template.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfDocument, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfAssetHash])
Method Boolean Equals(PdfBuildEngine.PdfBoundTemplate)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfBoundTemplate, PdfBuildEngine.PdfBoundTemplate)
Method Boolean op_Inequality(PdfBuildEngine.PdfBoundTemplate, PdfBuildEngine.PdfBoundTemplate)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfBoundTemplate <Clone>$()
Method System.String ToString()
Method Void Deconstruct(PdfBuildEngine.PdfDocument ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfAssetHash] ByRef)
Property PdfBuildEngine.PdfDocument Document
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfAssetHash] Assets
```

</details>

<a id="type-pdfpersistenceexception"></a>

## PdfPersistenceException

A persistence or template operation rejected input.

<a id="member-4cb7a106a17f4414"></a>

### Diagnostic

A diagnostic with a redacted message and an optional structural path.

<details>
<summary>Public signatures</summary>

```text
Property PdfBuildEngine.PdfDiagnostic Diagnostic
```

</details>

<a id="type-pdfrecordedrender"></a>

## PdfRecordedRender

The render result and, on success, the reproducibility record for the bytes written.

<a id="member-a601c8b51467c8e5"></a>

### constructor

The render result and, on success, the reproducibility record for the bytes written.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfRenderResult, PdfBuildEngine.PdfReproductionRecord)
Method Boolean Equals(PdfBuildEngine.PdfRecordedRender)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfRecordedRender, PdfBuildEngine.PdfRecordedRender)
Method Boolean op_Inequality(PdfBuildEngine.PdfRecordedRender, PdfBuildEngine.PdfRecordedRender)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfRecordedRender <Clone>$()
Method System.String ToString()
Method Void Deconstruct(PdfBuildEngine.PdfRenderResult ByRef, PdfBuildEngine.PdfReproductionRecord ByRef)
Property PdfBuildEngine.PdfRenderResult Render
Property PdfBuildEngine.PdfReproductionRecord Record
```

</details>

<a id="type-pdfrendersettings"></a>

## PdfRenderSettings

The render settings that can be stored in a document or template.

<a id="member-143d1e29b3fb57dd"></a>

### constructor

The render settings that can be stored in a document or template.

<a id="member-b5c31c4b1acc35f1"></a>

### FromOptions

Captures the values of an engine's render settings.

<a id="member-a3f9f6c75c9f069d"></a>

### ToOptions

Creates engine options from the stored values.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfVersion, Boolean, PdfBuildEngine.PdfLimits, System.Collections.Immutable.ImmutableArray`1[System.String], PdfBuildEngine.PdfStyle)
Method Boolean Equals(PdfBuildEngine.PdfRenderSettings)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfRenderSettings, PdfBuildEngine.PdfRenderSettings)
Method Boolean op_Inequality(PdfBuildEngine.PdfRenderSettings, PdfBuildEngine.PdfRenderSettings)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfEngineOptions ToOptions()
Method PdfBuildEngine.PdfRenderSettings <Clone>$()
Method PdfBuildEngine.PdfRenderSettings FromOptions(PdfBuildEngine.PdfEngineOptions)
Method System.String ToString()
Method Void Deconstruct(PdfBuildEngine.PdfVersion ByRef, Boolean ByRef, PdfBuildEngine.PdfLimits ByRef, System.Collections.Immutable.ImmutableArray`1[System.String] ByRef, PdfBuildEngine.PdfStyle ByRef)
Property Boolean CompressStreams
Property PdfBuildEngine.PdfLimits Limits
Property PdfBuildEngine.PdfStyle DefaultStyle
Property PdfBuildEngine.PdfVersion Version
Property System.Collections.Immutable.ImmutableArray`1[System.String] FallbackFonts
```

</details>

<a id="type-pdfreproductionrecord"></a>

## PdfReproductionRecord

Identifies the exact input snapshots, settings, assets and PDF bytes used for one render.

<a id="member-8b5f7d058766f806"></a>

### constructor

Identifies the exact input snapshots, settings, assets and PDF bytes used for one render.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, PdfBuildEngine.PdfRenderSettings, System.String, PdfBuildEngine.PdfRuntimeIdentity, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfAssetHash], System.String, Int64, System.String, System.String)
Method Boolean Equals(PdfBuildEngine.PdfReproductionRecord)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfReproductionRecord, PdfBuildEngine.PdfReproductionRecord)
Method Boolean op_Inequality(PdfBuildEngine.PdfReproductionRecord, PdfBuildEngine.PdfReproductionRecord)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfReproductionRecord <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, PdfBuildEngine.PdfRenderSettings ByRef, System.String ByRef, PdfBuildEngine.PdfRuntimeIdentity ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfAssetHash] ByRef, System.String ByRef, Int64 ByRef, System.String ByRef, System.String ByRef)
Property Int64 Bytes
Property PdfBuildEngine.PdfRenderSettings Settings
Property PdfBuildEngine.PdfRuntimeIdentity Runtime
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfAssetHash] Assets
Property System.String DataSha256
Property System.String DocumentSha256
Property System.String PdfSha256
Property System.String SettingsSha256
Property System.String TemplateSha256
```

</details>

<a id="type-pdfruntimeidentity"></a>

## PdfRuntimeIdentity

The engine, platform and globalization configuration of a reproducibility baseline.

<a id="member-d54ba7bac8345cf8"></a>

### constructor

The engine, platform and globalization configuration of a reproducibility baseline.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.Guid, System.String, System.String, System.String, System.String, System.String)
Method Boolean Equals(PdfBuildEngine.PdfRuntimeIdentity)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfRuntimeIdentity, PdfBuildEngine.PdfRuntimeIdentity)
Method Boolean op_Inequality(PdfBuildEngine.PdfRuntimeIdentity, PdfBuildEngine.PdfRuntimeIdentity)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfRuntimeIdentity <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.Guid ByRef, System.String ByRef, System.String ByRef, System.String ByRef, System.String ByRef, System.String ByRef)
Property System.Guid EngineModuleId
Property System.String EngineVersion
Property System.String Globalization
Property System.String OperatingSystem
Property System.String OperatingSystemArchitecture
Property System.String ProcessArchitecture
Property System.String Runtime
```

</details>

<a id="type-pdfsaveddocument"></a>

## PdfSavedDocument

A document definition together with its reproducible settings and asset identities.

- `Document` — The immutable document definition.
- `Settings` — The persisted render settings.
- `Assets` — The immutable manifest of expected asset hashes.

<a id="member-d9f39279cb0511bd"></a>

### constructor

A document definition together with its reproducible settings and asset identities.

- `Document` — The immutable document definition.
- `Settings` — The persisted render settings.
- `Assets` — The immutable manifest of expected asset hashes.

<a id="member-e9e435505dd19ded"></a>

### Assets

The immutable manifest of expected asset hashes.

<a id="member-798c1450fd926d74"></a>

### Document

The immutable document definition.

<a id="member-d4889750dab9484f"></a>

### Settings

The persisted render settings.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfDocument, PdfBuildEngine.PdfRenderSettings, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfAssetHash])
Method Boolean Equals(PdfBuildEngine.PdfSavedDocument)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfSavedDocument, PdfBuildEngine.PdfSavedDocument)
Method Boolean op_Inequality(PdfBuildEngine.PdfSavedDocument, PdfBuildEngine.PdfSavedDocument)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfSavedDocument <Clone>$()
Method System.String ToString()
Method Void Deconstruct(PdfBuildEngine.PdfDocument ByRef, PdfBuildEngine.PdfRenderSettings ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfAssetHash] ByRef)
Property PdfBuildEngine.PdfDocument Document
Property PdfBuildEngine.PdfRenderSettings Settings
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfAssetHash] Assets
```

</details>

<a id="type-pdfsavedtemplate"></a>

## PdfSavedTemplate

The persisted form of a template and its render settings and static asset identities.

<a id="member-c5f35cf08a35cbf4"></a>

### constructor

The persisted form of a template and its render settings and static asset identities.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfTemplate, PdfBuildEngine.PdfRenderSettings, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfAssetHash])
Method Boolean Equals(PdfBuildEngine.PdfSavedTemplate)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfSavedTemplate, PdfBuildEngine.PdfSavedTemplate)
Method Boolean op_Inequality(PdfBuildEngine.PdfSavedTemplate, PdfBuildEngine.PdfSavedTemplate)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfSavedTemplate <Clone>$()
Method System.String ToString()
Method Void Deconstruct(PdfBuildEngine.PdfTemplate ByRef, PdfBuildEngine.PdfRenderSettings ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfAssetHash] ByRef)
Property PdfBuildEngine.PdfRenderSettings Settings
Property PdfBuildEngine.PdfTemplate Template
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfAssetHash] Assets
```

</details>

<a id="type-pdftemplate"></a>

## PdfTemplate

An immutable document skeleton with typed declarative bindings.

- `Document` — The skeleton to bind.
- `Parameters` — The unique named parameter definitions.
- `Bindings` — Bindings applied to existing elements.
- `Culture` — A runtime-supported specific culture for number and date formatting.

<a id="member-aa923ad56b36d046"></a>

### constructor

An immutable document skeleton with typed declarative bindings.

- `Document` — The skeleton to bind.
- `Parameters` — The unique named parameter definitions.
- `Bindings` — Bindings applied to existing elements.
- `Culture` — A runtime-supported specific culture for number and date formatting.

<a id="member-0c8b617f281b5475"></a>

### Bindings

Bindings applied to existing elements.

<a id="member-a945bfd12520babf"></a>

### BooleanLabels

Overrides the labels used when a Boolean value is bound as text.

<a id="member-8ac7061ec925f82f"></a>

### Culture

A runtime-supported specific culture for number and date formatting.

<a id="member-59d6fc6cdf1717a4"></a>

### Document

The skeleton to bind.

<a id="member-571cc68b83ee1e73"></a>

### Parameters

The unique named parameter definitions.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfDocument, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfTemplateParameter], System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfTemplateBinding], System.String)
Method Boolean Equals(PdfBuildEngine.PdfTemplate)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTemplate, PdfBuildEngine.PdfTemplate)
Method Boolean op_Inequality(PdfBuildEngine.PdfTemplate, PdfBuildEngine.PdfTemplate)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTemplate <Clone>$()
Method System.String ToString()
Method Void Deconstruct(PdfBuildEngine.PdfDocument ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfTemplateParameter] ByRef, System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfTemplateBinding] ByRef, System.String ByRef)
Property PdfBuildEngine.PdfDocument Document
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfTemplateBinding] Bindings
Property System.Collections.Immutable.ImmutableArray`1[PdfBuildEngine.PdfTemplateParameter] Parameters
Property System.String Culture
Property PdfBuildEngine.PdfTemplateBooleanLabels BooleanLabels
```

</details>

<a id="type-pdftemplateasset"></a>

## PdfTemplateAsset

A caller-declared asset identifier and its exact digest.

<a id="member-10c2cc783e09b3a5"></a>

### constructor

A caller-declared asset identifier and its exact digest.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(PdfBuildEngine.PdfAssetHash)
Method Boolean Equals(PdfBuildEngine.PdfTemplateAsset)
Method Boolean Equals(PdfBuildEngine.PdfTemplateValue)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTemplateAsset, PdfBuildEngine.PdfTemplateAsset)
Method Boolean op_Inequality(PdfBuildEngine.PdfTemplateAsset, PdfBuildEngine.PdfTemplateAsset)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTemplateAsset <Clone>$()
Method System.String ToString()
Method Void Deconstruct(PdfBuildEngine.PdfAssetHash ByRef)
Property PdfBuildEngine.PdfAssetHash Asset
```

</details>

<a id="type-pdftemplatebinder"></a>

## PdfTemplateBinder

Binds declared parameters to a document without evaluating executable expressions.

<a id="member-d5c14bc61cdda3dd"></a>

### Bind

Applies the template's declared bindings and returns a standalone document definition.

<details>
<summary>Public signatures</summary>

```text
Method PdfBuildEngine.PdfBoundTemplate Bind(PdfBuildEngine.PdfTemplate, PdfBuildEngine.PdfTemplateData, PdfBuildEngine.PdfLimits, System.Threading.CancellationToken)
```

</details>

<a id="type-pdftemplatebinding"></a>

## PdfTemplateBinding

An allowlisted binding targeting an existing document element and one input parameter.

- `Element` — The logical element identifier.
- `Parameter` — The declared parameter name.

<a id="member-8e1102ab5248838a"></a>

### constructor

An allowlisted binding targeting an existing document element and one input parameter.

- `Element` — The logical element identifier.
- `Parameter` — The declared parameter name.

<a id="member-a12ca3a5bd4d5057"></a>

### Element

The logical element identifier.

<a id="member-5f2d2c0f909ee2f7"></a>

### Parameter

The declared parameter name.

<details>
<summary>Public signatures</summary>

```text
Method Boolean Equals(PdfBuildEngine.PdfTemplateBinding)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTemplateBinding, PdfBuildEngine.PdfTemplateBinding)
Method Boolean op_Inequality(PdfBuildEngine.PdfTemplateBinding, PdfBuildEngine.PdfTemplateBinding)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTemplateBinding <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.String ByRef)
Property System.String Element
Property System.String Parameter
```

</details>

<a id="type-pdftemplatebooleanlabels"></a>

## PdfTemplateBooleanLabels

Text and optional language for Boolean template values.

- `WhenTrue` — The single-line label for a true value.
- `WhenFalse` — The single-line label for a false value.
- `Language` — A BCP 47 language tag, or null to inherit.

<a id="member-ae2d1439752618d0"></a>

### constructor

Text and optional language for Boolean template values.

- `WhenTrue` — The single-line label for a true value.
- `WhenFalse` — The single-line label for a false value.
- `Language` — A BCP 47 language tag, or null to inherit.

<a id="member-81d20e817cecc4fe"></a>

### Language

The language of the labels, or null to inherit.

<a id="member-1be0d9a94b48fd60"></a>

### WhenFalse

The single-line label for a false value.

<a id="member-b2b94de9ce8399e0"></a>

### WhenTrue

The single-line label for a true value.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.String, System.String)
Method Boolean Equals(PdfBuildEngine.PdfTemplateBooleanLabels)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTemplateBooleanLabels, PdfBuildEngine.PdfTemplateBooleanLabels)
Method Boolean op_Inequality(PdfBuildEngine.PdfTemplateBooleanLabels, PdfBuildEngine.PdfTemplateBooleanLabels)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTemplateBooleanLabels <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.String ByRef, System.String ByRef)
Property System.String Language
Property System.String WhenFalse
Property System.String WhenTrue
```

</details>

<a id="type-pdftemplatecolumn"></a>

## PdfTemplateColumn

A field and format for one repeated table column. Specify either a fixed language or a language field.

<a id="member-3ca17c8c61323e87"></a>

### constructor

A field and format for one repeated table column. Specify either a fixed language or a language field.

<a id="member-eba0bf9ca23bec19"></a>

### Language

A BCP 47 language tag for every generated cell in this column.

<a id="member-64da1b27db2139f3"></a>

### LanguageField

A declared text field supplying each generated cell's BCP 47 tag. Empty text inherits the document language.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, System.String)
Method Boolean Equals(PdfBuildEngine.PdfTemplateColumn)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTemplateColumn, PdfBuildEngine.PdfTemplateColumn)
Method Boolean op_Inequality(PdfBuildEngine.PdfTemplateColumn, PdfBuildEngine.PdfTemplateColumn)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTemplateColumn <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, System.String ByRef)
Property System.String Field
Property System.String Format
Property System.String Language
Property System.String LanguageField
```

</details>

<a id="type-pdftemplatedata"></a>

## PdfTemplateData

Values supplied to one template binding operation.

<a id="member-f7b0478f364c38c9"></a>

### constructor

Values supplied to one template binding operation.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.Collections.Immutable.ImmutableDictionary`2[System.String,PdfBuildEngine.PdfTemplateValue])
Method Boolean Equals(PdfBuildEngine.PdfTemplateData)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTemplateData, PdfBuildEngine.PdfTemplateData)
Method Boolean op_Inequality(PdfBuildEngine.PdfTemplateData, PdfBuildEngine.PdfTemplateData)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTemplateData <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.Collections.Immutable.ImmutableDictionary`2[System.String,PdfBuildEngine.PdfTemplateValue] ByRef)
Property System.Collections.Immutable.ImmutableDictionary`2[System.String,PdfBuildEngine.PdfTemplateValue] Values
```

</details>

<a id="type-pdftemplatedate"></a>

## PdfTemplateDate

A date without a time or time zone.

<a id="member-ae7ae90da584f2c5"></a>

### constructor

A date without a time or time zone.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.DateOnly)
Method Boolean Equals(PdfBuildEngine.PdfTemplateDate)
Method Boolean Equals(PdfBuildEngine.PdfTemplateValue)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTemplateDate, PdfBuildEngine.PdfTemplateDate)
Method Boolean op_Inequality(PdfBuildEngine.PdfTemplateDate, PdfBuildEngine.PdfTemplateDate)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTemplateDate <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.DateOnly ByRef)
Property System.DateOnly Value
```

</details>

<a id="type-pdftemplateflag"></a>

## PdfTemplateFlag

A Boolean flag.

<a id="member-400b070cd34d30c6"></a>

### constructor

A Boolean flag.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(Boolean)
Method Boolean Equals(PdfBuildEngine.PdfTemplateFlag)
Method Boolean Equals(PdfBuildEngine.PdfTemplateValue)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTemplateFlag, PdfBuildEngine.PdfTemplateFlag)
Method Boolean op_Inequality(PdfBuildEngine.PdfTemplateFlag, PdfBuildEngine.PdfTemplateFlag)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTemplateFlag <Clone>$()
Method System.String ToString()
Method Void Deconstruct(Boolean ByRef)
Property Boolean Value
```

</details>

<a id="type-pdftemplatenumber"></a>

## PdfTemplateNumber

A decimal number.

<a id="member-c724d2dedd9532b8"></a>

### constructor

A decimal number.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.Decimal)
Method Boolean Equals(PdfBuildEngine.PdfTemplateNumber)
Method Boolean Equals(PdfBuildEngine.PdfTemplateValue)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTemplateNumber, PdfBuildEngine.PdfTemplateNumber)
Method Boolean op_Inequality(PdfBuildEngine.PdfTemplateNumber, PdfBuildEngine.PdfTemplateNumber)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTemplateNumber <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.Decimal ByRef)
Property System.Decimal Value
```

</details>

<a id="type-pdftemplateparameter"></a>

## PdfTemplateParameter

Declares one named input and an optional typed default.

- `Name` — The unique logical parameter name.
- `Type` — The required type of the value.
- `Required` — Whether the parameter requires a value or default.
- `Default` — A checked value used when no value is supplied.
- `Fields` — The declared scalar field types for a rows parameter.

<a id="member-205e9b83f93c7b1f"></a>

### constructor

Declares one named input and an optional typed default.

- `Name` — The unique logical parameter name.
- `Type` — The required type of the value.
- `Required` — Whether the parameter requires a value or default.
- `Default` — A checked value used when no value is supplied.
- `Fields` — The declared scalar field types for a rows parameter.

<a id="member-24bda696bec3aea4"></a>

### Default

A checked value used when no value is supplied.

<a id="member-40725e76c31fc3c0"></a>

### Fields

The declared scalar field types for a rows parameter.

<a id="member-d3f35ea145f5b1e0"></a>

### Name

The unique logical parameter name.

<a id="member-a092f6c412a99e80"></a>

### Required

Whether the parameter requires a value or default.

<a id="member-a253e964bb6b3071"></a>

### Type

The required type of the value.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String, PdfBuildEngine.PdfTemplateType, Boolean, PdfBuildEngine.PdfTemplateValue, System.Collections.Immutable.ImmutableDictionary`2[System.String,PdfBuildEngine.PdfTemplateType])
Method Boolean Equals(PdfBuildEngine.PdfTemplateParameter)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTemplateParameter, PdfBuildEngine.PdfTemplateParameter)
Method Boolean op_Inequality(PdfBuildEngine.PdfTemplateParameter, PdfBuildEngine.PdfTemplateParameter)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTemplateParameter <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef, PdfBuildEngine.PdfTemplateType ByRef, Boolean ByRef, PdfBuildEngine.PdfTemplateValue ByRef, System.Collections.Immutable.ImmutableDictionary`2[System.String,PdfBuildEngine.PdfTemplateType] ByRef)
Property Boolean Required
Property PdfBuildEngine.PdfTemplateType Type
Property PdfBuildEngine.PdfTemplateValue Default
Property System.Collections.Immutable.ImmutableDictionary`2[System.String,PdfBuildEngine.PdfTemplateType] Fields
Property System.String Name
```

</details>

<a id="type-pdftemplaterows"></a>

## PdfTemplateRows

A list of typed records. Field names and types are declared on the parameter.

<a id="member-494f4fbad62d6442"></a>

### constructor

A list of typed records. Field names and types are declared on the parameter.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.Collections.Immutable.ImmutableArray`1[System.Collections.Immutable.ImmutableDictionary`2[System.String,PdfBuildEngine.PdfTemplateValue]])
Method Boolean Equals(PdfBuildEngine.PdfTemplateRows)
Method Boolean Equals(PdfBuildEngine.PdfTemplateValue)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTemplateRows, PdfBuildEngine.PdfTemplateRows)
Method Boolean op_Inequality(PdfBuildEngine.PdfTemplateRows, PdfBuildEngine.PdfTemplateRows)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTemplateRows <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.Collections.Immutable.ImmutableArray`1[System.Collections.Immutable.ImmutableDictionary`2[System.String,PdfBuildEngine.PdfTemplateValue]] ByRef)
Property System.Collections.Immutable.ImmutableArray`1[System.Collections.Immutable.ImmutableDictionary`2[System.String,PdfBuildEngine.PdfTemplateValue]] Value
```

</details>

<a id="type-pdftemplatetext"></a>

## PdfTemplateText

A plain text value.

<a id="member-e1b896e7c81addc8"></a>

### constructor

A plain text value.

<details>
<summary>Public signatures</summary>

```text
Constructor Void .ctor(System.String)
Method Boolean Equals(PdfBuildEngine.PdfTemplateText)
Method Boolean Equals(PdfBuildEngine.PdfTemplateValue)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTemplateText, PdfBuildEngine.PdfTemplateText)
Method Boolean op_Inequality(PdfBuildEngine.PdfTemplateText, PdfBuildEngine.PdfTemplateText)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTemplateText <Clone>$()
Method System.String ToString()
Method Void Deconstruct(System.String ByRef)
Property System.String Value
```

</details>

<a id="type-pdftemplatetype"></a>

## PdfTemplateType

The supported types of declared template input.

<a id="member-5322cedf8d03fff9"></a>

### Asset

A logical asset reference.

<a id="member-19a56c8f19cb526d"></a>

### Boolean

A Boolean flag.

<a id="member-6abc3f509ed776cc"></a>

### Date

A date without a time or time zone.

<a id="member-efd2f457cd6712b7"></a>

### Decimal

A decimal number.

<a id="member-dd44e6e2f6562b5b"></a>

### Rows

A list of records with declared field types.

<a id="member-554fd7d73e9d9e90"></a>

### Text

Plain text.

<details>
<summary>Public signatures</summary>

```text
Asset = 4
Boolean = 3
Date = 2
Decimal = 1
Rows = 5
Text = 0
```

</details>

<a id="type-pdftemplatevalue"></a>

## PdfTemplateValue

A value that can be supplied to a template.

<details>
<summary>Public signatures</summary>

```text
Method Boolean Equals(PdfBuildEngine.PdfTemplateValue)
Method Boolean Equals(System.Object)
Method Boolean op_Equality(PdfBuildEngine.PdfTemplateValue, PdfBuildEngine.PdfTemplateValue)
Method Boolean op_Inequality(PdfBuildEngine.PdfTemplateValue, PdfBuildEngine.PdfTemplateValue)
Method Int32 GetHashCode()
Method PdfBuildEngine.PdfTemplateValue <Clone>$()
Method System.String ToString()
```

</details>
