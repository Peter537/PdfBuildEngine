using System.Buffers.Binary;
using System.Text;

namespace PdfBuildEngine;

internal sealed class PdfFontResource(TrueTypeFont font, PdfReference reference)
{
    private const int UnicodeBlockLength = 100;
    private readonly Dictionary<(ushort Index, string Source), ushort> _assignments = [];
    private readonly List<(ushort Index, string Source)> _entries = [];

    internal PdfReference Reference { get; } = reference;

    internal ushort Register(ShapedGlyph glyph)
    {
        var key = (glyph.Index, glyph.Source);
        if (_assignments.TryGetValue(key, out var cid))
            return cid;
        if (_entries.Count == ushort.MaxValue)
            throw PdfValidationException.Error("FNT004", PdfDiagnosticStage.Typography,
                "A font resource exceeds its character identifier space.");
        cid = (ushort)(_entries.Count + 1);
        _assignments.Add(key, cid);
        _entries.Add(key);
        return cid;
    }

    internal void Populate(PdfFile file, CancellationToken token)
    {
        var (name, program, bounds) = font.BuildCidProgram(_entries.Select(entry => entry.Index), file, token);
        var fontName = new PdfName(name);
        var embedded = file.AddStream(new PdfDictionary(("Length1", program.Length)), program);
        var mapBytes = new byte[(_entries.Count + 1) * 2];
        var widths = new PdfValue[_entries.Count + 1];
        widths[0] = font.PdfUnits(font.Advance(0));
        for (var i = 0; i < _entries.Count; i++)
        {
            var index = _entries[i].Index;
            BinaryPrimitives.WriteUInt16BigEndian(mapBytes.AsSpan((i + 1) * 2), index);
            widths[i + 1] = font.PdfUnits(font.Advance(index));
        }
        var map = file.AddStream(new PdfDictionary(), mapBytes);
        var fontBox = new PdfArray(font.PdfUnits(bounds.XMin), font.PdfUnits(bounds.YMin),
            font.PdfUnits(bounds.XMax), font.PdfUnits(bounds.YMax));
        var flags = 4 | (font.IsMonospace ? 1 : 0) | (font.ItalicAngle == 0 ? 0 : 64);
        var descriptor = file.Add(new PdfDictionary(("Type", new PdfName("FontDescriptor")), ("FontName", fontName),
            ("Flags", flags), ("FontBBox", fontBox), ("ItalicAngle", font.ItalicAngle), ("StemV", 80),
            ("Ascent", font.PdfUnits(font.Ascent)), ("Descent", font.PdfUnits(font.Descent)),
            ("CapHeight", font.PdfUnits(font.CapHeight)), ("FontFile2", embedded)));
        var system = new PdfDictionary(("Registry", new PdfText("Adobe")), ("Ordering", new PdfText("Identity")),
            ("Supplement", 0));
        var descendant = file.Add(new PdfDictionary(("Type", new PdfName("Font")), ("Subtype", new PdfName("CIDFontType2")),
            ("BaseFont", fontName), ("CIDSystemInfo", system), ("FontDescriptor", descriptor),
            ("CIDToGIDMap", map), ("W", new PdfArray(0, new PdfArray(widths)))));
        var unicode = file.AddStream(new PdfDictionary(), UnicodeMap());
        file.Set(Reference, new PdfDictionary(("Type", new PdfName("Font")), ("Subtype", new PdfName("Type0")),
            ("BaseFont", fontName), ("Encoding", new PdfName("Identity-H")), ("DescendantFonts", new PdfArray(descendant)),
            ("ToUnicode", unicode)));
    }

    private byte[] UnicodeMap()
    {
        var map = new StringBuilder();
        map.Append("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n");
        map.Append("/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n");
        map.Append("/CMapName /PdfBuildEngineUnicode def\n/CMapType 2 def\n");
        map.Append("1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
        for (var start = 0; start < _entries.Count; start += UnicodeBlockLength)
        {
            var count = Math.Min(UnicodeBlockLength, _entries.Count - start);
            map.Append(FormattableString.Invariant($"{count} beginbfchar\n"));
            for (var i = start; i < start + count; i++)
            {
                var unicode = Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(_entries[i].Source));
                map.Append(FormattableString.Invariant($"<{i + 1:X4}> <{unicode}>\n"));
            }
            map.Append("endbfchar\n");
        }
        map.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
        return Encoding.ASCII.GetBytes(map.ToString());
    }
}
