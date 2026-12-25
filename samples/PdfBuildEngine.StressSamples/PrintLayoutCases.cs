using PdfBuildEngine;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreatePrintCases()
    {
        yield return CoatCheck(swapRearIds: false);
        yield return CoatCheck(swapRearIds: true);
        yield return SewingTiles();
        yield return RegistrationGrid();
    }

    private static StressCase CoatCheck(bool swapRearIds)
    {
        var pages = new List<PdfPage>();
        var proof = new List<AuthoredPage>();
        var samples = new List<RasterSample>();
        var trimInk = new PdfColor(80, 86, 90);
        var trimSteps = new List<PdfVectorStep>();
        foreach (var cornerX in new[] { 8d, 163d })
        foreach (var cornerY in new[] { 8d, 140d })
        {
            trimSteps.Add(PdfVectorStep.Move(cornerX + (cornerX == 8 ? -6 : 6), cornerY));
            trimSteps.Add(PdfVectorStep.Line(cornerX, cornerY));
            trimSteps.Add(PdfVectorStep.Move(cornerX, cornerY + (cornerY == 8 ? -6 : 6)));
            trimSteps.Add(PdfVectorStep.Line(cornerX, cornerY));
        }
        var trim = new PdfVectorPath([.. trimSteps], Stroke: trimInk, StrokeWidth: 1.5);
        for (var side = 0; side < 2; side++)
        {
            var title = side == 0 ? "Coat check tickets" : "Claim stubs";
            var elements = new List<PdfPlacement> { TicketTitle($"side-{side}", title, 34, 35, 510, 25) };
            var authored = new System.Text.StringBuilder(title);
            for (var row = 0; row < 4; row++)
            for (var col = 0; col < 3; col++)
            {
                var frontX = 36 + 177 * (side == 0 ? col : 2 - col);
                var x = side == 0 ? frontX : 595.275591 - frontX - 155;
                var y = 90 + 153 * row;
                var number = row * 3 + (side == 0 ? col + 1 : 3 - col);
                if (swapRearIds && side == 1 && row == 0 && col < 2)
                    number = 5 - number;
                var id = FormattableString.Invariant($"CK-{number:00}");
                var color = side == 0 ? Teal : Blue;
                elements.Add(At(new PdfArtifact($"trim-{side}-{id}", trim), x - 8, y - 8, 171, 148));
                elements.Add(Band($"rule-{side}-{id}", x, y, 155, 4, color));
                elements.Add(At(Text($"ticket-{side}-{id}", id)
                    with { Style = new PdfStyle { FontSize = 26, Font = "display" } }, x + 8, y + 17, 136, 40));
                authored.Append(id);
                samples.Add(new(side + 1, x + 6, y + 2, color));
                samples.Add(new(side + 1, x + 6, y + 9, new(255, 255, 255)));
                samples.Add(new(side + 1, x - 3, y + 132, trimInk));
                samples.Add(new(side + 1, x + 155, y + 135, trimInk));
                samples.Add(new(side + 1, x - 3, y + 135, new(255, 255, 255)));
            }
            var corner = side == 0 ? 36 : 595.275591 - 40;
            elements.Add(Band($"corner-{side}", corner, 61, 4, 10, Amber));
            samples.Add(new(side + 1, corner + 2, 66, Amber));
            pages.Add(Sheet(PdfPageSize.A4, [.. elements]));
            proof.Add(new(595.275591, 841.889764, authored.ToString()));
        }
        var probe = new VerificationProbe(Fault: swapRearIds ? "middle-text" : null, PageText: "Claim stubsCK-03CK-02", TextPage: 2);
        return new(swapRearIds ? "print-coat-check-id-fault" : "print-coat-check-duplex",
            "Twelve front/back tickets with crop marks and a mirrored registration corner.",
            Document("Coat check duplex", [.. pages]), 2, Probe: probe, AuthoredPages: [.. proof], RasterSamples: [.. samples]);
    }

    private static StressCase SewingTiles()
    {
        const double inset = 24, width = 548, height = 750, overlap = 28;
        var pages = new List<PdfPage>();
        var proof = new List<AuthoredPage>();
        var samples = new List<RasterSample>();
        var path = new PdfVectorPath(
        [
            PdfVectorStep.Move(0, 119),
            PdfVectorStep.Cubic(360, 60, 300, 670, 557, 629),
            PdfVectorStep.Cubic(835, 581, 808, 1030, 1100, 879),
            PdfVectorStep.Cubic(1320, 767, 1514, 932, 1588, 1172),
            PdfVectorStep.Line(1420, 1392),
            PdfVectorStep.Line(500, 1200),
            PdfVectorStep.Line(0, 560),
            PdfVectorStep.Close()
        ], Stroke: Blue, StrokeWidth: 2);
        for (var row = 0; row < 2; row++)
        for (var col = 0; col < 3; col++)
        {
            var tile = row * 3 + col + 1;
            var x = col * (width - overlap);
            var y = row * (height - overlap);
            var title = FormattableString.Invariant($"Sewing pattern / tile {tile} of 6");
            var marks = new List<PdfPlacement>
            {
                At(new PdfArtifact($"tile-{tile}", path with
                {
                    Transform = new PdfTransform(1, 0, 0, 1, -x, -y),
                    Clip = new PdfBox(x, y, width, height)
                }), inset, inset, width, height),
                TicketTitle($"name-{tile}", title, inset, 780, 520, 18),
                Band($"scale-bar-{tile}", 35, 809, PdfLength.FromMillimetres(100).Points, 4, Ink),
                At(Text($"scale-text-{tile}", "100 mm"), 332, 806, 95, 18)
            };
            if (col > 0) Cross("left", inset + overlap / 2, inset + 196);
            if (col < 2) Cross("right", inset + width - overlap / 2, inset + 196);
            Cross("horizontal", inset + 410, inset + (row == 0 ? height - overlap / 2 : overlap / 2));
            samples.Add(new(tile, 37, 811, Ink));
            samples.Add(new(tile, 316, 811, Ink));
            samples.Add(new(tile, 322, 811, new(255, 255, 255)));
            pages.Add(Sheet(PdfPageSize.A4, [.. marks]));
            proof.Add(new(595.275591, 841.889764, title + "100 mm"));

            void Cross(string name, double centerX, double centerY)
            {
                marks.Add(Band($"cross-h-{tile}-{name}", centerX - 6, centerY - 1, 12, 2, Amber));
                marks.Add(Band($"cross-v-{tile}-{name}", centerX - 1, centerY - 6, 2, 12, Amber));
                samples.Add(new(tile, centerX, centerY, Amber));
            }
        }
        return new("print-sewing-tiles", "Six overlapping A4 pattern tiles with seam fiducials and a 100 mm scale bar.",
            Document("Sewing tiles", [.. pages]), 6, Probe: new(ScaleMark: new(5, new(33, 810, 288, 2))),
            AuthoredPages: [.. proof], RasterSamples: [.. samples]);
    }

    private static StressCase RegistrationGrid()
    {
        var pages = new List<PdfPage>();
        var proof = new List<AuthoredPage>();
        var samples = new List<RasterSample>();
        var paper = new PdfPageSize(PdfLength.FromMillimetres(105), PdfLength.FromMillimetres(148));
        for (var index = 0; index < 48; index++)
        {
            var label = FormattableString.Invariant($"Grid sheet {index + 1:00} of 48");
            var placement = new List<PdfPlacement> { TicketTitle($"title-{index}", label, 24, 28, 248, 23) };
            for (var col = 0; col < 7; col++)
                placement.Add(Band($"v-{index}-{col}", 36 + col * 38, 67, 1, 304, Teal));
            for (var row = 0; row < 9; row++)
                placement.Add(Band($"h-{index}-{row}", 36, 67 + row * 38, 229, 1, Teal));
            var x = 55 + 38 * (index % 6);
            var y = 86 + 38 * (index / 6);
            placement.Add(Band($"spot-{index}", x - 5, y - 5, 10, 10, Amber));
            samples.Add(new(index + 1, 36.5, 70, Teal));
            samples.Add(new(index + 1, 60, 67.5, Teal));
            samples.Add(new(index + 1, x, y, Amber));
            var otherX = 55 + 38 * ((index + 1) % 6);
            samples.Add(new(index + 1, otherX, y, new(255, 255, 255)));
            pages.Add(Sheet(paper, [.. placement]));
            proof.Add(new(297.637795, 419.527559, label));
        }
        return new("print-registration-grid", "Forty-eight A6 pages with a fixed grid and one advancing registration mark.",
            Document("A6 registration sequence", [.. pages]), 48, AuthoredPages: [.. proof], RasterSamples: [.. samples]);
    }
}
