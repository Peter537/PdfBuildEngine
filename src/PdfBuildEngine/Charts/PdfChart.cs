using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json.Serialization;

namespace PdfBuildEngine;

/// <summary>A native categorical chart shape.</summary>
public enum PdfChartKind
{
    /// <summary>Grouped vertical bars.</summary>
    Bar,
    /// <summary>Connected points in category order.</summary>
    Line
}

/// <summary>A named set of values, one for each category.</summary>
/// <param name="Name">The visible series label.</param>
/// <param name="Values">Finite values in category order.</param>
public sealed record PdfChartSeries(string Name, ImmutableArray<double> Values)
{
    internal static bool HasSameTableValue(double plotted, decimal exact)
    {
        var text = plotted.ToString("R", CultureInfo.InvariantCulture).AsSpan();
        if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var displayed) || displayed != exact)
            return false;

        var marker = text.IndexOf('E');
        var significand = marker < 0 ? text : text[..marker];
        var radix = significand.IndexOf('.');
        var fractionalDigits = radix < 0 ? 0 : significand.Length - radix - 1;
        var exponent = marker < 0 ? 0 : int.Parse(text[(marker + 1)..], CultureInfo.InvariantCulture);
        // Parsing can round a nonzero digit beyond the maximum decimal scale.
        return fractionalDigits - exponent <= 28;
    }
}

/// <summary>A native vector chart with an associated tagged table.</summary>
/// <param name="Id">A document element identifier.</param>
/// <param name="Kind">The type of chart.</param>
/// <param name="Title">A visible chart title.</param>
/// <param name="Alternative">A description that conveys the chart's purpose.</param>
/// <param name="Categories">The categories in display order.</param>
/// <param name="Series">The series and their values.</param>
/// <param name="Unit">An optional unit of measure.</param>
/// <param name="Culture">A runtime-supported specific culture for numeric formatting.</param>
/// <param name="AxisMinimum">An optional minimum for the linear scale.</param>
/// <param name="AxisMaximum">An optional maximum for the linear scale.</param>
/// <param name="Caption">An optional visible caption below the plot.</param>
/// <param name="FlowHeight">The figure height in points before allocating its table.</param>
public sealed record PdfChart(string Id, PdfChartKind Kind, string Title, string Alternative,
    ImmutableArray<string> Categories, ImmutableArray<PdfChartSeries> Series, string? Unit = null, string Culture = "en-GB",
    double? AxisMinimum = null, double? AxisMaximum = null, string? Caption = null, double FlowHeight = 220) : PdfBlock(Id)
{
    private readonly PdfExactChartReadings? _exactReadings;

    /// <summary>Overrides the first column heading in the chart's associated table.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CategoryHeading { get; init; }

    /// <summary>Supplies a BCP 47 language tag for the custom category heading.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CategoryHeadingLanguage { get; init; }

    [JsonInclude]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal PdfExactChartReadings? ExactTemplateReadings
    {
        get => _exactReadings?.Match(Categories, Series);
        init => _exactReadings = value;
    }

    private PdfChart(PdfChart source) : base(source)
    {
        Kind = source.Kind;
        Title = source.Title;
        Alternative = source.Alternative;
        Categories = source.Categories;
        Series = source.Series;
        Unit = source.Unit;
        Culture = source.Culture;
        AxisMinimum = source.AxisMinimum;
        AxisMaximum = source.AxisMaximum;
        Caption = source.Caption;
        FlowHeight = source.FlowHeight;
        CategoryHeading = source.CategoryHeading;
        CategoryHeadingLanguage = source.CategoryHeadingLanguage;
        // Retire changed or deleted readings before applying another record edit.
        _exactReadings = source.ExactTemplateReadings;
    }

    /// <summary>Compares the chart definition and the exact readings used by its data table.</summary>
    public bool Equals(PdfChart? other) =>
        ReferenceEquals(this, other) || other is not null && base.Equals(other) &&
        Kind == other.Kind && Title == other.Title && Alternative == other.Alternative &&
        Categories.Equals(other.Categories) && Series.Equals(other.Series) &&
        Unit == other.Unit && Culture == other.Culture && AxisMinimum.Equals(other.AxisMinimum) &&
        AxisMaximum.Equals(other.AxisMaximum) && Caption == other.Caption && FlowHeight.Equals(other.FlowHeight) &&
        CategoryHeading == other.CategoryHeading && CategoryHeadingLanguage == other.CategoryHeadingLanguage &&
        PdfExactChartReadings.SameValues(ExactTemplateReadings, other.ExactTemplateReadings);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(base.GetHashCode());
        hash.Add(Kind);
        hash.Add(Title);
        hash.Add(Alternative);
        hash.Add(Categories);
        hash.Add(Series);
        hash.Add(Unit);
        hash.Add(Culture);
        hash.Add(AxisMinimum);
        hash.Add(AxisMaximum);
        hash.Add(Caption);
        hash.Add(FlowHeight);
        hash.Add(CategoryHeading);
        hash.Add(CategoryHeadingLanguage);
        if (ExactTemplateReadings is { } exact)
            foreach (var column in exact.Series)
                foreach (var reading in column.Values)
                {
                    hash.Add(reading);
                    if (reading != decimal.Zero)
                        hash.Add(reading.Scale);
                }
        return hash.ToHashCode();
    }
}

internal sealed record PdfExactChartSeries(string Name, ImmutableArray<decimal> Values);

internal sealed record PdfExactChartReadings(ImmutableArray<string> Categories, ImmutableArray<PdfExactChartSeries> Series)
{
    internal static bool SameValues(PdfExactChartReadings? left, PdfExactChartReadings? right) =>
        ReferenceEquals(left, right) || left is not null && right is not null && left.Series.Length == right.Series.Length &&
        left.Series.Zip(right.Series).All(columns => columns.First.Values.Length == columns.Second.Values.Length &&
            columns.First.Values.Zip(columns.Second.Values).All(values => values.First == values.Second &&
                (values.First == decimal.Zero || values.First.Scale == values.Second.Scale)));

    internal PdfExactChartReadings? Match(ImmutableArray<string> categories, ImmutableArray<PdfChartSeries> series)
    {
        if (Categories.IsDefaultOrEmpty || Categories.Length > 128 || Series.IsDefaultOrEmpty || Series.Length > 8 ||
            categories.IsDefaultOrEmpty || categories.Length > 128 || categories.Any(string.IsNullOrEmpty) ||
            series.IsDefaultOrEmpty || series.Length > 8)
            return null;

        var sourceIndices = Enumerable.Range(0, categories.Length).ToArray();
        if (!Categories.AsSpan().SequenceEqual(categories.AsSpan()))
        {
            var sourceByName = Categories.Select((name, index) => (name, index))
                .GroupBy(entry => entry.name, StringComparer.Ordinal).Where(group => group.Count() == 1)
                .ToDictionary(group => group.Key, group => group.Single().index, StringComparer.Ordinal);
            var duplicates = categories.GroupBy(name => name, StringComparer.Ordinal)
                .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
            for (var index = 0; index < categories.Length; index++)
                sourceIndices[index] = !duplicates.Contains(categories[index]) &&
                    sourceByName.TryGetValue(categories[index], out var sourceIndex) ? sourceIndex : -1;
        }

        var current = ImmutableArray.CreateBuilder<PdfExactChartSeries>(series.Length);
        var hasExactReading = false;
        foreach (var column in series)
        {
            if (column is null || column.Values.IsDefault || column.Values.Length != categories.Length)
                return null;
            var source = Series.FirstOrDefault(entry => entry.Name == column.Name)?.Values ?? default;
            var values = ImmutableArray.CreateBuilder<decimal>(categories.Length);
            for (var index = 0; index < categories.Length; index++)
            {
                var previous = sourceIndices[index];
                var candidate = !source.IsDefault && (uint)previous < (uint)source.Length ? source[previous] : decimal.Zero;
                var reading = (double)candidate == column.Values[index] ? candidate : decimal.Zero;
                hasExactReading |= reading != decimal.Zero;
                values.Add(reading);
            }
            current.Add(new(column.Name, values.MoveToImmutable()));
        }
        return hasExactReading ? new(categories, current.MoveToImmutable()) : null;
    }
}
