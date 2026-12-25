using System.Collections.Immutable;
using System.Globalization;

namespace PdfBuildEngine;

internal enum PathStepKind
{
    Move, Line, Cubic, Close
}

internal readonly record struct PathStep(PathStepKind Kind, double X, double Y,
    double X2 = 0, double Y2 = 0, double X3 = 0, double Y3 = 0);
internal readonly record struct PaintColor(byte Red, byte Green, byte Blue);
internal readonly record struct PaintMatrix(double A, double B, double C, double D, double X, double Y);
internal readonly record struct PaintBounds(double X, double Y, double Width, double Height);

internal sealed record PdfPathPaint(
    ImmutableArray<PathStep> Steps, PaintColor? Fill, PaintColor? Stroke,
    double StrokeWidth = 1, ImmutableArray<double> Dashes = default, double Alpha = 1,
    PaintMatrix? Transform = null, PaintBounds? Clip = null, PaintBounds? PlacementClip = null) : PdfPaint
{
    internal override long VectorTerms => (Steps.IsDefault ? 0L : Steps.Length) + (Dashes.IsDefault ? 0 : Dashes.Length);

    internal override void Write(Stream output, double pageHeight, PdfPageResources resources)
    {
        if (resources.SharedVector(this) is { } name)
        {
            Operation(output, "Do", name);
            return;
        }
        if (Steps.IsDefaultOrEmpty || Steps[0].Kind != PathStepKind.Move || (Fill is null && Stroke is null) ||
            !double.IsFinite(Alpha) || Alpha is < 0 or > 1 ||
            (Stroke is not null && !PositivePdfNumber(StrokeWidth)) ||
            (!Dashes.IsDefaultOrEmpty && (Dashes.Any(x => !(x >= 0 && x <= PdfReal.MaxMagnitude)) ||
                !Dashes.Any(PositivePdfNumber))))
            throw PdfValidationException.Error("VEC001", PdfDiagnosticStage.Layout, "The vector path is invalid.");

        Operation(output, "q");
        Operation(output, "cm", 1, 0, 0, -1, 0, pageHeight);
        if (PlacementClip is { } placementClip)
            WriteClip(output, placementClip);
        if (Transform is { } transform)
        {
            RequireInvertible(transform);
            Operation(output, "cm", transform.A, transform.B, transform.C, transform.D, transform.X, transform.Y);
        }
        if (Clip is { } clip)
            WriteClip(output, clip);

        if (Alpha != 1)
            Operation(output, "gs", resources.Opacity(Alpha));
        if (Stroke is { } stroke)
        {
            Operation(output, "w", StrokeWidth);
            Color(output, "RG", stroke);
            if (!Dashes.IsDefaultOrEmpty)
            {
                output.Ascii("[");
                foreach (var value in Dashes)
                {
                    output.Ascii(" ");
                    output.Ascii(PdfNumber.Format(value));
                }
                output.Ascii(" ] 0 d\n");
            }
        }
        if (Fill is { } fill)
            Color(output, "rg", fill);
        foreach (var step in Steps)
        {
            switch (step.Kind)
            {
                case PathStepKind.Move: Operation(output, "m", step.X, step.Y); break;
                case PathStepKind.Line: Operation(output, "l", step.X, step.Y); break;
                case PathStepKind.Cubic: Operation(output, "c", step.X, step.Y, step.X2, step.Y2, step.X3, step.Y3); break;
                case PathStepKind.Close: Operation(output, "h"); break;
                default: throw PdfValidationException.Error("VEC001", PdfDiagnosticStage.Layout,
                    "The vector path has an unknown step.");
            }
        }
        Operation(output, Fill is null ? "S" : Stroke is null ? "f" : "B");
        Operation(output, "Q");
    }

    private static void WriteClip(Stream output, PaintBounds clip)
    {
        if (!PositivePdfNumber(clip.Width) || !PositivePdfNumber(clip.Height))
            throw PdfValidationException.Error("VEC001", PdfDiagnosticStage.Layout, "The vector clip is invalid.");
        Operation(output, "re", clip.X, clip.Y, clip.Width, clip.Height);
        Operation(output, "W");
        Operation(output, "n");
    }

    private static void RequireInvertible(PaintMatrix matrix)
    {
        if (matrix is { A: 1, B: 0, C: 0, D: 1 })
            return;
        if (!(Math.Abs(matrix.A) <= PdfReal.MaxMagnitude && Math.Abs(matrix.B) <= PdfReal.MaxMagnitude &&
            Math.Abs(matrix.C) <= PdfReal.MaxMagnitude && Math.Abs(matrix.D) <= PdfReal.MaxMagnitude) ||
            Emitted(matrix.A) * Emitted(matrix.D) == Emitted(matrix.B) * Emitted(matrix.C))
            throw PdfValidationException.Error("VEC001", PdfDiagnosticStage.Layout,
                "The vector transform must be invertible at PDF operand precision.");

        static decimal Emitted(double operand) => decimal.Parse(PdfNumber.Format(operand), CultureInfo.InvariantCulture);
    }

    private static bool PositivePdfNumber(double value)
        => value is > 0 and <= PdfReal.MaxMagnitude && PdfNumber.Format(value) != "0";

    private static void Color(Stream output, string op, PaintColor color)
        => Operation(output, op, color.Red / 255.0, color.Green / 255.0, color.Blue / 255.0);
}
