using System.Collections.Immutable;

namespace PdfBuildEngine;

/// <summary>File versions supported by the PDF writer.</summary>
public enum PdfVersion
{
    /// <summary>PDF 1.7.</summary>
    Pdf17,
    /// <summary>PDF 2.0.</summary>
    Pdf20
}

/// <summary>Provides caller-owned assets using logical identifiers.</summary>
/// <remarks>Keep returned memory stable until the engine copies it following resolution. Calls may run concurrently
/// if the resolver is shared by concurrent renders. Identifiers contain at most 128 ASCII letters,
/// digits, periods, underscores or hyphens. They start with a letter or digit and exclude consecutive periods.</remarks>
public interface IPdfAssetResolver
{
    /// <summary>Supplies bytes or null when the asset is missing.</summary>
    ReadOnlyMemory<byte>? Resolve(string id, CancellationToken cancellationToken);

    /// <summary>Supplies bytes or null when the asset is missing.</summary>
    ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken cancellationToken);
}

/// <summary>Positive per-operation bounds for input and generated documents.</summary>
public sealed record PdfLimits
{
    internal const int SupportedDefinitionDepth = 256;

    /// <summary>Maximum authored block depth or JSON container depth. Values above 256 use 256.</summary>
    /// <remarks>Top-level blocks count as one. JSON counts its own containers independently.</remarks>
    public int MaxDepth { get; init; } = 64;
    /// <summary>Maximum pages per document.</summary>
    public int MaxPages { get; init; } = 1024;
    /// <summary>Maximum drawing operations and work in several rendering, layout and template passes.</summary>
    public int MaxOperations { get; init; } = 1_000_000;
    /// <summary>Maximum total path steps and dash lengths per rendered document.</summary>
    public int MaxVectorTerms { get; init; } = 1_000_000;
    /// <summary>Maximum page-count passes for each pagination strategy.</summary>
    public int MaxPaginationPasses { get; init; } = 8;
    /// <summary>Maximum JSON bytes.</summary>
    public int MaxJsonBytes { get; init; } = 16 * 1024 * 1024;
    /// <summary>Maximum encoded bytes per asset.</summary>
    public int MaxAssetBytes { get; init; } = 32 * 1024 * 1024;
    /// <summary>Maximum aggregate encoded bytes for a render.</summary>
    public int MaxTotalAssetBytes { get; init; } = 128 * 1024 * 1024;
    /// <summary>Maximum pixels per image.</summary>
    public int MaxPixelsPerImage { get; init; } = 16_000_000;
    /// <summary>Maximum aggregate decoded image bytes.</summary>
    public int MaxDecodedImageBytes { get; init; } = 128 * 1024 * 1024;
    /// <summary>Maximum bytes staged for an output PDF.</summary>
    public int MaxPdfBytes { get; init; } = 64 * 1024 * 1024;

    internal int DefinitionDepth => Math.Min(MaxDepth, SupportedDefinitionDepth);

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxPages);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxOperations);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxVectorTerms);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxPaginationPasses);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxJsonBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxAssetBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxTotalAssetBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxPixelsPerImage);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxDecodedImageBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxPdfBytes);
    }
}

/// <summary>Immutable output settings, limits and ordered fallback font identifiers.</summary>
public sealed class PdfEngineOptions
{
    /// <summary>Creates settings and snapshots the supplied fallback sequence.</summary>
    public PdfEngineOptions(
        PdfVersion version = PdfVersion.Pdf17,
        bool compressStreams = true,
        PdfLimits? limits = null,
        IEnumerable<string>? fallbackFonts = null,
        PdfStyle? defaultStyle = null)
    {
        if (!Enum.IsDefined(version))
            throw new ArgumentOutOfRangeException(nameof(version));

        Version = version;
        CompressStreams = compressStreams;
        DefaultStyle = defaultStyle;
        Limits = limits ?? new PdfLimits();
        Limits.Validate();
        FallbackFonts = fallbackFonts is null ? [] : [.. fallbackFonts];
        foreach (var id in FallbackFonts)
        {
            if (!PdfAssetIdentifier.IsValid(id))
                throw new ArgumentException("A fallback font identifier is invalid.", nameof(fallbackFonts));
        }
    }

    /// <summary>The file version to emit.</summary>
    public PdfVersion Version { get; }

    /// <summary>Whether to compress suitable streams.</summary>
    public bool CompressStreams { get; }

    /// <summary>Configured per-operation limits.</summary>
    public PdfLimits Limits { get; }

    /// <summary>Ordered fallback font asset identifiers.</summary>
    public ImmutableArray<string> FallbackFonts { get; }

    /// <summary>Style properties that apply before document and element overrides.</summary>
    public PdfStyle? DefaultStyle { get; }
}

internal static class PdfAssetIdentifier
{
    internal static bool IsValid(string? id)
    {
        if (id is not { Length: > 0 and <= 128 } || !char.IsAsciiLetterOrDigit(id[0]) ||
            id.Contains("..", StringComparison.Ordinal))
            return false;

        foreach (var c in id)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-'))
                return false;
        }

        return true;
    }

    internal static void Validate(string? id, string path)
    {
        if (!IsValid(id))
            throw PdfValidationException.Error("AST001", PdfDiagnosticStage.Assets,
                "The asset identifier is invalid.", path);
    }
}
