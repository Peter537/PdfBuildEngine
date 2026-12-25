using PdfBuildEngine;
using PdfBuildEngine.Tests;
using PdfBuildEngine.Verification;
using static PdfBuildEngine.Tests.PdfInspector;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateImageInterpretationCases()
    {
        const string asset = "interpretation-bytes";
        var row = Raw("rgb-row", asset, PdfImageFormat.RawRgb, 4, 1, "Four opaque colors in a row.");
        var square = Raw("rgb-square", asset, PdfImageFormat.RawRgb, 2, 2, "The same opaque colors in two rows.");
        var alpha = Raw("rgba-row", asset, PdfImageFormat.RawRgba, 3, 1, "Two translucent colors and one opaque color.");
        var first = Sheet(Size(285, 230),
            TicketTitle("interpretations", "One source, three raster shapes", 20, 15, 245, 13),
            At(row, 24, 48, 160, 40), At(square, 24, 100, 80, 80), At(alpha, 140, 112, 120, 40),
            At(Text("format-row", "Four RGB pixels"), 24, 88, 140, 15),
            At(Text("format-grid", "A two-by-two RGB grid"), 24, 186, 140, 24),
            At(Text("format-alpha", "Three RGBA pixels"), 140, 161, 130, 23));
        var second = Sheet(Size(285, 230), TicketTitle("repeat-heading", "Reused RGB grid", 20, 15, 245, 13),
            At(square with { Id = "repeat-square" }, 24, 100, 80, 80));
        var mixed = new StressCase("mixed-raw-image-formats", "One source has three interpretations and a repeated grid across pages.",
            Document("Shared raster source", first, second), 2, Limits: new() { MaxDecodedImageBytes = 36 },
            RasterSamples:
            [
                new(1, 44, 68, new(240, 20, 40)), new(1, 84, 68, new(128, 24, 200)),
                new(1, 124, 68, new(80, 255, 200)), new(1, 164, 68, new(60, 220, 64)),
                new(1, 44, 120, new(240, 20, 40)), new(1, 84, 120, new(128, 24, 200)),
                new(1, 44, 160, new(80, 255, 200)), new(1, 84, 160, new(60, 220, 64)),
                new(1, 160, 132, new(247, 137, 147), Tolerance: 3), new(1, 200, 132, new(24, 200, 80)),
                new(1, 240, 132, new(241, 206, 246), Tolerance: 3),
                new(2, 44, 120, new(240, 20, 40)), new(2, 84, 120, new(128, 24, 200)),
                new(2, 44, 160, new(80, 255, 200)), new(2, 84, 160, new(60, 220, 64))
            ]);
        yield return mixed;
        yield return mixed with { Id = "mixed-raw-image-formats-short-limit", Limits = new() { MaxDecodedImageBytes = 35 },
            ExpectedDiagnostic = "IMG003", RasterSamples = default };
        yield return new("mixed-raw-image-format-mismatch",
            "The same source and size are accepted as RGB but lack enough bytes for RGBA.",
            Document("Incompatible raster formats", Sheet(Size(180, 90),
                At(square, 20, 20, 50, 50), At(square with { Id = "invalid-alpha", Format = PdfImageFormat.RawRgba }, 100, 20, 50, 50))),
            Limits: new() { MaxDecodedImageBytes = 28 }, ExpectedDiagnostic: "IMG001");
        yield return ChromaticJpegs();
        yield return PaintOrder();
    }

    private static StressCase ChromaticJpegs()
    {
        var tiles = new (string Id, string Label, string Colors, double X, double Y)[]
        {
            ("numeric", "Numeric component IDs", "Brown and blue", 26, 60),
            ("ascii", "RGB component IDs", "Purple and green", 228, 60),
            ("adobe-rgb", "APP14 RGB override", "Purple and green", 26, 166),
            ("adobe-ycc", "APP14 chroma override", "Brown and blue", 228, 166)
        };
        var content = new List<PdfPlacement> { TicketTitle("chroma-heading", "Chromatic decoder comparison", 24, 19, 372, 15) };
        foreach (var tile in tiles)
        {
            content.Add(At(new PdfImage($"{tile.Id}-photo", $"chroma-{tile.Id}", PdfImageFormat.Jpeg,
                tile.Colors + " side-by-side swatches."), tile.X, tile.Y, 160, 80));
            content.Add(At(Text($"{tile.Id}-label", tile.Label), tile.X, tile.Y + 83, 160, 20));
        }
        return new("chromatic-jpeg-transforms", "Component IDs and APP14 select interpretations of identical chromatic coefficients.",
            Document("Chromatic decoder comparison", Sheet(Size(420, 286), [.. content])),
            RasterSamples:
            [
                new(1, 66, 100, new(176, 111, 21), Tolerance: 4), new(1, 146, 100, new(67, 92, 159), Tolerance: 4),
                new(1, 268, 100, new(120, 72, 168), Tolerance: 4), new(1, 348, 100, new(92, 166, 110), Tolerance: 4),
                new(1, 66, 206, new(120, 72, 168), Tolerance: 4), new(1, 146, 206, new(92, 166, 110), Tolerance: 4),
                new(1, 268, 206, new(176, 111, 21), Tolerance: 4), new(1, 348, 206, new(67, 92, 159), Tolerance: 4)
            ]);
    }

    private static StressCase PaintOrder()
    {
        var overlap = Sheet(Size(330, 278),
            TicketTitle("paint-heading", "Layer order on two grounds", 21, 15, 285, 13),
            At(Text("red-first", "Red then blue"), 30, 43, 125, 18),
            At(Text("blue-first", "Blue then red"), 185, 43, 125, 18),
            Band("white-paper", 20, 64, 290, 90, new(255, 255, 255)),
            Patch("white-red-first", "overlap-red", 30, 69), Patch("white-blue-second", "overlap-blue", 70, 69),
            Patch("white-blue-first", "overlap-blue", 185, 69), Patch("white-red-second", "overlap-red", 225, 69),
            Band("black-paper", 20, 174, 290, 90, new(0, 0, 0)),
            Patch("black-red-first", "overlap-red", 30, 179), Patch("black-blue-second", "overlap-blue", 70, 179),
            Patch("black-blue-first", "overlap-blue", 185, 179), Patch("black-red-second", "overlap-red", 225, 179));
        var vector = BoxPath(125, 80, new(200, 0, 0)) with
        {
            Opacity = 0.5, Transform = new PdfTransform(1, 0, 0, 1, 20, 12), Clip = new PdfBox(0, 0, 70, 80)
        };
        var restoration = Sheet(Size(330, 190),
            TicketTitle("restoration-heading", "Opaque image after a clipped vector", 21, 15, 285, 13),
            Band("white-control", 20, 50, 290, 122, new(255, 255, 255)),
            At(new PdfArtifact("clipped-vector", vector), 22, 52, 200, 108),
            At(Raw("opaque-after", "overlap-green", PdfImageFormat.RawRgb, 1, 1, "An opaque green reference square."), 83, 68, 80, 80));
        return new("raster-layer-order", "Reversed partial-alpha overlap and opaque paint after an isolated vector.",
            Document("Layer order and state restoration", overlap, restoration), 2,
            RasterSamples:
            [
                new(1, 52, 109, new(255, 127, 127), Tolerance: 3),
                new(1, 90, 109, new(127, 63, 191), Tolerance: 3),
                new(1, 140, 109, new(127, 127, 255), Tolerance: 3),
                new(1, 245, 109, new(191, 63, 127), Tolerance: 3), new(1, 168, 109, new(255, 255, 255)),
                new(1, 90, 219, new(64, 0, 128), Tolerance: 3),
                new(1, 245, 219, new(128, 0, 64), Tolerance: 3), new(1, 168, 219, new(0, 0, 0)),
                new(2, 55, 85, new(227, 127, 127), Tolerance: 3),
                new(2, 125, 66, new(255, 255, 255)),
                new(2, 92, 110, new(0, 255, 0)), new(2, 146, 110, new(0, 255, 0)),
                new(2, 170, 110, new(255, 255, 255))
            ]);

        static PdfPlacement Patch(string id, string asset, double x, double y) =>
            At(Raw(id, asset, PdfImageFormat.RawRgba, 1, 1, "A half-opaque primary color."), x, y, 80, 80);
    }

    private static PdfImage Raw(string id, string asset, PdfImageFormat format, int width, int height, string alternative) =>
        new(id, asset, format, alternative, Width: width, Height: height);

    internal static void VerifyImageInterpretations(string id, PdfInspector pdf)
    {
        if (id == "mixed-raw-image-formats")
        {
            var photos = ImageDraws(pdf, 0);
            if (photos.Length != 3 || photos.Distinct().Count() != 3 || !ImageDraws(pdf, 1).SequenceEqual([photos[1]]))
                throw new InvalidDataException("Each interpretation needs a distinct image and the second-page grid must reuse its reference.");
            byte[] color = [240, 20, 40, 128, 24, 200, 80, 255, 200, 60, 220, 64];
            VerifyPixels(photos[0], 4, 1, color, []);
            VerifyPixels(photos[1], 2, 2, color, []);
            VerifyPixels(photos[2], 3, 1, [240, 20, 40, 24, 200, 80, 200, 60, 220], [128, 255, 64]);
        }
        else if (id == "raster-layer-order")
        {
            var photos = ImageDraws(pdf, 0);
            if (photos.Length != 8 || Equals(photos[0], photos[1]) ||
                !photos.SequenceEqual([photos[0], photos[1], photos[1], photos[0], photos[0], photos[1], photos[1], photos[0]]))
                throw new InvalidDataException("The raster paint order or image reuse changed.");
            VerifyPixels(photos[0], 1, 1, [255, 0, 0], [128]);
            VerifyPixels(photos[1], 1, 1, [0, 0, 255], [128]);
            VerifyPixels(ImageDraws(pdf, 1).Single(), 1, 1, [0, 255, 0], []);
            var levels = 0;
            foreach (var operation in pdf.Operations(1))
            {
                if (operation.Name is "q") levels++;
                if (operation.Name is "Q") levels--;
                if (levels < 0 || operation.Name is "Do" && levels != 1)
                    throw new InvalidDataException("The image must paint within only its own graphics state.");
            }
            if (levels != 0)
                throw new InvalidDataException("The vector and image resources left an unbalanced graphics state.");
        }
        else if (id == "chromatic-jpeg-transforms")
        {
            var photos = ImageDraws(pdf, 0);
            if (photos.Length != 4 || photos.Distinct().Count() != 4)
                throw new InvalidDataException("Expected four independent JPEG interpretations.");
            VerifyJpeg(photos[0], [1, 2, 3], null, 1);
            VerifyJpeg(photos[1], "RGB"u8, null, 0);
            VerifyJpeg(photos[2], [1, 2, 3], 0, 0);
            VerifyJpeg(photos[3], "RGB"u8, 1, 1);
        }

        void VerifyPixels(object reference, int width, int height, byte[] colors, byte[] alpha)
        {
            var image = Dictionary(pdf.Resolve(reference));
            if (PdfInspector.Number(image["Width"]) != width || PdfInspector.Number(image["Height"]) != height ||
                image["ColorSpace"] is not "/DeviceRGB" || !pdf.Payload(reference).AsSpan().SequenceEqual(colors) ||
                image.ContainsKey("SMask") != (alpha.Length > 0))
                throw new InvalidDataException("The image geometry or color bytes differ from the authored samples.");
            if (alpha.Length == 0)
                return;
            var mask = Dictionary(pdf.Resolve(image["SMask"]));
            if (PdfInspector.Number(mask["Width"]) != width || PdfInspector.Number(mask["Height"]) != height ||
                mask["ColorSpace"] is not "/DeviceGray" || !pdf.Payload(image["SMask"]).AsSpan().SequenceEqual(alpha))
                throw new InvalidDataException("The image mask differs from the authored samples.");
        }

        void VerifyJpeg(object reference, ReadOnlySpan<byte> ids, byte? adobe, int transform)
        {
            var image = Dictionary(pdf.Resolve(reference));
            if (image["Filter"] is not "/DCTDecode" || image["ColorSpace"] is not "/DeviceRGB" || image.ContainsKey("SMask") ||
                PdfInspector.Number(image["BitsPerComponent"]) != 8 || PdfInspector.Number(image["Width"]) != 16 ||
                PdfInspector.Number(image["Height"]) != 8 ||
                PdfInspector.Number(Dictionary(image["DecodeParms"])["ColorTransform"]) != transform ||
                !pdf.EncodedPayload(reference).AsSpan().SequenceEqual(StressAssets.ChromaticJpeg(ids, adobe)))
                throw new InvalidDataException("The JPEG dictionary or encoded colors changed.");
        }

        static object[] ImageDraws(PdfInspector pdf, int page)
        {
            var photos = Dictionary(Dictionary(pdf.Pages[page]["Resources"])["XObject"]);
            return pdf.Operations(page).Where(op => op.Name == "Do")
                .Select(op => photos[((string)op.Operands.Single())[1..]]).ToArray();
        }
    }
}
