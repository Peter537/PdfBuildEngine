# Record and reproduce a workshop report

Use the .NET 10 SDK and the `PdfBuildEngine` 0.1.0 package. This recipe binds a workshop name and two typed rows to a template. It saves the version 1 template, typed data, and bound document as separate JSON files. The bound document can be rendered on its own with the same font. The reproduction record belongs to the template and data render.

```sh
dotnet new console -f net10.0 --no-restore -o WorkshopReport
cd WorkshopReport
dotnet package add PdfBuildEngine --version 0.1.0 --no-restore
dotnet restore
```

For an unpublished build, use `dotnet restore --source <local-package-directory>`. Copy a static TrueType outline font you have permission to embed into the project as `recipe-font.ttf`. The source checkout supplies [Liberation Sans and its license](https://github.com/Peter537/PdfBuildEngine/tree/main/samples/PdfBuildEngine.Samples/Assets). The package expects the caller to supply this font.

Replace `Program.cs` with this file.

```csharp
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using PdfBuildEngine;

if (args.Length is < 2 or > 3 || (args.Length == 3 && args[2] != "--pdf20"))
{
    Console.Error.WriteLine("Usage: <font.ttf> <new-output-directory> [--pdf20]");
    return 2;
}

var output = args[1];
if (Directory.Exists(output))
    throw new IOException("Choose a new output directory.");

var font = File.ReadAllBytes(args[0]);
var version = args.Length == 3 ? PdfVersion.Pdf20 : PdfVersion.Pdf17;
var settings = new PdfRenderSettings(version);
var fontHash = new PdfAssetHash("workshop-font", Convert.ToHexString(SHA256.HashData(font)));
var document = new PdfDocument("Workshop report", "en-GB", fontHash.Id,
[
    new(PdfPageSize.Letter,
    [
        new(new PdfHeading("title", 1, "Workshop report"), new(48, 48, 516, 28)),
        new(new PdfParagraph("workshop", ""), new(48, 88, 516, 24)),
        new(new PdfTable("parts", ["Item", "Cost"], []), new(48, 130, 516, 110))
    ])
]);
var fields = ImmutableDictionary<string, PdfTemplateType>.Empty
    .Add("item", PdfTemplateType.Text).Add("cost", PdfTemplateType.Decimal);
var template = new PdfTemplate(document,
    [new("workshop", PdfTemplateType.Text), new("parts", PdfTemplateType.Rows, Fields: fields)],
    [new PdfBindText("workshop", "workshop", Prefix: "Workshop: "),
     new PdfBindRows("parts", "parts", [new("item"), new("cost", "0.00")])], "en-GB");
var input = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
    .Add("workshop", new PdfTemplateText("Bicycle repair"))
    .Add("parts", new PdfTemplateRows([Part("Brake cable", 8.50m), Part("Inner tube", 5.25m)])));

var templateJson = PdfArchive.SaveTemplate(new(template, settings, [fontHash]));
var dataJson = PdfArchive.SaveTemplateData(input);
var saved = PdfArchive.LoadTemplate(templateJson);
var data = PdfArchive.LoadTemplateData(dataJson);
var bound = PdfTemplateBinder.Bind(saved.Template, data);
var documentJson = PdfArchive.SaveDocument(new(bound.Document, saved.Settings, saved.Assets));
var standalone = PdfArchive.LoadDocument(documentJson);

var engine = new PdfEngine(saved.Settings.ToOptions(), new WorkshopFonts(font));
using var standalonePdf = new MemoryStream();
RequireSuccess(engine.Render(standalone.Document, standalonePdf));
using var recordedPdf = new MemoryStream();
var recorded = engine.RenderRecorded(saved, data, recordedPdf);
RequireSuccess(recorded.Render);
var recordJson = PdfArchive.SaveReproduction(recorded.Record!);
var record = PdfArchive.LoadReproduction(recordJson);

using var replayPdf = new MemoryStream();
RequireSuccess(engine.Reproduce(saved, data, record, replayPdf).Render);
var bytes = recordedPdf.ToArray();
if (!bytes.AsSpan().SequenceEqual(replayPdf.ToArray()) ||
    !bytes.AsSpan().SequenceEqual(standalonePdf.ToArray()))
    throw new InvalidDataException("The replay or saved bound document differs from the recorded PDF.");

var changed = data with { Values = data.Values.SetItem("workshop", new PdfTemplateText("Frame repair")) };
using var rejectedPdf = new UnwrittenDestination();
var rejection = engine.Reproduce(saved, changed, record, rejectedPdf).Render;
if (rejection.Succeeded || rejection.Diagnostics is not [{ Id: "REP001" }] ||
    rejectedPdf.Length != 0 || !rejectedPdf.CanWrite)
    throw new InvalidDataException("Changed data must be rejected before the first destination write.");

Directory.CreateDirectory(output);
Save("template.json", templateJson);
Save("data.json", dataJson);
Save("document.json", documentJson);
Save("reproduction.json", recordJson);
Save("recorded.pdf", bytes);
Save("replayed.pdf", replayPdf.ToArray());
Console.WriteLine(JsonSerializer.Serialize(new
{
    diagnostic = rejection.Diagnostics[0].Id,
    severity = rejection.Diagnostics[0].Severity.ToString(),
    destinationBytes = rejectedPdf.Length
}));
return 0;

void Save(string name, byte[] bytes)
{
    using var file = new FileStream(Path.Combine(output, name), FileMode.CreateNew);
    file.Write(bytes);
}

static ImmutableDictionary<string, PdfTemplateValue> Part(string name, decimal cost) =>
    ImmutableDictionary<string, PdfTemplateValue>.Empty
        .Add("item", new PdfTemplateText(name)).Add("cost", new PdfTemplateNumber(cost));

static void RequireSuccess(PdfRenderResult result)
{
    if (!result.Succeeded)
        throw new InvalidDataException(string.Join(Environment.NewLine, result.Diagnostics));
}

sealed class WorkshopFonts(byte[] font) : IPdfAssetResolver
{
    public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (id == "workshop-font")
            return font;
        return null;
    }

    public ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken token) =>
        ValueTask.FromResult(Resolve(id, token));
}

sealed class UnwrittenDestination : MemoryStream
{
    public override void Write(byte[] buffer, int offset, int count) =>
        throw new InvalidOperationException("Reproduction attempted a destination write.");

    public override void Write(ReadOnlySpan<byte> buffer) =>
        throw new InvalidOperationException("Reproduction attempted a destination write.");

    public override void WriteByte(byte value) =>
        throw new InvalidOperationException("Reproduction attempted a destination write.");
}
```

Run once per edition. Use a fresh directory for each run.

```sh
dotnet run --no-restore -- recipe-font.ttf pdf17
dotnet run --no-restore -- recipe-font.ttf pdf20 --pdf20
```

Each directory contains the four JSON snapshots and two identical PDFs for that edition. The report has a heading bookmark, the workshop name, and a table with the two items and their decimal costs. The console reports `REP001` and zero destination bytes for the changed-data control. The caller opens and disposes the streams and supplies the same font bytes for recording and replay.

Keep `template.json`, `data.json`, `reproduction.json`, and the exact font bytes together. Reproduce on the baseline captured in the record, which includes the package assembly, .NET runtime, platform and relevant globalization data. The two PDF editions use distinct render settings and records. See [saved definitions](persistence.md#recording-and-reproducing-a-render) for the full input contract.
