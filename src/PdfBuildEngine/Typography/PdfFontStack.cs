using System.Collections;

namespace PdfBuildEngine;

internal sealed class PdfFontStack(TrueTypeFont primary, IReadOnlyList<TrueTypeFont> fallback) : IReadOnlyList<TrueTypeFont>
{
    public int Count => fallback.Count + 1;

    public TrueTypeFont this[int index] => index == 0 ? primary : fallback[index - 1];

    public IEnumerator<TrueTypeFont> GetEnumerator()
    {
        yield return primary;
        foreach (var font in fallback)
            yield return font;
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
