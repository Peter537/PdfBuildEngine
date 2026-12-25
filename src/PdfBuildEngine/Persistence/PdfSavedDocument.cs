using System.Collections.Immutable;

namespace PdfBuildEngine;

/// <summary>The render settings that can be stored in a document or template.</summary>
public sealed record PdfRenderSettings(PdfVersion Version = PdfVersion.Pdf17, bool CompressStreams = true,
    PdfLimits? Limits = null, ImmutableArray<string> FallbackFonts = default, PdfStyle? DefaultStyle = null)
{
    /// <summary>Creates engine options from the stored values.</summary>
    public PdfEngineOptions ToOptions() => new(Version, CompressStreams, Limits,
        FallbackFonts.IsDefault ? null : FallbackFonts, DefaultStyle);

    /// <summary>Captures the values of an engine's render settings.</summary>
    public static PdfRenderSettings FromOptions(PdfEngineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new PdfRenderSettings(options.Version, options.CompressStreams, options.Limits, options.FallbackFonts, options.DefaultStyle);
    }
}

/// <summary>An exact snapshot reference to a caller-managed asset.</summary>
/// <param name="Id">The logical asset identifier.</param>
/// <param name="Sha256">The SHA-256 digest of the original asset bytes as uppercase hexadecimal.</param>
public sealed record PdfAssetHash(string Id, string Sha256);

/// <summary>A document definition together with its reproducible settings and asset identities.</summary>
/// <param name="Document">The immutable document definition.</param>
/// <param name="Settings">The persisted render settings.</param>
/// <param name="Assets">The immutable manifest of expected asset hashes.</param>
public sealed record PdfSavedDocument(PdfDocument Document, PdfRenderSettings Settings, ImmutableArray<PdfAssetHash> Assets = default);

/// <summary>A persistence or template operation rejected input.</summary>
public sealed class PdfPersistenceException : Exception
{
    internal PdfPersistenceException(PdfDiagnostic diagnostic) : base(diagnostic.Message) => Diagnostic = diagnostic;

    /// <summary>A diagnostic with a redacted message and an optional structural path.</summary>
    public PdfDiagnostic Diagnostic { get; }

    internal static PdfPersistenceException Error(string id, string message, string? path = null)
        => new(new PdfDiagnostic(id, PdfDiagnosticSeverity.Error, PdfDiagnosticStage.Persistence, message, path));
}
