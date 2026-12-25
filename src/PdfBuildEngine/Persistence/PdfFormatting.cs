using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace PdfBuildEngine;

[Flags]
internal enum PdfFormattingData
{
    None = 0,
    Numbers = 1,
    Dates = 2,
    LegacyLabels = 4,
}

internal sealed record PdfFormattingUsage(CultureInfo Culture, PdfFormattingData Data);

internal static class PdfFormatting
{
    private static readonly Lazy<Dictionary<string, CultureInfo>> Cultures = new(() =>
        CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Where(culture => culture.Name.Length > 0 && !culture.IsNeutralCulture)
            .Select(culture => CultureInfo.GetCultureInfo(culture.Name))
            .GroupBy(culture => culture.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase));

    internal static CultureInfo? Resolve(string? name)
        => name is not null && Cultures.Value.TryGetValue(name, out var culture) ? culture : null;

    internal static (string Text, string? Language) LegacyCategoryHeading(string documentLanguage)
    {
        if (HasPrimaryLanguage(documentLanguage, "da"))
            return ("Kategori", null);
        return ("Category", HasPrimaryLanguage(documentLanguage, "en") ? null : "en-GB");
    }

    internal static PdfTemplateBooleanLabels LegacyBooleanLabels(string culture)
        => culture == "da-DK" ? new("ja", "nej", "da-DK") : new("yes", "no", "en-GB");

    private static bool HasPrimaryLanguage(string name, string language)
        => name.Equals(language, StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith(language + "-", StringComparison.OrdinalIgnoreCase);

    internal static string Fingerprint(IEnumerable<CultureInfo> charts, PdfFormattingUsage? template)
    {
        var used = new SortedDictionary<string, PdfFormattingUsage>(StringComparer.Ordinal);
        if (template is not null)
            used.Add(template.Culture.Name, template);
        foreach (var culture in charts)
        {
            var data = used.GetValueOrDefault(culture.Name)?.Data ?? PdfFormattingData.None;
            used[culture.Name] = new(culture, data | PdfFormattingData.Numbers);
        }

        var formatting = used.Values.Select(usage =>
        {
            var culture = usage.Culture;
            var number = culture.NumberFormat;
            var date = usage.Data.HasFlag(PdfFormattingData.Dates) ? culture.DateTimeFormat : null;
            var sorting = culture.CompareInfo.Version;
            return new
            {
                culture.Name,
                SortVersion = sorting.FullVersion,
                sorting.SortId,
                Numbers = usage.Data.HasFlag(PdfFormattingData.Numbers) ? new
                {
                    number.NumberDecimalSeparator,
                    number.NumberGroupSeparator,
                    number.NumberGroupSizes,
                    number.NegativeSign,
                    number.PositiveSign,
                } : null,
                Dates = date is not null ? new
                {
                    Calendar = date.Calendar.GetType().FullName,
                    CalendarStart = date.Calendar.MinSupportedDateTime.Ticks,
                    CalendarEnd = date.Calendar.MaxSupportedDateTime.Ticks,
                    HijriAdjustment = date.Calendar is HijriCalendar hijri ? hijri.HijriAdjustment : (int?)null,
                    Eras = date.Calendar.Eras.Select(era => new { Id = era, Name = date.GetEraName(era) }).ToArray(),
                    date.DateSeparator,
                    date.MonthNames,
                    date.MonthGenitiveNames,
                } : null,
            };
        });
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(formatting)));
    }
}
