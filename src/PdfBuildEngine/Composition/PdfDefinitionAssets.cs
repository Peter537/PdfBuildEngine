using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace PdfBuildEngine;

internal sealed record PdfDefinitionAssets(ImmutableArray<string> Fonts, ImmutableArray<(PdfImageInput Input, string Path)> Images,
    ImmutableArray<CultureInfo> ChartCultures)
{
    internal static PdfDefinitionAssets Collect(PdfDocument source, PdfEngineOptions settings, CancellationToken token,
        bool captureFormatting = false)
    {
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        var images = ImmutableArray.CreateBuilder<(PdfImageInput Input, string Path)>();
        var cultures = captureFormatting ? new HashSet<CultureInfo>() : null;
        var visitCount = 0;
        for (var index = 0; index < source.Pages.Length; index++)
        {
            var page = source.Pages[index];
            if (page is null)
                continue;
            var path = FormattableString.Invariant($"pages[{index}]");
            VisitPlacements(page.Content, 1, path);
            if (page.Flow is not { } flow)
                continue;
            if (!string.IsNullOrEmpty(flow.Header))
                Collect("Header", null, path);
            if (!string.IsNullOrEmpty(flow.Footer))
                Collect("Footer", null, path);
            var blocks = Items(flow.Content);
            for (var i = 0; i < blocks.Length; i++)
                Visit(blocks[i], 1, FormattableString.Invariant($"{path}.flow[{i}]"));
        }
        return new PdfDefinitionAssets([.. identifiers.Order(StringComparer.Ordinal)], images.ToImmutable(),
            cultures is null ? [] : [.. cultures]);

        void Collect(string role, PdfBlock? block, string path)
        {
            token.ThrowIfCancellationRequested();
            var style = PdfStyles.Resolve(source.Font, settings, source.Theme, role, block, path);
            identifiers.Add(style.Font!);
        }

        void VisitPlacements(ImmutableArray<PdfPlacement> placements, int depth, string path)
        {
            var children = Items(placements);
            for (var i = 0; i < children.Length; i++)
                Visit(children[i]?.Block, depth, FormattableString.Invariant($"{path}.content[{i}]"));
        }

        void Visit(PdfBlock? block, int depth, string path)
        {
            token.ThrowIfCancellationRequested();
            if (++visitCount > settings.Limits.MaxOperations || depth > settings.Limits.DefinitionDepth ||
                !RuntimeHelpers.TryEnsureSufficientExecutionStack())
                throw PdfValidationException.Error("DEF008", PdfDiagnosticStage.Definition,
                    "The definition exceeds its element or nesting limit.", "pages");
            if (block is null)
                return;
            if (block is PdfParagraph or PdfHeading or PdfList or PdfTable or PdfLink ||
                block is PdfFigure figure && !string.IsNullOrWhiteSpace(figure.Caption))
                Collect(PdfFixedLayout.Role(block), block, path);
            switch (block)
            {
                case PdfImage image:
                    images.Add((PdfImageInput.Of(image), path + ".asset"));
                    if (!image.IsDecorative && !string.IsNullOrWhiteSpace(image.Caption))
                        Collect("Figure", image, path);
                    break;
                case PdfChart chart:
                    Collect("Figure", chart, path);
                    Collect("Table", null, path);
                    if (cultures is not null && PdfFormatting.Resolve(chart.Culture) is { } culture)
                        cultures.Add(culture);
                    break;
                case PdfSection section:
                    VisitPlacements(section.Children, depth + 1, path);
                    break;
                case PdfStack stack:
                    var blocks = Items(stack.Content);
                    for (var i = 0; i < blocks.Length; i++)
                        Visit(blocks[i], depth + 1, FormattableString.Invariant($"{path}.content[{i}]"));
                    break;
                case PdfRow row:
                    var cells = Items(row.Cells);
                    for (var i = 0; i < cells.Length; i++)
                        Visit(cells[i]?.Content, depth + 1, FormattableString.Invariant($"{path}.content[{i}]"));
                    break;
            }
        }

        static ImmutableArray<T> Items<T>(ImmutableArray<T> array) => array.IsDefault ? [] : array;
    }
}
