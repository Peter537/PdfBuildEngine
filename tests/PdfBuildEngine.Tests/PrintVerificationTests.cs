namespace PdfBuildEngine.Tests;

public sealed class PrintVerificationTests
{
    [Theory]
    [InlineData(PdfVersion.Pdf17, "rear IDs")]
    [InlineData(PdfVersion.Pdf20, "rear IDs")]
    [InlineData(PdfVersion.Pdf17, "tile seam")]
    [InlineData(PdfVersion.Pdf20, "tile seam")]
    [InlineData(PdfVersion.Pdf17, "frame count")]
    [InlineData(PdfVersion.Pdf20, "frame count")]
    public void PrintReadbackDetectsAnIsolatedPlacementFault(PdfVersion version, string fault)
    {
        var original = Readback(null);
        var control = Readback(fault);
        Assert.Equal(["CK-02", "CK-01"], original.RearIds);
        Assert.Equal(8, original.SeamX);
        Assert.Equal(1, original.Frames);
        Assert.Equal(fault == "rear IDs" ? ["CK-01", "CK-02"] : original.RearIds, control.RearIds);
        Assert.Equal(fault == "tile seam" ? 11 : 8, control.SeamX);
        Assert.Equal(fault == "frame count" ? 2 : 1, control.Frames);

        var differences = new List<string>();
        if (!original.RearIds.SequenceEqual(control.RearIds))
            differences.Add("rear IDs");
        if (original.SeamX != control.SeamX)
            differences.Add("tile seam");
        if (original.Frames != control.Frames)
            differences.Add("frame count");
        Assert.Equal(fault, Assert.Single(differences));

        (string[] RearIds, double SeamX, int Frames) Readback(string? change)
        {
            var ids = change == "rear IDs" ? new[] { "CK-01", "CK-02" } : ["CK-02", "CK-01"];
            var placements = new List<PdfPlacement>
            {
                new(new PdfParagraph("first", ids[0]), new(10, 28, 60, 15)),
                new(new PdfParagraph("second", ids[1]), new(82, 28, 60, 15)),
                Frame("seam", change == "tile seam" ? 11 : 8)
            };
            if (change == "frame count")
                placements.Add(Frame("seam-copy", 8));
            var document = new PdfDocument("Print control", "en", "report-font",
                [new(PdfPageSize.A4, [.. placements])]);
            var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
            using var output = new MemoryStream();
            Assert.True(engine.Render(document, output, TestContext.Current.CancellationToken).Succeeded);
            var file = new PdfInspector(output.ToArray());
            var logical = new List<(int Page, int Mark)>();
            TagInspector.Validate(file, logical);
            var text = CompositionTests.MarkedText(file);
            var operations = file.Operations(0);
            var frames = operations.Where(op => op.Name == "cm" && PdfInspector.Number(op.Operands[3]) == 1).ToArray();
            return ([.. logical.Select(mark => text[mark])], PdfInspector.Number(frames[0].Operands[4]), frames.Length);
        }

        static PdfPlacement Frame(string id, double x) => new(new PdfArtifact(id, new PdfVectorPath(
            [PdfVectorStep.Move(0, 0), PdfVectorStep.Line(8, 0), PdfVectorStep.Line(8, 2),
                PdfVectorStep.Line(0, 2), PdfVectorStep.Close()], Fill: new PdfColor(0, 0, 0))), new(x, 10, 8, 2));
    }
}
