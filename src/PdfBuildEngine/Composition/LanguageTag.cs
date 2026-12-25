namespace PdfBuildEngine;

internal static class LanguageTag
{
    internal const int MaxLength = 255;

    // RFC 5646 §2.1. These fixed exceptions predate the current subtag syntax.
    private static readonly HashSet<string> Grandfathered = new(StringComparer.OrdinalIgnoreCase)
    {
        "en-GB-oed", "i-ami", "i-bnn", "i-default", "i-enochian", "i-hak", "i-klingon", "i-lux", "i-mingo",
        "i-navajo", "i-pwn", "i-tao", "i-tay", "i-tsu", "sgn-BE-FR", "sgn-BE-NL", "sgn-CH-DE",
        "art-lojban", "cel-gaulish", "no-bok", "no-nyn", "zh-guoyu", "zh-hakka", "zh-min", "zh-min-nan", "zh-xiang"
    };

    internal static bool IsWellFormed(string? tag)
    {
        if (tag is not { Length: > 0 and <= MaxLength })
            return false;
        if (Grandfathered.Contains(tag))
            return true;
        var parts = tag.Split('-');
        if (parts.Any(part => part.Length is < 1 or > 8 || !part.All(char.IsAsciiLetterOrDigit)))
            return false;
        if (IsPrivate(parts[0]))
            return parts.Length > 1;
        if (parts[0].Length < 2 || !IsLetters(parts[0]))
            return false;

        var index = 1;
        if (parts[0].Length <= 3)
        {
            while (index <= 3 && index < parts.Length && parts[index].Length == 3 && IsLetters(parts[index]))
                index++;
        }
        if (index < parts.Length && parts[index].Length == 4 && IsLetters(parts[index]))
            index++;
        if (index < parts.Length && ((parts[index].Length == 2 && IsLetters(parts[index])) ||
            (parts[index].Length == 3 && parts[index].All(char.IsAsciiDigit))))
            index++;

        var variants = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (index < parts.Length && (parts[index].Length >= 5 ||
            (parts[index].Length == 4 && char.IsAsciiDigit(parts[index][0]))))
        {
            if (!variants.Add(parts[index++]))
                return false;
        }
        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (index < parts.Length && parts[index].Length == 1 && !IsPrivate(parts[index]))
        {
            if (!extensions.Add(parts[index++]) || index == parts.Length || parts[index].Length == 1)
                return false;
            while (index < parts.Length && parts[index].Length >= 2)
                index++;
        }
        return index == parts.Length || (IsPrivate(parts[index]) && index + 1 < parts.Length);
    }

    private static bool IsPrivate(string value) => value.Equals("x", StringComparison.OrdinalIgnoreCase);
    private static bool IsLetters(string value) => value.All(char.IsAsciiLetter);
}
