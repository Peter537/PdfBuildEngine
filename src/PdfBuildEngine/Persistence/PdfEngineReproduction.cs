using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace PdfBuildEngine;

public sealed partial class PdfEngine
{
    /// <summary>Renders with the saved settings and records the exact input and output identities.</summary>
    public PdfRecordedRender RenderRecorded(PdfSavedDocument source, Stream output,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Record(source, null, null, null, output, cancellationToken);
    }

    /// <summary>Binds and renders a saved template, recording template and input identities separately.</summary>
    public PdfRecordedRender RenderRecorded(PdfSavedTemplate source, PdfTemplateData data, Stream output,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(data);
        return RecordTemplate(source, data, null, output, cancellationToken);
    }

    /// <summary>Writes the exact recorded PDF if the supplied document, assets, settings and runtime match.</summary>
    public PdfRecordedRender Reproduce(PdfSavedDocument source, PdfReproductionRecord expected, Stream output,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(expected);
        return Record(source, null, null, expected, output, cancellationToken);
    }

    /// <summary>Writes the exact recorded PDF if the template, supplied data, assets, settings and runtime match.</summary>
    public PdfRecordedRender Reproduce(PdfSavedTemplate source, PdfTemplateData data, PdfReproductionRecord expected, Stream output,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(expected);
        return RecordTemplate(source, data, expected, output, cancellationToken);
    }

    private PdfRecordedRender RecordTemplate(PdfSavedTemplate source, PdfTemplateData data, PdfReproductionRecord? expected,
        Stream output, CancellationToken token)
    {
        EnsureDestination(output);
        token.ThrowIfCancellationRequested();
        PdfSavedDocument document;
        string templateHash;
        string dataHash;
        PdfFormattingUsage? formatting;
        try
        {
            var limits = RecordedLimits(source.Settings);
            templateHash = Hash(PdfArchive.SaveTemplate(source, limits, token));
            dataHash = Hash(PdfArchive.SaveTemplateData(data, limits, token));
            if (expected is not null && (templateHash != expected.TemplateSha256 || dataHash != expected.DataSha256))
                throw ChangedInput();
            var bound = PdfTemplateBinder.Bind(source.Template, data, limits, token);
            formatting = bound.Formatting;
            var assets = ManifestForBoundTemplate(source, bound, token);
            document = new PdfSavedDocument(bound.Document, source.Settings!, assets);
        }
        catch (PdfPersistenceException failure)
        {
            return RecordedFailure(failure.Diagnostic);
        }
        catch (PdfValidationException failure)
        {
            return RecordedFailure(failure.Diagnostic);
        }
        return Record(document, templateHash, dataHash, expected, output, token, formatting);
    }

    private PdfRecordedRender Record(PdfSavedDocument source, string? templateHash, string? dataHash,
        PdfReproductionRecord? expected, Stream output, CancellationToken token, PdfFormattingUsage? formatting = null)
    {
        EnsureDestination(output);
        token.ThrowIfCancellationRequested();
        var (staged, result) = StageRecorded(source, templateHash, dataHash, expected, token, formatting);
        using (staged)
            staged?.EmitTo(output);
        return result;
    }

    private (PdfBuffer? Staged, PdfRecordedRender Result) StageRecorded(PdfSavedDocument source, string? templateHash,
        string? dataHash, PdfReproductionRecord? expected, CancellationToken token, PdfFormattingUsage? formatting)
    {
        PdfBuffer? staged = null;
        try
        {
            var limits = RecordedLimits(source.Settings);
            var documentHash = Hash(PdfArchive.SaveDocument(source, limits, token));
            var configured = new PdfEngine(source.Settings!.ToOptions(), _assetResolver);
            var settings = PdfRenderSettings.FromOptions(configured.Options);
            var settingsHash = Hash(PdfArchive.SaveSettings(settings, limits, token));
            var runtime = CurrentRuntime(expected?.Runtime?.Globalization ?? string.Empty);
            if (expected is not null && (documentHash != expected.DocumentSha256 || settingsHash != expected.SettingsSha256 ||
                templateHash != expected.TemplateSha256 || dataHash != expected.DataSha256 || runtime != expected.Runtime ||
                expected.Settings is null || Hash(PdfArchive.SaveSettings(expected.Settings, limits, token)) != settingsHash))
                throw ChangedInput();

            var recordedAssets = expected is null ? [] : PdfArchive.AssetManifest(expected.Assets);
            var declared = MergeManifests(source.Assets, recordedAssets).ToDictionary(asset => asset.Id,
                asset => asset.Sha256, StringComparer.Ordinal);
            var definition = configured.ResolveDefinition(source.Document, synchronous: true, token,
                trackAssets: true, expectedAssets: declared, inspectFormatting: cultures =>
                {
                    var globalization = PdfFormatting.Fingerprint(cultures, formatting);
                    if (expected is not null && globalization != expected.Runtime.Globalization)
                        throw ChangedInput();
                    runtime = runtime with { Globalization = globalization };
                }).GetAwaiter().GetResult();
            if (expected is not null && !recordedAssets.SequenceEqual(definition.AssetHashes))
                throw PdfPersistenceException.Error("REP002", "The resolved assets differ from the recorded assets.", "assets");
            (staged, var result) = configured.Stage(definition, token);
            if (staged is null)
                return (null, new PdfRecordedRender(result, null));
            var pdfHash = Convert.ToHexString(staged.Digest());
            if (expected is not null && (pdfHash != expected.PdfSha256 || staged.Length != expected.Bytes))
                throw PdfPersistenceException.Error("REP003", "The staged PDF differs from the recorded PDF.");
            var record = new PdfReproductionRecord(documentHash, settings, settingsHash, runtime, definition.AssetHashes,
                pdfHash, staged.Length, templateHash, dataHash);
            var completed = staged;
            staged = null;
            return (completed, new PdfRecordedRender(result, record));
        }
        catch (PdfValidationException failure)
        {
            return (null, RecordedFailure(failure.Diagnostic));
        }
        catch (PdfPersistenceException failure)
        {
            return (null, RecordedFailure(failure.Diagnostic));
        }
        finally
        {
            staged?.Dispose();
        }
    }

    private static ImmutableArray<PdfAssetHash> MergeManifests(ImmutableArray<PdfAssetHash> first, ImmutableArray<PdfAssetHash> second)
    {
        var merged = PdfArchive.AssetManifest(first).ToDictionary(asset => asset.Id, StringComparer.Ordinal);
        foreach (var asset in second)
        {
            if (merged.TryGetValue(asset.Id, out var previous) && previous != asset)
                throw PdfPersistenceException.Error("REP002", "The template and bound data declare different asset hashes.", "assets");
            merged[asset.Id] = asset;
        }
        return [.. merged.Values.OrderBy(asset => asset.Id, StringComparer.Ordinal)];
    }

    private static ImmutableArray<PdfAssetHash> ManifestForBoundTemplate(PdfSavedTemplate source, PdfBoundTemplate bound,
        CancellationToken token)
    {
        var declared = PdfArchive.AssetManifest(source.Assets);
        var selected = bound.Assets.ToDictionary(asset => asset.Id, StringComparer.Ordinal);
        if (declared.Any(asset => selected.TryGetValue(asset.Id, out var other) && other != asset))
        {
            var options = source.Settings.ToOptions();
            var document = NormalizeTheme(bound.Document);
            var fonts = PdfDefinitionAssets.Collect(document, options, token).Fonts;
            var requiredStatic = bound.StaticImages.Union(fonts).Union(options.FallbackFonts).Add(document.Font);
            declared = [.. declared.Where(asset => !selected.ContainsKey(asset.Id) || requiredStatic.Contains(asset.Id))];
        }
        return MergeManifests(declared, bound.Assets);
    }

    private static PdfRuntimeIdentity CurrentRuntime(string globalization)
    {
        var assembly = typeof(PdfEngine).Assembly;
        return new PdfRuntimeIdentity(assembly.GetName().Version!.ToString(), assembly.ManifestModule.ModuleVersionId,
            RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
            RuntimeInformation.OSArchitecture.ToString(), RuntimeInformation.ProcessArchitecture.ToString(), globalization);
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static PdfLimits RecordedLimits(PdfRenderSettings? settings)
    {
        var limits = settings?.Limits ?? new PdfLimits();
        try
        {
            limits.Validate();
            return limits;
        }
        catch (ArgumentOutOfRangeException)
        {
            throw PdfPersistenceException.Error("PST002", "The saved render settings are not supported.", "settings");
        }
    }

    private static PdfRecordedRender RecordedFailure(PdfDiagnostic diagnostic)
        => new(new PdfRenderResult(false, 0, 0, [diagnostic]), null);

    private static PdfPersistenceException ChangedInput() =>
        PdfPersistenceException.Error("REP001", "The input snapshots, settings or runtime differ from the recorded render.");
}
