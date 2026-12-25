namespace PdfBuildEngine;

/// <summary>The significance of a validation observation.</summary>
public enum PdfDiagnosticSeverity
{
    /// <summary>Rendering can proceed.</summary>
    Warning,
    /// <summary>A judgment about the document requires human review.</summary>
    HumanReview,
    /// <summary>Validation rejected the input.</summary>
    Error
}

/// <summary>The stage that detected an observation.</summary>
public enum PdfDiagnosticStage
{
    /// <summary>The document definition.</summary>
    Definition,
    /// <summary>Asset resolution or decoding.</summary>
    Assets,
    /// <summary>Text and fonts.</summary>
    Typography,
    /// <summary>Layout and pagination.</summary>
    Layout,
    /// <summary>Structure and reading order.</summary>
    Semantics,
    /// <summary>PDF staging and serialization.</summary>
    Output,
    /// <summary>JSON or template processing.</summary>
    Persistence
}

/// <summary>A stable diagnostic with a content-free message and an optional structural path.</summary>
public sealed record PdfDiagnostic
{
    internal PdfDiagnostic(string id, PdfDiagnosticSeverity severity, PdfDiagnosticStage stage,
        string message, string? path)
    {
        Id = id;
        Severity = severity;
        Stage = stage;
        Message = message;
        Path = path;
    }

    /// <summary>The stable programmatic code.</summary>
    public string Id { get; }

    /// <summary>The observation's severity.</summary>
    public PdfDiagnosticSeverity Severity { get; }

    /// <summary>The detection stage.</summary>
    public PdfDiagnosticStage Stage { get; }

    /// <summary>A diagnostic message without document values.</summary>
    public string Message { get; }

    /// <summary>An optional structural index path, such as pages[0].blocks[1].</summary>
    public string? Path { get; }
}

internal sealed class PdfValidationException(PdfDiagnostic diagnostic) : Exception(diagnostic.Message)
{
    internal PdfDiagnostic Diagnostic { get; } = diagnostic;

    internal static PdfValidationException Error(
        string id, PdfDiagnosticStage stage, string message, string? path = null)
        => new(new PdfDiagnostic(id, PdfDiagnosticSeverity.Error, stage, message, path));
}
