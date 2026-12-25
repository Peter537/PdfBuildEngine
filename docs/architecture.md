# Architecture

A document definition describes content, style and semantics. Binding operates on that definition. Layout owns measurement and pagination and produces pages with coordinates, drawing commands and references to semantic elements. The PDF writer consumes those pages and owns PDF object numbering, resources and conversion to bottom-left coordinates. Layout and PDF emission share the results of text shaping so measurements match the glyphs used on the page.

For example, a page can contain a flowing heading and paragraph alongside an absolutely positioned figure. Definition validation checks the nesting depth and the figure's semantic description. The caller resolves the figure's asset by identifier. The engine checks asset size before taking its single snapshot and bounds the decoded data before expanding it. The layout engine measures the heading and paragraph within the pagination and page limits, fits the figure at its fixed coordinates and diagnoses overflow. The semantic tree retains the title, paragraph and figure in logical order even when the figure is painted first.

The engine holds immutable configuration. Each render owns its layout, asset and PDF state. Structural paths use indices and diagnostic messages use fixed text so default errors omit document values. The writer checks representable operands and drawing operations for the selected PDF version and stages the validated PDF under a byte limit. Seekable destinations must be empty and at position zero. The caller retains ownership of the stream. Validation or cancellation before copying leaves it untouched. A destination failure or cancellation during copying may leave partial output, which the caller discards before retrying with a fresh destination.

The package version identifies the API implementation. The file version controls serialization rules and defaults to PDF 1.7, with PDF 2.0 available explicitly. Persistence schema versions are independent of both.

The library has one runtime assembly and no NuGet dependencies. Development-only packages are confined to the test project.
