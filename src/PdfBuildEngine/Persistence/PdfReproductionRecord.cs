using System.Collections.Immutable;

namespace PdfBuildEngine;

/// <summary>The engine, platform and globalization configuration of a reproducibility baseline.</summary>
public sealed record PdfRuntimeIdentity(string EngineVersion, Guid EngineModuleId, string Runtime, string OperatingSystem,
    string OperatingSystemArchitecture, string ProcessArchitecture, string Globalization);

/// <summary>Identifies the exact input snapshots, settings, assets and PDF bytes used for one render.</summary>
public sealed record PdfReproductionRecord(string DocumentSha256, PdfRenderSettings Settings, string SettingsSha256,
    PdfRuntimeIdentity Runtime, ImmutableArray<PdfAssetHash> Assets, string PdfSha256, long Bytes,
    string? TemplateSha256 = null, string? DataSha256 = null);

/// <summary>The render result and, on success, the reproducibility record for the bytes written.</summary>
public sealed record PdfRecordedRender(PdfRenderResult Render, PdfReproductionRecord? Record);
