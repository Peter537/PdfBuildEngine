using System.Globalization;

namespace PdfBuildEngine;

/// <summary>Measures a signed distance in PDF points, with the origin at the top left.</summary>
public readonly record struct PdfLength
{
    private PdfLength(double points, string parameterName)
    {
        if (!double.IsFinite(points))
            throw new ArgumentOutOfRangeException(parameterName, "A finite distance is required.");

        Points = points == 0 ? 0 : points;
    }

    /// <summary>The distance in points, at 72 points per inch.</summary>
    public double Points { get; }

    /// <summary>Measures a distance in points.</summary>
    public static PdfLength FromPoints(double points) => new(points, nameof(points));

    /// <summary>Measures a distance in inches.</summary>
    public static PdfLength FromInches(double inches) => new(inches * 72, nameof(inches));

    /// <summary>Measures a distance in centimetres.</summary>
    public static PdfLength FromCentimetres(double centimetres) => new(centimetres * (72 / 2.54), nameof(centimetres));

    /// <summary>Measures a distance in millimetres.</summary>
    public static PdfLength FromMillimetres(double millimetres) => new(millimetres * (72 / 25.4), nameof(millimetres));
}

/// <summary>A top-left-origin position in points.</summary>
/// <param name="X">Horizontal coordinate.</param>
/// <param name="Y">Vertical coordinate.</param>
public readonly record struct PdfPoint(PdfLength X, PdfLength Y);

/// <summary>A document page size in points.</summary>
public sealed record PdfPageSize
{
    /// <summary>Creates a page with positive width and height.</summary>
    public PdfPageSize(PdfLength width, PdfLength height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width.Points, nameof(width));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height.Points, nameof(height));
        Width = width;
        Height = height;
    }

    /// <summary>The width.</summary>
    public PdfLength Width { get; }

    /// <summary>The height.</summary>
    public PdfLength Height { get; }

    /// <summary>A4, 210 mm by 297 mm.</summary>
    public static PdfPageSize A4 { get; } = new(PdfLength.FromMillimetres(210), PdfLength.FromMillimetres(297));

    /// <summary>US Letter, 8.5 in by 11 in.</summary>
    public static PdfPageSize Letter { get; } = new(PdfLength.FromInches(8.5), PdfLength.FromInches(11));

    /// <summary>Swaps the width and height.</summary>
    public PdfPageSize Rotate() => new(Height, Width);

    internal PdfBox Frame(string? path = null)
    {
        if (Width.Points is < 0.000001 or > 14400 || Height.Points is < 0.000001 or > 14400)
            throw PdfValidationException.Error("LAY004", PdfDiagnosticStage.Layout,
                "A page size is outside the supported PDF range.", path);
        return new PdfBox(0, 0, Width.Points, Height.Points);
    }
}

internal static class PdfNumber
{
    private const string OutputFormat = "F6";

    internal static string Format(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value), "A finite PDF operand is required.");

        // Fixed-point formatting rounds without an intermediate multiply that can create a false midpoint.
        var rounded = value.ToString(OutputFormat, CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.');
        return rounded == "-0" ? "0" : rounded;
    }

    internal static double EmittedValue(double value)
    {
        if (!(Math.Abs(value) <= PdfReal.MaxMagnitude) || value == Math.Truncate(value))
            return value;

        Span<char> buffer = stackalloc char[24];
        if (!value.TryFormat(buffer, out var written, OutputFormat, CultureInfo.InvariantCulture))
            throw new ArgumentOutOfRangeException(nameof(value));
        return double.Parse(buffer[..written], CultureInfo.InvariantCulture);
    }
}
