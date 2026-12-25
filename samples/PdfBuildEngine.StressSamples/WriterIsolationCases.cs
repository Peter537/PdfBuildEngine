using System.Collections.Immutable;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static bool IsWriterIsolation(StressCase item) => item.Id.StartsWith("writer-isolation-", StringComparison.Ordinal);

    internal static StressCase[] CreateWriterIsolationCases()
    {
        const string summary = "isolation-summary", ledger = "isolation-ledger";
        var typography = Sheet(PdfPageSize.Letter, [
            At(Heading("isolation-type-title", "Typography handover"), 36, 36, 500, 35),
            .. Enumerable.Range(1, 12).Select(i => At(new PdfParagraph($"type-{i}",
                FormattableString.Invariant($"Line {i:00} / Blue department"))
                { Style = new PdfStyle { Font = i % 2 == 0 ? "display" : "body" } }, 36, 80 + 25 * i, 500, 22))]);
        var pixels = new PdfImage("isolation-image", "prompt-cue-swatch", PdfImageFormat.RawRgb,
            "Blue and gold warehouse indicator.", Width: 2, Height: 1);
        var media = Sheet(PdfPageSize.Letter,
            At(Heading("isolation-media-title", "Warehouse indicators"), 36, 36, 500, 35),
            At(pixels, 36, 100, 160, 80), At(pixels with { Id = "repeat-image" }, 236, 100, 160, 80),
            At(new PdfImage("tinted", "overlap-red", PdfImageFormat.RawRgba, "Translucent stop indicator.",
                Width: 1, Height: 1), 36, 225, 160, 90));
        var opening = Sheet(PdfPageSize.Letter,
            At(Heading(summary, "Rack allocation summary"), 36, 36, 500, 35),
            At(new PdfLink("isolation-to-ledger", "Open the rack ledger", ledger), 36, 100, 500, 24))
            with { Label = "Summary" };
        var rows = Enumerable.Range(1, 24).Select(i => ImmutableArray.Create(
            FormattableString.Invariant($"RK-{i:00}"), i % 2 == 0 ? "Ready" : "Hold"));
        var closing = Sheet(PdfPageSize.Letter,
            At(Heading(ledger, "Rack allocation ledger", 2), 36, 36, 500, 35),
            At(new PdfTable("isolation-racks", ["Rack", "State"], [.. rows]), 36, 90, 500, 610),
            At(new PdfLink("isolation-to-summary", "Return to the allocation summary", summary), 36, 724, 500, 24))
            with { Label = "Ledger" };

        return [
            new("writer-isolation-type", "Two font faces and twelve ordered records, rendered alongside other jobs.",
                Document("Typography handover", typography)),
            new("writer-isolation-media", "Shared RGB and distinct alpha assets rendered in the same engine as text and tables.",
                Document("Warehouse indicators", media)),
            new("writer-isolation-table", "Two linked sheets and twenty-four rack records from a concurrent render.",
                Document("Rack allocation", opening, closing), MinimumPages: 2),
            new("writer-isolation-invalid-image", "The declared RGB dimensions exceed the supplied bytes while sibling jobs succeed.",
                Document("Invalid warehouse indicator", Sheet(PdfPageSize.Letter,
                    At(pixels with { Width = 3 }, 36, 100, 160, 80))), ExpectedDiagnostic: "IMG001")];
    }
}

internal sealed record IsolationResult(PdfRenderResult Render, byte[] Bytes);

internal static class WriterIsolationProof
{
    internal static async Task<Dictionary<string, IsolationResult>> Run(PdfVersion version, StressAssets assets)
    {
        var cases = StressCases.CreateWriterIsolationCases();
        var resolver = new Rendezvous(assets, cases.Length);
        var engine = new PdfEngine(new PdfEngineOptions(version, fallbackFonts: ["display"]), resolver);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        IsolationResult Serial(StressCase item)
        {
            using var output = new MemoryStream();
            return Check(item, engine.Render(item.Document, output, limit.Token), output);
        }

        var serial = cases.ToDictionary(item => item.Id, Serial, StringComparer.Ordinal);
        var concurrent = await Task.WhenAll(cases.Select(async item =>
        {
            using var output = new MemoryStream();
            var render = await engine.RenderAsync(item.Document, output, limit.Token);
            var result = Check(item, render, output);
            CompareBaseline(item.Id, "concurrent render", result, serial[item.Id]);
            return (item.Id, result);
        }));
        foreach (var item in cases.Where(item => item.ExpectedDiagnostic is null))
            CompareBaseline(item.Id, "retry", Serial(item), serial[item.Id]);
        return concurrent.ToDictionary(pair => pair.Id, pair => pair.result, StringComparer.Ordinal);
    }

    private static void CompareBaseline(string id, string pass, IsolationResult result, IsolationResult serial)
    {
        if (!result.Bytes.AsSpan().SequenceEqual(serial.Bytes) || !result.Render.Diagnostics.SequenceEqual(serial.Render.Diagnostics))
            throw new InvalidDataException($"The {pass} differs from its serial baseline for {id}.");
    }

    private static IsolationResult Check(StressCase item, PdfRenderResult result, MemoryStream output)
    {
        var success = result.Succeeded && result.PageCount == item.MinimumPages && result.BytesWritten == output.Length;
        var rejection = !result.Succeeded && result.PageCount == 0 && result.BytesWritten == 0 && output.Length == 0 &&
            result.Diagnostics is [{ Severity: PdfDiagnosticSeverity.Error } error] && error.Id == item.ExpectedDiagnostic;
        if (!output.CanWrite || !(item.ExpectedDiagnostic is null ? success : rejection))
            throw new InvalidDataException($"Unexpected writer outcome for {item.Id}: {string.Join(", ", result.Diagnostics)}");
        return new(result, output.ToArray());
    }

    private sealed class Rendezvous(StressAssets assets, int participants) : IPdfAssetResolver
    {
        private readonly TaskCompletionSource _allAtFont = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _remaining = participants;

        public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken token) => assets.Resolve(id, token);

        public async ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken token)
        {
            if (id == "body")
            {
                if (Interlocked.Decrement(ref _remaining) == 0)
                    _allAtFont.SetResult();
                await _allAtFont.Task.WaitAsync(token);
            }
            return assets.Resolve(id, token);
        }
    }
}
