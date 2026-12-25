using PdfBuildEngine;
using PdfBuildEngine.Tests;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateVectorInteractionCases()
    {
        yield return ShearedContours();
        yield return MirroredDashPattern();
        yield return FillWithEmptySubpaths();
        yield return MiterBoundary();
    }

    private static StressCase MiterBoundary()
    {
        var blue = new PdfColor(0, 0, 255);
        var red = new PdfColor(255, 0, 0);
        var white = new PdfColor(255, 255, 255);
        var follow = new PdfVectorPath([PdfVectorStep.Move(10, 0), PdfVectorStep.Line(40, 0),
            PdfVectorStep.Line(40, 10), PdfVectorStep.Line(10, 10), PdfVectorStep.Close()], Fill: red);
        var bevel = Flow("bevel", 28.399, 100);
        var miter = Flow("miter", 28.399001, 170);
        var clearMiter = Flow("clear-miter", 28.5, 170);
        return new("vector-miter-boundary", "One emitted unit changes the default join between bevel and miter.",
            Document("Bevel and miter threshold", bevel, miter, clearMiter), 3,
            AuthoredPages: [new(180, 100, "", HasInk: true), new(180, 170, "", HasInk: true), new(180, 170, "", HasInk: true)],
            // Near the threshold readers can disagree on the spike. The shared samples observe the body and follower.
            RasterSamples: [new(1, 90, 69, blue), new(1, 90, 80, white), new(1, 30, 75, red),
                new(2, 90, 69, blue), new(2, 76, 110, white), new(2, 30, 135, red),
                new(3, 90, 110, blue), new(3, 76, 110, white), new(3, 30, 135, red)]);

        PdfPage Flow(string name, double y, double height)
        {
            var path = new PdfVectorPath([PdfVectorStep.Move(76.82398, y), PdfVectorStep.Line(80, 60),
                PdfVectorStep.Line(83.17602, y)], Stroke: blue, StrokeWidth: 12);
            return new(Size(180, height), [], Flow: new PdfPageFlow([
                new PdfArtifact(name, path), new PdfArtifact(name + "-next", follow)], new PdfInsets(10)));
        }
    }

    private static StressCase FillWithEmptySubpaths()
    {
        var blue = new PdfColor(0, 0, 255);
        var red = new PdfColor(255, 0, 0);
        var triangle = new PdfVectorPath([PdfVectorStep.Move(10, 20), PdfVectorStep.Line(40, 10),
            PdfVectorStep.Line(10, 10)], Fill: blue);
        var emptySubpaths = triangle with { Steps = [PdfVectorStep.Move(70, 90), .. triangle.Steps,
            PdfVectorStep.Move(80, 95), PdfVectorStep.Close(),
            PdfVectorStep.Move(78, 93), PdfVectorStep.Cubic(78.0000002, 93.0000001, 78.0000002, 93, 78, 93),
            PdfVectorStep.Move(80, 82)] };
        var follow = new PdfVectorPath([PdfVectorStep.Move(10, 0), PdfVectorStep.Line(40, 0),
            PdfVectorStep.Line(40, 10), PdfVectorStep.Line(10, 10), PdfVectorStep.Close()], Fill: red);

        PdfPage Flow(string prefix, PdfVectorPath first) => new(Size(180, 50), [], Flow: new PdfPageFlow([
            new PdfArtifact($"{prefix}-triangle", first), new PdfArtifact($"{prefix}-next-fill", follow)], new PdfInsets(10)));

        return new("vector-empty-fill-subpaths", "A fill-only triangle, with and without empty subpaths, fits before a second fill.",
            Document("Fill-only path extent", Flow("ordinary", triangle), Flow("empty-subpaths", emptySubpaths)), 2,
            AuthoredPages: [new(180, 50, "", HasInk: true), new(180, 50, "", HasInk: true)],
            RasterSamples: [new(1, 25, 22, blue), new(1, 30, 35, red), new(1, 83, 42, new(255, 255, 255)),
                new(2, 25, 22, blue), new(2, 30, 35, red), new(2, 83, 42, new(255, 255, 255))]);
    }

    private static StressCase ShearedContours()
    {
        var blue = new PdfColor(0, 0, 255);
        var red = new PdfColor(255, 0, 0);
        var white = new PdfColor(255, 255, 255);
        var contours = new PdfVectorPath([
            PdfVectorStep.Move(0, 0), PdfVectorStep.Line(84, 0), PdfVectorStep.Line(84, 60),
            PdfVectorStep.Line(0, 60), PdfVectorStep.Close(),
            PdfVectorStep.Move(30, 27), PdfVectorStep.Line(30, 49), PdfVectorStep.Line(52, 49),
            PdfVectorStep.Line(52, 27), PdfVectorStep.Close(),
            PdfVectorStep.Move(4, 24), PdfVectorStep.Line(26, 24), PdfVectorStep.Line(26, 48),
            PdfVectorStep.Line(4, 48), PdfVectorStep.Close()
        ], Fill: blue, Stroke: red, StrokeWidth: 8,
            Transform: new PdfTransform(0.5, 1, 0.5, 0, 4, -12), Clip: new PdfBox(5, 18, 83, 60));
        var page = Sheet(Size(168, 130),
            At(Text("contour-heading", "Sheared contours"), 12, 12, 140, 18),
            At(new PdfFigure("contour", contours, "Blue and red contours with a white center."), 40, 40, 92, 52));
        return new("vector-sheared-contours", "Opposite and matching windings inside two distinct clipping rectangles.",
            Document("Sheared contours", page), RasterSamples:
            [
                new(1, 70.5, 46, blue), new(1, 86, 52, red), new(1, 88.5, 80, red), new(1, 65, 46, red),
                new(1, 83, 68, white), new(1, 69, 68, white), new(1, 95, 100, white), new(1, 90, 48, white)
            ]);
    }

    private static StressCase MirroredDashPattern()
    {
        var stock = new PdfColor(234, 226, 210);
        var laidOverStock = new PdfColor(212, 133, 115);
        var blue = new PdfColor(26, 62, 174);
        var dashes = new PdfVectorPath([
            PdfVectorStep.Move(20, 60), PdfVectorStep.Cubic(44, 28, 84, 28, 108, 60),
            PdfVectorStep.Line(198, 60), PdfVectorStep.Move(4, 115), PdfVectorStep.Line(178, 115)
        ], Stroke: new PdfColor(190, 40, 20), StrokeWidth: 10, Dashes: [36, 32, 14], Opacity: 0.5,
            Transform: new PdfTransform(-1, 0, 0, 1, 198, 6), Clip: new PdfBox(5, 24, 160, 97));
        var reference = new PdfVectorPath([PdfVectorStep.Move(0, 5), PdfVectorStep.Line(180, 5)],
            Stroke: blue, StrokeWidth: 10);
        var page = Sheet(Size(250, 220),
            Band("stock", 0, 0, 250, 220, stock),
            At(Text("dash-heading", "Mirrored dashed curve"), 18, 17, 214, 18),
            At(new PdfFigure("dash", dashes, "A reflected dashed curve and a restarted dashed line."), 32, 50, 182, 132),
            At(new PdfArtifact("solid-reference", reference), 28, 188, 180, 10));
        return new("vector-mirrored-dashes", "An odd dash pattern through a reflected curve, line and subpath restart.",
            Document("Mirrored dashed curve", page), RasterSamples:
            [
                new(1, 189.5, 98, laidOverStock, Tolerance: 3), new(1, 166, 92, stock),
                new(1, 142.5, 98, laidOverStock, Tolerance: 3), new(1, 114.5, 116, stock),
                new(1, 92, 116, laidOverStock, Tolerance: 3), new(1, 220, 171, stock),
                new(1, 209, 171, laidOverStock, Tolerance: 3), new(1, 175, 171, stock),
                new(1, 150, 171, laidOverStock, Tolerance: 3), new(1, 93, 171, laidOverStock, Tolerance: 3),
                new(1, 56, 171, stock), new(1, 125, 171, stock), new(1, 48, 193, blue), new(1, 80, 193, blue)
            ]);
    }

    internal static void VerifyVectorInteractions(string id, PdfInspector pdf)
    {
        if (id is not ("vector-sheared-contours" or "vector-mirrored-dashes"))
            return;

        var contour = id == "vector-sheared-contours";
        var operations = pdf.Operations(0).ToArray();
        var transform = contour ? new[] { 0.5, 1, 0.5, 0, 44, 28 } : [-1, 0, 0, 1, 230, 56];
        var matrix = System.Array.FindIndex(operations, op => op.Name == "cm" &&
            op.Operands.Select(PdfInspector.Number).SequenceEqual(transform));
        if (matrix < 5 ||
            operations[matrix - 5].Name != "q" ||
            !Matches(matrix - 4, "cm", [1, 0, 0, -1, 0, contour ? 130 : 220]) ||
            !Matches(matrix - 3, "re", contour ? [40, 40, 92, 52] : [32, 50, 182, 132]) ||
            operations[matrix - 2].Name != "W" || operations[matrix - 1].Name != "n" ||
            !Matches(matrix + 1, "re", contour ? [5, 18, 83, 60] : [5, 24, 160, 97]) ||
            operations[matrix + 2].Name != "W" || operations[matrix + 3].Name != "n")
            throw new InvalidDataException("A placement clip, affine transform or local clip was reordered or changed.");

        var end = System.Array.FindIndex(operations, matrix + 4, op => op.Name == "Q");
        if (end < 0)
            throw new InvalidDataException("The vector paint scope did not restore its graphics state.");

        var operators = operations[(matrix + 4)..end].Select(op => op.Name);
        if (contour)
        {
            if (!operators.SequenceEqual(["w", "RG", "rg", "m", "l", "l", "l", "h", "m", "l", "l", "l", "h",
                    "m", "l", "l", "l", "h", "B"]))
                throw new InvalidDataException("A closed contour or nonzero fill and stroke operation changed.");
        }
        else
        {
            if (!operators.SequenceEqual(["gs", "w", "RG", "d", "m", "c", "l", "m", "l", "S"]) ||
                !PdfInspector.Array(operations[matrix + 7].Operands[0]).Select(PdfInspector.Number).SequenceEqual([36, 32, 14]) ||
                PdfInspector.Number(operations[matrix + 7].Operands[1]) != 0)
                throw new InvalidDataException("The odd dash pattern or two subpaths changed.");
            var resources = PdfInspector.Dictionary(pdf.Pages[0]["Resources"]);
            var states = PdfInspector.Dictionary(resources["ExtGState"]);
            var name = (string)operations[matrix + 4].Operands.Single();
            var opacity = PdfInspector.Dictionary(pdf.Resolve(states[name[1..]]));
            if (PdfInspector.Number(opacity["ca"]) != 0.5 || PdfInspector.Number(opacity["CA"]) != 0.5)
                throw new InvalidDataException("The vector opacity changed.");
        }

        bool Matches(int index, string name, double[] values) =>
            operations[index].Name == name && operations[index].Operands.Select(PdfInspector.Number).SequenceEqual(values);
    }
}
