using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using PdfBuildEngine;
using PdfBuildEngine.Tests;

var writer = new PdfEngine();
var vector = new PdfResolvedDocument("Vector benchmark",
    [new PdfResolvedPage(PdfPageSize.Letter, [new PdfRectanglePaint(10, 20, 30, 40, 0, 120, 200, 0.5)])]);
Measure("one-page vector", 100, 1_000, () => Bytes(writer.Render(vector, Stream.Null)));

var assets = new BenchmarkAssets();
var engine = new PdfEngine(assets: assets);
var one = TextPages(1);
var ten = TextPages(10);
var hundred = TextPages(100);
Measure("one tagged page", 25, 160, () => Bytes(engine.Render(one, Stream.Null)));
Measure("ten tagged pages", 15, 100, () => Bytes(engine.Render(ten, Stream.Null)));
Measure("one hundred tagged pages", 8, 30, () => Bytes(engine.Render(hundred, Stream.Null)));
var thousand = TextPages(1_000);
Measure("one thousand tagged pages", 2, 8, () => Bytes(engine.Render(thousand, Stream.Null)));

var table = new PdfTable("table", ["Item", "Quantity"],
    [.. Enumerable.Range(1, 300).Select(index => ImmutableArray.Create(
        FormattableString.Invariant($"Item {index}"), index.ToString(CultureInfo.InvariantCulture)))]);
var flow = new PdfPageFlow([new PdfHeading("table-title", 1, "Inventory"), table], new PdfInsets(32), Footer: "Page {page} of {pages}");
var tableDoc = new PdfDocument("Large table", "en-GB", "font", [new(PdfPageSize.A4, [], Flow: flow)]);
Measure("300-row table", 8, 35, () => Bytes(engine.Render(tableDoc, Stream.Null)));

var image = new PdfImage("image", "pixels", PdfImageFormat.RawRgba, "A sample color tile.", Width: 16, Height: 16);
var imageDoc = new PdfDocument("Repeated images", "en-GB", "font", [new(PdfPageSize.A4,
    [.. Enumerable.Range(0, 100).Select(index => new PdfPlacement(
        image with { Id = FormattableString.Invariant($"image{index}") },
        new PdfBox(24 + 52 * (index % 10), 24 + 52 * (index / 10), 48, 48)))])]);
Measure("100 repeated images", 12, 65, () => Bytes(engine.Render(imageDoc, Stream.Null)));

var chart = new PdfChart("chart", PdfChartKind.Bar, "Inventory by group",
    "Four groups dip below zero before the last group reaches a maximum.",
    ["A", "B", "C", "D", "E", "F", "G", "H"], [new("North", [0, 2, -1, 4, -3, 2, -1, 4]), new("South", [1, 0, 2, -1, 4, 2, -1, 6])], "kg");
var chartDoc = new PdfDocument("Chart", "en-GB", "font", [new(PdfPageSize.A4, [new(chart, new PdfBox(30, 30, 530, 420))])]);
Measure("native chart and table", 12, 60, () => Bytes(engine.Render(chartDoc, Stream.Null)));

var template = new PdfTemplate(one, [new("content", PdfTemplateType.Text)],
    [new PdfBindText("body1", "content")]);
var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("content", new PdfTemplateText("Inventory status")));
Measure("template binding and render", 15, 100,
    () => Bytes(engine.Render(PdfTemplateBinder.Bind(template, data).Document, Stream.Null)));
var saved = new PdfSavedDocument(tableDoc, new PdfRenderSettings());
Measure("JSON round trip", 15, 75, () =>
{
    var json = PdfArchive.SaveDocument(saved);
    var loaded = PdfArchive.LoadDocument(json);
    if (loaded.Document.Pages.Length != 1)
        throw new InvalidOperationException("The JSON workload must preserve its definition.");
    return json.Length;
}, unit: "JSON bytes");

Measure("four concurrent ten-page renders", 5, 35, () =>
{
    long sum = 0;
    Parallel.For(0, 4, _ => Interlocked.Add(ref sum, Bytes(engine.Render(ten, Stream.Null))));
    return sum;
}, concurrent: true);

var reference = RenderBytes(engine, ten);
var referenceDigest = SHA256.HashData(reference);
var boundedWriter = new PdfEngine(new PdfEngineOptions(limits: new() { MaxPdfBytes = reference.Length - 1 }), assets);
using var cancelled = new CancellationTokenSource();
cancelled.Cancel();
Measure("bounded rejection, cancellation and fresh retry", 10, 40, () =>
{
    using var rejected = new MemoryStream();
    var failed = boundedWriter.Render(ten, rejected);
    if (failed.Succeeded || failed.Diagnostics.Single().Id != "PDF001" || rejected.Length != 0 || !rejected.CanWrite)
        throw new InvalidOperationException("The bounded workload must reject before touching the destination.");
    using var interrupted = new MemoryStream();
    var observedCancellation = false;
    try
    {
        engine.Render(ten, interrupted, cancelled.Token);
    }
    catch (OperationCanceledException) when (cancelled.IsCancellationRequested)
    {
        observedCancellation = true;
    }
    if (!observedCancellation || interrupted.Length != 0 || !interrupted.CanWrite)
        throw new InvalidOperationException("The cancelled workload must leave the destination open and empty.");
    var retry = RenderBytes(engine, ten);
    if (!SHA256.HashData(retry).AsSpan().SequenceEqual(referenceDigest))
        throw new InvalidOperationException("The fresh retry must reproduce the same bytes.");
    return retry.LongLength;
});

foreach (var count in new[] { 1, 10, 100, 1_000 })
{
    var sparse = vector with { Pages = [.. Enumerable.Repeat(vector.Pages[0], count)] };
    var dense = TextPages(count, recordsPerPage: 12);
    var (warmups, iterations) = count >= 100 ? (2, 8) : (10, 30);
    Measure($"{count} sparse vector pages", warmups, iterations, () => Bytes(writer.Render(sparse, Stream.Null)));
    Measure($"{count} dense tagged pages", warmups, iterations, () => Bytes(engine.Render(dense, Stream.Null)));
}

static byte[] RenderBytes(PdfEngine engine, PdfDocument document)
{
    using var destination = new MemoryStream();
    _ = Bytes(engine.Render(document, destination));
    return destination.ToArray();
}

static PdfDocument TextPages(int count, int recordsPerPage = 1)
{
    var pages = ImmutableArray.CreateBuilder<PdfPage>(count);
    for (var index = 1; index <= count; index++)
    {
        var records = ImmutableArray.CreateBuilder<PdfPlacement>(recordsPerPage);
        for (var row = 0; row < recordsPerPage; row++)
        {
            var id = row == 0 ? FormattableString.Invariant($"body{index}") : FormattableString.Invariant($"body{index}-{row}");
            records.Add(new(new PdfParagraph(id, "Warehouse inventory status."), new PdfBox(35, 35 + row * 28, 400, 20)));
        }
        pages.Add(new(PdfPageSize.Letter, records.MoveToImmutable()));
    }
    return new("Text benchmark", "en-GB", "font", pages.MoveToImmutable());
}

static long Bytes(PdfRenderResult result)
{
    if (!result.Succeeded)
        throw new InvalidOperationException(result.Diagnostics[0].Id);
    return result.BytesWritten;
}

static void Measure(string name, int warmups, int runs, Func<long> action, string unit = "PDF bytes", bool concurrent = false)
{
    for (var index = 0; index < warmups; index++)
        _ = action();
    var retainedBefore = GC.GetTotalMemory(forceFullCollection: true);
    var allocatedBefore = concurrent ? GC.GetTotalAllocatedBytes(precise: true) : GC.GetAllocatedBytesForCurrentThread();
    var timings = new double[runs];
    using var process = Process.GetCurrentProcess();
    var managedPeak = retainedBefore;
    long size = 0;
    for (var index = 0; index < runs; index++)
    {
        var start = Stopwatch.GetTimestamp();
        size = action();
        timings[index] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        managedPeak = Math.Max(managedPeak, GC.GetTotalMemory(forceFullCollection: false));
    }
    var allocatedAfter = concurrent ? GC.GetTotalAllocatedBytes(precise: true) : GC.GetAllocatedBytesForCurrentThread();
    var retainedAfter = GC.GetTotalMemory(forceFullCollection: true);
    Array.Sort(timings);
    var median = (timings[(runs - 1) / 2] + timings[runs / 2]) / 2;
    var p95 = timings[(int)Math.Ceiling(runs * 0.95) - 1];
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{name}: {warmups} warmups, {runs} iterations, mean {timings.Average():F3} ms, p50 {median:F3} ms, p95 {p95:F3} ms, " +
        $"{(allocatedAfter - allocatedBefore) / runs} B allocated/op, {size} {unit}, " +
        $"{retainedAfter - retainedBefore} B retained delta, {managedPeak} B sampled managed peak, " +
        $"{process.PeakWorkingSet64} B process peak working set"));
}

internal sealed class BenchmarkAssets : IPdfAssetResolver
{
    private readonly byte[] _font = TrueTypeFixture.Create();
    private readonly byte[] _pixels = [.. Enumerable.Range(0, 16 * 16 * 4).Select(index => (byte)index)];

    public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return id switch
        {
            "font" => new ReadOnlyMemory<byte>(_font),
            "pixels" => new ReadOnlyMemory<byte>(_pixels),
            _ => null
        };
    }

    public ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken cancellationToken)
        => ValueTask.FromResult(Resolve(id, cancellationToken));
}
