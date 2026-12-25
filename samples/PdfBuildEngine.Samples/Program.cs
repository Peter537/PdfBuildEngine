using PdfBuildEngine;
using PdfBuildEngine.Samples;
using PdfBuildEngine.Tests;
using PdfBuildEngine.Verification;

var evidence = args.LastOrDefault() == "--evidence";
var checkPlacements = args.LastOrDefault() == "--verify-placements";
if (evidence || checkPlacements)
    args = args[..^1];
if (args is ["--list"])
{
    foreach (var id in Gallery.Recipes.Keys)
        Console.WriteLine(id);
    return 0;
}

var captionControl = (evidence || checkPlacements) && args.LastOrDefault() == "--caption-control";
if (captionControl)
    args = args[..^1];
var options = args.Skip(2).ToList();
string? recipe = null;
var selection = options.IndexOf("--sample");
if (selection >= 0 && selection + 1 < options.Count)
{
    recipe = options[selection + 1];
    options.RemoveRange(selection, 2);
}
var switches = options.ToHashSet(StringComparer.Ordinal);
if (args.Length < 2 || switches.Count != options.Count ||
    switches.Any(option => option is not ("--pdf20" or "--flow" or "--media")) ||
    (switches.Contains("--flow") && switches.Contains("--media")) ||
    (recipe is not null && (!Gallery.Recipes.ContainsKey(recipe) || switches.Overlaps(["--flow", "--media"]))) ||
    (captionControl && recipe != "photo-inspection"))
{
    Console.Error.WriteLine("Usage: PdfBuildEngine.Samples --list");
    Console.Error.WriteLine("       PdfBuildEngine.Samples <output.pdf> <font.ttf|--demo-font> [--pdf20] [--sample <id>|--flow|--media]");
    return 2;
}

var source = args[1] == "--demo-font" ? TrueTypeFixture.Create() : File.ReadAllBytes(args[1]);
var version = switches.Contains("--pdf20") ? PdfVersion.Pdf20 : PdfVersion.Pdf17;
var engine = new PdfEngine(new PdfEngineOptions(version), new SampleAssets(source));
var flow = switches.Contains("--flow");
var media = switches.Contains("--media");
var definition = captionControl ? Gallery.PhotoInspection(true) : recipe is not null ? Gallery.Recipes[recipe]()
    : flow ? FlowDocument.Create() : media ? MediaDocument.Create() : FixedDocument.Typed();
if (checkPlacements)
{
    _ = BrowserExpectation.VerifyExistingPlacements(args[0], definition, engine.InspectLayout(definition), engine);
    return 0;
}
using var typed = new MemoryStream();
var first = await engine.RenderAsync(definition, typed);
if (!first.Succeeded)
{
    foreach (var diagnostic in first.Diagnostics)
        Console.Error.WriteLine($"{diagnostic.Id} {diagnostic.Path} {diagnostic.Message}");
    return 1;
}
var bytes = typed.ToArray();
if (evidence)
{
    using var comparison = new MemoryStream();
    var equivalent = recipe is not null || flow || media ? definition : FixedDocument.Fluent();
    var result = engine.Render(equivalent, comparison);
    if (!result.Succeeded || !bytes.AsSpan().SequenceEqual(comparison.ToArray()) || first.BytesWritten != bytes.Length)
        throw new InvalidDataException("Both render paths must produce the same PDF.");
}

await using (var output = new FileStream(args[0], FileMode.CreateNew, FileAccess.Write, FileShare.None))
    await output.WriteAsync(bytes);
if (evidence)
{
    var file = new FileInfo(args[0]);
    var id = captionControl ? "photo-caption-fault" : recipe ?? (flow ? "public-flow" : media ? "public-media" : "public-fixed");
    var probe = recipe == "photo-inspection"
        ? new VerificationProbe(Fault: captionControl ? "paint" : null, Ink: new PdfBox(44, 433, 230, 14))
        : null;
    await BrowserExpectation.Write(file.DirectoryName!, id, file.Name, bytes, definition, engine.InspectLayout(definition), probe);
}
Console.WriteLine(FormattableString.Invariant($"Wrote {first.PageCount} pages and {bytes.Length} bytes."));
return 0;

internal sealed class SampleAssets(ReadOnlyMemory<byte> bytes) : IPdfAssetResolver
{
    public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return id switch
        {
            "report-font" => bytes,
            "owned-swatch" => MediaDocument.Swatch,
            "gallery-upper" => Upper.Value,
            "gallery-lower" => Lower.Value,
            "gallery-logo" => Logo.Value,
            "gallery-diagram" => Diagram.Value,
            _ => (ReadOnlyMemory<byte>?)null
        };
    }

    private static readonly Lazy<byte[]> Upper = new(() => Load("upper-housing.jpg"));
    private static readonly Lazy<byte[]> Lower = new(() => Load("lower-housing.jpg"));
    private static readonly Lazy<byte[]> Logo = new(() => Load("workshop-logo.png"));
    private static readonly Lazy<byte[]> Diagram = new(() => Load("fasteners.png"));

    private static byte[] Load(string name)
    {
        using var resource = typeof(SampleAssets).Assembly.GetManifestResourceStream("PdfBuildEngine.Samples.Assets." + name)
            ?? throw new InvalidOperationException("The gallery asset is missing: " + name);
        using var bytes = new MemoryStream();
        resource.CopyTo(bytes);
        return bytes.ToArray();
    }

    public ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken cancellationToken)
        => ValueTask.FromResult(Resolve(id, cancellationToken));
}
