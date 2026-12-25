namespace PdfBuildEngine.GettingStarted;

internal static class PublishPdf
{
    internal static async Task<PdfRenderResult> WriteAsync(string path,
        Func<Stream, CancellationToken, ValueTask<PdfRenderResult>> render,
        CancellationToken cancellationToken = default)
    {
        var destination = Path.GetFullPath(path);
        var staging = Path.Combine(Path.GetDirectoryName(destination)!, $".pdfbuild-{Guid.NewGuid():N}.tmp");
        var ownsStaging = false;
        try
        {
            PdfRenderResult result;
            await using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                ownsStaging = true;
                result = await render(stream, cancellationToken);
            }

            if (result.Succeeded)
            {
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(staging, destination);
                ownsStaging = false;
            }
            return result;
        }
        finally
        {
            if (ownsStaging)
                File.Delete(staging);
        }
    }
}
