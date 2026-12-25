using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace PdfBuildEngine;

/// <summary>The supported types of declared template input.</summary>
public enum PdfTemplateType
{
    /// <summary>Plain text.</summary>
    Text,
    /// <summary>A decimal number.</summary>
    Decimal,
    /// <summary>A date without a time or time zone.</summary>
    Date,
    /// <summary>A Boolean flag.</summary>
    Boolean,
    /// <summary>A logical asset reference.</summary>
    Asset,
    /// <summary>A list of records with declared field types.</summary>
    Rows
}

/// <summary>A value that can be supplied to a template.</summary>
public abstract record PdfTemplateValue;

/// <summary>A plain text value.</summary>
public sealed record PdfTemplateText(string Value) : PdfTemplateValue;

/// <summary>A decimal number.</summary>
public sealed record PdfTemplateNumber(decimal Value) : PdfTemplateValue;

/// <summary>A date without a time or time zone.</summary>
public sealed record PdfTemplateDate(DateOnly Value) : PdfTemplateValue;

/// <summary>A Boolean flag.</summary>
public sealed record PdfTemplateFlag(bool Value) : PdfTemplateValue;

/// <summary>A caller-declared asset identifier and its exact digest.</summary>
public sealed record PdfTemplateAsset(PdfAssetHash Asset) : PdfTemplateValue;

/// <summary>A list of typed records. Field names and types are declared on the parameter.</summary>
public sealed record PdfTemplateRows(ImmutableArray<ImmutableDictionary<string, PdfTemplateValue>> Value) : PdfTemplateValue;

/// <summary>Declares one named input and an optional typed default.</summary>
/// <param name="Name">The unique logical parameter name.</param>
/// <param name="Type">The required type of the value.</param>
/// <param name="Required">Whether the parameter requires a value or default.</param>
/// <param name="Default">A checked value used when no value is supplied.</param>
/// <param name="Fields">The declared scalar field types for a rows parameter.</param>
public sealed record PdfTemplateParameter(string Name, PdfTemplateType Type, bool Required = true,
    PdfTemplateValue? Default = null, ImmutableDictionary<string, PdfTemplateType>? Fields = null);

/// <summary>An allowlisted binding targeting an existing document element and one input parameter.</summary>
/// <param name="Element">The logical element identifier.</param>
/// <param name="Parameter">The declared parameter name.</param>
public abstract record PdfTemplateBinding(string Element, string Parameter);

/// <summary>Replaces a paragraph or heading with safely formatted text.</summary>
public sealed record PdfBindText(string Element, string Parameter, string? Format = null,
    string Prefix = "", string Suffix = "") : PdfTemplateBinding(Element, Parameter);

/// <summary>Includes a section or stack only when the Boolean parameter matches its condition.</summary>
public sealed record PdfBindCondition(string Element, string Parameter, bool IncludeWhen = true)
    : PdfTemplateBinding(Element, Parameter);

/// <summary>A field and format for one repeated table column. Specify either a fixed language or a language field.</summary>
public sealed record PdfTemplateColumn(string Field, string? Format = null)
{
    /// <summary>A BCP 47 language tag for every generated cell in this column.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Language { get; init; }

    /// <summary>A declared text field supplying each generated cell's BCP 47 tag. Empty text inherits the document language.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LanguageField { get; init; }
}

/// <summary>Generates a table's data rows and their language tags from one typed rows parameter.</summary>
/// <remarks>The table skeleton can specify language tags for header cells.</remarks>
public sealed record PdfBindRows(string Element, string Parameter, ImmutableArray<PdfTemplateColumn> Columns)
    : PdfTemplateBinding(Element, Parameter);

/// <summary>Replaces an image's logical asset identifier.</summary>
public sealed record PdfBindImage(string Element, string Parameter) : PdfTemplateBinding(Element, Parameter);

/// <summary>Replaces chart categories and series values from a typed rows parameter.</summary>
public sealed record PdfBindChart(string Element, string Parameter, string CategoryField, ImmutableArray<string> ValueFields)
    : PdfTemplateBinding(Element, Parameter);

/// <summary>An immutable document skeleton with typed declarative bindings.</summary>
/// <param name="Document">The skeleton to bind.</param>
/// <param name="Parameters">The unique named parameter definitions.</param>
/// <param name="Bindings">Bindings applied to existing elements.</param>
/// <param name="Culture">A runtime-supported specific culture for number and date formatting.</param>
public sealed record PdfTemplate(PdfDocument Document, ImmutableArray<PdfTemplateParameter> Parameters,
    ImmutableArray<PdfTemplateBinding> Bindings, string Culture = "en-GB")
{
    /// <summary>Overrides the labels used when a Boolean value is bound as text.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PdfTemplateBooleanLabels? BooleanLabels { get; init; }
}

/// <summary>Text and optional language for Boolean template values.</summary>
/// <param name="WhenTrue">The single-line label for a true value.</param>
/// <param name="WhenFalse">The single-line label for a false value.</param>
/// <param name="Language">A BCP 47 language tag, or null to inherit.</param>
public sealed record PdfTemplateBooleanLabels(string WhenTrue, string WhenFalse, string? Language = null)
{
    /// <summary>The language of the labels, or null to inherit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Language { get; init; } = Language;
}

/// <summary>Values supplied to one template binding operation.</summary>
public sealed record PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue> Values);

/// <summary>The persisted form of a template and its render settings and static asset identities.</summary>
public sealed record PdfSavedTemplate(PdfTemplate Template, PdfRenderSettings Settings,
    ImmutableArray<PdfAssetHash> Assets = default);

/// <summary>A bound definition and verified declarations for any assets selected by the template.</summary>
public sealed record PdfBoundTemplate(PdfDocument Document, ImmutableArray<PdfAssetHash> Assets)
{
    internal ImmutableHashSet<string> StaticImages { get; init; } = ImmutableHashSet<string>.Empty;
    internal PdfFormattingUsage? Formatting { get; init; }
}
