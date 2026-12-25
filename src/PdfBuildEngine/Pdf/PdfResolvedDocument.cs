using System.Collections.Immutable;

namespace PdfBuildEngine;

internal sealed record PdfResolvedDocument(
    string Title, ImmutableArray<PdfResolvedPage> Pages, PdfSemanticNode? Structure = null, string? Language = null,
    ImmutableDictionary<string, PdfResolvedDestination>? Destinations = null, PdfLayoutResult? Layout = null,
    ImmutableArray<PdfAssetHash> AssetHashes = default, ImmutableArray<PdfBookmark> Bookmarks = default);
internal sealed record PdfResolvedPage(PdfPageSize Size, ImmutableArray<PdfPaint> Commands,
    ImmutableArray<PdfResolvedLink> Links = default, string? Label = null);
internal sealed record PdfSemanticNode(
    int Key, string Role, ImmutableArray<PdfSemanticNode> Children, string? Language = null, string? Alternative = null,
    int? LogicalOrder = null, PdfListNumbering? ListNumbering = null);
internal sealed record PdfResolvedLink(int Key, ImmutableArray<PdfBox> Lines, string Caption, string Target, bool IsExternal, string Path);
internal readonly record struct PdfResolvedDestination(int Page, int Key, double X, double Y);
internal sealed record PdfBookmark(string Title, int Level, PdfResolvedDestination Destination);

internal abstract record PdfPaint
{
    internal virtual long VectorTerms => 0;

    internal abstract void Write(Stream output, double pageHeight, PdfPageResources resources);

    internal static void Operation(Stream output, string name, params PdfValue[] operands)
    {
        foreach (var operand in operands)
        {
            operand.Write(output);
            output.Ascii(" ");
        }
        output.Ascii(name);
        output.Ascii("\n");
    }
}

internal sealed record PdfSemanticPaint(int Key, PdfPaint Paint, int? LogicalOrder = null) : PdfPaint
{
    internal override long VectorTerms => Paint.VectorTerms;

    internal override void Write(Stream output, double pageHeight, PdfPageResources resources)
        => Paint.Write(output, pageHeight, resources);
}

internal sealed record PdfArtifactPaint(PdfPaint Paint, string? Pagination = null) : PdfPaint
{
    internal override long VectorTerms => Paint.VectorTerms;

    internal override void Write(Stream output, double pageHeight, PdfPageResources resources)
        => Paint.Write(output, pageHeight, resources);
}

internal sealed record PdfProtectedText(PdfTextPaint Source, PdfTextPaint Text, ImmutableArray<PdfPaint> Occluders);

internal sealed record PdfRectanglePaint(
    double X, double Y, double Width, double Height,
    byte Red = 0, byte Green = 0, byte Blue = 0, double Alpha = 1,
    ImmutableArray<PdfProtectedText> ProtectedText = default) : PdfPaint
{
    internal override void Write(Stream output, double pageHeight, PdfPageResources resources)
    {
        if (!double.IsFinite(Alpha) || Alpha is < 0 or > 1 ||
            !(Width > 0.0000005) || !(Height > 0.0000005))
            throw PdfValidationException.Error("LAY001", PdfDiagnosticStage.Layout,
                "A rectangle has an invalid size or opacity.");

        Operation(output, "q");
        if (Alpha != 1)
            Operation(output, "gs", resources.Opacity(Alpha));
        Operation(output, "rg", Red / 255.0, Green / 255.0, Blue / 255.0);
        Operation(output, "re", X, BottomY(pageHeight, Y, Height), Width, Height);
        Operation(output, "f");
        Operation(output, "Q");
        if (!ProtectedText.IsDefaultOrEmpty)
            Operation(output, "Do", resources.ProtectedInk(this, pageHeight));
    }

    internal static double BottomY(double pageHeight, double y, double height) => pageHeight - y - height;
}

internal sealed record PdfTextPaint(
    ShapedLine Text, double X, double Baseline, double Size,
    byte Red = 0, byte Green = 0, byte Blue = 0) : PdfPaint
{
    internal override void Write(Stream output, double pageHeight, PdfPageResources resources)
    {
        if (Text.Glyphs.IsEmpty)
            return;
        Operation(output, "q");
        Operation(output, "rg", Red / 255.0, Green / 255.0, Blue / 255.0);
        Operation(output, "BT");
        PdfName? selected = null;
        foreach (var glyph in Text.Glyphs)
        {
            var (name, font) = resources.UseFont(glyph.Font);
            if (name != selected)
            {
                Operation(output, "Tf", name, Size);
                selected = name;
            }
            Operation(output, "Tm", 1, 0, 0, 1, X + glyph.X, pageHeight - Baseline);
            var cid = font.Register(glyph);
            Operation(output, "Tj", new PdfBytes(new byte[] { (byte)(cid >> 8), (byte)cid }));
        }
        Operation(output, "ET");
        Operation(output, "Q");
    }
}
