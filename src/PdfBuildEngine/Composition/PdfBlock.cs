using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace PdfBuildEngine;

/// <summary>Content with a logical identifier for ordering and links.</summary>
/// <param name="Id">An identifier unique throughout the document.</param>
public abstract record PdfBlock(string Id)
{
    /// <summary>An optional named style from the document theme.</summary>
    public string? StyleName { get; init; }

    /// <summary>Properties which override the resolved style.</summary>
    public PdfStyle? Style { get; init; }
}

/// <summary>Text with an optional language override.</summary>
/// <param name="Text">The original text sequence.</param>
/// <param name="Language">A BCP 47 language tag, or null to inherit.</param>
public sealed record PdfRun(string Text, string? Language = null);

/// <summary>A document paragraph.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Runs">Runs in logical order.</param>
[method: JsonConstructor]
public sealed record PdfParagraph(string Id, ImmutableArray<PdfRun> Runs) : PdfBlock(Id)
{
    /// <summary>Creates a paragraph with one text run.</summary>
    public PdfParagraph(string id, string text) : this(id, [new PdfRun(text)]) { }
}

/// <summary>A heading with an explicit logical level.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Level">The heading level from 1 to 6.</param>
/// <param name="Text">The heading text.</param>
public sealed record PdfHeading(string Id, int Level, string Text) : PdfBlock(Id)
{
    private readonly string _text = Text;

    /// <summary>The visible heading text.</summary>
    public string Text
    {
        get => _text;
        init
        {
            if (!string.Equals(_text, value, StringComparison.Ordinal))
                BoundLabelLanguage = null;
            _text = value;
        }
    }

    [JsonInclude]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    internal PdfHeadingLabelLanguage? BoundLabelLanguage { get; init; }
}

internal sealed record PdfHeadingLabelLanguage(int Start, int Length, string Language);

/// <summary>A semantic section with child placements relative to the section box.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Children">The child placements in painting order.</param>
/// <param name="ReadingOrder">An optional permutation of semantic child identifiers.</param>
public sealed record PdfSection(string Id, ImmutableArray<PdfPlacement> Children,
    ImmutableArray<string> ReadingOrder = default) : PdfBlock(Id);

/// <summary>A list item with a visible label and body.</summary>
/// <param name="Label">The visible marker or number.</param>
/// <param name="Text">The item body.</param>
public sealed record PdfListItem(string Label, string Text);

/// <summary>A simple tagged list.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Items">The items in order.</param>
/// <param name="Numbering">The scheme used by the visible labels.</param>
public sealed record PdfList(string Id, ImmutableArray<PdfListItem> Items, PdfListNumbering Numbering) : PdfBlock(Id);

/// <summary>Numbering or marker schemes for tagged lists.</summary>
public enum PdfListNumbering
{
    /// <summary>Filled circular markers.</summary>
    Disc,
    /// <summary>Unfilled circular markers.</summary>
    Circle,
    /// <summary>Square markers.</summary>
    Square,
    /// <summary>Arabic numerals.</summary>
    Decimal,
    /// <summary>Uppercase Roman numerals.</summary>
    UpperRoman,
    /// <summary>Lowercase Roman numerals.</summary>
    LowerRoman,
    /// <summary>Uppercase letters.</summary>
    UpperAlpha,
    /// <summary>Lowercase letters.</summary>
    LowerAlpha
}

/// <summary>A simple table with a single column-header row.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Headers">Column headers in order.</param>
/// <param name="Rows">Data rows, each with one value per header.</param>
/// <param name="Columns">Optional column allocations, one per header.</param>
public sealed record PdfTable(string Id, ImmutableArray<string> Headers,
    ImmutableArray<ImmutableArray<string>> Rows, ImmutableArray<PdfColumn> Columns = default) : PdfBlock(Id)
{
    /// <summary>Optional language overrides. Each cell can appear once. Unlisted cells inherit the document language.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<PdfTableCellLanguage> CellLanguages { get; init; }
}

/// <summary>Assigns a language to a table cell for assistive technology.</summary>
/// <param name="Row">Zero for the header row, one for the first data row, and so on.</param>
/// <param name="Column">The zero-based column index.</param>
/// <param name="Language">A well-formed BCP 47 language tag.</param>
[method: JsonConstructor]
public readonly record struct PdfTableCellLanguage(int Row, int Column, string Language);

/// <summary>A meaningful vector figure.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Path">The vector drawing in local coordinates.</param>
/// <param name="Alternative">Text describing the figure's purpose.</param>
/// <param name="Caption">An optional visible caption.</param>
public sealed record PdfFigure(string Id, PdfVectorPath Path, string Alternative, string? Caption = null) : PdfBlock(Id);

/// <summary>A decorative vector drawing omitted from logical reading order.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Path">The vector drawing in local coordinates.</param>
public sealed record PdfArtifact(string Id, PdfVectorPath Path) : PdfBlock(Id);

/// <summary>A visible link with an element identifier or absolute HTTPS destination.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Text">Visible link text.</param>
/// <param name="Destination">The target element identifier or HTTPS address.</param>
/// <param name="IsExternal">Whether the destination is an external address.</param>
public sealed record PdfLink(string Id, string Text, string Destination, bool IsExternal = false) : PdfBlock(Id);
