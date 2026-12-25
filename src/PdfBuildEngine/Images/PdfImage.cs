namespace PdfBuildEngine;

/// <summary>The encoding of a caller-supplied image asset.</summary>
public enum PdfImageFormat
{
    /// <summary>An eight-bit baseline JPEG in grayscale or three-component color with dimensions in the frame header.</summary>
    Jpeg,
    /// <summary>A non-interlaced eight-bit RGB or RGBA PNG.</summary>
    Png,
    /// <summary>Packed RGB bytes, in top-to-bottom row order.</summary>
    RawRgb,
    /// <summary>Packed unassociated RGBA bytes, in top-to-bottom row order.</summary>
    RawRgba
}

/// <summary>A figure with an image resolved from an explicitly supplied asset.</summary>
/// <param name="Id">A document element identifier.</param>
/// <param name="Asset">The logical image asset identifier.</param>
/// <param name="Format">The source encoding.</param>
/// <param name="Alternative">Text conveying the meaningful information in the image.</param>
/// <param name="Caption">Optional visible text associated with the image.</param>
/// <param name="Width">The pixel width for raw images. Encoded images declare their own width.</param>
/// <param name="Height">The pixel height for raw images. Encoded images declare their own height.</param>
/// <param name="FlowHeight">The preferred height in points for the image in a flowing block.</param>
/// <param name="IsDecorative">Whether the image is purely decorative and excluded from reading order.</param>
public sealed record PdfImage(string Id, string Asset, PdfImageFormat Format, string? Alternative = null,
    string? Caption = null, int Width = 0, int Height = 0, double FlowHeight = 120, bool IsDecorative = false) : PdfBlock(Id);
