using System.Collections.Immutable;

namespace PdfBuildEngine;

internal sealed partial class PdfFixedLayout
{
    private PdfSemanticNode? PlaceImage(int key, PdfImage image, PdfBox box, string path, ImmutableArray<PdfPaint>.Builder paint)
    {
        if (image.IsDecorative && !string.IsNullOrWhiteSpace(image.Caption))
            throw Error("DEF005", "A decorative image cannot have a semantic caption.", path);
        if (!image.IsDecorative && string.IsNullOrWhiteSpace(image.Alternative))
            throw Error("DEF005", "A meaningful image requires a text alternative.", path);
        var data = _images[PdfImageInput.Of(image)];
        var captionHeight = CaptionHeight(image.Caption, _activeStyle, path);
        var available = box with { Height = box.Height - captionHeight };
        var scale = Math.Min(available.Width / data.Width, available.Height / data.Height);
        var width = data.Width * scale;
        var height = data.Height * scale;
        if (!(width > 0.0000005) || !(height > 0.0000005))
            throw Overflow(path);
        var fitted = new PdfBox(available.X + (available.Width - width) / 2,
            available.Y + (available.Height - height) / 2, width, height);
        var drawing = new PdfImagePaint(data, fitted);
        if (image.IsDecorative)
        {
            paint.Add(new PdfArtifactPaint(drawing));
            return null;
        }
        paint.Add(new PdfSemanticPaint(key, drawing));
        if (captionHeight == 0)
            return new PdfSemanticNode(key, "Figure", [], Alternative: image.Alternative);
        var captionKey = NewKey(path);
        DrawText(captionKey, image.Caption!, box with { Y = box.Y + available.Height, Height = captionHeight },
            _activeStyle.FontSize!.Value, path, paint);
        return new PdfSemanticNode(key, "Figure", [new PdfSemanticNode(captionKey, "Caption", [])], Alternative: image.Alternative);
    }

    private double ImageFlowHeight(PdfImage image, PdfStyle style, string path)
    {
        if (!(image.FlowHeight is > 0 and <= 14400))
            throw Overflow(path);
        return image.FlowHeight + CaptionHeight(image.Caption, style, path);
    }

    private double CaptionHeight(string? caption, PdfStyle style, string path)
        => string.IsNullOrWhiteSpace(caption) ? 0 : Math.Max(14, CountLines(caption, path) * Leading(style));
}

internal sealed record PdfImagePaint(PdfImageData Image, PdfBox Fitted) : PdfPaint
{
    internal override void Write(Stream output, double pageHeight, PdfPageResources resources)
    {
        Operation(output, "q");
        Operation(output, "cm", Fitted.Width, 0, 0, Fitted.Height, Fitted.X, pageHeight - Fitted.Y - Fitted.Height);
        Operation(output, "Do", resources.UseImage(Image));
        Operation(output, "Q");
    }
}
