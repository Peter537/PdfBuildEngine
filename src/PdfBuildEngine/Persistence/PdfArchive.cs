using System.Buffers;
using System.Buffers.Text;
using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PdfBuildEngine;

/// <summary>Reads and writes the allowlisted version-one JSON representation.</summary>
public static class PdfArchive
{
    private static readonly int DefaultDepth = new PdfLimits().MaxDepth;
    private static readonly int DefaultJsonBytes = new PdfLimits().MaxJsonBytes;
    private static readonly JsonSerializerOptions DefaultSerializer = CreateSerializer(DefaultDepth);

    private static readonly HashSet<string> KnownKinds = new(StringComparer.Ordinal)
    {
        "paragraph", "heading", "section", "list", "table", "figure", "artifact", "link", "row", "stack", "pageBreak",
        "image", "chart", "text", "condition", "rows", "decimal", "date", "boolean", "asset"
    };

    /// <summary>Serializes a document, its render settings and its asset manifest to canonical UTF-8 JSON.</summary>
    public static byte[] SaveDocument(PdfSavedDocument source, PdfLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        _ = JsonBodyBudget(source.Settings, source.Assets, limits, cancellationToken);
        Validate(source.Document, source.Settings);
        return Save("document", source with { Assets = AssetManifest(source.Assets, cancellationToken) }, limits, cancellationToken);
    }

    /// <summary>Loads a versioned document definition and its render settings and asset manifest.</summary>
    public static PdfSavedDocument LoadDocument(ReadOnlyMemory<byte> json, PdfLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        var source = Load<PdfSavedDocument>("document", json, limits, cancellationToken);
        Validate(source.Document, source.Settings);
        return source with { Assets = AssetManifest(source.Assets, cancellationToken) };
    }

    /// <summary>Serializes a template and its render settings and static assets to canonical UTF-8 JSON.</summary>
    public static byte[] SaveTemplate(PdfSavedTemplate source, PdfLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var budget = JsonBodyBudget(source.Settings, source.Assets, limits, cancellationToken);
        Validate(source.Template?.Document, source.Settings);
        ValidateDefaults(source.Template!, budget, cancellationToken);
        return Save("template", source with { Assets = AssetManifest(source.Assets, cancellationToken) }, limits, cancellationToken);
    }

    /// <summary>Loads a versioned template definition without evaluating its bindings.</summary>
    public static PdfSavedTemplate LoadTemplate(ReadOnlyMemory<byte> json, PdfLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        var source = Load<PdfSavedTemplate>("template", json, limits, cancellationToken);
        Validate(source.Template?.Document, source.Settings);
        ValidateDefaults(source.Template!, json.Length, cancellationToken);
        return source with { Assets = AssetManifest(source.Assets, cancellationToken) };
    }

    /// <summary>Serializes typed template input to canonical UTF-8 JSON.</summary>
    public static byte[] SaveTemplateData(PdfTemplateData source, PdfLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ValidateData(source, JsonBodyBudget(null, [], limits, cancellationToken), cancellationToken);
        return Save("templateData", source, limits, cancellationToken);
    }

    /// <summary>Loads versioned typed template input.</summary>
    public static PdfTemplateData LoadTemplateData(ReadOnlyMemory<byte> json, PdfLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        var data = Load<PdfTemplateData>("templateData", json, limits, cancellationToken);
        ValidateData(data, json.Length, cancellationToken);
        return data;
    }

    /// <summary>Saves a reproducibility record for later comparison with a render.</summary>
    public static byte[] SaveReproduction(PdfReproductionRecord record, PdfLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        _ = JsonBodyBudget(record.Settings, record.Assets, limits, cancellationToken);
        ValidateRecord(record);
        return Save("reproduction", record with { Assets = AssetManifest(record.Assets, cancellationToken) }, limits, cancellationToken);
    }

    /// <summary>Loads the exact hashes, settings and runtime of a recorded render.</summary>
    public static PdfReproductionRecord LoadReproduction(ReadOnlyMemory<byte> json, PdfLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        var record = Load<PdfReproductionRecord>("reproduction", json, limits, cancellationToken);
        ValidateRecord(record);
        return record with { Assets = AssetManifest(record.Assets, cancellationToken) };
    }

    internal static byte[] SaveSettings(PdfRenderSettings settings, PdfLimits limits, CancellationToken token)
        => Save("settings", settings, limits, token);

    private static int JsonBodyBudget(PdfRenderSettings? settings, ImmutableArray<PdfAssetHash> assets,
        PdfLimits? configured, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        configured?.Validate();
        var remaining = configured?.MaxJsonBytes ?? DefaultJsonBytes;
        // Each valid entry contains at least 64 ASCII digest bytes before JSON framing.
        if (!assets.IsDefaultOrEmpty)
            ChargeMinimumBytes(ref remaining, assets.Length, 64);
        if (settings is { FallbackFonts.IsDefaultOrEmpty: false })
            ChargeMinimumBytes(ref remaining, settings.FallbackFonts.Length, 2);
        return remaining;
    }

    internal static ImmutableArray<PdfAssetHash> AssetManifest(ImmutableArray<PdfAssetHash> input, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (input.IsDefaultOrEmpty)
            return [];
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in input)
        {
            token.ThrowIfCancellationRequested();
            ValidateAsset(item);
            if (!ids.Add(item.Id))
                throw PdfPersistenceException.Error("PST005", "An asset hash or identifier is invalid or duplicated.", "assets");
        }
        return [.. input.OrderBy(asset => asset.Id, StringComparer.Ordinal)];
    }

    internal static void ValidateAsset(PdfAssetHash? asset)
    {
        if (asset is null || !PdfAssetIdentifier.IsValid(asset.Id) || !IsDigest(asset.Sha256))
            throw PdfPersistenceException.Error("PST005", "An asset hash or identifier is invalid or duplicated.", "assets");
    }

    private static void ChargeMinimumBytes(ref int remaining, int count, int bytesPerItem = 1)
    {
        if (count > remaining / bytesPerItem)
            throw PdfPersistenceException.Error("PST001", "JSON exceeds the configured byte limit.");
        remaining -= count * bytesPerItem;
    }

    private static void ValidateRecord(PdfReproductionRecord record)
    {
        if (record.Runtime is not { } runtime || record.Settings is null || record.Bytes <= 0 ||
            runtime.EngineModuleId == Guid.Empty || string.IsNullOrWhiteSpace(runtime.EngineVersion) ||
            string.IsNullOrWhiteSpace(runtime.Runtime) || string.IsNullOrWhiteSpace(runtime.OperatingSystem) ||
            string.IsNullOrWhiteSpace(runtime.OperatingSystemArchitecture) || string.IsNullOrWhiteSpace(runtime.ProcessArchitecture) ||
            string.IsNullOrWhiteSpace(runtime.Globalization) ||
            !IsDigest(record.DocumentSha256) || !IsDigest(record.SettingsSha256) || !IsDigest(record.PdfSha256) ||
            (record.TemplateSha256 is null) != (record.DataSha256 is null) ||
            record.TemplateSha256 is { } template && (!IsDigest(template) || !IsDigest(record.DataSha256)))
            throw PdfPersistenceException.Error("PST002", "The reproducibility record is incomplete or contains an invalid digest.");
        try
        {
            _ = record.Settings.ToOptions();
        }
        catch (ArgumentException)
        {
            throw PdfPersistenceException.Error("PST002", "The recorded render settings are not supported.", "settings");
        }
    }

    private static bool IsDigest(string? input) => input is { Length: 64 } && input.All(char.IsAsciiHexDigitUpper);

    private static void Validate(PdfDocument? document, PdfRenderSettings? settings)
    {
        if (document is null || settings is null)
            throw PdfPersistenceException.Error("PST002", "A saved document or its settings are missing.");
        if (document.Theme?.Named?.Values.Any(value => value is null) == true ||
            document.Theme?.Roles?.Values.Any(value => value is null) == true)
            throw PdfPersistenceException.Error("PST002", "A theme contains a missing style.", "theme");
        try
        {
            _ = settings.ToOptions();
        }
        catch (ArgumentException)
        {
            throw PdfPersistenceException.Error("PST002", "The saved render settings are not supported.", "settings");
        }
    }

    private static void ValidateData(PdfTemplateData data, int remaining, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (data.Values is null)
            throw PdfPersistenceException.Error("PST002", "Template data is missing its typed value map.", "values");
        ChargeMinimumBytes(ref remaining, data.Values.Count, 2);
        foreach (var entry in data.Values)
        {
            token.ThrowIfCancellationRequested();
            if (!PdfAssetIdentifier.IsValid(entry.Key) || entry.Value is null)
                throw PdfPersistenceException.Error("PST002", "Template data contains an invalid name or missing typed value.", "values");
            ChargeMinimumBytes(ref remaining, entry.Key.Length);
            ValidateValue(entry.Value, "values", ref remaining, token);
        }
    }

    private static void ValidateDefaults(PdfTemplate template, int remaining, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (template.Parameters.IsDefault)
            throw PdfPersistenceException.Error("PST002", "A saved template is missing its parameters.", "parameters");
        ChargeMinimumBytes(ref remaining, template.Parameters.Length, 2);
        foreach (var parameter in template.Parameters)
        {
            token.ThrowIfCancellationRequested();
            if (parameter?.Default is { } value)
                ValidateValue(value, "parameters", ref remaining, token);
        }
    }

    private static void ValidateValue(PdfTemplateValue value, string path, ref int remaining, CancellationToken token)
    {
        if (value is not PdfTemplateRows rows)
        {
            ValidateScalar(value, path, ref remaining);
            return;
        }
        if (rows.Value.IsDefault)
            throw PdfPersistenceException.Error("PST002", "A typed rows value is missing its records.", path);
        ChargeMinimumBytes(ref remaining, rows.Value.Length, 2);
        foreach (var row in rows.Value)
        {
            token.ThrowIfCancellationRequested();
            if (row is null)
                throw PdfPersistenceException.Error("PST002", "A typed rows value contains a missing record.", path);
            ChargeMinimumBytes(ref remaining, row.Count, 2);
            foreach (var field in row)
            {
                token.ThrowIfCancellationRequested();
                if (!PdfAssetIdentifier.IsValid(field.Key) || field.Value is null or PdfTemplateRows)
                    throw PdfPersistenceException.Error("PST002", "A row field must contain a named scalar value.", path);
                ChargeMinimumBytes(ref remaining, field.Key.Length);
                ValidateScalar(field.Value, path, ref remaining);
            }
        }
    }

    private static void ValidateScalar(PdfTemplateValue value, string path, ref int remaining)
    {
        if (value is PdfTemplateText text)
        {
            if (text.Value is null)
                throw PdfPersistenceException.Error("PST002", "A typed text value is missing.", path);
            ChargeMinimumBytes(ref remaining, text.Value.Length);
        }
        if (value is PdfTemplateAsset asset)
        {
            ValidateAsset(asset.Asset);
            ChargeMinimumBytes(ref remaining, 64);
        }
    }

    private static byte[] Save<T>(string kind, T source, PdfLimits? configured, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var limits = configured ?? new PdfLimits();
        limits.Validate();
        var depth = Math.Min(limits.MaxDepth, 256);
        try
        {
            var serializer = Serializer(depth);
            var temporary = new JsonBuffer(limits.MaxJsonBytes, token);
            using (var writer = new Utf8JsonWriter(temporary, new JsonWriterOptions { MaxDepth = depth }))
                JsonSerializer.Serialize(writer, new Envelope<T>(1, kind, source), serializer);
            using var parsed = JsonDocument.Parse(temporary.Written, new JsonDocumentOptions { MaxDepth = depth });
            RequireUniqueMembers(parsed.RootElement, token);
            _ = parsed.RootElement.Deserialize<Envelope<T>>(serializer);
            var canonical = new JsonBuffer(limits.MaxJsonBytes, token);
            using (var writer = new Utf8JsonWriter(canonical, new JsonWriterOptions { MaxDepth = depth }))
                WriteCanonical(writer, parsed.RootElement, token);
            token.ThrowIfCancellationRequested();
            return canonical.Written.ToArray();
        }
        catch (Exception failure) when (failure is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            throw PdfPersistenceException.Error("PST002", "The definition cannot be represented in this JSON schema.");
        }
    }

    private static T Load<T>(string kind, ReadOnlyMemory<byte> json, PdfLimits? configured, CancellationToken token) where T : class
    {
        token.ThrowIfCancellationRequested();
        var limits = configured ?? new PdfLimits();
        limits.Validate();
        if (json.Length > limits.MaxJsonBytes)
            throw PdfPersistenceException.Error("PST001", "JSON exceeds the configured byte limit.");
        var depth = Math.Min(limits.MaxDepth, 256);
        try
        {
            using var parsed = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = depth });
            var root = parsed.RootElement;
            RequireUniqueMembers(root, token);
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("schemaVersion", out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != 1)
                throw PdfPersistenceException.Error("PST003", "The JSON schema version is not supported.", "schemaVersion");
            if (!root.TryGetProperty("kind", out var label) || label.ValueKind != JsonValueKind.String || label.GetString() != kind)
                throw PdfPersistenceException.Error("PST004", "The JSON definition kind is not supported.", "kind");
            var envelope = root.Deserialize<Envelope<T>>(Serializer(depth));
            token.ThrowIfCancellationRequested();
            return envelope?.Value ?? throw PdfPersistenceException.Error("PST002", "A saved definition value is missing.", "value");
        }
        catch (Exception failure) when (failure is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            throw PdfPersistenceException.Error("PST002", "JSON is malformed or contains fields outside the supported schema.");
        }
    }

    private static void RequireUniqueMembers(JsonElement item, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (item.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in item.EnumerateObject())
            {
                if (!names.Add(member.Name))
                    throw PdfPersistenceException.Error("PST002", "A JSON object contains a duplicate member.");
                if (member.NameEquals("$kind") && member.Value.ValueKind == JsonValueKind.String &&
                    !KnownKinds.Contains(member.Value.GetString()!))
                    throw PdfPersistenceException.Error("PST004", "A JSON object type is outside the allowlisted schema.");
                RequireUniqueMembers(member.Value, token);
            }
        }
        else if (item.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in item.EnumerateArray())
            {
                if (entry.ValueKind == JsonValueKind.Null)
                    throw PdfPersistenceException.Error("PST002", "A JSON array contains a missing item.");
                RequireUniqueMembers(entry, token);
            }
        }
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in value.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(writer, property.Value, token);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray())
                    WriteCanonical(writer, item, token);
                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    private static JsonSerializerOptions Serializer(int depth)
        => depth == DefaultDepth ? DefaultSerializer : CreateSerializer(depth);

    private static JsonSerializerOptions CreateSerializer(int depth)
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(ApplySchema);
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = resolver,
            // The writer and parser enforce container depth. The serializer also counts a value in the last container.
            MaxDepth = depth + 1,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true,
            AllowOutOfOrderMetadataProperties = true
        };
        options.Converters.Add(new ExactEnum<PdfVersion>());
        options.Converters.Add(new ExactEnum<PdfImageFormat>());
        options.Converters.Add(new ExactEnum<PdfChartKind>());
        options.Converters.Add(new ExactEnum<PdfListNumbering>());
        options.Converters.Add(new ExactEnum<PdfVectorOperator>());
        options.Converters.Add(new ExactEnum<PdfTextAlignment>());
        options.Converters.Add(new ExactEnum<PdfTemplateType>());
        options.Converters.Add(new FiniteDouble());
        options.Converters.Add(new ExactDecimal());
        options.Converters.Add(new ScalarString());
        options.Converters.Add(new JsonLength());
        options.MakeReadOnly();
        return options;
    }

    private static void ApplySchema(JsonTypeInfo type)
    {
        JsonDerivedType[] variations = type.Type == typeof(PdfBlock)
            ? [new(typeof(PdfParagraph), "paragraph"), new(typeof(PdfHeading), "heading"),
                new(typeof(PdfSection), "section"), new(typeof(PdfList), "list"), new(typeof(PdfTable), "table"),
                new(typeof(PdfFigure), "figure"), new(typeof(PdfArtifact), "artifact"), new(typeof(PdfLink), "link"),
                new(typeof(PdfRow), "row"), new(typeof(PdfStack), "stack"), new(typeof(PdfPageBreak), "pageBreak"),
                new(typeof(PdfImage), "image"), new(typeof(PdfChart), "chart")]
            : type.Type == typeof(PdfTemplateBinding)
                ? [new(typeof(PdfBindText), "text"), new(typeof(PdfBindCondition), "condition"),
                    new(typeof(PdfBindRows), "rows"), new(typeof(PdfBindImage), "image"), new(typeof(PdfBindChart), "chart")]
            : type.Type == typeof(PdfTemplateValue)
                ? [new(typeof(PdfTemplateText), "text"), new(typeof(PdfTemplateNumber), "decimal"),
                    new(typeof(PdfTemplateDate), "date"), new(typeof(PdfTemplateFlag), "boolean"),
                    new(typeof(PdfTemplateAsset), "asset"), new(typeof(PdfTemplateRows), "rows")]
            : [];
        if (variations.Length != 0)
        {
            var polymorphism = new JsonPolymorphismOptions { TypeDiscriminatorPropertyName = "$kind" };
            foreach (var variation in variations)
                polymorphism.DerivedTypes.Add(variation);
            type.PolymorphismOptions = polymorphism;
        }
        foreach (var property in type.Properties)
        {
            if (!property.PropertyType.IsGenericType || property.PropertyType.GetGenericTypeDefinition() != typeof(ImmutableArray<>))
                continue;
            var unset = Activator.CreateInstance(property.PropertyType);
            property.ShouldSerialize = (_, value) => !Equals(value, unset);
        }
    }

    private sealed record Envelope<T>(int SchemaVersion, string Kind, T Value);

    private sealed class ExactEnum<T> : JsonConverter<T> where T : struct, Enum
    {
        private static readonly Dictionary<string, T> Names = Enum.GetValues<T>().ToDictionary(
            value => JsonNamingPolicy.CamelCase.ConvertName(value.ToString()), StringComparer.Ordinal);

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String || !Names.TryGetValue(reader.GetString()!, out var value))
                throw new JsonException();
            return value;
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            if (!Enum.IsDefined(value))
                throw new JsonException();
            writer.WriteStringValue(JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));
        }
    }

    private sealed class FiniteDouble : JsonConverter<double>
    {
        public override double Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.Number || !reader.TryGetDouble(out var value) || !double.IsFinite(value))
                throw new JsonException();
            return value;
        }

        public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options)
            => writer.WriteNumberValue(value);
    }

    private sealed class ExactDecimal : JsonConverter<decimal>
    {
        private const int MaxSignificantDigits = 29;

        public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.Number || !reader.TryGetDecimal(out var value))
                throw new JsonException();

            var input = reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan;
            Span<byte> formatted = stackalloc byte[32];
            Span<byte> inputDigits = stackalloc byte[MaxSignificantDigits];
            Span<byte> valueDigits = stackalloc byte[MaxSignificantDigits];
            if (!Utf8Formatter.TryFormat(value, formatted, out var length))
                throw new JsonException();

            var inputPower = Normalize(input, inputDigits, out var inputCount);
            var valuePower = Normalize(formatted[..length], valueDigits, out var valueCount);
            if (inputPower != valuePower || !inputDigits[..inputCount].SequenceEqual(valueDigits[..valueCount]))
                throw new JsonException();
            return value;
        }

        public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options)
            => writer.WriteNumberValue(value);

        private static long Normalize(ReadOnlySpan<byte> number, Span<byte> digits, out int count)
        {
            var marker = number.IndexOfAny((byte)'e', (byte)'E');
            var mantissa = marker < 0 ? number : number[..marker];
            if (mantissa[0] == '-')
                mantissa = mantissa[1..];
            count = 0;
            var first = mantissa.IndexOfAnyExcept((byte)'0', (byte)'.');
            if (first < 0)
                return 0;

            var exponent = 0;
            if (marker >= 0)
            {
                var suffix = number[(marker + 1)..];
                if (!Utf8Parser.TryParse(suffix, out exponent, out var consumed) || consumed != suffix.Length)
                    throw new JsonException();
            }

            var last = mantissa.LastIndexOfAnyExcept((byte)'0', (byte)'.');
            var dot = mantissa.IndexOf((byte)'.');
            var fractional = dot < 0 ? 0 : mantissa.Length - dot - 1;
            var trailingZeros = mantissa.Length - last - 1 - (dot > last ? 1 : 0);
            foreach (var digit in mantissa[first..(last + 1)])
            {
                if (digit == '.')
                    continue;
                if (count == digits.Length)
                    throw new JsonException();
                digits[count++] = digit;
            }
            return (long)exponent - fractional + trailingZeros;
        }
    }

    private sealed class ScalarString : JsonConverter<string>
    {
        private static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => reader.TokenType == JsonTokenType.String ? reader.GetString()! : throw new JsonException();

        public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => reader.GetString()!;

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            _ = StrictUtf8.GetByteCount(value);
            writer.WriteStringValue(value);
        }

        public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            _ = StrictUtf8.GetByteCount(value);
            writer.WritePropertyName(value);
        }
    }

    private sealed class JsonLength : JsonConverter<PdfLength>
    {
        public override PdfLength Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.Number || !reader.TryGetDouble(out var points) || !double.IsFinite(points))
                throw new JsonException();
            return PdfLength.FromPoints(points);
        }

        public override void Write(Utf8JsonWriter writer, PdfLength value, JsonSerializerOptions options)
            => writer.WriteNumberValue(value.Points);
    }

    private sealed class JsonBuffer(int limit, CancellationToken token) : IBufferWriter<byte>
    {
        private byte[] _data = [];
        private int _written;
        internal ReadOnlyMemory<byte> Written => _data.AsMemory(0, _written);

        public void Advance(int count)
        {
            if (count < 0 || count > _data.Length - _written)
                throw new ArgumentOutOfRangeException(nameof(count));
            if (count > limit - _written)
                throw PdfPersistenceException.Error("PST001", "JSON exceeds the configured byte limit.");
            _written += count;
        }

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            token.ThrowIfCancellationRequested();
            var need = Math.Max(1, sizeHint);
            // The UTF-8 writer requests worst-case escaped-string capacity and minimum blocks.
            // Advance checks the number of bytes actually written.
            var scratchLimit = Math.Min(int.MaxValue, 6L * limit + 4096);
            if (need > scratchLimit - _written)
                throw PdfPersistenceException.Error("PST001", "JSON exceeds the configured byte limit.");
            if (need > _data.Length - _written)
            {
                var size = (int)Math.Min(scratchLimit, Math.Max(_written + (long)need, _data.Length * 2L));
                Array.Resize(ref _data, size);
            }
            return _data.AsMemory(_written);
        }

        public Span<byte> GetSpan(int sizeHint = 0) => GetMemory(sizeHint).Span;
    }
}
