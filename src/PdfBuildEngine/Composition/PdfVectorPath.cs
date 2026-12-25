using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace PdfBuildEngine;

/// <summary>A vector path operator.</summary>
public enum PdfVectorOperator
{
    /// <summary>Starts a subpath.</summary>
    Move,
    /// <summary>Draws a line.</summary>
    Line,
    /// <summary>Draws a cubic curve.</summary>
    Cubic,
    /// <summary>Closes the current subpath.</summary>
    Close
}

/// <summary>A path command in top-left-origin local coordinates.</summary>
/// <param name="Operator">The path operator.</param>
/// <param name="X">The first horizontal coordinate.</param>
/// <param name="Y">The first vertical coordinate.</param>
/// <param name="X2">The second control point's horizontal coordinate for a cubic.</param>
/// <param name="Y2">The second control point's vertical coordinate for a cubic.</param>
/// <param name="X3">The end point's horizontal coordinate for a cubic.</param>
/// <param name="Y3">The end point's vertical coordinate for a cubic.</param>
[method: JsonConstructor]
public readonly record struct PdfVectorStep(PdfVectorOperator Operator, double X = 0, double Y = 0,
    double X2 = 0, double Y2 = 0, double X3 = 0, double Y3 = 0)
{
    /// <summary>Starts a new subpath.</summary>
    public static PdfVectorStep Move(double x, double y) => new(PdfVectorOperator.Move, x, y);
    /// <summary>Draws a line to the specified point.</summary>
    public static PdfVectorStep Line(double x, double y) => new(PdfVectorOperator.Line, x, y);
    /// <summary>Draws a cubic curve using two control points and an end point.</summary>
    public static PdfVectorStep Cubic(double x1, double y1, double x2, double y2, double x3, double y3)
        => new(PdfVectorOperator.Cubic, x1, y1, x2, y2, x3, y3);
    /// <summary>Closes the current subpath.</summary>
    public static PdfVectorStep Close() => new(PdfVectorOperator.Close);
}

/// <summary>An eight-bit RGB color.</summary>
/// <param name="Red">The red channel.</param>
/// <param name="Green">The green channel.</param>
/// <param name="Blue">The blue channel.</param>
[method: JsonConstructor]
public readonly record struct PdfColor(byte Red, byte Green, byte Blue)
{
    internal PaintColor Paint => new(Red, Green, Blue);
}

/// <summary>An affine transform in the path's top-left-origin coordinate system.</summary>
/// <param name="A">The horizontal contribution to the transformed horizontal coordinate.</param>
/// <param name="B">The horizontal contribution to the transformed vertical coordinate.</param>
/// <param name="C">The vertical contribution to the transformed horizontal coordinate.</param>
/// <param name="D">The vertical contribution to the transformed vertical coordinate.</param>
/// <param name="X">The horizontal translation in points.</param>
/// <param name="Y">The vertical translation in points.</param>
[method: JsonConstructor]
public readonly record struct PdfTransform(double A, double B, double C, double D, double X = 0, double Y = 0)
{
    /// <summary>The identity transform.</summary>
    public static PdfTransform Identity { get; } = new(1, 0, 0, 1);
}

/// <summary>A vector path with a fill, a stroke, or both.</summary>
/// <param name="Steps">The drawing commands in order.</param>
/// <param name="Fill">The optional fill color.</param>
/// <param name="Stroke">The optional stroke color.</param>
/// <param name="StrokeWidth">Stroke width in points.</param>
/// <param name="Dashes">Optional dash lengths in points.</param>
/// <param name="Opacity">Opacity from zero through one.</param>
/// <param name="Transform">An optional local transform applied inside the placement box.</param>
/// <param name="Clip">An optional rectangle in the path's untransformed coordinates.</param>
public sealed record PdfVectorPath(ImmutableArray<PdfVectorStep> Steps, PdfColor? Fill = null,
    PdfColor? Stroke = null, double StrokeWidth = 1, ImmutableArray<double> Dashes = default, double Opacity = 1,
    PdfTransform? Transform = null, PdfBox? Clip = null);
