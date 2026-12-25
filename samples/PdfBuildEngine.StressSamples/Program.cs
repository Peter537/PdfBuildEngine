using System.Text.Json;
using PdfBuildEngine;
using PdfBuildEngine.StressSamples;
using PdfBuildEngine.Tests;
using PdfBuildEngine.Verification;

if (args is ["--reproduce-stdin", var replayBody, var replayDisplay])
    return await TemplateReplay.Receive(replayBody, replayDisplay);

var evidence = args.LastOrDefault() == "--evidence";
var checkPlacements = args.LastOrDefault() == "--verify-placements";
if (evidence || checkPlacements)
    args = args[..^1];
var proofFontPaths = args.Length >= 7 && args[^3] == "--proof-fonts" ? args[^2..] : null;
if (proofFontPaths is not null)
    args = args[..^3];
var mode = args.Length > 3 && args[3].StartsWith("--", StringComparison.Ordinal) ? args[3] : null;
if (args.Length is < 3 or > 5 || args.Length == 5 && mode is null || proofFontPaths is not null && mode != "--checks" ||
    mode is not (null or "--corpus" or "--discovery" or "--expansion" or "--campaign" or "--company" or "--organisations" or "--navigation" or "--checks" or "--archive-proofs"))
{
    Console.Error.WriteLine("Usage: PdfBuildEngine.StressSamples <output-dir> <body.ttf> <display.ttf> [--corpus|--discovery|--expansion|--campaign|--company|--organisations|--navigation|--checks|--archive-proofs] [case-id] [--proof-fonts <italic.ttf> <identifier.ttf>] [--evidence|--verify-placements]");
    return 2;
}

var proofFonts = proofFontPaths is null ? null : new Dictionary<string, byte[]>(StringComparer.Ordinal)
{
    ["italic"] = await File.ReadAllBytesAsync(proofFontPaths[0]),
    ["identifier"] = await File.ReadAllBytesAsync(proofFontPaths[1])
};
var assets = new StressAssets(await File.ReadAllBytesAsync(args[1]), await File.ReadAllBytesAsync(args[2]), proofFonts);
var selection = mode switch
{
    "--corpus" => StressCases.CreateCorpus(),
    "--discovery" => StressCases.CreateDiscoveryCorpus(),
    "--expansion" => StressCases.CreateExpansionCorpus(),
    "--campaign" => StressCases.CreateCorpus().Concat(StressCases.CreateDiscoveryCorpus()).Concat(StressCases.CreateExpansionCorpus()),
    "--company" => StressCases.CreateCompanyCorpus(),
    "--organisations" => StressCases.CreateOrganisationCorpus(),
    "--navigation" => StressCases.CreateNavigationCases(),
    "--archive-proofs" => StressCases.CreateArchiveProofCases(assets),
    "--checks" => StressCases.CreateVerificationCases().Concat(StressCases.CreateTextFidelityCases(assets.HasProofFonts))
        .Concat(StressCases.CreatePaginationCases(assets.HasProofFonts)).Concat(StressCases.CreateInkClearanceCases())
        .Concat(StressCases.CreateBusinessDataCases())
        .Concat(StressCases.CreateBusinessReaderCases())
        .Concat(StressCases.CreateDispatchReaderCases())
        .Concat(StressCases.CreatePrintCases()).Concat(StressCases.CreateMediaProofs())
        .Concat(StressCases.CreateArchiveProofCases(assets)).Concat(StressCases.CreateChartPrecisionCases())
        .Concat(StressCases.CreateImageInterpretationCases()).Concat(StressCases.CreateFlowInteractionCases())
        .Concat(StressCases.CreateVectorInteractionCases()).Concat(StressCases.CreateSnapshotCases(assets))
        .Concat(StressCases.CreateWriterIsolationCases()),
    _ => StressCases.Create(assets)
};
var caseId = args.Length > (mode is null ? 3 : 4) ? args[^1] : null;
var cases = selection.Where(item => caseId is null || item.Id == caseId).ToArray();
if (cases.Length == 0)
{
    Console.Error.WriteLine("No sample matches that case ID.");
    return 2;
}

var variants = cases.SelectMany(item => new[] { (item, PdfVersion.Pdf17), (item, PdfVersion.Pdf20) }).ToArray();
if (checkPlacements)
{
    var directory = Path.GetFullPath(args[0]);
    var prior = JsonSerializer.Deserialize<SampleResult[]>(await File.ReadAllBytesAsync(Path.Combine(directory, "run-results.json")))!
        .ToDictionary(row => (row.Id, row.Version));
    long placements = 0;
    int documents = 0;
    await Parallel.ForEachAsync(variants.Where(variant => variant.item.ExpectedDiagnostic is null), new ParallelOptions
    {
        MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 4, 1, 4)
    }, (variant, _) =>
    {
        var (item, version) = variant;
        var result = prior[(item.Id, version == PdfVersion.Pdf17 ? "1.7" : "2.0")];
        var source = item.Template is { } template && item.Data is { } data ? PdfTemplateBinder.Bind(template, data).Document : item.Document;
        var engine = new PdfEngine(RenderSettings(item, version).ToOptions(), assets);
        var layout = engine.InspectLayout(source);
        if (result.Status != "Rendered" || result.File is null || layout.Pages.Length != result.Pages ||
            layout.Diagnostics.Any(diagnostic => diagnostic.Severity == PdfDiagnosticSeverity.Error))
            throw new InvalidDataException($"The authored source placement replay differs for {item.Id} ({result.Version}).");
        var path = Path.Combine(directory, result.File);
        Interlocked.Add(ref placements, BrowserExpectation.VerifyExistingPlacements(path, source, layout, engine, item.Probe));
        Interlocked.Increment(ref documents);
        return ValueTask.CompletedTask;
    });
    Console.WriteLine(FormattableString.Invariant($"Verified {placements} authored block placements in {documents} existing PDF results."));
    return 0;
}

var outputDirectory = Directory.CreateDirectory(args[0]);
if (outputDirectory.EnumerateFileSystemInfos().Any())
{
    Console.Error.WriteLine("Choose an empty output directory.");
    return 2;
}

if (evidence)
{
    using var inventory = File.Open(Path.Combine(outputDirectory.FullName, "run-inventory.json"), FileMode.CreateNew);
    await JsonSerializer.SerializeAsync(inventory, variants.Select(variant => new
    {
        variant.item.Id,
        Version = variant.Item2 == PdfVersion.Pdf17 ? "1.7" : "2.0",
        variant.item.MinimumPages,
        variant.item.ExpectedDiagnostic
    }));
}
var concurrent = new Dictionary<PdfVersion, Dictionary<string, IsolationResult>>();
if (cases.Any(StressCases.IsWriterIsolation))
    foreach (var version in new[] { PdfVersion.Pdf17, PdfVersion.Pdf20 })
        concurrent.Add(version, await WriterIsolationProof.Run(version, assets));

var results = new SampleResult[variants.Length];
await Parallel.ForEachAsync(Enumerable.Range(0, variants.Length), new ParallelOptions
{
    MaxDegreeOfParallelism = evidence ? Math.Clamp(Environment.ProcessorCount / 4, 1, 4) : 1
}, async (index, _) =>
{
    var (item, version) = variants[index];
    var result = await Run(item, version);
    results[index] = result;
    Console.WriteLine(FormattableString.Invariant(
        $"{result.Id} {result.Version} {result.Status} ({result.Pages} pages) {string.Join(" | ", result.Observations)}"));
});

using (var manifest = File.Open(Path.Combine(outputDirectory.FullName, "run-results.json"), FileMode.CreateNew))
    await JsonSerializer.SerializeAsync(manifest, results, new JsonSerializerOptions { WriteIndented = true });

return results.All(result => result.Status is "Rendered" or "Expected rejection") ? 0 : 1;

static PdfRenderSettings RenderSettings(StressCase item, PdfVersion version) => new(version,
    CompressStreams: !item.Uncompressed, Limits: item.Limits,
    FallbackFonts: item.FallbackFonts.IsDefault ? ["display"] : item.FallbackFonts);

async Task<SampleResult> Run(StressCase item, PdfVersion version)
{
    var versionLabel = version == PdfVersion.Pdf17 ? "1.7" : "2.0";
    var observations = new List<string>();
    var diagnostics = new List<SampleDiagnostic>();
    var roles = new List<string>();
    string? filename = null;
    var pages = 0;
    SampleResult Result(string status) => new(item.Id, item.Purpose, versionLabel, item.ExpectedDiagnostic,
        status, pages, filename, observations, roles, diagnostics);

    try
    {
        var settings = RenderSettings(item, version);
        var engine = new PdfEngine(settings.ToOptions(), assets);
        var document = item.Document;
        using var destination = new MemoryStream();
        byte[]? freshReplay = null;
        PdfRenderResult render;
        if (item.Template is { } template && item.Data is { } data)
        {
            var saved = new PdfSavedTemplate(template, settings, item.DeclaredAssets);
            var canonical = PdfArchive.SaveTemplate(saved);
            var loaded = PdfArchive.LoadTemplate(canonical);
            var canonicalData = PdfArchive.SaveTemplateData(data);
            var loadedData = PdfArchive.LoadTemplateData(canonicalData);
            if (!canonical.AsSpan().SequenceEqual(PdfArchive.SaveTemplate(loaded)))
                observations.Add("Template archive changed after load and resave.");
            if (!canonicalData.AsSpan().SequenceEqual(PdfArchive.SaveTemplateData(loadedData)))
                observations.Add("Template data changed after load and resave.");
            document = PdfTemplateBinder.Bind(loaded.Template, loadedData).Document;
            var recorded = engine.RenderRecorded(loaded, loadedData, destination);
            render = recorded.Render;
            if (recorded.Record is { } record)
            {
                var canonicalRecord = PdfArchive.SaveReproduction(record);
                var loadedRecord = PdfArchive.LoadReproduction(canonicalRecord);
                if (!canonicalRecord.AsSpan().SequenceEqual(PdfArchive.SaveReproduction(loadedRecord)))
                    observations.Add("Reproduction record changed after load and resave.");
                if (item.FreshReplay)
                {
                    freshReplay = await TemplateReplay.ReplayInNewProcess(args[1], args[2], canonical, canonicalData, canonicalRecord);
                    if (!destination.ToArray().AsSpan().SequenceEqual(freshReplay))
                        observations.Add("The clean-process replay did not reproduce the same bytes.");
                }
                else
                {
                    using var reproduced = new MemoryStream();
                    if (!engine.Reproduce(loaded, loadedData, loadedRecord, reproduced).Render.Succeeded ||
                        !destination.ToArray().AsSpan().SequenceEqual(reproduced.ToArray()))
                        observations.Add("The saved reproduction record did not reproduce the same bytes.");
                }
            }
            else if (render.Succeeded)
            {
                observations.Add("Recorded rendering succeeded without a reproduction record.");
            }
        }
        else if (item.VerifyArchive)
        {
            var canonical = PdfArchive.SaveDocument(new PdfSavedDocument(document, settings, item.DeclaredAssets));
            var loaded = PdfArchive.LoadDocument(canonical);
            if (!canonical.AsSpan().SequenceEqual(PdfArchive.SaveDocument(loaded)))
                observations.Add("Document archive changed after load and resave.");
            var recorded = engine.RenderRecorded(loaded, destination);
            render = recorded.Render;
            if (render.Succeeded)
            {
                using var reproduced = new MemoryStream();
                if (recorded.Record is not { } record ||
                    !engine.Reproduce(loaded, PdfArchive.LoadReproduction(PdfArchive.SaveReproduction(record)), reproduced).Render.Succeeded ||
                    !destination.ToArray().AsSpan().SequenceEqual(reproduced.ToArray()))
                    observations.Add("The document reproduction record did not reproduce the same bytes.");
            }
        }
        else if (StressCases.IsWriterIsolation(item))
        {
            var checkedRender = concurrent[version][item.Id];
            render = checkedRender.Render;
            destination.Write(checkedRender.Bytes);
        }
        else
        {
            render = engine.Render(document, destination);
        }

        foreach (var diagnostic in render.Diagnostics)
        {
            diagnostics.Add(new(diagnostic.Id, diagnostic.Severity.ToString()));
            observations.Add($"{diagnostic.Id} [{diagnostic.Severity}] {diagnostic.Path} {diagnostic.Message}".Trim());
        }
        if (!render.Succeeded)
        {
            var expected = item.ExpectedDiagnostic is { } id && destination.Length == 0 &&
                render.Diagnostics is [{ Severity: PdfDiagnosticSeverity.Error } error] && error.Id == id;
            return Result(expected ? "Expected rejection" : "Unexpected rejection");
        }

        var renderedBytes = freshReplay ?? destination.ToArray();
        var bytes = BrowserExpectation.ApplyControl(renderedBytes, item.Probe);
        filename = $"{item.Id}-pdf{(version == PdfVersion.Pdf17 ? "17" : "20")}.pdf";
        using (var file = File.Open(Path.Combine(outputDirectory.FullName, filename), FileMode.CreateNew))
            await file.WriteAsync(bytes);
        pages = render.PageCount;
        PdfInspector? inspected = null;
        try
        {
            inspected = new PdfInspector(bytes);
            roles.AddRange(TagInspector.Validate(inspected));
            if (inspected.Header != $"%PDF-{versionLabel}" || inspected.Pages.Length != pages || pages < item.MinimumPages)
                observations.Add("File version or page count differs from the public result or the sample expectation.");
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or KeyNotFoundException)
        {
            observations.Add($"The structure inspector rejected the file ({error.GetType().Name}).");
        }

        using var asynchronous = new MemoryStream();
        var asyncRender = await engine.RenderAsync(document, asynchronous);
        if (!asyncRender.Succeeded || !renderedBytes.AsSpan().SequenceEqual(asynchronous.ToArray()))
            observations.Add("Synchronous and asynchronous rendering did not produce the same bytes.");

        var layout = engine.InspectLayout(document);
        if (layout.Pages.Length != pages || layout.Diagnostics.Any(diagnostic => diagnostic.Severity == PdfDiagnosticSeverity.Error))
            observations.Add("Layout inspection and rendering disagree about the resolved pages.");
        if (evidence && observations.Count == 0)
        {
            if (item.Id == "pagination-soft-line-budget")
            {
                var letters = layout.Items.Single(block => block.ElementId == "letters").Bounds;
                var breaks = layout.Items.Single(block => block.ElementId == "breaks").Bounds;
                if (letters.Y != 0 || letters.Height != 30 || breaks.Y != 30 || breaks.Height != 50)
                    throw new InvalidDataException("The soft-wrap control must retain three wrapped and five explicit lines.");
            }
            var tableRows = item.Id switch
            {
                _ when item.Id.StartsWith("pagination-valve-audit-", StringComparison.Ordinal) => StressCases.VerifyValveAudit(item.Id, inspected!),
                _ when item.Id.StartsWith("precision-calibration", StringComparison.Ordinal) => StressCases.VerifyChartPrecision(inspected!),
                _ => BusinessDataChecks.Verify(item, document, inspected!)
            };
            if (item.Id is "nav-reader-bulletin" or "nav-reader-bulletin-quad-fault")
                ReaderNavigationChecks.Verify(inspected!, item.Probe?.Fault == "quad");
            BusinessReaderChecks.Verify(item.Id, inspected!);
            StressCases.VerifyCollectionAppointment(item.Id, inspected!);
            StressCases.VerifyImageInterpretations(item.Id, inspected!);
            StressCases.VerifyFlowInteractions(item.Id, inspected!);
            StressCases.VerifyVectorInteractions(item.Id, inspected!);
            StressCases.VerifySnapshotCases(item.Id, inspected!);
            ArchiveProofChecks.Verify(item, inspected!);
            await BrowserExpectation.Write(outputDirectory.FullName, item.Id, filename, bytes, document, layout, item.Probe,
                inspected, item.AuthoredPages, tableRows, item.RasterSamples, StressCases.NavigationWitnesses(item.Id), item.InkRegions);
        }

        return Result(item.ExpectedDiagnostic is not null ? "Unexpected acceptance"
            : observations.Count == 0 ? "Rendered" : "Failed check");
    }
    catch (PdfPersistenceException error)
    {
        diagnostics.Add(new(error.Diagnostic.Id, error.Diagnostic.Severity.ToString()));
        observations.Add($"{error.Diagnostic.Id} {error.Diagnostic.Path} {error.Diagnostic.Message}".Trim());
        return Result(filename is null && error.Diagnostic.Id == item.ExpectedDiagnostic
            ? "Expected rejection" : "Unexpected rejection");
    }
    catch (Exception error)
    {
        observations.Add($"{error.GetType().Name} {error.Message}");
        return Result("Execution error");
    }
}

internal sealed record SampleResult(string Id, string Purpose, string Version, string? ExpectedDiagnostic, string Status,
    int Pages, string? File, List<string> Observations, List<string> Roles, List<SampleDiagnostic> Diagnostics);

internal sealed record SampleDiagnostic(string Id, string Severity);
