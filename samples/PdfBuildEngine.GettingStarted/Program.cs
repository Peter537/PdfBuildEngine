using PdfBuildEngine;
using PdfBuildEngine.GettingStarted;
#if CORPUS_EVIDENCE
using PdfBuildEngine.Verification;

var evidence = args.LastOrDefault() == "--evidence";
var checkPlacements = args.LastOrDefault() == "--verify-placements";
if (evidence || checkPlacements)
    args = args[..^1];
var legacy = (evidence || checkPlacements) && args.LastOrDefault() == "--legacy-fixture";
if (legacy)
    args = args[..^1];
#else
const bool legacy = false;
#endif

if (args.Length is < 2 or > 3 || (args.Length == 3 && args[2] != "--pdf20"))
{
    Console.Error.WriteLine("Usage: <font.ttf> <new-output.pdf> [--pdf20]");
    return 2;
}

using var cancellation = new CancellationTokenSource();
ConsoleCancelEventHandler cancel = (_, request) =>
{
    request.Cancel = true;
    cancellation.Cancel();
};
Console.CancelKeyPress += cancel;
try
{
    return await RunAsync(args, legacy, cancellation.Token);
}
catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
{
    Console.Error.WriteLine("PDF generation cancelled.");
    return 130;
}
catch (IOException failure)
{
    Console.Error.WriteLine(failure.Message);
    return 3;
}
finally
{
    Console.CancelKeyPress -= cancel;
}

async Task<int> RunAsync(string[] arguments, bool useLegacyFixture, CancellationToken cancellationToken)
{
    var font = await File.ReadAllBytesAsync(arguments[0], cancellationToken);
    var version = arguments.Length == 3 ? PdfVersion.Pdf20 : PdfVersion.Pdf17;
    var engine = new PdfEngine(new PdfEngineOptions(version), new ReportFont(font));
    var document = useLegacyFixture ? PdfDocument.Create("Stock summary", "en-GB", "report-font", doc =>
        doc.Page(PdfPageSize.A4, page => page
            .Place(new PdfHeading("heading", 1, "Stock summary"), new PdfBox(36, 36, 500, 24))
            .Place(new PdfParagraph("status", [new PdfRun("Status: "), new PdfRun("På lager", "da-DK")]),
                new PdfBox(36, 72, 500, 20))))
        : PdfDocument.Create("A letter from Harbour Workshop", "en-GB", "report-font", doc =>
            doc.Page(PdfPageSize.A4, page => page.Flow(new PdfPageFlow(
                [
                    new PdfHeading("heading", 1, "Welcome to Harbour Workshop"),
                    new PdfParagraph("date", "4 December 2026"),
                    new PdfParagraph("salutation", "Dear Alex,"),
                    new PdfParagraph("welcome", "Thank you for joining our winter repair programme. Your first session starts at 10 am on Saturday in the workshop beside the south entrance."),
                    new PdfParagraph("details", "Bring the item you would like to repair and any spare parts you already have. We will provide tools, safety equipment and a place to work."),
                    new PdfParagraph("signoff", "See you on Saturday,\nThe Harbour Workshop team")
                ], new PdfInsets(60)))));

#if CORPUS_EVIDENCE
    if (checkPlacements)
    {
        _ = BrowserExpectation.VerifyExistingPlacements(arguments[1], document, engine.InspectLayout(document), engine);
        return 0;
    }
#endif

    var result = await PublishPdf.WriteAsync(arguments[1],
        (stream, token) => engine.RenderAsync(document, stream, token), cancellationToken);
    foreach (var diagnostic in result.Diagnostics)
        Console.Error.WriteLine($"{diagnostic.Id} {diagnostic.Path} {diagnostic.Message}");
    if (!result.Succeeded)
        return 1;

#if CORPUS_EVIDENCE
    if (evidence)
    {
        var file = new FileInfo(arguments[1]);
        await BrowserExpectation.Write(file.DirectoryName!, useLegacyFixture ? "getting-started" : "intro-letter", file.Name,
            await File.ReadAllBytesAsync(file.FullName, cancellationToken), document, engine.InspectLayout(document));
    }
#endif
    Console.WriteLine(FormattableString.Invariant($"Wrote {result.PageCount} page and {result.BytesWritten} bytes."));
    return 0;
}

internal sealed class ReportFont(ReadOnlyMemory<byte> font) : IPdfAssetResolver
{
    public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (id == "report-font")
            return font;
        return null;
    }

    public ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken cancellationToken)
        => ValueTask.FromResult(Resolve(id, cancellationToken));
}
