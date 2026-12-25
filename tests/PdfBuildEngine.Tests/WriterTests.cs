using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PdfBuildEngine.Tests;

public sealed class WriterTests
{
    [Theory]
    [InlineData(PdfVersion.Pdf17, false)]
    [InlineData(PdfVersion.Pdf17, true)]
    [InlineData(PdfVersion.Pdf20, false)]
    [InlineData(PdfVersion.Pdf20, true)]
    public void FullByteStructureAndResourceReuse(PdfVersion version, bool compressed)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version, compressed));
        var bytes = Render(engine, Vector("Æble & <Pear>", twoPages: true));
        var pdf = new PdfInspector(bytes);
        Assert.Equal(version == PdfVersion.Pdf17 ? "%PDF-1.7" : "%PDF-2.0", pdf.Header);
        Assert.Equal(2, pdf.Pages.Length);
        var identities = PdfInspector.Array(pdf.Trailer["ID"]);
        Assert.Equal(2, identities.Count);
        Assert.Equal(16, Assert.IsType<byte[]>(identities[0]).Length);
        Assert.Equal(Assert.IsType<byte[]>(identities[0]), Assert.IsType<byte[]>(identities[1]));
        var metadata = new UTF8Encoding(false, true).GetString(pdf.Payload(pdf.Catalog["Metadata"]));
        var packet = XDocument.Parse(metadata);
        Assert.Collection(packet.Nodes().OfType<XProcessingInstruction>(),
            begin =>
            {
                Assert.Equal("xpacket", begin.Target);
                Assert.Equal("begin=\"\uFEFF\" id=\"W5M0MpCehiHzreSzNTczkc9d\"", begin.Data);
            },
            end =>
            {
                Assert.Equal("xpacket", end.Target);
                Assert.Equal("end=\"w\"", end.Data);
            });
        Assert.Equal("Æble & <Pear>", packet.Descendants(XName.Get("li",
            "http://www.w3.org/1999/02/22-rdf-syntax-ns#")).Single().Value);
        var states = pdf.Pages.Select((page, index) =>
        {
            Assert.Equal([0, 0, 612, 792], PdfInspector.Array(page["MediaBox"]).Select(PdfInspector.Number));
            var content = PdfInspector.Dictionary(pdf.Resolve(page["Contents"]));
            Assert.Equal(compressed, content.TryGetValue("Filter", out _));
            var placement = index == 0 ? "10 732 30 40" : "50 712 30 40";
            Assert.Equal($"q\n/GS1 gs\n1 0 0 rg\n{placement} re\nf\nQ\n",
                Encoding.ASCII.GetString(pdf.Payload(page["Contents"])));
            var resources = PdfInspector.Dictionary(page["Resources"]);
            var graphics = PdfInspector.Dictionary(resources["ExtGState"]);
            return PdfInspector.Reference(graphics["GS1"]);
        }).ToArray();
        Assert.Equal(states[0], states[1]);
        var opacity = PdfInspector.Dictionary(pdf.Resolve(states[0]));
        Assert.Equal(0.5, PdfInspector.Number(opacity["ca"]));
        var operations = pdf.Operations(0);
        Assert.Equal(["q", "gs", "rg", "re", "f", "Q"], operations.Select(x => x.Name));
        Assert.Equal("/GS1", Assert.Single(operations[1].Operands));
        Assert.Equal([10, 732, 30, 40], operations[3].Operands.Select(PdfInspector.Number));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, false)]
    [InlineData(PdfVersion.Pdf17, true)]
    [InlineData(PdfVersion.Pdf20, false)]
    [InlineData(PdfVersion.Pdf20, true)]
    public void BlankPagesHaveValidContentStreams(PdfVersion version, bool compressed)
    {
        var assets = new ImageTests.ImageAssets(new Dictionary<string, byte[]>());
        var engine = new PdfEngine(new PdfEngineOptions(version, compressed), assets);
        var document = new PdfDocument("Reserved pages", "en", "report-font", [
            new(PdfPageSize.Letter, []),
            new(PdfPageSize.Letter, [new(new PdfParagraph("notice", "Occupied page"), new(30, 30, 480, 26))]),
            new(PdfPageSize.Letter, [], Flow: new([new PdfPageBreak("reserve-next")], new(30)))]);
        using var output = new MemoryStream();
        var result = engine.Render(document, output, TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal(4, pdf.Pages.Length);
        Assert.Equal(4, result.PageCount);
        foreach (var index in new[] { 0, 2, 3 })
            Assert.Empty(pdf.Payload(pdf.Pages[index]["Contents"]));
        var occupied = pdf.Pages[1]["Contents"];
        Assert.Equal(compressed, PdfInspector.Dictionary(pdf.Resolve(occupied)).ContainsKey("Filter"));
        Assert.NotEmpty(pdf.Payload(occupied));
    }

    [Fact]
    public void IndependentFixtureDetectsDeliberateStructuralFaults()
    {
        const string fixture = "%PDF-1.7\n" +
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n" +
            "2 0 obj\n<< /Type /Pages /Count 1 /Kids [3 0 R] >>\nendobj\n" +
            "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources <<>> /Contents 4 0 R >>\nendobj\n" +
            "4 0 obj\n<< /Length 3 >>\nstream\nq\nQ\nendstream\nendobj\n" +
            "xref\n0 5\n0000000000 65535 f \n0000000009 00000 n \n0000000058 00000 n \n" +
            "0000000115 00000 n \n0000000218 00000 n \ntrailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n270\n%%EOF\n";
        var pdf = new PdfInspector(Encoding.ASCII.GetBytes(fixture));
        Assert.Equal(["q", "Q"], pdf.Operations(0).Select(op => op.Name));
        Assert.Throws<InvalidDataException>(() => new PdfInspector(
            Encoding.ASCII.GetBytes(fixture.Replace("0000000058", "0000000059", StringComparison.Ordinal))));
        Assert.Throws<InvalidDataException>(() => new PdfInspector(
            Encoding.ASCII.GetBytes(fixture.Replace("/Length 3", "/Length 4", StringComparison.Ordinal))));
        Assert.Throws<InvalidDataException>(() => new PdfInspector(
            Encoding.ASCII.GetBytes(fixture.Replace("/Contents 4", "/Contents 5", StringComparison.Ordinal))));
        var fused = fixture.Replace("endstream\nendobj", "endstreamendobj", StringComparison.Ordinal)
            .Replace("270\n%%EOF", "269\n%%EOF", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => new PdfInspector(Encoding.ASCII.GetBytes(fused)));
        var trailingLine = fixture.Replace("q\nQ\nendstream", "q\nQ\n\nendstream", StringComparison.Ordinal)
            .Replace("270\n%%EOF", "271\n%%EOF", StringComparison.Ordinal);
        _ = new PdfInspector(Encoding.ASCII.GetBytes(trailingLine.Replace("/Length 3", "/Length 4", StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(() => new PdfInspector(Encoding.ASCII.GetBytes(trailingLine)));
        var nonDigit = fixture.Replace("0000000058 00000 n", "000000058\0 00000 n", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => new PdfInspector(Encoding.ASCII.GetBytes(nonDigit)));
        var invalidFraming = new[]
        {
            fixture.Replace("\nxref\n", "\n!xref\n", StringComparison.Ordinal)
                .Replace("\n270\n%%EOF", "\n271\n%%EOF", StringComparison.Ordinal),
            fixture.Replace("xref\n0 5", "xref\n0\t5", StringComparison.Ordinal),
            fixture.Replace("startxref\n270", "startxref\n\n270", StringComparison.Ordinal),
            fixture.Replace("endobj\n2 0 obj", "endobj/2 0 obj", StringComparison.Ordinal),
            fixture.Replace("/MediaBox", "/BadBoxZZ", StringComparison.Ordinal)
        };
        Assert.All(invalidFraming, bytes => Assert.Throws<InvalidDataException>(
            () => new PdfInspector(Encoding.ASCII.GetBytes(bytes))));
    }

    [Fact]
    public void DuplicatePageLeafIsRejectedEvenWithValidReferencesAndOffsets()
    {
        var original = Encoding.Latin1.GetString(Render(new PdfEngine(), Vector("Duplicate check", twoPages: true)));
        var duplicate = Regex.Replace(original, @"(/Kids \[ )(\d 0 R) \d 0 R", "$1$2 $2",
            RegexOptions.CultureInvariant);
        Assert.NotEqual(original, duplicate);
        Assert.Equal(original.Length, duplicate.Length);
        Assert.Throws<InvalidDataException>(() => new PdfInspector(Encoding.Latin1.GetBytes(duplicate)));
    }

    [Fact]
    public void TypedOperandsEncodeDelimitersAndBinaryData()
    {
        using var buffer = new PdfBuffer(4096, default);
        new PdfDictionary(("a /#æ", new PdfText("a(b)\\endobj")),
            ("Unicode", new PdfText("Å")),
            ("Data", new PdfBytes(new byte[] { 0, 13, 62, 255 })),
            ("Values", new PdfArray(2, 0.125, true))).Write(buffer);
        Assert.Equal("<< /a#20#2F#23#C3#A6 (a\\(b\\)\\\\endobj) /Unicode <FEFF00C5> /Data <000D3EFF> /Values [ 2 0.125 true ] >>",
            Encoding.ASCII.GetString(buffer.ToArray()));
        Assert.Equal("PDF002", Assert.Throws<PdfValidationException>(
            () => new PdfReal(32768).Write(buffer)).Diagnostic.Id);
    }

    [Fact]
    public async Task ForwardOnlySinksMatchSeekableOutputAndRemainOpen()
    {
        var engine = new PdfEngine();
        var document = Vector("Forward");
        var expected = Render(engine, document);
        using var synchronous = new ObservedDestination();
        using var asynchronous = new ObservedDestination();
        Assert.True(engine.Render(document, synchronous, TestContext.Current.CancellationToken).Succeeded);
        Assert.True((await engine.RenderAsync(document, asynchronous, TestContext.Current.CancellationToken)).Succeeded);
        Assert.Equal(expected, synchronous.Bytes);
        Assert.Equal(expected, asynchronous.Bytes);
        Assert.True(synchronous.SyncCalls > 0);
        Assert.True(asynchronous.AsyncCalls > 0);
        Assert.False(synchronous.Closed);
        Assert.False(asynchronous.Closed);
    }

    [Fact]
    public async Task FailedOutputAndCancellationLeaveCallerOwnershipIntact()
    {
        var engine = new PdfEngine();
        var doc = Vector("Output checks");
        using var nonempty = new MemoryStream([0xA5]);
        Assert.Throws<ArgumentException>(() => engine.Render(doc, nonempty, TestContext.Current.CancellationToken));
        Assert.Equal(0, nonempty.Position);
        Assert.Equal([0xA5], nonempty.ToArray());
        using var nonzero = new MemoryStream { Position = 2 };
        Assert.Throws<ArgumentException>(() => engine.Render(doc, nonzero, TestContext.Current.CancellationToken));
        Assert.Equal(0, nonzero.Length);
        Assert.Equal(2, nonzero.Position);

        using var beforeCopy = new CancellationTokenSource();
        beforeCopy.Cancel();
        using var untouched = new ObservedDestination();
        Assert.Throws<OperationCanceledException>(() => engine.Render(doc, untouched, beforeCopy.Token));
        Assert.Empty(untouched.Bytes);
        Assert.False(untouched.Closed);

        using var throwing = new ObservedDestination { WritePrefix = 5, ThrowOnWrite = true };
        await Assert.ThrowsAsync<IOException>(async () =>
        {
            await engine.RenderAsync(doc, throwing, TestContext.Current.CancellationToken);
        });
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(throwing.Bytes));
        Assert.False(throwing.Closed);

        using var duringCopy = new CancellationTokenSource();
        using var cancelled = new ObservedDestination { OnWrite = duringCopy.Cancel };
        var disabledCompression = new PdfEngine(new PdfEngineOptions(compressStreams: false));
        var large = RepeatedVector();
        var expected = Render(disabledCompression, large);
        Assert.Throws<OperationCanceledException>(() => disabledCompression.Render(large, cancelled, duringCopy.Token));
        Assert.InRange(cancelled.Bytes.Length, 1, expected.Length - 1);
        Assert.Equal(expected[..cancelled.Bytes.Length], cancelled.Bytes);
        Assert.False(cancelled.Closed);
        Assert.Single(new PdfInspector(Render(engine, doc)).Pages);
    }

    [Fact]
    public async Task PendingAsyncWriteReceivesCancellationAndKeepsTheSinkOpen()
    {
        var engine = new PdfEngine();
        var document = Vector("Async cancellation");
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var sink = new ObservedDestination { WritePrefix = 5, WaitForCancellation = true };
        var render = engine.RenderAsync(document, sink, source.Token).AsTask();
        try
        {
            Assert.False(render.IsCompleted);
            Assert.Equal(source.Token, sink.LastAsyncToken);
        }
        finally
        {
            source.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => render);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(sink.Bytes));
        Assert.False(sink.Closed);
        using var retry = new MemoryStream();
        Assert.True((await engine.RenderAsync(document, retry, TestContext.Current.CancellationToken)).Succeeded);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public async Task PublicRenderReportsCancellationBeforeCopyAndAfterTheFinalWrite(PdfVersion version)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var document = CopyTestDocument();
        var token = TestContext.Current.CancellationToken;
        using var baseline = new MemoryStream();
        Assert.True(engine.Render(document, baseline, token).Succeeded);
        var expected = baseline.ToArray();

        using var beforeCopy = CancellationTokenSource.CreateLinkedTokenSource(token);
        beforeCopy.Cancel();
        using var untouched = new ObservedDestination();
        Assert.ThrowsAny<OperationCanceledException>(() => engine.Render(document, untouched, beforeCopy.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            engine.RenderAsync(document, untouched, beforeCopy.Token).AsTask());
        Assert.Equal(0, untouched.SyncCalls);
        Assert.Equal(0, untouched.AsyncCalls);
        Assert.Empty(untouched.Bytes);
        Assert.True(untouched.CanWrite);

        using var syncCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var synchronous = new ObservedDestination { OnWrite = syncCancellation.Cancel };
        Assert.ThrowsAny<OperationCanceledException>(() => engine.Render(document, synchronous, syncCancellation.Token));
        Assert.Equal(1, synchronous.SyncCalls);
        Assert.Equal(expected, synchronous.Bytes);
        Assert.True(synchronous.CanWrite);
        using var syncRetry = new ObservedDestination();
        Assert.True(engine.Render(document, syncRetry, token).Succeeded);
        Assert.Equal(expected, syncRetry.Bytes);
        Assert.True(syncRetry.CanWrite);

        using var asyncCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var asynchronous = new ObservedDestination { OnWrite = asyncCancellation.Cancel };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            engine.RenderAsync(document, asynchronous, asyncCancellation.Token).AsTask());
        Assert.Equal(1, asynchronous.AsyncCalls);
        Assert.Equal(expected, asynchronous.Bytes);
        Assert.True(asynchronous.CanWrite);

        using var asyncRetry = new ObservedDestination();
        Assert.True((await engine.RenderAsync(document, asyncRetry, token)).Succeeded);
        Assert.Equal(expected, asyncRetry.Bytes);
        Assert.True(asyncRetry.CanWrite);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public async Task PublicRenderCopyFailuresLeavePartialBytesAndAllowFreshRetries(PdfVersion version)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var document = CopyTestDocument();
        var token = TestContext.Current.CancellationToken;
        using var baseline = new MemoryStream();
        Assert.True(engine.Render(document, baseline, token).Succeeded);
        var expected = baseline.ToArray();

        using var synchronous = new ObservedDestination { WritePrefix = 5, ThrowOnWrite = true };
        Assert.Throws<IOException>(() => engine.Render(document, synchronous, token));
        Assert.Equal(1, synchronous.SyncCalls);
        Assert.Equal(expected[..5], synchronous.Bytes);
        Assert.True(synchronous.CanWrite);
        using var syncRetry = new ObservedDestination();
        Assert.True(engine.Render(document, syncRetry, token).Succeeded);
        Assert.Equal(expected, syncRetry.Bytes);
        Assert.True(syncRetry.CanWrite);

        using var asynchronous = new ObservedDestination { WritePrefix = 5, ThrowOnWrite = true };
        await Assert.ThrowsAsync<IOException>(() => engine.RenderAsync(document, asynchronous, token).AsTask());
        Assert.Equal(1, asynchronous.AsyncCalls);
        Assert.Equal(expected[..5], asynchronous.Bytes);
        Assert.True(asynchronous.CanWrite);
        using var asyncRetry = new ObservedDestination();
        Assert.True((await engine.RenderAsync(document, asyncRetry, token)).Succeeded);
        Assert.Equal(expected, asyncRetry.Bytes);
        Assert.True(asyncRetry.CanWrite);
    }

    [Fact]
    public void StageEnforcesLimitsBeforeCopyAndAllowsFreshRetry()
    {
        var document = Vector("Bounded stage");
        var full = Render(new PdfEngine(), document);
        var accepts = new PdfEngine(new PdfEngineOptions(limits: new() { MaxPdfBytes = full.Length }));
        Assert.Equal(full, Render(accepts, document));
        var rejects = new PdfEngine(new PdfEngineOptions(limits: new() { MaxPdfBytes = full.Length - 1 }));
        using var output = new ObservedDestination();
        var result = rejects.Render(document, output, TestContext.Current.CancellationToken);
        Assert.False(result.Succeeded);
        Assert.Equal("PDF001", Assert.Single(result.Diagnostics).Id);
        Assert.Empty(output.Bytes);
        Assert.False(output.Closed);
        Assert.Equal(full, Render(accepts, document));
    }

    [Fact]
    public void StagingLimitAppliesToCompressedBytesRatherThanDecodedCommands()
    {
        var document = RepeatedVector();
        var full = Render(new PdfEngine(), document);
        var inspector = new PdfInspector(full);
        Assert.True(inspector.Payload(inspector.Pages[0]["Contents"]).Length > full.Length);
        var exact = new PdfEngine(new PdfEngineOptions(limits: new() { MaxPdfBytes = full.Length }));
        Assert.Equal(full, Render(exact, document));
        using var sink = new ObservedDestination();
        var shortLimit = new PdfEngine(new PdfEngineOptions(limits: new() { MaxPdfBytes = full.Length - 1 }));
        var rejected = shortLimit.Render(document, sink, TestContext.Current.CancellationToken);
        Assert.Equal("PDF001", Assert.Single(rejected.Diagnostics).Id);
        Assert.Empty(sink.Bytes);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void StagingBudgetRejectsAnOversizedUncompressedFontBeforeRepacking(PdfVersion version)
    {
        const int cap = 8192;
        var font = TrueTypeFixture.Create(permissions: 0x100, retainedTableBytes: 2 * 1024 * 1024);
        var assets = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["font"] = font });
        var limits = new PdfLimits { MaxPdfBytes = cap };
        var page = new PdfPage(PdfPageSize.Letter, [new(new PdfParagraph("letter", "A"), new(20, 20, 100, 30))]);
        var document = new PdfDocument("Font stream budget", "en", "font", [page]);
        var plain = new PdfEngine(new PdfEngineOptions(version, compressStreams: false, limits: limits), assets);
        var compressed = new PdfEngine(new PdfEngineOptions(version, compressStreams: true, limits: limits), assets);
        var token = TestContext.Current.CancellationToken;
        using var output = new ObservedDestination();
        Assert.False(plain.Render(document, output, token).Succeeded); // Warm the same public path before measuring it.
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = plain.Render(document, output, token);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal("PDF001", Assert.Single(result.Diagnostics).Id);
        Assert.Equal(0, result.BytesWritten);
        Assert.Empty(output.Bytes);
        Assert.False(output.Closed);
        // The resolver buffer is snapshotted. There is no need to allocate another full-size font program.
        Assert.InRange(allocated, 0, font.Length + 512 * 1024);

        using var compact = new MemoryStream();
        Assert.True(compressed.Render(document, compact, token).Succeeded);
        Assert.InRange(compact.Length, 1, cap);
        Assert.Single(new PdfInspector(compact.ToArray()).Pages);
    }

    [Theory]
    [InlineData("Before\rAfter")]
    [InlineData("Before\r\nAfter")]
    [InlineData("Before\nAfter")]
    public void XmpTitlePreservesExplicitLineBreaks(string title)
    {
        var pdf = new PdfInspector(Render(new PdfEngine(), Vector(title)));
        using var metadata = new MemoryStream(pdf.Payload(pdf.Catalog["Metadata"]));
        var packet = XDocument.Load(metadata);
        Assert.Equal(title, packet.Descendants(XName.Get("li",
            "http://www.w3.org/1999/02/22-rdf-syntax-ns#")).Single().Value);
    }

    [Theory]
    [InlineData(32768, "PDF002")]
    [InlineData(double.NaN, "PDF002")]
    public void InvalidLayoutNeverWritesToTheSink(double x, string diagnostic)
    {
        var document = new PdfResolvedDocument("Bad geometry",
            [new PdfResolvedPage(PdfPageSize.Letter, [new PdfRectanglePaint(x, 20, 30, 40)])]);
        using var output = new ObservedDestination();
        var result = new PdfEngine().Render(document, output, TestContext.Current.CancellationToken);
        Assert.Equal(diagnostic, Assert.Single(result.Diagnostics).Id);
        Assert.False(result.Succeeded);
        Assert.Empty(output.Bytes);
    }

    [Fact]
    public void RectangleSizeMustSurviveOperandRounding()
    {
        var bad = new PdfRectanglePaint(10, 10, 0.0000005, 3);
        var page = new PdfResolvedPage(PdfPageSize.Letter, [bad]);
        var input = new PdfResolvedDocument("Rectangle rounding", [page]);
        using var output = new MemoryStream();
        var engine = new PdfEngine();
        var token = TestContext.Current.CancellationToken;
        Assert.Equal("LAY001", Assert.Single(engine.Render(input, output, token).Diagnostics).Id);
        Assert.Equal(0, output.Length);
        var valid = input with { Pages = [page with { Commands = [bad with { Width = 0.00000051 }] }] };
        Assert.True(engine.Render(valid, output, token).Succeeded);
        var rectangle = Assert.Single(new PdfInspector(output.ToArray()).Operations(0), op => op.Name == "re");
        Assert.Equal([10, 779, 0.000001, 3], rectangle.Operands.Select(PdfInspector.Number));
    }

    [Fact]
    public void DocumentAndOperationLimitsRejectBeforeCopy()
    {
        var input = Vector("Caps", twoPages: true);
        using var output = new ObservedDestination();
        var onePage = new PdfEngine(new PdfEngineOptions(limits: new() { MaxPages = 1 }));
        var oneOperation = new PdfEngine(new PdfEngineOptions(limits: new() { MaxOperations = 1 }));
        Assert.Equal("LAY002", Assert.Single(onePage.Render(input, output, TestContext.Current.CancellationToken).Diagnostics).Id);
        Assert.Equal("LAY003", Assert.Single(oneOperation.Render(input, output, TestContext.Current.CancellationToken).Diagnostics).Id);
        Assert.Empty(output.Bytes);
        Assert.False(output.Closed);
    }

    [Fact]
    public void ImpossiblePageObjectCountIsRejectedBeforeAllocatingPageReferences()
    {
        const int pageCount = 65_536;
        var page = new PdfResolvedPage(PdfPageSize.Letter, []);
        var document = new PdfResolvedDocument("Impossible output cap", [.. Enumerable.Repeat(page, pageCount)]);
        var engine = new PdfEngine(new PdfEngineOptions(limits: new() { MaxPages = pageCount, MaxPdfBytes = 1024 }));
        using var output = new ObservedDestination();
        var token = TestContext.Current.CancellationToken;
        _ = engine.Render(document, output, token);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var failure = engine.Render(document, output, token);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal("PDF001", Assert.Single(failure.Diagnostics).Id);
        Assert.Empty(output.Bytes);
        Assert.InRange(allocated, 0, 128 * 1024);
    }

    [Fact]
    public void InvalidXmlMetadataReturnsARedactedDiagnostic()
    {
        using var output = new ObservedDestination();
        var result = new PdfEngine().Render(Vector("private-data\u0001"), output, TestContext.Current.CancellationToken);
        var failure = Assert.Single(result.Diagnostics);
        Assert.Equal("DEF002", failure.Id);
        Assert.Equal("metadata.title", failure.Path);
        Assert.DoesNotContain("private-data", failure.ToString());
        Assert.Empty(output.Bytes);
    }

    [Fact]
    public async Task ConcurrentRendersAreDeterministicAndAreIsolated()
    {
        var engine = new PdfEngine(new PdfEngineOptions(PdfVersion.Pdf20));
        var a = Vector("Concurrent Alpha");
        var b = Vector("Concurrent Beta", twoPages: true);
        var fingerprint = Convert.ToHexString(SHA256.HashData(Render(engine, a)));
        var other = Convert.ToHexString(SHA256.HashData(Render(engine, b)));
        Assert.NotEqual(fingerprint, other);
        var output = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(() =>
            Convert.ToHexString(SHA256.HashData(Render(engine, i % 2 == 0 ? a : b))),
            TestContext.Current.CancellationToken)));
        Assert.All(output.Where((_, index) => index % 2 == 0), value => Assert.Equal(fingerprint, value));
        Assert.All(output.Where((_, index) => index % 2 != 0), value => Assert.Equal(other, value));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, 1)]
    [InlineData(PdfVersion.Pdf17, 10)]
    [InlineData(PdfVersion.Pdf17, 100)]
    [InlineData(PdfVersion.Pdf17, 1000)]
    [InlineData(PdfVersion.Pdf20, 1)]
    [InlineData(PdfVersion.Pdf20, 10)]
    [InlineData(PdfVersion.Pdf20, 100)]
    [InlineData(PdfVersion.Pdf20, 1000)]
    public void RepeatedAndUniqueResourcesScaleWithTheirContents(PdfVersion version, int pages)
    {
        var assets = new ImageTests.ImageAssets(new Dictionary<string, byte[]>
        {
            ["original"] = [34, 57, 193, 128], ["repeat"] = [34, 57, 193, 128],
            ["color"] = [35, 57, 193, 128], ["opacity"] = [34, 57, 193, 129],
        });
        var document = RasterPages(pages);
        var engine = new PdfEngine(new PdfEngineOptions(version), assets);
        using var output = new MemoryStream();
        var result = engine.Render(document, output, TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal(pages, pdf.Pages.Length);
        var objects = PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Pages[0]["Resources"])["XObject"]).Values.ToArray();
        Assert.Equal(3, objects.Length);
        Assert.All(pdf.Pages, page => Assert.Equal(objects,
            PdfInspector.Dictionary(PdfInspector.Dictionary(page["Resources"])["XObject"]).Values));
        Assert.Equal(["/Im1", "/Im1", "/Im2", "/Im3"],
            pdf.Operations(pages - 1).Where(op => op.Name == "Do").Select(op => op.Operands.Single()));
        for (var index = 0; index < objects.Length; index++)
        {
            Assert.Equal([(byte)(index == 1 ? 35 : 34), 57, 193], pdf.Payload(objects[index]));
            var image = PdfInspector.Dictionary(pdf.Resolve(objects[index]));
            Assert.Equal([(byte)(index == 2 ? 129 : 128)], pdf.Payload(image["SMask"]));
        }
        Assert.All(assets.Reads, entry => Assert.Equal(1, entry.Value));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public async Task ResourceRichJobsRemainIsolatedWhenOneRenderFails(PdfVersion version)
    {
        var assets = new ImageTests.ImageAssets(new Dictionary<string, byte[]>
        {
            ["original"] = [34, 57, 193, 128], ["repeat"] = [34, 57, 193, 128],
            ["color"] = [35, 57, 193, 128], ["opacity"] = [34, 57, 193, 129],
            ["receiving-font"] = TrueTypeFixture.Create(aAdvance: 650),
        });
        var engine = new PdfEngine(new PdfEngineOptions(version), assets);
        var token = TestContext.Current.CancellationToken;
        var text = new PdfDocument("Receiving notes", "en-GB", "report-font",
            [.. Enumerable.Range(1, 100).Select(i => new PdfPage(PdfPageSize.Letter,
                [new(new PdfParagraph(FormattableString.Invariant($"record-{i}"), FormattableString.Invariant($"Receiving note A-{i}"))
                    { Style = i % 2 == 0 ? new PdfStyle { Font = "receiving-font" } : null }, new(30, 30, 480, 26))]))]);
        var table = new PdfTable("inventory", ["Reference", "Bin", "Count"],
            [.. Enumerable.Range(1, 600).Select(i => ImmutableArray.Create(
                FormattableString.Invariant($"Inventory {i}"), "R-17",
                i.ToString(CultureInfo.InvariantCulture)))]);
        var dense = new PdfDocument("Receipts", "en-GB", "report-font",
            [new(PdfPageSize.Letter, [], Flow: new([table], new(30), Footer: "Page {page} of {pages}"))]);
        var images = RasterPages(100);
        var missing = images with { Pages = [new(PdfPageSize.Letter,
            [new(new PdfImage("missing", "unknown", PdfImageFormat.RawRgb, "Missing tile.", Width: 1, Height: 1),
                new(20, 20, 50, 50))])] };
        var good = new[] { text, dense, images };
        var baselines = good.Select(document =>
        {
            using var destination = new MemoryStream();
            Assert.True(engine.Render(document, destination, token).Succeeded);
            return destination.ToArray();
        }).ToArray();

        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var jobs = Enumerable.Range(0, 9).Select(async index =>
        {
            await start.Task.WaitAsync(token);
            if (index % 4 == 3)
            {
                using var failed = new MemoryStream();
                var result = await engine.RenderAsync(missing, failed, token);
                Assert.False(result.Succeeded);
                Assert.Equal("AST002", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, failed.Length);
                Assert.Equal(0, failed.Position);
                Assert.True(failed.CanWrite);
                return;
            }
            var selected = index % good.Length;
            using var destination = new ObservedDestination();
            var rendered = await engine.RenderAsync(good[selected], destination, token);
            Assert.True(rendered.Succeeded, rendered.Diagnostics.FirstOrDefault()?.Message);
            Assert.False(destination.Closed);
            Assert.Equal(baselines[selected], destination.Bytes);
        }).ToArray();
        start.SetResult();
        await Task.WhenAll(jobs);
        using var retry = new MemoryStream();
        Assert.True((await engine.RenderAsync(images, retry, token)).Succeeded);
        Assert.Equal(baselines[2], retry.ToArray());
    }

    private static PdfDocument CopyTestDocument() => new("Stream copy", "en-GB", "report-font",
        [new(PdfPageSize.Letter, [new(new PdfParagraph("body", "A"), new(24, 24, 120, 25))])]);

    private static PdfDocument RasterPages(int pages) => new("Asset register", "en-GB", "report-font",
        [.. Enumerable.Range(0, pages).Select(index => new PdfPage(PdfPageSize.Letter,
            [.. new[] { "original", "repeat", "color", "opacity" }.Select((asset, cell) => new PdfPlacement(
                new PdfImage(FormattableString.Invariant($"tile-{index}-{cell}"), asset, PdfImageFormat.RawRgba,
                    "One inspection marker.", Width: 1, Height: 1), new(24 + cell * 84, 36, 68, 68)))]))]);

    private static PdfResolvedDocument RepeatedVector()
    {
        var page = new PdfResolvedPage(PdfPageSize.Letter,
            [.. Enumerable.Repeat<PdfPaint>(new PdfRectanglePaint(1, 2, 3, 4), 1000)]);
        return new PdfResolvedDocument("Repeated vector", [page]);
    }

    private static PdfResolvedDocument Vector(string title, bool twoPages = false)
    {
        var page = new PdfResolvedPage(PdfPageSize.Letter, [new PdfRectanglePaint(10, 20, 30, 40, 255, 0, 0, 0.5)]);
        var second = new PdfResolvedPage(PdfPageSize.Letter, [new PdfRectanglePaint(50, 40, 30, 40, 255, 0, 0, 0.5)]);
        return new PdfResolvedDocument(title, twoPages ? [page, second] : [page]);
    }

    private static byte[] Render(PdfEngine engine, PdfResolvedDocument document)
    {
        using var output = new MemoryStream();
        var result = engine.Render(document, output);
        Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
        Assert.Equal(document.Pages.Length, result.PageCount);
        Assert.Equal(output.Length, result.BytesWritten);
        return output.ToArray();
    }

    private sealed class ObservedDestination : Stream
    {
        private readonly MemoryStream _data = new();
        internal byte[] Bytes => _data.ToArray();
        internal bool Closed { get; private set; }
        internal int SyncCalls { get; private set; }
        internal int AsyncCalls { get; private set; }
        internal int WritePrefix { get; init; } = int.MaxValue;
        internal bool ThrowOnWrite { get; init; }
        internal bool WaitForCancellation { get; init; }
        internal CancellationToken LastAsyncToken { get; private set; }
        internal Action? OnWrite { get; init; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => !Closed;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            SyncCalls++;
            WriteCore(buffer);
        }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AsyncCalls++;
            LastAsyncToken = cancellationToken;
            WriteCore(buffer.Span);
            return WaitForCancellation
                ? new ValueTask(Task.Delay(Timeout.Infinite, cancellationToken))
                : ValueTask.CompletedTask;
        }
        private void WriteCore(ReadOnlySpan<byte> buffer)
        {
            _data.Write(buffer[..Math.Min(buffer.Length, WritePrefix)]);
            OnWrite?.Invoke();
            if (ThrowOnWrite)
                throw new IOException("Fixture destination stopped after a prefix.");
        }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            Closed = true;
            if (disposing)
                _data.Dispose();
            base.Dispose(disposing);
        }
    }
}
