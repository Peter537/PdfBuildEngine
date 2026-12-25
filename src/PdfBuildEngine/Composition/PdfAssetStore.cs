using System.Collections.Immutable;
using System.Security.Cryptography;

namespace PdfBuildEngine;

internal sealed class PdfAssetStore(IPdfAssetResolver? resolver, PdfLimits limits, CancellationToken cancellationToken,
    IReadOnlyDictionary<string, string>? expected = null)
{
    private readonly Dictionary<string, byte[]> _assets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _digests = new(StringComparer.Ordinal);
    private int _totalBytes;

    internal ImmutableArray<PdfAssetHash> Hashes()
    {
        var hashes = ImmutableArray.CreateBuilder<PdfAssetHash>(_assets.Count);
        foreach (var item in _assets.OrderBy(asset => asset.Key, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var digest = _digests.GetValueOrDefault(item.Key) ?? Convert.ToHexString(SHA256.HashData(item.Value));
            hashes.Add(new PdfAssetHash(item.Key, digest));
        }
        return hashes.MoveToImmutable();
    }

    internal byte[] Read(string identifier, string path)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PdfAssetIdentifier.Validate(identifier, path);
        return _assets.TryGetValue(identifier, out var asset) ? asset
            : Remember(identifier, resolver?.Resolve(identifier, cancellationToken), path);
    }

    internal async ValueTask<byte[]> ReadAsync(string identifier, string path)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PdfAssetIdentifier.Validate(identifier, path);
        if (_assets.TryGetValue(identifier, out var asset))
            return asset;
        var source = resolver is null ? null : await resolver.ResolveAsync(identifier, cancellationToken).ConfigureAwait(false);
        return Remember(identifier, source, path);
    }

    private byte[] Remember(string id, ReadOnlyMemory<byte>? input, string path)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (input is not { } bytes)
            throw PdfValidationException.Error("AST002", PdfDiagnosticStage.Assets, "A required asset could not be resolved.", path);
        if (bytes.Length > limits.MaxAssetBytes || bytes.Length > limits.MaxTotalAssetBytes - _totalBytes)
            throw PdfValidationException.Error("AST003", PdfDiagnosticStage.Assets, "An asset exceeds the configured byte limit.", path);
        var snapshot = bytes.ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        if (expected?.TryGetValue(id, out var required) == true)
        {
            var digest = Convert.ToHexString(SHA256.HashData(snapshot));
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.Equals(required, digest, StringComparison.Ordinal))
                throw PdfValidationException.Error("REP002", PdfDiagnosticStage.Persistence,
                    "A resolved asset differs from its declared bytes.", path);
            _digests.Add(id, digest);
        }
        _totalBytes += snapshot.Length;
        _assets.Add(id, snapshot);
        return snapshot;
    }
}
