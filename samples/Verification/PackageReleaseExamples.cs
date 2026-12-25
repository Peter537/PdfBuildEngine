using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using PdfBuildEngine;
using PdfBuildEngine.Tests;

namespace PdfBuildEngine.Verification;

internal static class PackageReleaseExamples
{
    internal static async Task<ReleaseExampleOutput> RegisterTutorial(string directory, PdfVersion version,
        string tutorialAssembly, string tutorialDirectory, byte[] font)
    {
        var program = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(tutorialAssembly));
        var tutorial = program.GetType("FirstPdf", throwOnError: true)!;
        var factory = tutorial.GetMethod("Describe", BindingFlags.Public | BindingFlags.Static);
        var document = (PdfDocument)(factory?.Invoke(null, null) ?? throw new InvalidDataException("The tutorial source could not be inspected."));
        var resolverType = tutorial.GetNestedType("LetterFonts", BindingFlags.NonPublic)
            ?? throw new InvalidDataException("The tutorial's asset resolver could not be inspected.");
        var resolver = (IPdfAssetResolver)Activator.CreateInstance(resolverType, [font])!;
        Check(resolver.Resolve("missing", default) is null && await resolver.ResolveAsync("missing", default) is null,
            "The tutorial's resolver must return null for missing assets.");
        var engine = new PdfEngine(new(version), resolver);
        var suffix = version == PdfVersion.Pdf17 ? "17" : "20";
        var bytes = await File.ReadAllBytesAsync(Path.Combine(tutorialDirectory, $"welcome-pdf{suffix}.pdf"));
        using var replay = new MemoryStream();
        Check(engine.Render(document, replay).Succeeded && replay.ToArray().AsSpan().SequenceEqual(bytes),
            "The PDF from the exact tutorial commands differs from its documented source.");
        var path = await Publish(directory, $"package-tutorial-pdf{suffix}.pdf", bytes);
        await BrowserExpectation.Write(directory, "package-tutorial", path, bytes, document, engine.InspectLayout(document),
            authoredPages: [new(595.275591, 841.889764, "Welcome to the workshopBring the item you want to repair.")]);
        return Complete(directory, path, bytes);
    }

    internal static async Task<IReadOnlyList<ReleaseExampleOutput>> RegisterWorkshop(string directory,
        PdfVersion version, string recipeDirectory, byte[] font)
    {
        var suffix = version == PdfVersion.Pdf17 ? "17" : "20";
        var source = Path.Combine(recipeDirectory, $"pdf{suffix}");
        var standalone = PdfArchive.LoadDocument(await File.ReadAllBytesAsync(Path.Combine(source, "document.json")));
        Check(standalone.Settings.Version == version, "The standalone workshop document uses the wrong edition.");
        var engine = new PdfEngine(standalone.Settings.ToOptions(), new ExampleAssets(font, fontId: "workshop-font"));
        using var rendered = new MemoryStream();
        Check(engine.Render(standalone.Document, rendered).Succeeded, "The standalone workshop document did not render.");
        var layout = engine.InspectLayout(standalone.Document);
        var outputs = new List<ReleaseExampleOutput>();
        foreach (var variant in new[] { "recorded", "replayed" })
        {
            var bytes = await File.ReadAllBytesAsync(Path.Combine(source, variant + ".pdf"));
            Check(rendered.ToArray().AsSpan().SequenceEqual(bytes), "The workshop archive did not match the " + variant + " PDF.");
            var id = "package-workshop-" + variant;
            var path = await Publish(directory, $"{id}-pdf{suffix}.pdf", bytes);
            await BrowserExpectation.Write(directory, id, path, bytes, standalone.Document, layout,
                authoredPages: [new(612, 792, "Workshop reportWorkshop: Bicycle repairItemCostBrake cable8.50Inner tube5.25")],
                navigationWitnesses: new Dictionary<string, VerificationPoint> { ["title"] = new(1, 48, 744) });
            outputs.Add(Complete(directory, path, bytes));
        }
        return outputs;
    }

    internal static async Task<ReleaseExampleOutput> WriteLocalizedPhoto(string directory, PdfVersion version,
        byte[] font, byte[] image, bool fault)
    {
        byte[] original = [38, 91, 147, 255, 38, 91, 147, 0, 214, 137, 68, 192];
        var opacity = (byte[])original.Clone();
        if (fault)
            opacity[7] = 255;
        var settings = new PdfRenderSettings(version);
        var document = new PdfDocument("Inspection photographique D-17", "fr-FR", "letter-font",
        [
            new(PdfPageSize.Letter,
            [
                new(new PdfHeading("summary", 1, "Inspection photographique D-17"), new(36, 32, 500, 35)),
                new(new PdfParagraph("variance", ""), new(36, 76, 500, 24)),
                new(new PdfParagraph("state", ""), new(36, 105, 500, 24)),
                new(new PdfImage("housing", "housing", PdfImageFormat.Jpeg, "La plaque de la porte près du joint.",
                    "Plaque de la porte"), new(36, 147, 258, 190)),
                new(new PdfImage("overlay", "overlay", PdfImageFormat.RawRgba, "Deux repères encadrent la zone libre.",
                    Width: 3, Height: 1), new(330, 147, 108, 36)),
                new(new PdfParagraph("overlay-label", "Repères du joint"), new(330, 194, 150, 25)),
                new(new PdfLink("open", "Voir le joint inférieur", "seam"), new(36, 363, 300, 24)),
            ]) { Label = "Résumé" },
            new(PdfPageSize.Letter,
            [
                new(new PdfHeading("seam", 2, "Joint inférieur D-17"), new(36, 38, 500, 30)),
                new(new PdfParagraph("note", "Vérifier le joint à la prochaine visite."), new(36, 155, 500, 25)),
                new(new PdfLink("back", "Retour au résumé", "summary"), new(36, 198, 300, 24)),
            ]) { Label = "Joint" }
        ]);
        var template = new PdfTemplate(document,
            [new("variance", PdfTemplateType.Decimal), new("state", PdfTemplateType.Boolean)],
            [new PdfBindText("variance", "variance", "0.00", Prefix: "Écart mesuré : "),
                new PdfBindText("state", "state", Prefix: "Statut : ")], "fr-FR")
        {
            BooleanLabels = new("Validé", "À revoir", "fr-FR"),
        };
        var input = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("variance", new PdfTemplateNumber(-12.50m)).Add("state", new PdfTemplateFlag(true)));
        var saved = PdfArchive.LoadTemplate(PdfArchive.SaveTemplate(new PdfSavedTemplate(template, settings)));
        var engine = new PdfEngine(settings.ToOptions(), new ExampleAssets(font, image, opacity));
        using var stream = new MemoryStream();
        var rendered = engine.RenderRecorded(saved, input, stream);
        Check(rendered.Render.Succeeded && rendered.Record is not null,
            "Rendering the localized package photo report failed. " + string.Join(", ", rendered.Render.Diagnostics));
        var bytes = stream.ToArray();
        using var replay = new MemoryStream();
        Check(engine.Reproduce(saved, input, rendered.Record!, replay).Render.Succeeded && replay.ToArray().AsSpan().SequenceEqual(bytes),
            "The localized photo report did not reproduce.");
        if (!fault)
        {
            using var rejected = new MemoryStream();
            opacity[7] = 255;
            try
            {
                var result = engine.Reproduce(saved, input, rendered.Record!, rejected);
                Check(!result.Render.Succeeded && result.Render.Diagnostics is [{ Id: "REP002" }] && rejected.Length == 0,
                    "The original replay accepted the changed opacity sample.");
            }
            finally
            {
                opacity[7] = 0;
            }
        }
        var bound = PdfTemplateBinder.Bind(saved.Template, input).Document;
        var suffix = version == PdfVersion.Pdf17 ? "17" : "20";
        var id = fault ? "package-localized-photo-alpha-control" : "package-localized-photo";
        var path = await Publish(directory, $"{id}-pdf{suffix}.pdf", bytes);
        await BrowserExpectation.Write(directory, id, path, bytes, bound, engine.InspectLayout(bound),
            probe: new VerificationProbe(Fault: fault ? "blank-ink" : null, ClearArea: new(380, 155, 8, 8)),
            authoredPages:
            [
                new(612, 792, "Inspection photographique D-17Écart mesuré : -12,50Statut : ValidéPlaque de la porteRepères du jointVoir le joint inférieur", "Résumé"),
                new(612, 792, "Joint inférieur D-17Vérifier le joint à la prochaine visite.Retour au résumé", "Joint")
            ],
            navigationWitnesses: new Dictionary<string, VerificationPoint>
            {
                ["summary"] = new(1, 36, 760),
                ["seam"] = new(2, 36, 754)
            });
        return Complete(directory, path, bytes);
    }

    private static async Task<string> Publish(string directory, string file, byte[] bytes)
    {
        await using var target = new FileStream(Path.Combine(directory, file), FileMode.CreateNew);
        await target.WriteAsync(bytes);
        return file;
    }

    private static ReleaseExampleOutput Complete(string directory, string path, byte[] bytes)
    {
        var sidecar = File.ReadAllBytes(Path.Combine(directory, path + ".json"));
        return new(path, bytes.LongLength, Convert.ToHexString(SHA256.HashData(bytes)),
            Convert.ToHexString(SHA256.HashData(sidecar)));
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }

    private sealed class ExampleAssets(byte[] font, byte[]? housing = null, byte[]? exposure = null,
        string fontId = "letter-font") : IPdfAssetResolver
    {
        public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return id switch
            {
                _ when id == fontId => font,
                "housing" when housing is not null => housing,
                "overlay" when exposure is not null => exposure,
                _ => (ReadOnlyMemory<byte>?)null
            };
        }

        public ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken token)
            => ValueTask.FromResult(Resolve(id, token));
    }
}

internal sealed record ReleaseExampleOutput(string File, long Bytes, string Sha256, string SidecarSha256);
