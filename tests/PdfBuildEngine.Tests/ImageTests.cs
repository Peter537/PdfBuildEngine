using System.Buffers.Binary;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text;

using static PdfBuildEngine.Tests.ImageFixture;

namespace PdfBuildEngine.Tests;

public sealed class ImageTests
{
    private static readonly byte[] Rgba = [1, 2, 3, 255, 40, 50, 60, 64, 3, 5, 9, 200, 43, 54, 81, 10, 4, 8, 14, 180, 45, 58, 85, 20, 9, 13, 19, 100, 51, 62, 100, 22, 12, 16, 23, 90, 65, 70, 120, 23];
    private static readonly byte[] Filtered = [0, 1, 2, 3, 255, 40, 50, 60, 64, 1, 3, 5, 9, 200, 40, 49, 72, 66, 2, 1, 3, 5, 236, 2, 4, 4, 10, 3, 7, 9, 12, 10, 24, 27, 48, 218, 4, 3, 3, 4, 246, 14, 8, 20, 1];

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public async Task PngFiltersRawAlphaJpegAndResourceReuseRoundTrip(PdfVersion version)
    {
        var jpeg = Jpeg(1);
        var rgbJpeg = Jpeg(3);
        var assets = new ImageAssets(new Dictionary<string, byte[]>
        {
            ["png"] = Png(Filtered),
            ["raw"] = Rgba,
            ["jpeg"] = jpeg,
            ["rgb"] = rgbJpeg
        });
        var image = new PdfImage("png", "png", PdfImageFormat.Png, "Two columns of five color and opacity samples.", "Color samples");
        var page = new PdfPage(PdfPageSize.Letter,
            [new(image, new(20, 20, 100, 114)),
             new(new PdfImage("raw", "raw", PdfImageFormat.RawRgba, Width: 2, Height: 5, IsDecorative: true), new(150, 20, 100, 100)),
             new(new PdfImage("jpeg", "jpeg", PdfImageFormat.Jpeg, "Gray square sample."), new(20, 150, 100, 60)),
             new(new PdfImage("rgb", "rgb", PdfImageFormat.Jpeg, "RGB sample."), new(150, 150, 100, 60))]);
        var doc = new PdfDocument("Image verification", "en", "report-font",
            [page, page with { Content = [new(image with { Id = "again", Caption = null }, new(20, 20, 100, 100))] }]);
        var engine = new PdfEngine(new PdfEngineOptions(version), assets);
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        Assert.True((await engine.RenderAsync(doc, output, token)).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal(["/Document", "/Figure", "/Caption", "/Figure", "/Figure", "/Figure"], TagInspector.Validate(pdf));
        var root = PdfInspector.Dictionary(pdf.Resolve(pdf.Catalog["StructTreeRoot"]));
        var document = PdfInspector.Dictionary(pdf.Resolve(Assert.Single(PdfInspector.Array(root["K"]))));
        var figure = PdfInspector.Dictionary(pdf.Resolve(PdfInspector.Array(document["K"])[0]));
        Assert.Equal(image.Alternative, Encoding.ASCII.GetString(Assert.IsType<byte[]>(figure["Alt"])));
        Assert.Equal("Color samples", CompositionTests.MarkedText(pdf)[(0, 1)]);
        Assert.All(new[] { "report-font", "png", "raw", "jpeg", "rgb" }, id => Assert.Equal(1, assets.Reads[id]));
        var images = XObjects(pdf, 0);
        Assert.Equal(3, images.Count);
        Assert.Equal(images["Im1"], Assert.Single(XObjects(pdf, 1)).Value);
        var rgba = PdfInspector.Dictionary(pdf.Resolve(images["Im1"]));
        Assert.Equal("/DeviceRGB", rgba["ColorSpace"]);
        Assert.Equal(2, PdfInspector.Number(rgba["Width"]));
        Assert.Equal(5, PdfInspector.Number(rgba["Height"]));
        Assert.Equal(Rgba.Where((_, index) => index % 4 != 3), pdf.Payload(images["Im1"]));
        var mask = PdfInspector.Dictionary(pdf.Resolve(rgba["SMask"]));
        Assert.Equal("/DeviceGray", mask["ColorSpace"]);
        Assert.Equal(Rgba.Where((_, index) => index % 4 == 3), pdf.Payload(rgba["SMask"]));
        for (var index = 2; index <= 3; index++)
        {
            var item = images[FormattableString.Invariant($"Im{index}")];
            var header = PdfInspector.Dictionary(pdf.Resolve(item));
            Assert.Equal("/DCTDecode", header["Filter"]);
            Assert.Equal(index == 2 ? "/DeviceGray" : "/DeviceRGB", header["ColorSpace"]);
            Assert.Equal(index == 2 ? jpeg : rgbJpeg, pdf.EncodedPayload(item));
        }
        var matrices = pdf.Operations(0).Where(op => op.Name == "cm").ToArray();
        Assert.Equal([40, 0, 0, 100, 50, 672], matrices[0].Operands.Select(PdfInspector.Number));
        Assert.Equal([40, 0, 0, 100, 180, 672], matrices[1].Operands.Select(PdfInspector.Number));
        Assert.Equal([100, 0, 0, 50, 20, 587], matrices[2].Operands.Select(PdfInspector.Number));
        Assert.Equal(["/Im1", "/Im1", "/Im2", "/Im3"], pdf.Operations(0).Where(op => op.Name == "Do").Select(op => op.Operands[0]));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void ImageFitUsesProportionalLayoutAndPdfOperandPrecision(PdfVersion version)
    {
        var image = new PdfImage("regular", "swatch", PdfImageFormat.RawRgb, "Inspection swatch.", Width: 4, Height: 2);
        var assets = new ImageAssets(new() { ["swatch"] = new byte[24] });
        var engine = new PdfEngine(new PdfEngineOptions(version), assets);
        var page = new PdfPage(PdfPageSize.Letter,
            [new(image, new(20, 20, 120, 100)), new(image with { Id = "small" }, new(20, 20, 0.000003, 0.000002))]);
        var document = new PdfDocument("Image placement precision", "en", "report-font", [page]);
        using var output = new MemoryStream();
        var token = TestContext.Current.CancellationToken;

        Assert.True(engine.Render(document, output, token).Succeeded);

        var pdf = new PdfInspector(output.ToArray());
        var matrices = pdf.Operations(0).Where(operation => operation.Name == "cm").ToArray();
        Assert.Equal(2, matrices.Length);
        Assert.Equal([120, 0, 0, 60, 20, 692], matrices[0].Operands.Select(PdfInspector.Number));
        Assert.Equal([0.000003, 0, 0, 0.000002, 20, 771.999998], matrices[1].Operands.Select(PdfInspector.Number));
        var smaller = page with { Content = [new(image, new(20, 20, 0.000001, 0.000002))] };
        using var rejected = new MemoryStream();
        var failure = engine.Render(document with { Pages = [smaller] }, rejected, token);
        Assert.False(failure.Succeeded);
        var diagnosis = Assert.Single(failure.Diagnostics);
        Assert.Equal("LAY005", diagnosis.Id);
        Assert.Equal(PdfDiagnosticStage.Layout, diagnosis.Stage);
        Assert.Equal(0, failure.BytesWritten);
        Assert.Equal(0, rejected.Length);
        Assert.True(rejected.CanWrite);
    }

    [Theory]
    [InlineData("crc", "IMG001")]
    [InlineData("truncated", "IMG001")]
    [InlineData("excess", "IMG001")]
    [InlineData("interlaced", "IMG002")]
    [InlineData("pixels", "IMG003")]
    [InlineData("decoded", "IMG003")]
    [InlineData("unknown", "AST002")]
    [InlineData("progressive", "IMG002")]
    [InlineData("jpeg incomplete entropy", "IMG001")]
    [InlineData("jpeg invalid sampling", "IMG001")]
    [InlineData("jpeg selector order", "IMG001")]
    [InlineData("jpeg unused dc symbol", "IMG001")]
    [InlineData("jpeg unused ac symbol", "IMG001")]
    public void InvalidImagesLeaveTheDestinationEmptyAndAllowRetry(string fault, string code)
    {
        var bytes = Png(Filtered);
        var format = PdfImageFormat.Png;
        var limits = new PdfLimits();
        switch (fault)
        {
            case "crc": bytes[^1] ^= 1; break;
            case "truncated": bytes = Png(Filtered[..^1]); break;
            case "excess": bytes = Png([.. Filtered, 0]); break;
            case "interlaced": bytes = Png(Filtered, interlace: 1); break;
            case "pixels": limits = limits with { MaxPixelsPerImage = 9 }; break;
            case "decoded": limits = limits with { MaxDecodedImageBytes = 39 }; break;
            case "progressive":
                bytes = Jpeg(1);
                bytes[bytes.AsSpan().IndexOf(new byte[] { 0xff, 0xc0 }) + 1] = 0xc2;
                format = PdfImageFormat.Jpeg;
                break;
            case "jpeg incomplete entropy":
                bytes = Jpeg(1, width: 65535);
                format = PdfImageFormat.Jpeg;
                break;
            case "jpeg invalid sampling":
                bytes = Jpeg(3, sampling: [0x22, 0x22, 0x22], entropy: [0, 0, 0]);
                format = PdfImageFormat.Jpeg;
                break;
            case "jpeg selector order":
                bytes = Jpeg(3, reverseSelectors: true);
                format = PdfImageFormat.Jpeg;
                break;
            case "jpeg unused dc symbol":
                bytes = Jpeg(1, extraDc: 16);
                format = PdfImageFormat.Jpeg;
                break;
            case "jpeg unused ac symbol":
                bytes = Jpeg(1, extraAc: 0x10);
                format = PdfImageFormat.Jpeg;
                break;
        }
        var map = new Dictionary<string, byte[]>();
        if (fault != "unknown")
            map.Add("source", bytes);
        var assets = new ImageAssets(map);
        var engine = new PdfEngine(new PdfEngineOptions(limits: limits), assets);
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        var source = Source(new PdfImage("picture", "source", format, "Source sample."));
        Assert.Equal(code, Assert.Single(engine.Render(source, output, token).Diagnostics).Id);
        Assert.Equal(0, output.Length);
        map["source"] = [2, 3, 4];
        Assert.True(engine.Render(Source(new PdfImage("picture", "source", PdfImageFormat.RawRgb, "Source sample.",
            Width: 1, Height: 1)), output, token).Succeeded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationAndCallerAssetsAreIsolatedAcrossRenders(bool asynchronous)
    {
        var initial = new byte[] { 1, 2, 3, 4 };
        var map = new Dictionary<string, byte[]> { ["source"] = initial };
        var assets = new ImageAssets(map);
        var engine = new PdfEngine(assets: assets);
        var legacy = Source(new PdfImage("picture", "source", PdfImageFormat.RawRgba, "Colored sample.", Width: 1, Height: 1));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        assets.OnImage = stop.Cancel;
        using var rejected = new MemoryStream();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            if (asynchronous)
                await engine.RenderAsync(legacy, rejected, stop.Token);
            else
                engine.Render(legacy, rejected, stop.Token);
        });
        Assert.True(rejected.CanWrite);
        Assert.Equal(0, rejected.Length);
        assets.OnImage = null;
        var token = TestContext.Current.CancellationToken;
        using var one = new MemoryStream();
        using var two = new MemoryStream();
        Assert.True(engine.Render(legacy, one, token).Succeeded);
        initial[0] = 9;
        Assert.True((await engine.RenderAsync(legacy, two, token)).Succeeded);
        var original = new PdfInspector(one.ToArray());
        var updated = new PdfInspector(two.ToArray());
        Assert.Equal([1, 2, 3], original.Payload(Assert.Single(XObjects(original, 0)).Value));
        Assert.Equal([9, 2, 3], updated.Payload(Assert.Single(XObjects(updated, 0)).Value));
        Assert.Equal(3, assets.Reads["source"]);
    }

    private static PdfDocument Source(PdfImage picture) => new("Raster", "en", "report-font",
        [new(PdfPageSize.Letter, [new(picture, new(20, 20, 100, 100))])]);

    private static Dictionary<string, object> XObjects(PdfInspector pdf, int page)
        => PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Pages[page]["Resources"])["XObject"]);

    [Fact]
    public void TruecolorKeyTransparencyChargesTheMaskAndKeepsTheColorSamples()
    {
        var png = Png([0, 255, 0, 0, 0, 0, 255], height: 1, color: 2, transparency: [0, 255, 0, 0, 0, 0]);
        var assets = new ImageAssets(new Dictionary<string, byte[]> { ["source"] = png });
        var source = Source(new PdfImage("pic", "source", PdfImageFormat.Png, "Transparent red beside opaque blue."));
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        var tooSmall = new PdfEngine(new PdfEngineOptions(limits: new() { MaxDecodedImageBytes = 7 }), assets);
        Assert.Equal("IMG003", Assert.Single(tooSmall.Render(source, output, token).Diagnostics).Id);
        Assert.Equal(0, output.Length);
        var exact = new PdfEngine(new PdfEngineOptions(limits: new() { MaxDecodedImageBytes = 8 }), assets);
        Assert.True(exact.Render(source, output, token).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        var reference = Assert.Single(XObjects(pdf, 0)).Value;
        Assert.Equal([255, 0, 0, 0, 0, 255], pdf.Payload(reference));
        var image = PdfInspector.Dictionary(pdf.Resolve(reference));
        Assert.Equal([0, 255], pdf.Payload(image["SMask"]));
    }

    [Fact]
    public void BaselineSubsamplingAndRestartMarkersPreserveTheOriginalStreams()
    {
        var subsampled = Jpeg(3, sampling: [0x22, 0x11, 0x11], entropy: [0, 0x0f]);
        var restarted = Jpeg(1, width: 9, entropy: [0x3f, 0xff, 0xd0, 0x3f], restart: true);
        var unused = Jpeg(1, extraDc: 1, extraAc: 1);
        foreach (var original in new[] { subsampled, restarted, unused })
        {
            var engine = new PdfEngine(assets: new ImageAssets(new Dictionary<string, byte[]> { ["source"] = original }));
            using var output = new MemoryStream();
            Assert.True(engine.Render(Source(new PdfImage("pic", "source", PdfImageFormat.Jpeg, "Sample.")),
                output, TestContext.Current.CancellationToken).Succeeded);
            var pdf = new PdfInspector(output.ToArray());
            Assert.Equal(original, pdf.EncodedPayload(Assert.Single(XObjects(pdf, 0)).Value));
        }
    }

    [Fact]
    public void SourceAndAggregateDecodedCapsHaveExactBoundaries()
    {
        var token = TestContext.Current.CancellationToken;
        var fontSize = TrueTypeFixture.Create().Length;
        var width = fontSize / 3 + 150;
        var image = new byte[width * 3];
        var assets = new ImageAssets(new Dictionary<string, byte[]> { ["source"] = image });
        var input = Source(new PdfImage("pic", "source", PdfImageFormat.RawRgb, "A horizontal strip.", Width: width, Height: 1));
        using var output = new MemoryStream();
        var bounds = new PdfLimits { MaxAssetBytes = image.Length, MaxTotalAssetBytes = image.Length + fontSize };
        foreach (var rejected in new[] { bounds with { MaxAssetBytes = image.Length - 1 },
            bounds with { MaxTotalAssetBytes = image.Length + fontSize - 1 } })
        {
            var engine = new PdfEngine(new PdfEngineOptions(limits: rejected), assets);
            Assert.Equal("AST003", Assert.Single(engine.Render(input, output, token).Diagnostics).Id);
            Assert.Equal(0, output.Length);
        }
        var exactPixels = bounds with { MaxPixelsPerImage = width };
        var tooFewPixels = new PdfEngine(new PdfEngineOptions(limits: exactPixels with { MaxPixelsPerImage = width - 1 }), assets);
        Assert.Equal("IMG003", Assert.Single(tooFewPixels.Render(input, output, token).Diagnostics).Id);
        Assert.Equal(0, output.Length);
        Assert.True(output.CanWrite);
        Assert.True(new PdfEngine(new PdfEngineOptions(limits: exactPixels), assets).Render(input, output, token).Succeeded);
        using var pixelNeighbor = new MemoryStream();
        Assert.True(new PdfEngine(new PdfEngineOptions(limits: exactPixels with { MaxPixelsPerImage = width + 1 }), assets)
            .Render(input, pixelNeighbor, token).Succeeded);
        Assert.Equal(output.ToArray(), pixelNeighbor.ToArray());
        var big = new byte[2_100_000];
        var bigAssets = new ImageAssets(new Dictionary<string, byte[]> { ["source"] = big });
        var bounded = new PdfEngine(new PdfEngineOptions(limits: bounds), bigAssets);
        using var blocked = new MemoryStream();
        var large = Source(new PdfImage("pic", "source", PdfImageFormat.RawRgb, "A strip.", Width: 700_000, Height: 1));
        _ = bounded.Validate(large, token);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal("AST003", Assert.Single(bounded.Render(large, blocked, token).Diagnostics).Id);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 512 * 1024);
        Assert.Equal(0, blocked.Length);

        var two = new PdfDocument("Two pictures", "en", "report-font", [new(PdfPageSize.Letter,
            [new(new PdfImage("one", "one", PdfImageFormat.RawRgb, "First pixel.", Width: 1, Height: 1), new(20, 20, 100, 100)),
             new(new PdfImage("two", "two", PdfImageFormat.RawRgb, "Second pixel.", Width: 1, Height: 1), new(140, 20, 100, 100))])]);
        var pair = new ImageAssets(new Dictionary<string, byte[]> { ["one"] = [1, 2, 3], ["two"] = [4, 5, 6] });
        Assert.Equal("IMG003", Assert.Single(new PdfEngine(new PdfEngineOptions(limits: new() { MaxDecodedImageBytes = 5 }), pair)
            .Render(two, blocked, token).Diagnostics).Id);
        Assert.Equal(0, blocked.Length);
        Assert.True(new PdfEngine(new PdfEngineOptions(limits: new() { MaxDecodedImageBytes = 6 }), pair)
            .Render(two, blocked, token).Succeeded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationDuringTheImageSnapshotPropagatesThroughBothEntryPoints(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var bytes = new CancellingMemory(Png(Filtered), stop.Cancel);
        var engine = new PdfEngine(assets: new SnapshotAssets(bytes.Input));
        var source = Source(new PdfImage("pic", "source", PdfImageFormat.Png, "Color samples."));
        using var output = new MemoryStream();
        Assert.Equal(0, bytes.SpanReads);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            if (asynchronous)
                await engine.RenderAsync(source, output, stop.Token);
            else
                engine.Render(source, output, stop.Token);
        });
        Assert.Equal(1, bytes.SpanReads);
        Assert.True(output.CanWrite);
        Assert.Equal(0, output.Length);
        Assert.True(engine.Render(source, output, token).Succeeded);
    }

    [Theory]
    [InlineData(PdfImageFormat.Png)]
    [InlineData(PdfImageFormat.Jpeg)]
    [InlineData(PdfImageFormat.RawRgba)]
    public void DecoderObservesCancellationAfterReadingItsInput(PdfImageFormat format)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var source = new CancellingMemory(format switch
        {
            PdfImageFormat.Png => Png(Filtered),
            PdfImageFormat.Jpeg => Jpeg(1),
            _ => Rgba
        }, stop.Cancel);
        var decoder = new PdfImageDecoder(new PdfLimits(), stop.Token);
        var raw = format == PdfImageFormat.RawRgba;
        Assert.Throws<OperationCanceledException>(() => decoder.Decode(source.Input, format, raw ? 2 : 0, raw ? 5 : 0, "image"));
        Assert.Equal(1, source.SpanReads);
    }

    private sealed class SnapshotAssets(ReadOnlyMemory<byte> source) : IPdfAssetResolver
    {
        private readonly byte[] _font = TrueTypeFixture.Create();

        public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken cancellationToken)
            => id == "source" ? source : _font;

        public ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken cancellationToken)
            => ValueTask.FromResult(Resolve(id, cancellationToken));
    }

    private sealed class CancellingMemory(byte[] data, Action cancel) : MemoryManager<byte>
    {
        internal int SpanReads { get; private set; }
        internal ReadOnlyMemory<byte> Input => CreateMemory(data.Length);

        public override Span<byte> GetSpan()
        {
            if (++SpanReads == 1)
                cancel();
            return data.AsSpan();
        }

        public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();
        public override void Unpin() { }
        protected override void Dispose(bool disposing) { }
    }

    internal sealed class ImageAssets(Dictionary<string, byte[]> images) : IPdfAssetResolver
    {
        private readonly byte[] _font = TrueTypeFixture.Create();
        internal ConcurrentDictionary<string, int> Reads { get; } = new(StringComparer.Ordinal);
        internal Action? OnImage { get; set; }

        public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Reads.AddOrUpdate(id, 1, (_, count) => count + 1);
            if (id == "report-font")
                return _font;
            OnImage?.Invoke();
            return images.TryGetValue(id, out var bytes) ? bytes : (ReadOnlyMemory<byte>?)null;
        }

        public async ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken cancellationToken)
        {
            await Task.Yield();
            return Resolve(id, cancellationToken);
        }
    }
}
