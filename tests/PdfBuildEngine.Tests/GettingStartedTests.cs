using System.Security.Cryptography;
using System.Text.Json;
using PdfBuildEngine.GettingStarted;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.Tests;

public sealed class GettingStartedTests
{
    [Fact]
    public async Task RejectedRenderLeavesTheRequestedNameAvailableForRetry()
    {
        using var scratch = new Scratch();
        var path = Path.Combine(scratch.Path, "letter.pdf");
        var result = await PublishPdf.WriteAsync(path, async (stream, token) =>
        {
            await stream.WriteAsync(new byte[] { 1 }, token);
            return new(false, 0, 0, []);
        }, TestContext.Current.CancellationToken);
        Assert.False(result.Succeeded);
        Assert.Empty(Directory.GetFiles(scratch.Path));

        Assert.True((await PublishPdf.WriteAsync(path, SuccessfulRender, TestContext.Current.CancellationToken)).Succeeded);
        Assert.Equal(new byte[] { 1, 2 }, File.ReadAllBytes(path));
        Assert.Equal([path], Directory.GetFiles(scratch.Path));
    }

    [Fact]
    public async Task PublicationCollisionPreservesTheCompetingFile()
    {
        using var scratch = new Scratch();
        var path = Path.Combine(scratch.Path, "letter.pdf");
        await Assert.ThrowsAnyAsync<IOException>(() => PublishPdf.WriteAsync(path, async (stream, token) =>
        {
            var result = await SuccessfulRender(stream, token);
            await File.WriteAllBytesAsync(path, new byte[] { 42 }, token);
            return result;
        }, TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(path));
        Assert.Equal([path], Directory.GetFiles(scratch.Path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InterruptedRenderingRemovesOnlyItsStagingFile(bool cancel)
    {
        using var scratch = new Scratch();
        var path = Path.Combine(scratch.Path, "letter.pdf");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var operation = PublishPdf.WriteAsync(path, async (stream, token) =>
        {
            var result = await SuccessfulRender(stream, token);
            if (!cancel)
                throw new IOException("Interrupt the write.");
            cancellation.Cancel();
            return result;
        }, cancellation.Token);

        if (cancel)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation);
        else
            await Assert.ThrowsAnyAsync<IOException>(() => operation);
        Assert.Empty(Directory.GetFiles(scratch.Path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BrowserEvidenceCollisionPreservesTheCompetingFileAndAllowsRetry(bool stagingCollision)
    {
        using var scratch = new Scratch();
        const string filename = "letter.pdf";
        var token = TestContext.Current.CancellationToken;
        var document = new PdfDocument("Evidence ownership", "en", "report-font",
            [new(PdfPageSize.Letter, [])]);
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        using var rendered = new MemoryStream();
        Assert.True(engine.Render(document, rendered, token).Succeeded);
        var layout = engine.InspectLayout(document, token);
        var bytes = rendered.ToArray();

        var pdf = Path.Combine(scratch.Path, filename);
        var sidecar = pdf + ".json";
        var staging = sidecar + ".tmp";
        var competing = stagingCollision ? staging : sidecar;
        byte[] sentinel = [0xA5, 0x5A, 0x01];
        await File.WriteAllBytesAsync(pdf, bytes, token);
        await File.WriteAllBytesAsync(competing, sentinel, token);

        await Assert.ThrowsAnyAsync<IOException>(() => BrowserExpectation.Write(
            scratch.Path, "letter", filename, bytes, document, layout));
        Assert.True(File.Exists(competing), "The evidence writer removed a file owned by the competing writer.");
        Assert.Equal(sentinel, await File.ReadAllBytesAsync(competing, token));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(pdf, token));
        Assert.False(File.Exists(stagingCollision ? sidecar : staging));
        Assert.Equal(2, Directory.GetFiles(scratch.Path).Length);

        File.Delete(competing);
        await BrowserExpectation.Write(scratch.Path, "letter", filename, bytes, document, layout);
        Assert.False(File.Exists(staging));
        Assert.Equal(2, Directory.GetFiles(scratch.Path).Length);
        using var evidence = JsonDocument.Parse(await File.ReadAllBytesAsync(sidecar, token));
        Assert.Equal(filename, evidence.RootElement.GetProperty("file").GetString());
        Assert.Equal(bytes.Length, evidence.RootElement.GetProperty("bytes").GetInt32());
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)),
            evidence.RootElement.GetProperty("identity").GetString());
    }

    private static async ValueTask<PdfRenderResult> SuccessfulRender(Stream stream, CancellationToken token)
    {
        await stream.WriteAsync(new byte[] { 1, 2 }, token);
        return new(true, 1, 2, []);
    }

    private sealed class Scratch : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("pbe-publication-");

        internal string Path => _directory.FullName;

        public void Dispose()
        {
            foreach (var file in _directory.EnumerateFiles())
                file.Delete();
            _directory.Delete();
        }
    }
}
