# Saved documents and templates

`PdfArchive` reads and writes UTF-8 JSON. Each file has `schemaVersion`, `kind` and `value` members. Version 1 accepts these kinds.

| Kind | Value | API |
| --- | --- | --- |
| `document` | A document, render settings and optional asset hashes | `SaveDocument` and `LoadDocument` |
| `template` | A document skeleton, declared parameters, bindings, render settings and optional static asset hashes | `SaveTemplate` and `LoadTemplate` |
| `templateData` | Named, typed template inputs | `SaveTemplateData` and `LoadTemplateData` |
| `reproduction` | Input, settings, asset, engine, runtime and PDF identities | `SaveReproduction` and `LoadReproduction` |

Save methods put object members in ordinal order and preserve array order. Load methods accept object members in any order. The default render settings select PDF 1.7 and stream compression. Missing optional settings use the engine defaults. Page dimensions and boxes use points with a top-left origin. Archive validation checks version, kind, unique member names, required fields, finite numbers, depth and byte limits. A conservative size check catches oversized asset manifests, fallback lists and typed data before sorting, copying or traversing large collections. The writer also checks the actual encoded size. Decimal input must be exactly representable as a C# decimal. Exponents and trailing zeros are accepted when they preserve the numeric value. Enum fields take one explicit name. Typed values and array items require a payload. The engine validates the document, assets and layout when you render.

```json
{"schemaVersion":1,"kind":"document","value":{
  "settings":{"version":"pdf17","compressStreams":false},
  "document":{"title":"Hand-authored","language":"en-GB","font":"report-font","pages":[
    {"size":{"width":612,"height":792},"content":[
      {"block":{"$kind":"paragraph","id":"text","runs":[{"text":"A"}]},
       "box":{"x":20,"y":20,"width":100,"height":20}}
    ]}
  ]}
}}
```

Document block discriminators are `paragraph`, `heading`, `section`, `list`, `table`, `figure`, `artifact`, `link`, `row`, `stack`, `pageBreak`, `image` and `chart`. The discriminator property is `$kind`. Enum values use camel case, for example `pdf20`, `rawRgba` and `line`. Field names use camel-case forms of the model's public properties. Named styles and asset IDs are case-sensitive in saved definitions.

An inset object contains `top`, `right`, `bottom` and `left`. A vector path can include a `transform` with required `a`, `b`, `c` and `d` coefficients and optional `x` and `y` translations, and a local `clip` box. Omit both for the default placement.

## Template binding

Each parameter declares a name and a type. A missing required value needs a typed default. The scalar types are `text`, `decimal`, `date`, `boolean` and `asset`. A `rows` parameter declares the name and scalar type of every field in each record. An asset value contains an `asset` object with an `id` and uppercase `sha256`. Dates use the ISO `yyyy-MM-dd` form.

Bindings target a unique document element ID and a declared parameter. The available operations in `PdfTemplateBinder` are text replacement for paragraphs and headings, conditional inclusion of sections and stacks, repeated table rows, image asset selection and chart category/series binding. Each target takes one operation. A bound document carries its substituted content and can render independently of the template. Application code resolves logical asset IDs and supplies bytes.

Bound charts plot double-precision coordinates and preserve source decimal readings in the generated data table. Saved bound charts can carry optional `exactTemplateReadings` with category labels and named series. Matching values keep their readings when uniquely named categories or series move. Repeated category labels keep their positions while the category sequence stays the same. Replaced and removed values discard their stored readings. Older archives and directly authored double-valued charts render with their usual double representation.

Set `PdfTemplate.Culture` to a specific culture available to the .NET runtime, such as `en-GB`, `da-DK` or `fr-FR`. Names resolve case-insensitively to the runtime's canonical spelling and formatting ignores ambient culture and user overrides. An unknown, neutral, empty or unavailable name produces `TPL001`. In globalization-invariant mode, named template formatting is unavailable. The selected calendar must support the supplied date. Document and run language tags are separate BCP 47 metadata.

With no format, decimal values use their general representation and dates use `yyyy-MM-dd`. Decimal format choices are `0`, `0.0`, `0.00`, `0.000` and `#,##0.00`. Date format choices are `yyyy-MM-dd`, `dd/MM/yyyy` and `dd MMMM yyyy`. Text and Boolean bindings omit the format. Set `BooleanLabels = new PdfTemplateBooleanLabels("Validé", "À revoir", "fr-FR")` on a template to use your own labels. The defaults are `ja` and `nej` for `da-DK` and `yes` and `no` for other formatting cultures. Existing version 1 templates can omit the option.

Paragraph bindings apply the label language to Boolean text and the formatting culture to dates with a month name. A bound heading applies the label language only to the label. Literal prefixes and suffixes inherit the document language. The default Danish labels use `da-DK` and the default English labels use `en-GB`. A custom label without a language inherits the document language. An explicit custom label language carries over when the bound document's language changes. Existing templates whose document and default label languages agree still inherit that language.

Saved bound headings can carry an optional `boundLabelLanguage` range over the heading text. Editing that text clears the stored range. When a binding crosses a combining-character boundary, the complete grapheme uses the language of its base character.

Saved tables preserve `cellLanguages` entries with `row`, `column`, and `language` fields. Row `0` addresses the header. For generated data rows, set either `PdfTemplateColumn.Language` to a constant tag or `LanguageField` to a declared text field in the same data row. Both take precedence over the Boolean label's language. An empty language field value inherits the document language. Header tags carry through binding. A table with a row binding declares row-specific tags through the binding columns.

## Recording and reproducing a render

The [workshop report recipe](record-and-replay.md) runs this workflow in a package-only console project for both PDF editions.

Supply a saved definition and a caller-owned stream to `PdfEngine.RenderRecorded`. It applies the saved render settings and returns the render result and a record on success. Declared asset digests are checked against the snapshots taken from the resolver before decoding.

Keep the record with the exact saved definition and asset bytes. For a template render, keep both the template and typed input snapshots. The record includes a separate hash for bound data, so a change to an unused input can change the record while the PDF remains byte-identical. The runtime baseline identifies the assembly version and module, .NET runtime, operating system and architecture. Its globalization fingerprint covers the canonical cultures used for chart numbers and bound template numbers, dates and default Boolean labels. It includes the relevant separators, signs, grouping sizes and calendar data. Replay checks these identities before writing.

Pass these inputs and the loaded record to `PdfEngine.Reproduce`. It checks the input and runtime fields, all the resolved asset hashes and the staged PDF hash before writing. A missing asset is reported by asset resolution. A changed asset under a declared ID produces `REP002`. Keep caller-provided sources available for reproduction on the recorded baseline.
