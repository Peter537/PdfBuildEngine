# Write your first tagged PDF

You need the .NET 10 SDK and a static TrueType outline font that you have permission to embed. If you have the source checkout, use `samples/PdfBuildEngine.Samples/Assets/LiberationSans-Regular.ttf`. The accompanying `OFL-Liberation.txt` explains its redistribution and embedding terms. The NuGet package expects you to supply the font.

```sh
dotnet new console -f net10.0 --no-restore -o FirstPdf
cd FirstPdf
dotnet package add PdfBuildEngine --version 0.1.0 --no-restore
dotnet restore
```

For an unpublished build, use `dotnet restore --source <local-package-directory>`.

Copy the font to the project directory as `letter-font.ttf`. Replace `Program.cs` with this program.

```csharp
using PdfBuildEngine;

internal static class FirstPdf
{
    public static PdfDocument Describe() =>
        PdfDocument.Create("Workshop welcome", "en-GB", "letter-font", doc =>
            doc.Page(PdfPageSize.A4, page => page.Flow(new PdfPageFlow(
            [
                new PdfHeading("welcome", 1, "Welcome to the workshop"),
                new PdfParagraph("details", "Bring the item you want to repair.")
            ], new PdfInsets(60)))));

    public static async Task<int> Main(string[] args)
    {
        if (args.Length is < 2 or > 3 || (args.Length == 3 && args[2] != "--pdf20"))
        {
            Console.Error.WriteLine("Usage: <font.ttf> <new-output.pdf> [--pdf20]");
            return 2;
        }

        var font = await File.ReadAllBytesAsync(args[0]);
        var version = args.Length == 3 ? PdfVersion.Pdf20 : PdfVersion.Pdf17;
        var engine = new PdfEngine(new PdfEngineOptions(version), new LetterFonts(font));
        using var buffer = new MemoryStream();
        var result = await engine.RenderAsync(Describe(), buffer);
        foreach (var diagnostic in result.Diagnostics)
            Console.Error.WriteLine($"{diagnostic.Id} {diagnostic.Path} {diagnostic.Message}");
        if (!result.Succeeded)
            return 1;

        await using var target = new FileStream(args[1], FileMode.CreateNew);
        buffer.Position = 0;
        await buffer.CopyToAsync(target);
        return 0;
    }

    private sealed class LetterFonts(byte[] font) : IPdfAssetResolver
    {
        public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (id == "letter-font")
                return font;
            return null;
        }

        public ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken token)
            => ValueTask.FromResult(Resolve(id, token));
    }
}
```

Run the project with a new output name for each version.

```sh
dotnet run --no-restore -- letter-font.ttf welcome-pdf17.pdf
dotnet run --no-restore -- letter-font.ttf welcome-pdf20.pdf --pdf20
```

Both files contain one A4 page with a searchable heading and paragraph. The heading appears as a bookmark. The document title and language come from `PdfDocument.Create`. The `letter-font` asset ID resolves through `LetterFonts`, where you supply the font bytes.

The example renders to memory before creating the output file, so a rejected render leaves no file. For larger documents, see the [stream contract](usage.md#render-to-a-caller-owned-stream) and the [same-directory staging example](https://github.com/Peter537/PdfBuildEngine/blob/main/samples/PdfBuildEngine.GettingStarted/PublishPdf.cs).

- [Use flow and tables](usage.md#layout)
- [Choose fonts, images, and vector artwork](usage.md#fonts-and-assets)
- [Handle diagnostics](usage.md#render-to-a-caller-owned-stream)
- [Browse API members by type](reference/README.md)
- [Record and reproduce a PDF from typed template data](record-and-replay.md)

The [document gallery](https://github.com/Peter537/PdfBuildEngine/blob/main/samples/PdfBuildEngine.Samples/README.md) lists ten recipes, commands and previews.
