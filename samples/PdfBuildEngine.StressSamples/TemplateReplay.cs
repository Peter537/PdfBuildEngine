using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static class TemplateReplay
{
    private record Snapshots(byte[] Template, byte[] Data, byte[] Record);

    internal static async Task<byte[]> ReplayInNewProcess(string bodyFont, string displayFont, byte[] template,
        byte[] data, byte[] record)
    {
        var start = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            StandardInputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.Environment["DOTNET_ADD_GLOBAL_TOOLS_TO_PATH"] = "0";
        start.ArgumentList.Add(typeof(TemplateReplay).Assembly.Location);
        start.ArgumentList.Add("--reproduce-stdin");
        start.ArgumentList.Add(Path.GetFullPath(bodyFont));
        start.ArgumentList.Add(Path.GetFullPath(displayFont));
        using var process = Process.Start(start) ?? throw new InvalidOperationException("The replay process could not start.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = timeout.Token;
        using var output = new MemoryStream();
        var copy = process.StandardOutput.BaseStream.CopyToAsync(output, token);
        var errors = process.StandardError.ReadToEndAsync(token);
        try
        {
            await JsonSerializer.SerializeAsync(process.StandardInput.BaseStream, new Snapshots(template, data, record),
                cancellationToken: token).WaitAsync(token);
            process.StandardInput.Close();
            await Task.WhenAll(copy, errors, process.WaitForExitAsync(token)).WaitAsync(token);
            if (process.ExitCode != 0 || output.Length == 0)
                throw new InvalidOperationException($"Clean-process reproduction did not succeed (exit code {process.ExitCode}).");
            return output.ToArray();
        }
        finally
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) when (process.HasExited)
                {
                }
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await process.WaitForExitAsync(cleanup.Token);
            }
        }
    }

    internal static async Task<int> Receive(string bodyFont, string displayFont)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = timeout.Token;
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        var snapshots = await JsonSerializer.DeserializeAsync<Snapshots>(input, cancellationToken: token);
        if (snapshots is null)
            return 2;

        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var template = PdfArchive.LoadTemplate(snapshots.Template, cancellationToken: token);
            var data = PdfArchive.LoadTemplateData(snapshots.Data, cancellationToken: token);
            var record = PdfArchive.LoadReproduction(snapshots.Record, cancellationToken: token);
            var assets = new StressAssets(await File.ReadAllBytesAsync(bodyFont, token), await File.ReadAllBytesAsync(displayFont, token));
            return new PdfEngine(assets: assets).Reproduce(template, data, record, output, token).Render.Succeeded ? 0 : 1;
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
