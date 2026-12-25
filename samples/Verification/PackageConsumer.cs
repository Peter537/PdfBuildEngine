using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PdfBuildEngine;
using PdfBuildEngine.Tests;
using PdfBuildEngine.Verification;

if (args.Length != 11)
    return 2;

var font = await File.ReadAllBytesAsync(args[0]);
var display = await File.ReadAllBytesAsync(args[1]);
var pixels = await File.ReadAllBytesAsync(args[2]);
var directory = args[3];
var loadedLibrarySha256 = VerifyDebugPaths(args[4]);
VerifyPublicApi(args[5]);
var assets = new ConsumerAssets(font, display, pixels);
var tutorialFont = await File.ReadAllBytesAsync(args[8]);
var photo = await File.ReadAllBytesAsync(args[9]);
var marker = new PdfAssetHash("depot-pixels", Convert.ToHexString(SHA256.HashData(pixels)));
var legacyPixels = (byte[])pixels.Clone();
legacyPixels[0] ^= 0x40;
var legacyMarker = new PdfAssetHash(marker.Id, Convert.ToHexString(SHA256.HashData(legacyPixels)));
var document = new PdfDocument("Depot inspection", "en-GB", "body",
[
    new(PdfPageSize.Letter,
    [
        new(new PdfHeading("title", 1, "Depot inspection") { Style = new() { Font = "display" } }, new(36, 36, 480, 28)),
        new(new PdfParagraph("result", "Recorded variance"), new(36, 82, 480, 24)),
        new(new PdfLink("move", "Open the verification record", "record"), new(36, 118, 480, 22)),
        new(new PdfImage("swatch", "marker-placeholder", PdfImageFormat.RawRgb, "Four inspection marker colors.",
            Width: 2, Height: 2), new(36, 154, 72, 72)),
        new(new PdfStack("legacy-marker", [new PdfImage("old-swatch", marker.Id, PdfImageFormat.RawRgb,
            "Superseded inspection marker colors.", Width: 2, Height: 2, FlowHeight: 72)]), new(36, 250, 72, 72))
    ]) { Label = "Summary" },
    new(PdfPageSize.Letter,
    [
        new(new PdfHeading("record", 2, "Verification record") { Style = new() { Font = "display" } }, new(36, 116, 480, 28)),
        new(new PdfParagraph("note", [new("Status: "), new("Vérifié", "fr-FR")]), new(36, 156, 480, 24)),
        new(new PdfLink("return", "Return to the depot summary", "title"), new(36, 194, 480, 22))
    ]) { Label = "Record" }
]);
var template = new PdfTemplate(document,
    [new("variance", PdfTemplateType.Decimal), new("marker", PdfTemplateType.Asset),
     new("showLegacy", PdfTemplateType.Boolean, Default: new PdfTemplateFlag(false)),
     new("auditNote", PdfTemplateType.Text, Required: false)],
    [new PdfBindText("result", "variance", "#,##0.00", Prefix: "Recorded variance: "),
     new PdfBindImage("swatch", "marker"), new PdfBindCondition("legacy-marker", "showLegacy")], "en-GB");
var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
    .Add("variance", new PdfTemplateNumber(-1234.5m))
    .Add("marker", new PdfTemplateAsset(marker)));
var dataBytes = PdfArchive.SaveTemplateData(data);
var loadedData = PdfArchive.LoadTemplateData(dataBytes);
Require(PdfArchive.SaveTemplateData(loadedData).AsSpan().SequenceEqual(dataBytes), "Saved data is not canonical.");

var consumerOutputs = new List<ConsumerOutput>();
foreach (var version in new[] { PdfVersion.Pdf17, PdfVersion.Pdf20 })
{
    var snapshot = PdfArchive.SaveTemplate(new(template, new(version), [legacyMarker]));
    var saved = PdfArchive.LoadTemplate(snapshot);
    Require(PdfArchive.SaveTemplate(saved).AsSpan().SequenceEqual(snapshot), "The saved template is not canonical.");
    var bound = PdfTemplateBinder.Bind(saved.Template, loadedData);
    var engine = new PdfEngine(saved.Settings.ToOptions(), assets);
    using var sync = new MemoryStream();
    var first = engine.RenderRecorded(saved, loadedData, sync);
    Require(first.Render.Succeeded && first.Record is not null, "Recording the loaded template failed.");
    using var output = new MemoryStream();
    var rendered = await engine.RenderAsync(bound.Document, output);
    var bytes = ReplayBorrowedAssets(saved, loadedData, assets, [font, pixels, display]);
    Require(rendered.Succeeded && rendered.PageCount == 2 && rendered.BytesWritten == bytes.Length
        && sync.ToArray().AsSpan().SequenceEqual(bytes) && output.ToArray().AsSpan().SequenceEqual(bytes),
        "The package render did not reproduce across stream entry points.");
    var pdf = new PdfInspector(bytes);
    var suffix = version == PdfVersion.Pdf17 ? "17" : "20";
    Require(pdf.Header == (version == PdfVersion.Pdf17 ? "%PDF-1.7" : "%PDF-2.0"), "The package selected the wrong version.");
    Require(Encoding.ASCII.GetString((byte[])pdf.Catalog["Lang"]) == "en-GB", "The package lost the document language.");
    Require(TagInspector.Validate(pdf).SequenceEqual(["/Document", "/H1", "/P", "/P", "/Link", "/Figure", "/H2", "/P", "/Span", "/P", "/Link"]),
        "The package emitted an unexpected tag order.");
    var resources = PdfInspector.Dictionary(pdf.Pages[0]["Resources"]);
    Require(PdfInspector.Dictionary(resources["Font"]).Count == 2 &&
        pdf.Payload(PdfInspector.Dictionary(resources["XObject"]).Values.Single()).AsSpan().SequenceEqual(pixels),
        "The package did not embed both supplied fonts and the exact marker pixels.");
    var filename = $"package-consumer-pdf{suffix}.pdf";
    await using (var file = new FileStream(Path.Combine(directory, filename), FileMode.CreateNew, FileAccess.Write))
        await file.WriteAsync(bytes);
    await BrowserExpectation.Write(directory, "package-consumer", filename, bytes, bound.Document,
        engine.InspectLayout(bound.Document), inspection: pdf,
        authoredPages:
        [
            new(612, 792, "Depot inspectionRecorded variance: -1,234.50Open the verification record", "Summary"),
            new(612, 792, "Verification recordStatus: VérifiéReturn to the depot summary", "Record")
        ],
        rasterSamples:
        [
            new(1, 54, 172, new(43, 109, 199)), new(1, 90, 172, new(234, 173, 64)),
            new(1, 54, 208, new(20, 118, 95)), new(1, 90, 208, new(147, 63, 117))
        ]);
    consumerOutputs.Add(CaptureOutput(directory, filename, bytes, first.Record!));
    consumerOutputs.Add(await WriteLocalizedLedger(directory, version, assets, changedSign: false));
    consumerOutputs.Add(await WriteLocalizedLedger(directory, version, assets, changedSign: true));
    consumerOutputs.Add(await WriteExposureAudit(directory, version, assets, changedAlpha: false));
    consumerOutputs.Add(await WriteExposureAudit(directory, version, assets, changedAlpha: true));
    Add(await PackageReleaseExamples.RegisterTutorial(directory, version, args[6], args[7], tutorialFont));
    foreach (var workshop in await PackageReleaseExamples.RegisterWorkshop(directory, version, args[10], tutorialFont))
        Add(workshop);
    Add(await PackageReleaseExamples.WriteLocalizedPhoto(directory, version, tutorialFont, photo, fault: false));
    Add(await PackageReleaseExamples.WriteLocalizedPhoto(directory, version, tutorialFont, photo, fault: true));
}

void Add(ReleaseExampleOutput output)
    => consumerOutputs.Add(new(output.File, output.Bytes, output.Sha256, output.SidecarSha256));
await File.WriteAllTextAsync(Path.Combine(directory, "consumer-results.json"),
    JsonSerializer.Serialize(new { loadedLibrarySha256, outputs = consumerOutputs }, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
Console.WriteLine("Local package consumer passed PDF 1.7 and 2.0.");
return 0;

static async Task<ConsumerOutput> WriteLocalizedLedger(string directory, PdfVersion version, IPdfAssetResolver assets, bool changedSign)
{
    var table = new PdfTable("ledger", ["Note", "Montant"], []);
    var document = new PdfDocument("Révision", "fr-FR", "body",
        [new(PdfPageSize.Letter, [new(table, new(36, 36, 470, 150))])]);
    var fields = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("note", PdfTemplateType.Text)
        .Add("lang", PdfTemplateType.Text).Add("amount", PdfTemplateType.Decimal);
    var template = new PdfTemplate(document, [new("rows", PdfTemplateType.Rows, Fields: fields)],
        [new PdfBindRows("ledger", "rows", [new("note") { LanguageField = "lang" }, new("amount", "#,##0.00")])], "da-DK");
    var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
        .Add("rows", new PdfTemplateRows([
            Row("Efterregulering", "da-DK", changedSign ? 1234.50m : -1234.50m),
            Row("Crédit", "", 1234.50m)])));
    var canonical = PdfArchive.SaveTemplate(new PdfSavedTemplate(template, new PdfRenderSettings(version)));
    var dataBytes = PdfArchive.SaveTemplateData(data);
    var saved = PdfArchive.LoadTemplate(canonical);
    var loaded = PdfArchive.LoadTemplateData(dataBytes);
    Require(canonical.AsSpan().SequenceEqual(PdfArchive.SaveTemplate(saved)) &&
        dataBytes.AsSpan().SequenceEqual(PdfArchive.SaveTemplateData(loaded)), "The localized archive was not canonical.");
    var engine = new PdfEngine(saved.Settings.ToOptions(), assets);
    using var first = new ForwardOutput();
    var recording = WithCulture("en-US", () => engine.RenderRecorded(saved, loaded, first));
    Require(recording.Render.Succeeded && recording.Render.PageCount == 1 && recording.Record is not null,
        "Recording the localized ledger failed.");
    var record = PdfArchive.LoadReproduction(PdfArchive.SaveReproduction(recording.Record!));
    using var replayOutput = new ForwardOutput();
    var replay = WithCulture("fr-FR", () => engine.Reproduce(saved, loaded, record, replayOutput));
    var bytes = replayOutput.ToArray();
    Require(replay.Render.Succeeded && first.ToArray().AsSpan().SequenceEqual(bytes),
        "The localized template archive replay changed its output.");
    var bound = PdfTemplateBinder.Bind(saved.Template, loaded);
    var savedDocument = PdfArchive.SaveDocument(new PdfSavedDocument(bound.Document, saved.Settings, bound.Assets));
    var standalone = PdfArchive.LoadDocument(savedDocument);
    using var directOutput = new ForwardOutput();
    Require(engine.RenderRecorded(standalone, directOutput).Render.Succeeded &&
        directOutput.ToArray().AsSpan().SequenceEqual(bytes), "The localized standalone archive changed the template output.");
    if (!changedSign)
    {
        using var rejected = new ForwardOutput();
        var wrongHash = record with { PdfSha256 = new string('0', 64) };
        RequireUnwritten(engine.Reproduce(saved, loaded, wrongHash, rejected), "REP003", rejected,
            "The localized replay accepted an incorrect staged-PDF digest.");
        using var changed = new ForwardOutput();
        var signedRows = (PdfTemplateRows)loaded.Values["rows"];
        var unsignedRow = signedRows.Value[0].SetItem("amount", new PdfTemplateNumber(1234.50m));
        var changedRows = new PdfTemplateRows(signedRows.Value.SetItem(0, unsignedRow));
        var otherData = new PdfTemplateData(loaded.Values.SetItem("rows", changedRows));
        RequireUnwritten(engine.Reproduce(saved, otherData, record, changed), "REP001", changed,
            "The localized replay accepted a changed input sign against the original record.");
    }

    var suffix = version == PdfVersion.Pdf17 ? "17" : "20";
    var id = changedSign ? "package-settlement-sign-fault" : "package-settlement";
    var file = $"{id}-pdf{suffix}.pdf";
    var pdf = new PdfInspector(bytes);
    var literal = "NoteMontantEfterregulering" + (changedSign ? "1.234,50" : "-1.234,50") + "Crédit1.234,50";
    await using (var destination = new FileStream(Path.Combine(directory, file), FileMode.CreateNew, FileAccess.Write))
        await destination.WriteAsync(bytes);
    await BrowserExpectation.Write(directory, id, file, bytes, bound.Document, engine.InspectLayout(bound.Document),
        probe: new VerificationProbe(Fault: changedSign ? "locale-text" : null, PageText: "Efterregulering-1.234,50"),
        inspection: pdf, authoredPages: [new(612, 792, literal)]);
    return CaptureOutput(directory, file, bytes, record);

    static ImmutableDictionary<string, PdfTemplateValue> Row(string note, string language, decimal value) =>
        ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("note", new PdfTemplateText(note))
            .Add("lang", new PdfTemplateText(language)).Add("amount", new PdfTemplateNumber(value));
}

static async Task<ConsumerOutput> WriteExposureAudit(string directory, PdfVersion version, IPdfAssetResolver parent, bool changedAlpha)
{
    byte[] pixels = [17, 107, 199, 255, 17, 107, 199, 0, 234, 170, 59, 255];
    var changed = (byte[])pixels.Clone();
    changed[7] = 255;
    var alpha = changedAlpha ? changed : pixels;
    var asset = new PdfAssetHash("Tile", Convert.ToHexString(SHA256.HashData(alpha)));
    var padding = new PdfStyle { Padding = new PdfInsets(0) };
    var document = new PdfDocument("Exposure audit", "en-GB", "body",
    [
        new(PdfPageSize.Letter,
        [
            new(new PdfHeading("reference", 1, "Exposure audit") { Style = padding }, new(36, 20, 480, 28)),
            new(new PdfImage("reference-colors", "tile", PdfImageFormat.RawRgb, "Unmasked reference colors.", "RGB colors",
                Width: 2, Height: 2), new(36, 64, 72, 86)),
            new(new PdfImage("exposure-strip", "placeholder", PdfImageFormat.RawRgba, "Left and right positions are exposed.",
                "Exposure strip", Width: 3, Height: 1), new(156, 64, 108, 50)),
            new(new PdfLink("open-decision", "Open the exposure decision", "decision"), new(36, 164, 330, 22))
        ]) { Label = "Reference" },
        new(PdfPageSize.Letter,
        [
            new(new PdfHeading("decision", 2, "Exposure decision") { Style = padding }, new(36, 36, 480, 28)),
            new(new PdfParagraph("decision-code", "Released L-15"), new(36, 78, 450, 25)),
            new(new PdfLink("return-reference", "Return to the exposure audit", "reference"), new(36, 130, 330, 22))
        ]) { Label = "Decision" }
    ]);
    var template = new PdfTemplate(document, [new("swatch", PdfTemplateType.Asset)], [new PdfBindImage("exposure-strip", "swatch")]);
    var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("swatch", new PdfTemplateAsset(asset)));
    var source = PdfArchive.LoadTemplate(PdfArchive.SaveTemplate(new PdfSavedTemplate(template, new PdfRenderSettings(version))));
    var input = PdfArchive.LoadTemplateData(PdfArchive.SaveTemplateData(data));
    var forward = new OffsetImageAssets(parent, pixels, alpha, reverse: false);
    var engine = new PdfEngine(source.Settings.ToOptions(), forward);
    using var first = new ForwardOutput();
    var recording = engine.RenderRecorded(source, input, first);
    Require(recording.Render.Succeeded && recording.Render.PageCount == 2 && recording.Record is not null && first.CanWrite,
        "The borrowed exposure assets could not be recorded. " +
        string.Join(", ", recording.Render.Diagnostics.Select(diagnostic => $"{diagnostic.Id} {diagnostic.Path}")));
    var record = PdfArchive.LoadReproduction(PdfArchive.SaveReproduction(recording.Record!));
    Require(record.Assets.Length == 3 && record.Assets.Single(x => x.Id == "Tile").Sha256 == asset.Sha256 &&
        record.Assets.Single(x => x.Id == "tile").Sha256 == Convert.ToHexString(SHA256.HashData(pixels)),
        "The color reference and strip lost their separate persisted asset identities.");
    Require(forward.Reads.Order(StringComparer.Ordinal).SequenceEqual(["Tile", "tile"]),
        "The separate source identifiers were not read exactly once.");
    if (!changedAlpha)
    {
        var mismatch = new PdfEngine(source.Settings.ToOptions(), new OffsetImageAssets(parent, pixels, changed, reverse: false));
        using var rejected = new ForwardOutput();
        RequireUnwritten(mismatch.Reproduce(source, input, record, rejected), "REP002", rejected,
            "The historical exposure record accepted an altered alpha byte.");
    }

    var reversed = new OffsetImageAssets(parent, pixels, alpha, reverse: true);
    var replayEngine = new PdfEngine(source.Settings.ToOptions(), reversed);
    using var replayOutput = new ForwardOutput();
    var replay = replayEngine.Reproduce(source, input, record, replayOutput);
    var bytes = replayOutput.ToArray();
    Require(replay.Render.Succeeded && first.ToArray().AsSpan().SequenceEqual(bytes) && replayOutput.CanWrite &&
        reversed.Reads.Order(StringComparer.Ordinal).SequenceEqual(["Tile", "tile"]),
        "The same pixels at different borrowed offsets did not replay exactly.");
    var bound = PdfTemplateBinder.Bind(source.Template, input);
    var suffix = version == PdfVersion.Pdf17 ? "17" : "20";
    var id = changedAlpha ? "package-exposure-alpha-control" : "package-exposure-audit";
    var file = $"{id}-pdf{suffix}.pdf";
    var pdf = new PdfInspector(bytes);
    Require(TagInspector.Validate(pdf).SequenceEqual(
        ["/Document", "/H1", "/Figure", "/Caption", "/Figure", "/Caption", "/P", "/Link", "/H2", "/P", "/P", "/Link"]),
        "The exposure audit did not retain both distinct figures and captions.");
    await using (var destination = new FileStream(Path.Combine(directory, file), FileMode.CreateNew, FileAccess.Write))
        await destination.WriteAsync(bytes);
    await BrowserExpectation.Write(directory, id, file, bytes, bound.Document, engine.InspectLayout(bound.Document),
        probe: new VerificationProbe(Fault: changedAlpha ? "blank-ink" : null, ClearArea: new(206, 78, 8, 8)),
        inspection: pdf,
        authoredPages:
        [
            new(612, 792, "Exposure auditRGB colorsExposure stripOpen the exposure decision", "Reference"),
            new(612, 792, "Exposure decisionReleased L-15Return to the exposure audit", "Decision")
        ],
        rasterSamples:
        [
            new(1, 54, 82, new(17, 107, 199), 0), new(1, 90, 82, new(255, 17, 107), 0),
            new(1, 54, 118, new(199, 0, 234), 0), new(1, 90, 118, new(170, 59, 255), 0),
            new(1, 174, 82, new(17, 107, 199), 0), new(1, 246, 82, new(234, 170, 59), 0)
        ],
        navigationWitnesses: new Dictionary<string, VerificationPoint>
        {
            ["reference"] = new(1, 36, 772),
            ["decision"] = new(2, 36, 756)
        });
    return CaptureOutput(directory, file, bytes, record);
}

static PdfRecordedRender WithCulture(string name, Func<PdfRecordedRender> render)
{
    var before = CultureInfo.CurrentCulture;
    try
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
        return render();
    }
    finally
    {
        CultureInfo.CurrentCulture = before;
    }
}

static ConsumerOutput CaptureOutput(string directory, string filename, byte[] bytes, PdfReproductionRecord record)
{
    var digest = Convert.ToHexString(SHA256.HashData(bytes));
    Require(record.Bytes == bytes.Length && record.PdfSha256 == digest, "The replay record does not identify the emitted PDF.");
    using var expectation = File.OpenRead(Path.Combine(directory, filename + ".json"));
    return new(filename, bytes.Length, digest, Convert.ToHexString(SHA256.HashData(expectation)));
}

static byte[] ReplayBorrowedAssets(PdfSavedTemplate source, PdfTemplateData data, IPdfAssetResolver originals, byte[][] supplied)
{
    var ids = new[] { "body", "depot-pixels", "display" };
    var resolver = new BorrowedAssets(originals, supplied.Max(bytes => bytes.Length));
    var engine = new PdfEngine(source.Settings.ToOptions(), resolver);
    using var first = new ForwardOutput();
    var recording = engine.RenderRecorded(source, data, first);
    Require(recording.Render.Succeeded && recording.Record is not null && first.CanWrite && first.Writes > 0,
        "Recording caller-owned asset slices to a forward-only destination failed.");
    var expected = ids.Zip(supplied, (id, bytes) => new PdfAssetHash(id, Convert.ToHexString(SHA256.HashData(bytes))));
    var saved = PdfArchive.SaveReproduction(recording.Record!);
    var record = PdfArchive.LoadReproduction(saved);
    Require(record.Assets.SequenceEqual(expected) && saved.AsSpan().SequenceEqual(PdfArchive.SaveReproduction(record)),
        "The persisted record did not capture the exact caller-owned asset slices.");
    CheckReads();

    resolver.Reads.Clear();
    var bound = PdfTemplateBinder.Bind(source.Template, data);
    var standaloneBytes = PdfArchive.SaveDocument(new PdfSavedDocument(bound.Document, source.Settings, bound.Assets));
    var standalone = PdfArchive.LoadDocument(standaloneBytes);
    Require(PdfArchive.SaveDocument(standalone).AsSpan().SequenceEqual(standaloneBytes),
        "The standalone archive did not round-trip canonically.");
    using var separate = new ForwardOutput();
    var direct = engine.RenderRecorded(standalone, separate);
    Require(direct.Render.Succeeded && direct.Record is { } directRecord &&
        record.TemplateSha256 is not null && record.DataSha256 is not null &&
        directRecord.TemplateSha256 is null && directRecord.DataSha256 is null &&
        directRecord.DocumentSha256 == record.DocumentSha256 && directRecord.Assets.SequenceEqual(record.Assets) &&
        directRecord.PdfSha256 == record.PdfSha256 && separate.CanWrite &&
        separate.ToArray().AsSpan().SequenceEqual(first.ToArray()), "The standalone archive did not record the same document.");
    CheckReads();
    resolver.Reads.Clear();
    using var wrongRoute = new ForwardOutput();
    var mismatched = engine.Reproduce(standalone, record, wrongRoute);
    RequireUnwritten(mismatched, "REP001", wrongRoute, "A template reproduction record accepted the document overload.");
    Require(resolver.Reads.Count == 0, "A wrong-route reproduction read assets.");

    var withLegacy = data with { Values = data.Values.SetItem("showLegacy", new PdfTemplateFlag(true)) };
    using var conflict = new ForwardOutput();
    RequireUnwritten(engine.RenderRecorded(source, withLegacy, conflict), "REP002", conflict,
        "Two active declarations for the same marker with different bytes must reject.");
    Require(resolver.Reads.Count == 0, "A declaration conflict read assets.");

    var withNote = data with { Values = data.Values.SetItem("auditNote", new PdfTemplateText("Archived after review.")) };
    using var revised = new ForwardOutput();
    var revision = engine.RenderRecorded(source, withNote, revised);
    Require(revision.Render.Succeeded && revision.Record is { } revisedRecord &&
        revisedRecord.DataSha256 != record.DataSha256 && revisedRecord.TemplateSha256 == record.TemplateSha256 &&
        revisedRecord.DocumentSha256 == record.DocumentSha256 && revisedRecord.Assets.SequenceEqual(record.Assets) &&
        revisedRecord.PdfSha256 == record.PdfSha256 && revised.CanWrite &&
        revised.ToArray().AsSpan().SequenceEqual(first.ToArray()), "Unused data changed the rendered archive.");
    CheckReads();
    resolver.Reads.Clear();

    using var rejected = new ForwardOutput();
    var marker = supplied[1];
    marker[0] ^= 0x40;
    try
    {
        var result = engine.Reproduce(source, data, record, rejected);
        RequireUnwritten(result, "REP002", rejected, "A changed marker did not reject reproduction before writing.");
        CheckReads();
    }
    finally
    {
        marker[0] ^= 0x40;
    }

    resolver.Reads.Clear();
    using var retry = new ForwardOutput();
    var replay = engine.Reproduce(source, data, record, retry);
    var bytes = retry.ToArray();
    Require(replay.Render.Succeeded && retry.CanWrite && retry.Writes > 0 &&
        replay.Render.BytesWritten == bytes.Length && bytes.AsSpan().SequenceEqual(first.ToArray()),
        "Replaying restored asset slices did not recover identical PDF bytes.");
    CheckReads();
    Console.WriteLine("Borrowed-slice replay preserved lookup order, pruned claims and exact marker bytes. Active conflicts rejected before resolution or output.");
    return bytes;

    void CheckReads() => Require(resolver.Reads.SequenceEqual(["body", "display", "depot-pixels"]),
        "The active body, display and marker assets were not captured once in that order.");
}

static void RequireUnwritten(PdfRecordedRender result, string diagnostic, ForwardOutput sink, string message) =>
    Require(result.Render.Diagnostics is [{ Id: var id }] && id == diagnostic && !result.Render.Succeeded &&
        result.Render.BytesWritten == 0 && result.Record is null && sink.CanWrite && sink.Writes == 0 &&
        sink.ToArray().Length == 0, message);

static void VerifyPublicApi(string baseline)
{
    const BindingFlags declared = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    var lines = File.ReadAllLines(baseline);
    var expected = new HashSet<string>(StringComparer.Ordinal);
    var type = "";
    foreach (var line in lines)
    {
        if (line.StartsWith("PdfBuildEngine.", StringComparison.Ordinal))
        {
            type = line;
            Require(expected.Add(type), "The API baseline repeats a type.");
        }
        else if (line.StartsWith("  ", StringComparison.Ordinal))
        {
            Require(expected.Add(type + "." + line.TrimStart()), "The API baseline repeats a signature.");
        }
    }

    var actual = new HashSet<string>(StringComparer.Ordinal);
    var library = typeof(PdfEngine).Assembly;
    Require(library.GetReferencedAssemblies().All(reference => reference.Name?.StartsWith("System.", StringComparison.Ordinal) == true),
        "The package assembly unexpectedly references a non-framework assembly.");
    foreach (var exported in library.GetExportedTypes())
    {
        var name = exported.FullName!;
        actual.Add(name);
        if (exported.IsEnum)
        {
            foreach (var field in exported.GetFields(declared).Where(field => field.IsLiteral))
                actual.Add(FormattableString.Invariant($"{name}.{field.Name} = {field.GetRawConstantValue()}"));
            continue;
        }
        foreach (var member in exported.GetMembers(declared))
        {
            if (member is MethodInfo method &&
                (method.Name.StartsWith("get_", StringComparison.Ordinal) || method.Name.StartsWith("set_", StringComparison.Ordinal)))
                continue;
            actual.Add($"{name}.{member.MemberType} {member}");
        }
    }
    Require(expected.Count > 0 && expected.SetEquals(actual), "The public API differs from the packaged compatibility baseline.");
}

static string VerifyDebugPaths(string pdbFile)
{
    const string root = "/_/src/PdfBuildEngine/";
    var library = typeof(PdfEngine).Assembly;
    var local = Path.Combine(AppContext.BaseDirectory, "PdfBuildEngine.dll");
    Require(Path.GetFullPath(library.Location) == Path.GetFullPath(local), "The consumer loaded a library outside its installed directory.");
    using var assembly = File.OpenRead(library.Location);
    var digest = Convert.ToHexString(SHA256.HashData(assembly));
    assembly.Position = 0;
    using var reader = new PEReader(assembly);
    var libraryMetadata = reader.GetMetadataReader();
    Require(libraryMetadata.GetGuid(libraryMetadata.GetModuleDefinition().Mvid) == library.ManifestModule.ModuleVersionId,
        "The installed assembly identity differs from the module loaded by the consumer.");
    var codeView = reader.ReadDebugDirectory().Single(entry => entry.Type == DebugDirectoryEntryType.CodeView);
    var debug = reader.ReadCodeViewDebugDirectoryData(codeView);
    var codeViewPath = debug.Path.Replace('\\', '/');
    Require(codeViewPath.StartsWith(root, StringComparison.Ordinal) &&
        codeViewPath.EndsWith("/PdfBuildEngine.pdb", StringComparison.Ordinal), "The package CodeView path is not portable.");
    using var pdb = File.OpenRead(pdbFile);
    using var provider = MetadataReaderProvider.FromPortablePdbStream(pdb);
    var metadata = provider.GetMetadataReader();
    var symbols = new BlobContentId(metadata.DebugMetadataHeader!.Id);
    Require(symbols.Guid == debug.Guid && symbols.Stamp == codeView.Stamp && debug.Age == 1,
        "The portable debug information differs from the packaged assembly.");
    Require(metadata.Documents.Count > 0 && metadata.Documents.All(handle =>
        metadata.GetString(metadata.GetDocument(handle).Name).Replace('\\', '/').StartsWith(root, StringComparison.Ordinal)),
        "The Release PDB contains an unexpected document path.");
    return digest;
}

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidDataException(message);
}

internal sealed record ConsumerOutput(string File, long Bytes, string Sha256, string SidecarSha256);

internal sealed class ConsumerAssets(byte[] font, byte[] display, byte[] pixels) : IPdfAssetResolver
{
    public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return id switch
        {
            "body" => new ReadOnlyMemory<byte>(font),
            "display" => new ReadOnlyMemory<byte>(display),
            "depot-pixels" => new ReadOnlyMemory<byte>(pixels),
            _ => null
        };
    }

    public ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken token)
        => ValueTask.FromResult(Resolve(id, token));
}

internal sealed class OffsetImageAssets(IPdfAssetResolver parent, byte[] raw, byte[] alpha, bool reverse) : IPdfAssetResolver
{
    private readonly byte[] _buffer = new byte[40];
    internal List<string> Reads { get; } = [];

    public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (id is not ("tile" or "Tile"))
            return parent.Resolve(id, token);
        Reads.Add(id);
        _buffer.AsSpan().Fill(213);
        var bytes = id == "tile" ? raw : alpha;
        var offset = (id == "tile") == reverse ? 19 : 3;
        bytes.CopyTo(_buffer.AsSpan(offset));
        return _buffer.AsMemory(offset, bytes.Length);
    }

    public ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken token)
        => ValueTask.FromResult(Resolve(id, token));
}

internal sealed class BorrowedAssets(IPdfAssetResolver original, int capacity) : IPdfAssetResolver
{
    private readonly byte[] _buffer = new byte[capacity + 2];
    internal List<string> Reads { get; } = [];

    public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken token)
    {
        Reads.Add(id);
        var source = original.Resolve(id, token);
        if (source is not { } bytes)
            return null;
        bytes.CopyTo(_buffer.AsMemory(1));
        return _buffer.AsMemory(1, bytes.Length);
    }

    public ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken token)
        => ValueTask.FromResult(Resolve(id, token));
}

internal sealed class ForwardOutput : Stream
{
    private readonly MemoryStream _buffer = new();
    internal int Writes { get; private set; }
    internal byte[] ToArray() => _buffer.ToArray();
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => _buffer.CanWrite;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => _buffer.Flush();
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        Writes++;
        _buffer.Write(buffer);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _buffer.Dispose();
        base.Dispose(disposing);
    }
}
