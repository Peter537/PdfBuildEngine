using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace PdfBuildEngine;

/// <summary>Insets in points.</summary>
[method: JsonConstructor]
public readonly record struct PdfInsets(double Top, double Right, double Bottom, double Left)
{
    /// <summary>Sets the same inset on all sides.</summary>
    public PdfInsets(double uniform) : this(uniform, uniform, uniform, uniform) { }
}

/// <summary>Alignment of a line within its available width.</summary>
public enum PdfTextAlignment
{
    /// <summary>Aligns the line with the left edge.</summary>
    Left,
    /// <summary>Centers the line.</summary>
    Center,
    /// <summary>Aligns the line with the right edge.</summary>
    Right
}

/// <summary>Style properties that can be set independently at each precedence level.</summary>
public sealed record PdfStyle
{
    /// <summary>The logical identifier of the primary font asset.</summary>
    public string? Font { get; init; }
    /// <summary>The font size in points.</summary>
    public double? FontSize { get; init; }
    /// <summary>The color of visible text.</summary>
    public PdfColor? TextColor { get; init; }
    /// <summary>The alignment of each line.</summary>
    public PdfTextAlignment? Alignment { get; init; }
    /// <summary>The ratio of line height to font size.</summary>
    public double? LineSpacing { get; init; }
    /// <summary>Vertical space after a flowing paragraph, in points.</summary>
    public double? ParagraphSpacing { get; init; }
    /// <summary>Insets inside the block or cell, in points.</summary>
    public PdfInsets? Padding { get; init; }
    /// <summary>Solid table body-cell fill.</summary>
    public PdfColor? TableFill { get; init; }
    /// <summary>Solid table column-header fill.</summary>
    public PdfColor? TableHeaderFill { get; init; }
    /// <summary>Color of table borders.</summary>
    public PdfColor? BorderColor { get; init; }
    /// <summary>Table border thickness in points.</summary>
    public double? BorderWidth { get; init; }
}

/// <summary>Immutable defaults and role and named style maps.</summary>
public sealed record PdfTheme
{
    /// <summary>Base properties within this document.</summary>
    public PdfStyle? Defaults { get; init; }
    /// <summary>Overrides keyed by standard structure role.</summary>
    public ImmutableDictionary<string, PdfStyle>? Roles { get; init; }
    /// <summary>Named styles selected by blocks.</summary>
    public ImmutableDictionary<string, PdfStyle>? Named { get; init; }
}

/// <summary>Content and repeating decorations for a flowing page.</summary>
/// <param name="Content">Body blocks in flow order.</param>
/// <param name="Margins">Page margins in points.</param>
/// <param name="Header">Optional artifact text displayed at the top.</param>
/// <param name="Footer">Optional artifact text displayed at the bottom.</param>
/// <remarks>The repeating text supports {page} and {pages} for page numbering.</remarks>
public sealed record PdfPageFlow(ImmutableArray<PdfBlock> Content, PdfInsets Margins,
    string? Header = null, string? Footer = null);

/// <summary>Forces a new page in a flowing body.</summary>
/// <param name="Id">The identifier.</param>
public sealed record PdfPageBreak(string Id) : PdfBlock(Id);

/// <summary>A relative or fixed horizontal allocation.</summary>
/// <param name="Value">Positive points or an allocation weight.</param>
/// <param name="IsProportional">Whether the value is a weight.</param>
[method: JsonConstructor]
public readonly record struct PdfColumn(double Value, bool IsProportional)
{
    /// <summary>Alignment of this table column's header and cells. Inherits the table style when omitted.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PdfTextAlignment? Alignment { get; init; }

    /// <summary>Allocates an exact number of points.</summary>
    public static PdfColumn Fixed(double points) => new(points, false);
    /// <summary>Allocates a proportion of the remaining width.</summary>
    public static PdfColumn Weight(double weight = 1) => new(weight, true);
}

/// <summary>One cell in a horizontal flow row.</summary>
/// <param name="Width">The cell’s width allocation.</param>
/// <param name="Content">The child block.</param>
public sealed record PdfRowCell(PdfColumn Width, PdfBlock Content);

/// <summary>A horizontal row whose height is set by its largest cell.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Cells">Cells in left-to-right order.</param>
public sealed record PdfRow(string Id, ImmutableArray<PdfRowCell> Cells) : PdfBlock(Id);

/// <summary>A vertical stack that can be placed in an absolute box.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Content">The children in flow order.</param>
/// <param name="ReadingOrder">An optional permutation of semantic siblings.</param>
public sealed record PdfStack(string Id, ImmutableArray<PdfBlock> Content,
    ImmutableArray<string> ReadingOrder = default) : PdfBlock(Id);

/// <summary>A resolved box within a physical page.</summary>
/// <param name="PageIndex">Zero-based physical page index.</param>
/// <param name="Bounds">The allocated top-left-origin box.</param>
/// <param name="Style">The resolved style for this fragment.</param>
/// <param name="DrawingOrder">The fragment's order on the page.</param>
/// <param name="ElementId">The definition element shared across fragments.</param>
public sealed record PdfLayoutItem(int PageIndex, PdfBox Bounds, PdfStyle Style, int DrawingOrder, string ElementId);

/// <summary>The physical pages, placements and diagnostics produced during layout.</summary>
/// <param name="Pages">Resolved physical page sizes in order.</param>
/// <param name="Items">Resolved placements and fragments.</param>
/// <param name="Diagnostics">Diagnostics including any overflow evidence.</param>
public sealed record PdfLayoutResult(ImmutableArray<PdfPageSize> Pages, ImmutableArray<PdfLayoutItem> Items,
    ImmutableArray<PdfDiagnostic> Diagnostics);
