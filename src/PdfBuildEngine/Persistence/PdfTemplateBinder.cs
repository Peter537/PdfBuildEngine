using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace PdfBuildEngine;

/// <summary>Binds declared parameters to a document without evaluating executable expressions.</summary>
public static class PdfTemplateBinder
{
    /// <summary>Applies the template's declared bindings and returns a standalone document definition.</summary>
    public static PdfBoundTemplate Bind(PdfTemplate template, PdfTemplateData data, PdfLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(data);
        var configured = limits ?? new PdfLimits();
        configured.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        return new BindingSession(configured, cancellationToken).Apply(template, data);
    }

    private sealed class BindingSession(PdfLimits limits, CancellationToken token)
    {
        private readonly Dictionary<string, PdfTemplateValue?> _values = new(StringComparer.Ordinal);
        private readonly Dictionary<string, PdfTemplateParameter> _parameters = new(StringComparer.Ordinal);
        private readonly Dictionary<string, PdfTemplateBinding> _bindings = new(StringComparer.Ordinal);
        private readonly Dictionary<string, PdfAssetHash> _assets = new(StringComparer.Ordinal);
        private readonly ImmutableHashSet<string>.Builder _staticImages = ImmutableHashSet.CreateBuilder<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _visited = new(StringComparer.Ordinal);
        private CultureInfo _culture = CultureInfo.InvariantCulture;
        private string? _documentLanguage;
        private PdfTemplateBooleanLabels _labels = null!;
        private string? _booleanCellLanguage;
        private bool _legacyLabels;
        private PdfFormattingData _formatting;
        private long _work;

        internal PdfBoundTemplate Apply(PdfTemplate template, PdfTemplateData data)
        {
            if (template.Document is null || template.Document.Pages.IsDefault || template.Parameters.IsDefault ||
                template.Bindings.IsDefault || data.Values is null)
                throw Invalid("The template or its typed input is incomplete.");
            _culture = PdfFormatting.Resolve(template.Culture) ??
                throw Invalid("The template formatting culture must be a runtime-supported specific culture.");
            _legacyLabels = template.BooleanLabels is null;
            _labels = template.BooleanLabels ?? PdfFormatting.LegacyBooleanLabels(_culture.Name);
            if (!ValidLabel(_labels.WhenTrue) || !ValidLabel(_labels.WhenFalse) ||
                (_labels.Language is { } language && !LanguageTag.IsWellFormed(language)))
                throw Invalid("Boolean labels require single-line text and an optional well-formed BCP 47 language tag.");
            _documentLanguage = template.Document.Language;
            _booleanCellLanguage = _legacyLabels &&
                string.Equals(_culture.Name, _labels.Language, StringComparison.Ordinal) &&
                string.Equals(_documentLanguage, _labels.Language, StringComparison.OrdinalIgnoreCase)
                    ? null
                    : _labels.Language;
            Budget(template.Parameters.Length + (long)template.Bindings.Length + data.Values.Count);
            var provided = new Dictionary<string, PdfTemplateValue>(StringComparer.Ordinal);
            foreach (var item in data.Values)
            {
                token.ThrowIfCancellationRequested();
                if (!provided.TryAdd(item.Key, item.Value))
                    throw Invalid("An input parameter name is duplicated.");
            }
            foreach (var definition in template.Parameters)
            {
                token.ThrowIfCancellationRequested();
                if (definition is null || !PdfAssetIdentifier.IsValid(definition.Name) || !Enum.IsDefined(definition.Type) ||
                    _values.ContainsKey(definition.Name))
                    throw Invalid("A parameter name or type is invalid or duplicated.");
                var fields = definition.Fields;
                if (definition.Type == PdfTemplateType.Rows)
                {
                    if (fields is not { Count: > 0 })
                        throw Invalid("A rows parameter requires named scalar fields.");
                    Budget(fields.Count);
                    fields = OrdinalFields(fields);
                    foreach (var field in fields)
                    {
                        token.ThrowIfCancellationRequested();
                        if (!PdfAssetIdentifier.IsValid(field.Key) || !Enum.IsDefined(field.Value) || field.Value == PdfTemplateType.Rows)
                            throw Invalid("A row field name or type is invalid.");
                    }
                }
                else if (fields is not null)
                {
                    throw Invalid("Only a rows parameter can declare fields.");
                }
                var defaultValue = definition.Default is { } fallback ? ValidateValue(fallback, definition.Type, fields) : null;
                var supplied = provided.Remove(definition.Name, out var assigned);
                if (supplied)
                {
                    if (assigned is null)
                        throw Invalid("A supplied parameter has no typed value.");
                    assigned = ValidateValue(assigned, definition.Type, fields);
                }
                var value = supplied ? assigned : defaultValue;
                if (value is null && definition.Required)
                    throw Invalid("A required parameter value is missing.");
                _values.Add(definition.Name, value);
                _parameters.Add(definition.Name, ReferenceEquals(fields, definition.Fields) ? definition : definition with { Fields = fields });
            }
            if (provided.Count != 0)
                throw Invalid("The input contains an undeclared parameter.");
            foreach (var binding in template.Bindings)
            {
                token.ThrowIfCancellationRequested();
                if (binding is null || string.IsNullOrWhiteSpace(binding.Element) || string.IsNullOrWhiteSpace(binding.Parameter) ||
                    !_parameters.TryGetValue(binding.Parameter, out var definition) || !_bindings.TryAdd(binding.Element, binding))
                    throw Invalid("A binding has a missing or duplicate target or parameter.");
                ValidateBinding(binding, definition);
            }

            if (template.Document.Pages.Length > limits.MaxPages)
                throw Limit();
            var pages = ImmutableArray.CreateBuilder<PdfPage>(template.Document.Pages.Length);
            foreach (var page in template.Document.Pages)
            {
                token.ThrowIfCancellationRequested();
                if (page is null || page.Content.IsDefault)
                    throw Invalid("A template page or its fixed content is missing.");
                var removed = new HashSet<string>(StringComparer.Ordinal);
                var fixedContent = Placements(page.Content, removed, 1);
                PdfPageFlow? flow = page.Flow;
                if (flow is not null)
                    flow = flow with { Content = Blocks(flow.Content, removed, 1) };
                pages.Add(page with { Content = fixedContent, Flow = flow, ReadingOrder = Filter(page.ReadingOrder, removed) });
            }
            if (_bindings.Keys.Any(id => !_visited.Contains(id)))
                throw Invalid("A binding target does not exist in the document.");
            return new PdfBoundTemplate(template.Document with { Pages = pages.MoveToImmutable() },
                [.. _assets.Values.OrderBy(asset => asset.Id, StringComparer.Ordinal)])
            {
                StaticImages = _staticImages.ToImmutable(),
                Formatting = _formatting == PdfFormattingData.None ? null : new(_culture, _formatting),
            };
        }

        private static bool ValidLabel(string? label) => !string.IsNullOrWhiteSpace(label) &&
            label.Length <= TextShaper.MaxTextCodeUnits && label.AsSpan().IndexOfAny('\r', '\n') < 0;

        private ImmutableArray<PdfPlacement> Placements(ImmutableArray<PdfPlacement> source, HashSet<string> removed, int depth)
        {
            if (source.IsDefault)
                throw Invalid("A template is missing placements.");
            var result = ImmutableArray.CreateBuilder<PdfPlacement>();
            foreach (var entry in source)
            {
                if (entry?.Block is not { } block)
                    throw Invalid("A template placement is missing content.");
                if (Rewrite(block, depth) is { } bound)
                    result.Add(entry with { Block = bound });
                else
                    removed.Add(block.Id);
            }
            return result.ToImmutable();
        }

        private ImmutableArray<PdfBlock> Blocks(ImmutableArray<PdfBlock> source, HashSet<string> removed, int depth)
        {
            if (source.IsDefault)
                throw Invalid("A template is missing its child definitions.");
            var result = ImmutableArray.CreateBuilder<PdfBlock>();
            foreach (var child in source)
            {
                if (child is null)
                    throw Invalid("A template child is missing.");
                if (Rewrite(child, depth) is { } bound)
                    result.Add(bound);
                else
                    removed.Add(child.Id);
            }
            return result.ToImmutable();
        }

        private PdfBlock? Rewrite(PdfBlock block, int depth, bool active = true)
        {
            token.ThrowIfCancellationRequested();
            Budget(1);
            if (depth > limits.DefinitionDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
                throw Limit();
            if (string.IsNullOrWhiteSpace(block.Id) || !_visited.Add(block.Id))
                throw Invalid("A template contains a missing or duplicate element identifier.");
            _bindings.TryGetValue(block.Id, out var binding);
            if (!CompatibleTarget(block, binding))
                throw Invalid("A binding kind or target is incompatible.");
            if (binding is PdfBindRows && block is PdfTable skeleton && !skeleton.CellLanguages.IsDefaultOrEmpty)
            {
                Budget(skeleton.CellLanguages.Length);
                foreach (var cell in skeleton.CellLanguages)
                {
                    token.ThrowIfCancellationRequested();
                    if (cell.Row != 0)
                        throw Invalid("A table with repeated rows can declare body cell languages only through its column bindings.");
                }
            }
            if (active && binding is PdfBindCondition condition)
            {
                if (_values[condition.Parameter] is not PdfTemplateFlag flag)
                    throw Invalid("A condition requires a supplied Boolean value.");
                active = flag.Value == condition.IncludeWhen;
            }
            if (!active)
            {
                foreach (var child in ChildrenOf(block))
                    Rewrite(child, depth + 1, active: false);
                return null;
            }
            var removed = new HashSet<string>(StringComparer.Ordinal);
            switch (block)
            {
                case PdfSection section:
                    var children = Placements(section.Children, removed, depth + 1);
                    if (!section.Children.IsEmpty && children.IsEmpty)
                        return null;
                    block = section with { Children = children, ReadingOrder = Filter(section.ReadingOrder, removed) };
                    break;
                case PdfStack stack:
                    var blocks = Blocks(stack.Content, removed, depth + 1);
                    if (!stack.Content.IsEmpty && blocks.IsEmpty)
                        return null;
                    block = stack with { Content = blocks, ReadingOrder = Filter(stack.ReadingOrder, removed) };
                    break;
                case PdfRow row:
                    if (row.Cells.IsDefault)
                        throw Invalid("A template row is missing its cells.");
                    var cells = ImmutableArray.CreateBuilder<PdfRowCell>();
                    foreach (var cell in row.Cells)
                    {
                        if (cell?.Content is not { } content)
                            throw Invalid("A template row cell is missing content.");
                        if (Rewrite(content, depth + 1) is { } child)
                            cells.Add(cell with { Content = child });
                    }
                    if (!row.Cells.IsEmpty && cells.Count == 0)
                        return null;
                    block = row with { Cells = cells.ToImmutable() };
                    break;
            }
            if (binding is null && block is PdfImage imageWithoutBinding)
                _staticImages.Add(imageWithoutBinding.Asset);
            if (binding is null or PdfBindCondition)
                return block;
            if (_values[binding.Parameter] is not { } value)
                throw Invalid("A binding requires a supplied parameter.");
            return binding switch
            {
                PdfBindText text when block is PdfParagraph paragraph =>
                    paragraph with { Runs = BindRuns(text, value) },
                PdfBindText text when block is PdfHeading heading =>
                    BindHeading(heading, text, value),
                PdfBindRows rows when block is PdfTable table && value is PdfTemplateRows input =>
                    BindRows(table, rows, input),
                PdfBindImage when block is PdfImage image && value is PdfTemplateAsset asset =>
                    image with { Asset = BindAsset(asset.Asset) },
                PdfBindChart chart when block is PdfChart definition && value is PdfTemplateRows input =>
                    BindChart(definition, chart, input),
                _ => throw Invalid("A binding kind, parameter type or target is incompatible.")
            };
        }

        private static bool CompatibleTarget(PdfBlock block, PdfTemplateBinding? rule) => rule switch
        {
            null => true,
            PdfBindText => block is PdfParagraph or PdfHeading,
            PdfBindCondition => block is PdfSection or PdfStack,
            PdfBindRows rows => block is PdfTable table && !table.Headers.IsDefault && rows.Columns.Length == table.Headers.Length,
            PdfBindImage => block is PdfImage,
            PdfBindChart chart => block is PdfChart definition && !definition.Series.IsDefault && chart.ValueFields.Length == definition.Series.Length,
            _ => false
        };

        private static IEnumerable<PdfBlock> ChildrenOf(PdfBlock block)
        {
            switch (block)
            {
                case PdfSection section when !section.Children.IsDefault:
                    foreach (var child in section.Children)
                        yield return child?.Block ?? throw Invalid("A template placement is missing content.");
                    break;
                case PdfStack stack when !stack.Content.IsDefault:
                    foreach (var child in stack.Content)
                        yield return child ?? throw Invalid("A template child is missing.");
                    break;
                case PdfRow row when !row.Cells.IsDefault:
                    foreach (var child in row.Cells)
                        yield return child?.Content ?? throw Invalid("A template row cell is missing content.");
                    break;
                case PdfSection or PdfStack or PdfRow:
                    throw Invalid("A template container is missing its child definitions.");
            }
        }

        private void ValidateBinding(PdfTemplateBinding binding, PdfTemplateParameter definition)
        {
            switch (binding)
            {
                case PdfBindText text when SupportsFormat(definition.Type, text.Format) && text.Prefix is not null && text.Suffix is not null:
                    return;
                case PdfBindCondition when definition.Type == PdfTemplateType.Boolean:
                case PdfBindImage when definition.Type == PdfTemplateType.Asset:
                    return;
                case PdfBindRows rows when definition.Type == PdfTemplateType.Rows && !rows.Columns.IsDefaultOrEmpty:
                    Budget(rows.Columns.Length);
                    foreach (var column in rows.Columns)
                    {
                        token.ThrowIfCancellationRequested();
                        if (column is null || !SupportsFormat(FieldType(definition, column.Field), column.Format))
                            throw Invalid("A repeated column has an unsupported display format.");
                        if (column.Language is { } language && !LanguageTag.IsWellFormed(language))
                            throw Invalid("A repeated column has an invalid language tag.");
                        if (column.LanguageField is { } field &&
                            (column.Language is not null || FieldType(definition, field) != PdfTemplateType.Text))
                            throw Invalid("A repeated column's language field requires a text field and no fixed language.");
                    }
                    return;
                case PdfBindChart chart when definition.Type == PdfTemplateType.Rows && !chart.ValueFields.IsDefaultOrEmpty &&
                    chart.ValueFields.Length <= 8:
                    if (FieldType(definition, chart.CategoryField) != PdfTemplateType.Text ||
                        chart.ValueFields.Any(field => FieldType(definition, field) != PdfTemplateType.Decimal))
                        throw Invalid("Chart categories require text fields and values require decimal fields.");
                    return;
                default:
                    throw Invalid("A binding configuration does not match its declared parameter.");
            }
        }

        private static PdfTemplateType FieldType(PdfTemplateParameter definition, string name)
        {
            if (!PdfAssetIdentifier.IsValid(name) || definition.Fields is not { } fields ||
                !fields.TryGetKey(name, out var key) || !string.Equals(name, key, StringComparison.Ordinal))
                throw Invalid("A binding references an undeclared field.");
            return fields[key];
        }

        private static bool SupportsFormat(PdfTemplateType type, string? format) => type switch
        {
            PdfTemplateType.Text or PdfTemplateType.Boolean => format is null,
            PdfTemplateType.Decimal => format is null or "0" or "0.0" or "0.00" or "0.000" or "#,##0.00",
            PdfTemplateType.Date => format is null or "yyyy-MM-dd" or "dd/MM/yyyy" or "dd MMMM yyyy",
            _ => false
        };

        private ImmutableArray<string> Filter(ImmutableArray<string> order, HashSet<string> removed)
        {
            if (order.IsDefault)
                return order;
            Budget(order.Length);
            return removed.Count == 0 ? order : [.. order.Where(id => !removed.Contains(id))];
        }

        private PdfHeading BindHeading(PdfHeading heading, PdfBindText binding, PdfTemplateValue value)
        {
            var label = FormatBindingValue(binding, value);
            return heading with
            {
                Text = string.Concat(binding.Prefix, label, binding.Suffix),
                BoundLabelLanguage = value is PdfTemplateFlag && _labels.Language is { } language &&
                    (!_legacyLabels || !string.Equals(_documentLanguage, language, StringComparison.OrdinalIgnoreCase))
                    ? new(binding.Prefix.Length, label.Length, language)
                    : null,
            };
        }

        private ImmutableArray<PdfRun> BindRuns(PdfBindText binding, PdfTemplateValue value)
        {
            var text = FormatBindingValue(binding, value);
            var language = value switch
            {
                PdfTemplateFlag => _labels.Language,
                PdfTemplateDate when binding.Format == "dd MMMM yyyy" => _culture.Name,
                _ => null,
            };
            if (language is null || ((value is not PdfTemplateFlag || _legacyLabels) &&
                string.Equals(_documentLanguage, language, StringComparison.OrdinalIgnoreCase)))
                return [new PdfRun(string.Concat(binding.Prefix, text, binding.Suffix))];

            var combined = string.Concat(binding.Prefix, text, binding.Suffix);
            var start = EndOfCrossedTextElement(combined, binding.Prefix.Length);
            var end = EndOfCrossedTextElement(combined, binding.Prefix.Length + text.Length);
            var runs = ImmutableArray.CreateBuilder<PdfRun>(3);
            if (start > 0)
                runs.Add(new PdfRun(combined[..start]));
            if (end > start)
                runs.Add(new PdfRun(combined[start..end], language));
            if (end < combined.Length)
                runs.Add(new PdfRun(combined[end..]));
            return runs.ToImmutable();
        }

        private static int EndOfCrossedTextElement(string text, int boundary)
        {
            if (boundary == 0 || boundary == text.Length ||
                CharUnicodeInfo.GetUnicodeCategory(text, boundary) is not
                    (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark))
                return boundary;
            // The supported composed text elements have a single UTF-16 code unit for their base.
            var baseCharacter = boundary - 1;
            return baseCharacter + StringInfo.GetNextTextElementLength(text.AsSpan(baseCharacter));
        }

        private string FormatBindingValue(PdfBindText binding, PdfTemplateValue value)
        {
            if (binding.Prefix is null || binding.Suffix is null)
                throw Invalid("A text binding prefix or suffix is missing.");
            var text = Format(value, binding.Format);
            ChargeText(binding.Prefix.Length + (long)text.Length + binding.Suffix.Length);
            return text;
        }

        private PdfTable BindRows(PdfTable table, PdfBindRows binding, PdfTemplateRows source)
        {
            Budget(binding.Columns.Length * (long)source.Value.Length);
            var rows = ImmutableArray.CreateBuilder<ImmutableArray<string>>(source.Value.Length);
            ImmutableArray<PdfTableCellLanguage>.Builder? languages = null;
            for (var rowIndex = 0; rowIndex < source.Value.Length; rowIndex++)
            {
                token.ThrowIfCancellationRequested();
                var row = source.Value[rowIndex];
                var cells = ImmutableArray.CreateBuilder<string>(binding.Columns.Length);
                for (var columnIndex = 0; columnIndex < binding.Columns.Length; columnIndex++)
                {
                    token.ThrowIfCancellationRequested();
                    var column = binding.Columns[columnIndex];
                    var value = Field(row, column.Field);
                    var text = Format(value, column.Format);
                    ChargeText(text.Length);
                    cells.Add(text);
                    var language = column.LanguageField is null && column.Language is null && value is PdfTemplateFlag
                        ? _booleanCellLanguage
                        : CellLanguage(row, column);
                    if (language is not null)
                    {
                        languages ??= table.CellLanguages.IsDefault
                            ? ImmutableArray.CreateBuilder<PdfTableCellLanguage>()
                            : table.CellLanguages.ToBuilder();
                        languages.Add(new(rowIndex + 1, columnIndex, language));
                    }
                }
                rows.Add(cells.MoveToImmutable());
            }
            return table with { Rows = rows.MoveToImmutable(), CellLanguages = languages?.ToImmutable() ?? table.CellLanguages };
        }

        private static string? CellLanguage(ImmutableDictionary<string, PdfTemplateValue> row, PdfTemplateColumn column)
        {
            if (column.LanguageField is not { } field)
                return column.Language;
            if (Field(row, field) is not PdfTemplateText language ||
                (language.Value.Length != 0 && !LanguageTag.IsWellFormed(language.Value)))
                throw Invalid("A repeated cell has an invalid language tag.");
            return language.Value.Length == 0 ? null : language.Value;
        }

        private PdfChart BindChart(PdfChart chart, PdfBindChart binding, PdfTemplateRows source)
        {
            if (source.Value.IsEmpty || source.Value.Length > 128 || binding.ValueFields.IsDefaultOrEmpty ||
                chart.Series.IsDefault || chart.Series.Length != binding.ValueFields.Length || binding.ValueFields.Length > 8)
                throw Invalid("A chart binding requires categories and one field per series.");
            Budget((binding.ValueFields.Length + 1L) * source.Value.Length);
            var categories = ImmutableArray.CreateBuilder<string>(source.Value.Length);
            var values = Enumerable.Range(0, binding.ValueFields.Length)
                .Select(_ => ImmutableArray.CreateBuilder<decimal>(source.Value.Length)).ToArray();
            foreach (var row in source.Value)
            {
                token.ThrowIfCancellationRequested();
                if (Field(row, binding.CategoryField) is not PdfTemplateText category)
                    throw Invalid("A chart category field must be text.");
                ChargeText(category.Value.Length);
                categories.Add(category.Value);
                for (var field = 0; field < values.Length; field++)
                {
                    if (Field(row, binding.ValueFields[field]) is not PdfTemplateNumber number)
                        throw Invalid("A chart series field must be decimal.");
                    values[field].Add(number.Value);
                }
            }
            var labels = categories.MoveToImmutable();
            var exactSeries = ImmutableArray.CreateBuilder<PdfExactChartSeries>(values.Length);
            var hasExactReading = false;
            ImmutableArray<PdfChartSeries> series = [.. chart.Series.Select((entry, index) =>
            {
                if (entry is null)
                    throw Invalid("A template chart series is missing.");
                var exact = values[index].MoveToImmutable();
                ImmutableArray<double> plotted = [.. exact.Select(value => (double)value)];
                ImmutableArray<decimal> extraPrecision = [.. plotted.Zip(exact, (coordinate, reading) =>
                    PdfChartSeries.HasSameTableValue(coordinate, reading) ? decimal.Zero : reading)];
                hasExactReading |= extraPrecision.Any(reading => reading != decimal.Zero);
                exactSeries.Add(new(entry.Name, extraPrecision));
                return entry with { Values = plotted };
            })];
            return chart with { Categories = labels, Series = series, Culture = _culture.Name,
                ExactTemplateReadings = hasExactReading ? new(labels, exactSeries.MoveToImmutable()) : null };
        }

        private string BindAsset(PdfAssetHash asset)
        {
            if (_assets.TryGetValue(asset.Id, out var existing) && existing != asset)
                throw Invalid("Selected inputs assign different hashes to one asset.");
            _assets[asset.Id] = asset;
            return asset.Id;
        }

        private ImmutableDictionary<string, T> OrdinalFields<T>(ImmutableDictionary<string, T> fields)
        {
            if (ReferenceEquals(fields.KeyComparer, StringComparer.Ordinal) ||
                ReferenceEquals(fields.KeyComparer, EqualityComparer<string>.Default))
                return fields;
            var ordinal = ImmutableDictionary.CreateBuilder<string, T>(StringComparer.Ordinal);
            foreach (var field in fields)
            {
                token.ThrowIfCancellationRequested();
                if (!ordinal.TryAdd(field.Key, field.Value))
                    throw Invalid("A row field name is duplicated.");
            }
            return ordinal.ToImmutable();
        }

        private PdfTemplateValue ValidateValue(PdfTemplateValue value, PdfTemplateType type, ImmutableDictionary<string, PdfTemplateType>? fields)
        {
            token.ThrowIfCancellationRequested();
            switch (value)
            {
                case PdfTemplateText text when type == PdfTemplateType.Text && text.Value is not null:
                    ChargeText(text.Value.Length);
                    return value;
                case PdfTemplateNumber when type == PdfTemplateType.Decimal:
                case PdfTemplateDate when type == PdfTemplateType.Date:
                case PdfTemplateFlag when type == PdfTemplateType.Boolean:
                    return value;
                case PdfTemplateAsset asset when type == PdfTemplateType.Asset && asset.Asset is not null:
                    PdfArchive.ValidateAsset(asset.Asset);
                    return value;
                case PdfTemplateRows rows when type == PdfTemplateType.Rows && fields is not null && !rows.Value.IsDefault:
                    Budget(rows.Value.Length * (long)fields.Count);
                    ImmutableArray<ImmutableDictionary<string, PdfTemplateValue>>.Builder? normalized = null;
                    for (var index = 0; index < rows.Value.Length; index++)
                    {
                        token.ThrowIfCancellationRequested();
                        var input = rows.Value[index];
                        if (input is null || input.Count != fields.Count)
                            throw Invalid("A repeated record does not match the declared fields.");
                        var row = OrdinalFields(input);
                        if (!ReferenceEquals(input, row))
                        {
                            normalized ??= rows.Value.ToBuilder();
                            normalized[index] = row;
                        }
                        foreach (var field in row)
                        {
                            if (!fields.TryGetValue(field.Key, out var fieldType) || field.Value is null)
                                throw Invalid("A repeated record contains an undeclared or missing field.");
                            ValidateValue(field.Value, fieldType, null);
                        }
                    }
                    return normalized is null ? value : rows with { Value = normalized.ToImmutable() };
                default:
                    throw Invalid("A parameter does not match its declared type.");
            }
        }

        private static PdfTemplateValue Field(ImmutableDictionary<string, PdfTemplateValue> row, string name)
        {
            if (!PdfAssetIdentifier.IsValid(name) ||
                !row.TryGetKey(name, out var storedKey) || !string.Equals(name, storedKey, StringComparison.Ordinal))
                throw Invalid("A binding references an absent field.");
            return row[storedKey];
        }

        private string Format(PdfTemplateValue value, string? format)
        {
            switch (value)
            {
                case PdfTemplateText text:
                    return text.Value;
                case PdfTemplateNumber number:
                    _formatting |= PdfFormattingData.Numbers;
                    return number.Value.ToString(format ?? "G", _culture);
                case PdfTemplateDate date:
                    _formatting |= PdfFormattingData.Dates;
                    try
                    {
                        return date.Value.ToString(format ?? "yyyy-MM-dd", _culture);
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        throw Invalid("A date is outside the selected formatting culture's calendar range.");
                    }
                case PdfTemplateFlag flag:
                    if (_legacyLabels)
                        _formatting |= PdfFormattingData.LegacyLabels;
                    return flag.Value ? _labels.WhenTrue : _labels.WhenFalse;
                default:
                    throw Invalid("A value has an unsupported display format.");
            }
        }

        private void Budget(long amount)
        {
            token.ThrowIfCancellationRequested();
            if (amount > limits.MaxOperations - _work)
                throw Limit();
            _work += amount;
        }

        private long _textUnits;

        private void ChargeText(long amount)
        {
            if (amount > TextShaper.MaxTextCodeUnits || amount > limits.MaxJsonBytes - _textUnits)
                throw Limit();
            _textUnits += amount;
        }

        private static PdfPersistenceException Invalid(string message) => PdfPersistenceException.Error("TPL001", message);
        private static PdfPersistenceException Limit() =>
            PdfPersistenceException.Error("TPL002", "Template inputs or expansion exceed the configured limits.");
    }
}
