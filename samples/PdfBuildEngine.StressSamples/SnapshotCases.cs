using System.Collections.Immutable;
using System.Security.Cryptography;
using PdfBuildEngine;
using PdfBuildEngine.Tests;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateSnapshotCases(StressAssets assets)
    {
        const string assetId = "temperature-card";
        var currentHash = assets.Hash(assetId);
        var obsoletePixels = new byte[] { 220, 170, 20, 40, 80, 140, 20, 120, 90, 240, 240, 235 };
        var staleHash = new PdfAssetHash(assetId, Convert.ToHexString(SHA256.HashData(obsoletePixels)));
        var source = Document("Temperature card release QA-214",
            Sheet(Size(320, 220),
                At(Heading("card-index", "Release QA-214"), 24, 20, 270, 28),
                At(new PdfParagraph("status", [new("Storage review: "), new("Visé", "fr-FR")]), 24, 51, 270, 19),
                At(new PdfLink("card-forward", "Open temperature evidence", "card-proof"), 24, 83, 270, 20))
            with { Label = "Release QA-214" },
            Sheet(Size(420, 260),
                At(new PdfHeading("card-proof", 2, "Temperature evidence"), 24, 24, 340, 24),
                At(new PdfImage("current-card", "pending-card", PdfImageFormat.RawRgb, "Current temperature indicator card.",
                    Width: 2, Height: 2), 24, 68, 96, 96),
                At(new PdfSection("legacy-branch", [
                    At(new PdfImage("old-card", assetId, PdfImageFormat.RawRgb, "Approved duplicate of the temperature card.",
                        Width: 2, Height: 2), 0, 0, 96, 96)
                ]), 236, 68, 96, 96),
                At(new PdfLink("card-return", "Return to release", "card-index"), 24, 188, 340, 20))
            with { Label = "Evidence QA-214" });
        var template = new PdfTemplate(source, [new("legacy", PdfTemplateType.Boolean), new("card", PdfTemplateType.Asset)],
            [new PdfBindCondition("legacy-branch", "legacy"), new PdfBindImage("current-card", "card")], "en-GB");
        var current = Variant("cold-chain-calibration-current", legacy: false, staleHash) with { FreshReplay = true };
        yield return current;
        var bound = PdfTemplateBinder.Bind(template, current.Data!);
        yield return current with
        {
            Id = "cold-chain-calibration-bound",
            Document = bound.Document,
            Template = null,
            Data = null,
            FreshReplay = false,
            VerifyArchive = true,
            DeclaredAssets = bound.Assets
        };
        yield return Variant("cold-chain-calibration-aligned", legacy: true, currentHash);
        yield return Variant("cold-chain-calibration-conflict", legacy: true, staleHash) with
        {
            ExpectedDiagnostic = "REP002",
            RasterSamples = default
        };

        StressCase Variant(string id, bool legacy, PdfAssetHash declared)
        {
            var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
                .Add("legacy", new PdfTemplateFlag(legacy)).Add("card", new PdfTemplateAsset(currentHash)));
            return new(id, "A static card declaration follows the active bound edition through archive replay.",
                source, 2, Template: template, Data: data, DeclaredAssets: [declared],
                AuthoredPages:
                [
                    new(320, 220, "Release QA-214Storage review: ViséOpen temperature evidence", "Release QA-214"),
                    new(420, 260, "Temperature evidenceReturn to release", "Evidence QA-214")
                ],
                RasterSamples:
                [
                    new(2, 48, 92, new(20, 170, 20)), new(2, 96, 92, new(40, 80, 140)),
                    new(2, 48, 140, new(20, 120, 90)), new(2, 96, 140, new(240, 240, 235)),
                    new(2, 260, 92, legacy ? new(20, 170, 20) : new(255, 255, 255)),
                    new(2, 308, 140, legacy ? new(240, 240, 235) : new(255, 255, 255))
                ]);
        }
    }

    internal static void VerifySnapshotCases(string id, PdfInspector pdf)
    {
        if (!id.StartsWith("cold-chain-calibration-", StringComparison.Ordinal))
            return;

        var legacy = id == "cold-chain-calibration-aligned";
        var xobjects = PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Pages[1]["Resources"])["XObject"]);
        var photo = xobjects.Values.Single();
        var dictionary = PdfInspector.Dictionary(pdf.Resolve(photo));
        if (PdfInspector.Number(dictionary["Width"]) != 2 || PdfInspector.Number(dictionary["Height"]) != 2 ||
            !pdf.Payload(photo).AsSpan().SequenceEqual(new byte[] { 20, 170, 20, 40, 80, 140, 20, 120, 90, 240, 240, 235 }) ||
            pdf.Operations(1).Count(op => op.Name == "Do") != (legacy ? 2 : 1))
            throw new InvalidDataException("A bound card used obsolete bytes or did not share its image resource.");
        var nodes = new BusinessReadback(pdf).Root;
        var figures = nodes.Descendants("/Figure").ToArray();
        if (figures.Length != (legacy ? 2 : 1) || nodes.Descendants("/Span").Single().Language != "fr-FR")
            throw new InvalidDataException("The selected edition changed its logical figures or local language.");
    }
}
