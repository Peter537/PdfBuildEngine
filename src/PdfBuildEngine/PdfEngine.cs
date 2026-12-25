using System.Collections.Immutable;

namespace PdfBuildEngine;

/// <summary>Creates PDF documents with immutable settings and independent per-render state.</summary>
public sealed partial class PdfEngine
{
    private readonly IPdfAssetResolver? _assetResolver;

    /// <summary>Creates a reusable renderer with the selected settings.</summary>
    public PdfEngine(PdfEngineOptions? options = null, IPdfAssetResolver? assets = null)
    {
        Options = options ?? new PdfEngineOptions();
        _assetResolver = assets;
    }

    /// <summary>The immutable configuration of this renderer.</summary>
    public PdfEngineOptions Options { get; }

    /// <summary>Validates the definition, placement, assets and staged output.</summary>
    public ImmutableArray<PdfDiagnostic> Validate(PdfDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        var (output, result) = StageDefinition(document, synchronous: true, cancellationToken).GetAwaiter().GetResult();
        output?.Dispose();
        return result.Diagnostics;
    }

    /// <summary>Resolves physical pages and placed elements using the same layout as rendering.</summary>
    public PdfLayoutResult InspectLayout(PdfDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        try
        {
            return ResolveDefinition(document, synchronous: true, cancellationToken).GetAwaiter().GetResult().Layout!;
        }
        catch (PdfValidationException exception)
        {
            return new PdfLayoutResult([], [], [exception.Diagnostic]);
        }
    }

    /// <summary>Renders a tagged PDF to an empty destination and leaves the destination open.</summary>
    public PdfRenderResult Render(PdfDocument document, Stream output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        EnsureDestination(output);
        var (staged, result) = StageDefinition(document, synchronous: true, cancellationToken).GetAwaiter().GetResult();
        using (staged)
            staged?.EmitTo(output);
        return result;
    }

    /// <summary>Renders a tagged PDF using asynchronous asset resolution and destination writes.</summary>
    public async ValueTask<PdfRenderResult> RenderAsync(
        PdfDocument document, Stream output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        EnsureDestination(output);
        var (staged, result) = await StageDefinition(document, synchronous: false, cancellationToken).ConfigureAwait(false);
        using (staged)
            if (staged is not null)
                await staged.EmitToAsync(output).ConfigureAwait(false);
        return result;
    }

    private async ValueTask<(PdfBuffer? Staged, PdfRenderResult Result)> StageDefinition(
        PdfDocument document, bool synchronous, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            var resolved = await ResolveDefinition(document, synchronous, token).ConfigureAwait(false);
            return Stage(resolved, token);
        }
        catch (PdfValidationException exception)
        {
            return Rejected(exception);
        }
    }

    private async ValueTask<PdfResolvedDocument> ResolveDefinition(PdfDocument document, bool synchronous, CancellationToken token,
        bool trackAssets = false, IReadOnlyDictionary<string, string>? expectedAssets = null,
        Action<ImmutableArray<System.Globalization.CultureInfo>>? inspectFormatting = null)
    {
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(document.Title) || document.Title.Length > Options.Limits.MaxPdfBytes)
            throw PdfValidationException.Error("TAG002", PdfDiagnosticStage.Semantics,
                "Tagged documents require a title within the configured output limit.", "metadata.title");
        if (!LanguageTag.IsWellFormed(document.Language))
            throw PdfValidationException.Error("DEF009", PdfDiagnosticStage.Definition,
                "The document requires a well-formed BCP 47 language.", "metadata.language");
        if (document.Pages.IsDefaultOrEmpty || document.Pages.Length > Options.Limits.MaxPages)
            throw PdfValidationException.Error("DEF001", PdfDiagnosticStage.Definition, "The source page count is invalid.", "pages");
        document = NormalizeTheme(document);
        PdfDefinitionAssets? assets = null;
        if (inspectFormatting is not null)
        {
            assets = PdfDefinitionAssets.Collect(document, Options, token, captureFormatting: true);
            inspectFormatting(assets.ChartCultures);
        }
        var store = new PdfAssetStore(_assetResolver, Options.Limits, token, expectedAssets);
        var fonts = new Dictionary<string, TrueTypeFont>(StringComparer.Ordinal);
        await LoadFont(document.Font, "font").ConfigureAwait(false);
        var fallback = new List<TrueTypeFont>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var identifier in Options.FallbackFonts)
        {
            if (!seen.Add(identifier))
                continue;
            fallback.Add(await LoadFont(identifier, "settings.fallbackFonts").ConfigureAwait(false));
        }
        assets ??= PdfDefinitionAssets.Collect(document, Options, token);
        foreach (var identifier in assets.Fonts)
            await LoadFont(identifier, "styles.font").ConfigureAwait(false);
        var images = new Dictionary<PdfImageInput, PdfImageData>();
        var decoder = new PdfImageDecoder(Options.Limits, token);
        foreach (var (input, path) in assets.Images)
        {
            token.ThrowIfCancellationRequested();
            if (images.ContainsKey(input))
                continue;
            var bytes = synchronous ? store.Read(input.Asset, path) : await store.ReadAsync(input.Asset, path).ConfigureAwait(false);
            images.Add(input, decoder.Decode(bytes, input.Format, input.Width, input.Height, path));
        }
        var stacks = fonts.ToDictionary(item => item.Key,
            item => (IReadOnlyList<TrueTypeFont>)new PdfFontStack(item.Value, fallback), StringComparer.Ordinal);
        var dependsOnPageCount = document.Pages.Any(page => page?.Flow is { } flow &&
            (UsesPageCount(flow.Header) || UsesPageCount(flow.Footer)));
        var usedParagraphPreference = false;
        PdfResolvedDocument resolved;
        try
        {
            resolved = Paginate(preferParagraphFragments: true);
        }
        catch (PdfValidationException failure)
        {
            if (!usedParagraphPreference || (failure.Diagnostic.Id != "LAY007" && !CanRetryPageCount(failure.Diagnostic)))
                throw;
            // A preference can move text to a shorter page, exhaust a layout budget or change
            // the page count used in the decorations. Retry with the original line capacity.
            resolved = Paginate(preferParagraphFragments: false);
        }
        return trackAssets ? resolved with { AssetHashes = store.Hashes() } : resolved;

        PdfResolvedDocument Paginate(bool preferParagraphFragments)
        {
            var previousCounts = new HashSet<int>();
            var expected = document.Pages.Length;
            long nextUntried = expected;
            PdfValidationException? provisionalOverflow = null;
            var composed = false;
            for (var pass = 0; pass < Options.Limits.MaxPaginationPasses; pass++)
            {
                token.ThrowIfCancellationRequested();
                if (previousCounts.Contains(expected))
                {
                    while (nextUntried <= Options.Limits.MaxPages && previousCounts.Contains((int)nextUntried))
                        nextUntried++;
                    if (nextUntried > Options.Limits.MaxPages)
                        break;
                    expected = (int)nextUntried;
                }
                previousCounts.Add(expected);
                var composer = new PdfFixedLayout(Options, stacks, token, expected, images, preferParagraphFragments);
                PdfResolvedDocument layout;
                try
                {
                    layout = composer.Compose(document);
                    var boundaries = composer.SharedTableBoundaries();
                    if (boundaries.Count > 0)
                    {
                        usedParagraphPreference |= composer.UsedParagraphPreference;
                        composer = new PdfFixedLayout(Options, stacks, token, expected, images, preferParagraphFragments, boundaries);
                        layout = composer.Compose(document);
                        if (composer.SharedTableBoundaries().Count != 0)
                            throw PdfValidationException.Error("LAY005", PdfDiagnosticStage.Layout,
                                "The table edges cannot share a PDF coordinate.", "pages");
                    }
                    composer.EnsureTablePaintClearance();
                }
                catch (PdfValidationException failure) when (dependsOnPageCount &&
                    CanRetryPageCount(failure.Diagnostic))
                {
                    provisionalOverflow ??= failure;
                    continue;
                }
                finally
                {
                    usedParagraphPreference |= composer.UsedParagraphPreference;
                }
                composed = true;
                if (!dependsOnPageCount || layout.Pages.Length == expected)
                    return layout;
                expected = layout.Pages.Length;
            }
            if (!composed && provisionalOverflow is not null)
                throw provisionalOverflow;
            throw PdfValidationException.Error("LAY007", PdfDiagnosticStage.Layout,
                "Pagination did not converge within the configured pass limit.", "pages");
        }

        static bool UsesPageCount(string? text) => text?.Contains("{pages}", StringComparison.Ordinal) == true;

        static bool CanRetryPageCount(PdfDiagnostic diagnostic) =>
            diagnostic.Id is "DEF008" or "LAY002" or "LAY003" or "LAY005" or "TXT004" or "TXT005" ||
            diagnostic.Id == "TXT003" && (diagnostic.Path?.EndsWith(".header", StringComparison.Ordinal) == true ||
                diagnostic.Path?.EndsWith(".footer", StringComparison.Ordinal) == true);

        async ValueTask<TrueTypeFont> LoadFont(string identifier, string path)
        {
            PdfAssetIdentifier.Validate(identifier, path);
            if (fonts.TryGetValue(identifier, out var cached))
                return cached;
            var bytes = synchronous ? store.Read(identifier, path) : await store.ReadAsync(identifier, path).ConfigureAwait(false);
            var font = TrueTypeFont.Parse(bytes, path, Options.Limits.MaxAssetBytes);
            fonts.Add(identifier, font);
            return font;
        }
    }

    private static PdfDocument NormalizeTheme(PdfDocument document) => document.Theme is { } theme
        ? document with { Theme = theme with
        {
            Roles = theme.Roles?.WithComparers(StringComparer.Ordinal),
            Named = theme.Named?.WithComparers(StringComparer.Ordinal)
        } }
        : document;

    internal PdfRenderResult Render(PdfResolvedDocument document, Stream output, CancellationToken cancellationToken = default)
    {
        EnsureDestination(output);
        var (staged, result) = Stage(document, cancellationToken);
        staged?.EmitTo(output);
        return result;
    }

    internal async ValueTask<PdfRenderResult> RenderAsync(
        PdfResolvedDocument document, Stream output, CancellationToken cancellationToken = default)
    {
        EnsureDestination(output);
        var (staged, result) = Stage(document, cancellationToken);
        if (staged is not null)
            await staged.EmitToAsync(output).ConfigureAwait(false);
        return result;
    }

    private static void EnsureDestination(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite)
            throw new ArgumentException("The destination is not writable.", nameof(output));
        if (output.CanSeek && (output.Length != 0 || output.Position != 0))
            throw new ArgumentException("A seekable destination must be empty and at position zero.", nameof(output));
    }

    private (PdfBuffer? Staged, PdfRenderResult Result) Stage(
        PdfResolvedDocument document, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (document.Pages.Length < 1 || document.Pages.Length > Options.Limits.MaxPages)
                throw PdfValidationException.Error("LAY002", PdfDiagnosticStage.Layout,
                    "The document is outside the configured page limit.");

            // The catalog, page tree and metadata are followed by a page and content stream per page.
            PdfFile.EnsureObjectBudget(3 + 2L * document.Pages.Length, Options.Limits.MaxPdfBytes);
            var file = new PdfFile(Options, cancellationToken);
            var catalog = file.Reserve();
            var pageTree = file.Reserve();
            var metadata = file.AddMetadata(document.Title);
            var tags = document.Structure is { } semantics ? new PdfStructure(file, semantics, Options) : null;
            if (tags is not null && (string.IsNullOrWhiteSpace(document.Title) || string.IsNullOrWhiteSpace(document.Language)))
                throw PdfValidationException.Error("TAG002", PdfDiagnosticStage.Semantics,
                    "Tagged documents require a title and a document language.");
            var pages = new PdfReference[document.Pages.Length];
            var pageDictionaries = new PdfDictionary[pages.Length];
            var commandCount = 0;
            long vectorTerms = 0;
            for (var index = 0; index < document.Pages.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = document.Pages[index];
                if (page.Commands.Length > Options.Limits.MaxOperations - commandCount)
                    throw PdfValidationException.Error("LAY003", PdfDiagnosticStage.Layout,
                        "The document exceeds the configured drawing operation limit.");
                commandCount += page.Commands.Length;
                var frame = page.Size.Frame();
                var width = frame.Width;
                var height = frame.Height;
                var resources = new PdfPageResources(file, frame);
                resources.PrepareSharedVectors(page.Commands, cancellationToken);
                var taggedPageId = tags is null ? null : file.Reserve();
                var tagPage = taggedPageId is null ? null : tags!.AddPage(taggedPageId);
                var stream = file.AddPageContent(content =>
                {
                    foreach (var command in page.Commands)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        vectorTerms += command.VectorTerms;
                        if (vectorTerms > Options.Limits.MaxVectorTerms)
                            throw PdfValidationException.Error("VEC002", PdfDiagnosticStage.Layout,
                                "The document exceeds the configured vector path limit.");
                        if (tagPage is null)
                            command.Write(content, height, resources);
                        else
                            tagPage.Write(command, content, height, resources);
                    }
                });
                var pageData = new PdfDictionary(("Type", new PdfName("Page")),
                    ("Parent", pageTree), ("MediaBox", new PdfArray(0, 0, width, height)),
                    ("Resources", resources.AsDictionary()), ("Contents", stream));
                pageDictionaries[index] = pageData;
                if (taggedPageId is not null)
                {
                    pageData.Add("StructParents", index);
                    file.Set(taggedPageId, pageData);
                    pages[index] = taggedPageId;
                }
                else
                {
                    pages[index] = file.Add(pageData);
                }
            }

            if (tags is not null)
            {
                for (var index = 0; index < pages.Length; index++)
                {
                    var page = document.Pages[index];
                    if (page.Links.IsDefaultOrEmpty)
                        continue;
                    var annotations = new List<PdfValue>(page.Links.Length);
                    foreach (var link in page.Links)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        annotations.Add(tags.AddLink(link, pages[index], page.Size.Height.Points, document, pages));
                    }
                    pageDictionaries[index].Add("Tabs", new PdfName("S"));
                    pageDictionaries[index].Add("Annots", new PdfArray(annotations.ToArray()));
                }
            }

            file.Set(pageTree, new PdfDictionary(("Type", new PdfName("Pages")),
                ("Count", pages.Length), ("Kids", new PdfArray(pages))));
            var catalogData = new PdfDictionary(("Type", new PdfName("Catalog")),
                ("Pages", pageTree), ("Metadata", metadata));
            PdfNavigation.Write(file, catalogData, document, pages, cancellationToken);
            if (tags is not null)
            {
                catalogData.Add("Lang", new PdfText(document.Language!));
                catalogData.Add("MarkInfo", new PdfDictionary(("Marked", true)));
                catalogData.Add("ViewerPreferences", new PdfDictionary(("DisplayDocTitle", true)));
                catalogData.Add("StructTreeRoot", tags.Complete());
            }
            file.Set(catalog, catalogData);
            var staged = file.Write(catalog);
            return (staged, new PdfRenderResult(true, pages.Length, staged.Length, []));
        }
        catch (PdfValidationException exception)
        {
            return Rejected(exception);
        }
    }

    private static (PdfBuffer? Staged, PdfRenderResult Result) Rejected(PdfValidationException exception)
        => (null, new PdfRenderResult(false, 0, 0, [exception.Diagnostic]));
}

/// <summary>The outcome of rendering into a caller's stream.</summary>
/// <param name="Succeeded">Whether the PDF was written successfully.</param>
/// <param name="PageCount">The number of pages in a successful output.</param>
/// <param name="BytesWritten">The number of bytes in a successful output.</param>
/// <param name="Diagnostics">Structured observations made during rendering.</param>
public sealed record PdfRenderResult(
    bool Succeeded, int PageCount, long BytesWritten, ImmutableArray<PdfDiagnostic> Diagnostics);
