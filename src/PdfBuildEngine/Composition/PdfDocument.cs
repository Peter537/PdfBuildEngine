using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace PdfBuildEngine;

/// <summary>An immutable tagged document definition.</summary>
/// <param name="Title">The document title.</param>
/// <param name="Language">The document language as a BCP 47 tag.</param>
/// <param name="Font">The logical identifier of the primary TrueType font.</param>
/// <param name="Pages">The source pages in file order.</param>
/// <param name="Theme">Optional document style defaults and named styles.</param>
public sealed record PdfDocument(string Title, string Language, string Font, ImmutableArray<PdfPage> Pages,
    PdfTheme? Theme = null)
{
    /// <summary>Builds an immutable document through the fluent API.</summary>
    public static PdfDocument Create(string title, string language, string font, Action<PdfDocumentBuilder> compose)
    {
        ArgumentNullException.ThrowIfNull(compose);
        var builder = new PdfDocumentBuilder();
        compose(builder);
        return new PdfDocument(title, language, font, [.. builder.Pages], builder.DocumentTheme);
    }
}

/// <summary>A page of positioned content.</summary>
/// <param name="Size">The physical page size.</param>
/// <param name="Content">Content in painting order.</param>
/// <param name="ReadingOrder">An optional permutation of semantic sibling IDs from fixed and flowing content, including continuations.</param>
/// <param name="Flow">Optional content that may continue on new pages of this size.</param>
public sealed record PdfPage(PdfPageSize Size, ImmutableArray<PdfPlacement> Content,
    ImmutableArray<string> ReadingOrder = default, PdfPageFlow? Flow = null)
{
    /// <summary>An optional viewer page label for the first physical page of this source page.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Label { get; init; }
}

/// <summary>Associates a block with a top-left-origin box in points.</summary>
/// <param name="Block">The block to place.</param>
/// <param name="Box">The available bounds on the page.</param>
public sealed record PdfPlacement(PdfBlock Block, PdfBox Box);

/// <summary>A top-left-origin rectangle in points.</summary>
/// <param name="X">The horizontal position.</param>
/// <param name="Y">The vertical position.</param>
/// <param name="Width">The available width.</param>
/// <param name="Height">The available height.</param>
[method: JsonConstructor]
public readonly record struct PdfBox(double X, double Y, double Width, double Height);

/// <summary>Collects pages while constructing an immutable document.</summary>
public sealed class PdfDocumentBuilder
{
    internal List<PdfPage> Pages { get; } = [];
    internal PdfTheme? DocumentTheme { get; private set; }

    /// <summary>Sets the theme for the constructed document.</summary>
    public PdfDocumentBuilder Theme(PdfTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        DocumentTheme = theme;
        return this;
    }

    /// <summary>Adds a fixed page.</summary>
    public PdfDocumentBuilder Page(PdfPageSize size, Action<PdfPageBuilder> compose)
    {
        ArgumentNullException.ThrowIfNull(size);
        ArgumentNullException.ThrowIfNull(compose);
        var page = new PdfPageBuilder();
        compose(page);
        Pages.Add(new PdfPage(size, [.. page.Content], page.Order, page.FlowContent) { Label = page.ViewerLabel });
        return this;
    }
}

/// <summary>Collects positioned blocks and a reading order.</summary>
public sealed class PdfPageBuilder
{
    internal List<PdfPlacement> Content { get; } = [];
    internal ImmutableArray<string> Order { get; private set; }
    internal PdfPageFlow? FlowContent { get; private set; }
    internal string? ViewerLabel { get; private set; }

    /// <summary>Sets the viewer label for the first physical page.</summary>
    public PdfPageBuilder Label(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        ViewerLabel = label;
        return this;
    }

    /// <summary>Places a block and paints it after earlier placements.</summary>
    public PdfPageBuilder Place(PdfBlock block, PdfBox box)
    {
        ArgumentNullException.ThrowIfNull(block);
        Content.Add(new PdfPlacement(block, box));
        return this;
    }

    /// <summary>Supplies the logical order of the page's semantic siblings.</summary>
    public PdfPageBuilder ReadingOrder(params string[] ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        Order = [.. ids];
        return this;
    }

    /// <summary>Adds body content which continues on new pages when necessary.</summary>
    public PdfPageBuilder Flow(PdfPageFlow flow)
    {
        ArgumentNullException.ThrowIfNull(flow);
        FlowContent = flow;
        return this;
    }
}
