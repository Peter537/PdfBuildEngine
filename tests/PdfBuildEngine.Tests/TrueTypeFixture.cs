using System.Buffers.Binary;
using System.Text;

namespace PdfBuildEngine.Tests;

// Original miniature sfnt font for metric, outline and embedding assertions.
internal static class TrueTypeFixture
{
    internal enum RetracePath { None, Straight, SplitStraight, SplitQuadratic }

    internal static byte[] Create(bool partial = false, bool useFormat4 = false, ushort permissions = 0,
        bool compositeAccent = false, bool emptyNotDef = false, bool overhang = false, bool zeroAdvance = false,
        short? leftBearing = null, bool visibleSpace = false, bool raisedA = false, ushort aAdvance = 600,
        bool curvedA = false, bool enclosingA = false, RetracePath retrace = RetracePath.None,
        ushort unitsPerEm = 1000, short ascent = 800, short descent = -200, bool nestedAccent = false,
        bool wrapA = false, int curvePoints = 0, int retracePoints = 0, int retainedTableBytes = 0)
    {
        var head = new byte[54];
        Put32(head, 0, 0x00010000);
        Put32(head, 12, 0x5F0F3CF5);
        Put16(head, 16, 3);
        Put16(head, 18, unitsPerEm);
        Put16(head, 40, 570);
        Put16(head, 42, 780);
        Put16(head, 46, 8);
        Put16(head, 48, 2);
        Put16(head, 50, 1);

        var hhea = new byte[36];
        Put32(hhea, 0, 0x00010000);
        Put16(hhea, 4, ascent);
        Put16(hhea, 6, descent);
        Put16(hhea, 10, 620);
        Put16(hhea, 16, 570);
        Put16(hhea, 18, 1);
        Put16(hhea, 34, 6);

        var maxp = new byte[32];
        Put32(maxp, 0, 0x00010000);
        Put16(maxp, 4, 6);
        Put16(maxp, 6, 4);
        Put16(maxp, 8, 1);
        Put16(maxp, 14, 2);

        int[] advances = [500, zeroAdvance ? 0 : aAdvance, 550, 620, 500, 250];
        var hmtx = new byte[advances.Length * 4];
        for (var i = 0; i < advances.Length; i++)
            Put16(hmtx, i * 4, advances[i]);

        var outlines = new[]
        {
            Outline([(0, 0), (420, 0), (420, 650), (0, 650)]),
            Outline([(0, 0), (570, 0), (285, 710)]),
            Outline([(0, 710), (285, 0), (550, 710), (270, 150)]),
            Outline([(0, 0), (570, 0), (285, 780)]),
            Outline([(0, 0), (390, 0), (390, 620), (0, 620)]),
            Array.Empty<byte>()
        };
        if (overhang)
        {
            outlines[1] = Outline([(-100, -190), (700, 0), (285, 710)]);
            Put16(head, 36, -100);
            Put16(head, 38, -190);
            Put16(head, 40, 700);
            Put16(hmtx, 6, -100);
        }
        if (leftBearing is short bearing)
        {
            Put16(head, 16, 1);
            Put16(hmtx, 6, bearing);
        }
        if (raisedA)
        {
            outlines[1] = Outline([(0, 1060), (570, 1250), (285, 1960)], curvedA ? [1] : []);
            Put16(head, 42, 1960);
        }
        if (curvePoints > 0)
        {
            outlines[1] = Outline([(0, 1060), (570, 1250), (285, 1915), .. Enumerable.Range(1, curvePoints - 3)
                .Select(index => ((short)(285 - index), (short)(1915 - 3 * index)))], [1]);
            Put16(maxp, 6, curvePoints);
            Put16(head, 42, 1915);
        }
        if (enclosingA)
        {
            outlines[1] = Outline([(0, -2000), (5000, -2000), (5000, 0), (4800, 0), (4700, 3000), (0, 3000)], [3]);
            Put16(head, 38, -2000);
            Put16(head, 40, 5000);
            Put16(head, 42, 3000);
            Put16(maxp, 6, 6);
        }
        if (retrace != RetracePath.None)
        {
            outlines[1] = retrace switch
            {
                RetracePath.Straight => Outline([(0, 1060), (125, 1060), (600, 1250), (125, 1060), (0, 1600)]),
                RetracePath.SplitStraight => Outline([(0, 1060), (125, 1060), (605, 1260), (365, 1160), (125, 1060), (0, 1600)]),
                _ => Outline([(0, 0), (1000, 1000), (1000, 0), (1000, 500), (750, 500), (500, 500), (0, 0),
                    (180, 0), (0, 280)], [1, 3, 5])
            };
            Put16(head, 40, retrace == RetracePath.SplitQuadratic ? 1000 : 605);
            Put16(head, 42, retrace == RetracePath.SplitQuadratic ? 1000 : 1600);
            Put16(maxp, 6, retrace == RetracePath.SplitQuadratic ? 9 : 6);
        }
        if (retracePoints > 0)
        {
            outlines[1] = Outline([(0, 1060), (125, 1060), (600, 1250), (125, 1060), (0, 1600),
                .. Enumerable.Range(1, retracePoints - 5).Select(index => ((short)(4 * (index % 2)), (short)(1600 - 2 * index)))]);
            Put16(maxp, 6, retracePoints);
        }
        if (visibleSpace)
        {
            outlines[5] = Outline([(-72, 0), (320, 0), (150, 400)]);
            if (!overhang)
                Put16(head, 36, -72);
            Put16(hmtx, 22, -72);
        }
        if (emptyNotDef)
            outlines[0] = [];
        if (compositeAccent)
        {
            var accent = new byte[22];
            Put16(accent, 0, -1);
            Put16(accent, 6, 570);
            Put16(accent, 8, 780);
            Put16(accent, 10, 0x22);
            Put16(accent, 12, 1);
            Put16(accent, 18, 4);
            accent[20] = 2;
            outlines[3] = accent;
            Put16(maxp, 10, 7);
            Put16(maxp, 12, 2);
            Put16(maxp, 28, 2);
            Put16(maxp, 30, nestedAccent ? 2 : 1);
            if (nestedAccent)
            {
                var component = new byte[16];
                Put16(component, 0, -1);
                Put16(component, 6, 550);
                Put16(component, 8, 710);
                Put16(component, 10, 0x02);
                Put16(component, 12, 2);
                outlines[4] = component;
            }
        }
        if (wrapA)
        {
            outlines[3] = outlines[1];
            var component = new byte[16];
            outlines[1].AsSpan(0, 10).CopyTo(component);
            Put16(component, 0, -1);
            Put16(component, 10, 0x02);
            Put16(component, 12, 3);
            outlines[1] = component;
            Put16(maxp, 10, BinaryPrimitives.ReadUInt16BigEndian(maxp.AsSpan(6)));
            Put16(maxp, 12, 1);
            Put16(maxp, 28, 1);
            Put16(maxp, 30, 1);
        }
        var loca = new byte[(outlines.Length + 1) * 4];
        var glyf = outlines.SelectMany(glyph => glyph).ToArray();
        var glyphOffset = 0;
        for (var i = 0; i < outlines.Length; i++)
        {
            Put32(loca, i * 4, (uint)glyphOffset);
            glyphOffset += outlines[i].Length;
        }
        Put32(loca, outlines.Length * 4, (uint)glyphOffset);

        var os2 = new byte[96];
        Put16(os2, 0, 4);
        Put16(os2, 2, 500);
        Put16(os2, 4, 400);
        Put16(os2, 6, 5);
        Put16(os2, 8, permissions);
        Encoding.ASCII.GetBytes("PBE ", os2.AsSpan(58));
        Put16(os2, 62, 64);
        Put16(os2, 64, partial ? 'A' : 0x20);
        Put16(os2, 66, partial ? 'A' : 0x2212);
        Put16(os2, 68, ascent);
        Put16(os2, 70, descent);
        Put16(os2, 74, ascent);
        Put16(os2, 76, -descent);
        Put16(os2, 88, partial ? 0 : 620);
        Put16(os2, 92, partial ? 0 : 0x20);
        Put16(os2, 94, 2);

        var post = new byte[32];
        Put32(post, 0, 0x00030000);
        Put16(post, 8, -100);
        Put16(post, 10, 55);

        var faceName = partial ? "PdfFixturePartial" : "PdfFixture";
        var names = new[] { faceName, "Regular", faceName + " Regular 1", faceName + " Regular", "Version 1.0", faceName };
        var nameValues = names.Select(Encoding.BigEndianUnicode.GetBytes).ToArray();
        var headerLength = 6 + 12 * names.Length;
        var name = new byte[headerLength + nameValues.Sum(value => value.Length)];
        Put16(name, 2, names.Length);
        Put16(name, 4, headerLength);
        var valueOffset = 0;
        for (var i = 0; i < nameValues.Length; i++)
        {
            var item = nameValues[i];
            var nameRecord = 6 + 12 * i;
            Put16(name, nameRecord, 3);
            Put16(name, nameRecord + 2, 1);
            Put16(name, nameRecord + 4, 0x409);
            Put16(name, nameRecord + 6, i + 1);
            Put16(name, nameRecord + 8, item.Length);
            Put16(name, nameRecord + 10, valueOffset);
            item.CopyTo(name.AsSpan(headerLength + valueOffset));
            valueOffset += item.Length;
        }

        var kern = new byte[24];
        Put16(kern, 2, 1);
        Put16(kern, 6, 20);
        Put16(kern, 8, 1);
        Put16(kern, 10, 1);
        Put16(kern, 12, 6);
        Put16(kern, 18, 1);
        Put16(kern, 20, 2);
        Put16(kern, 22, -80);

        var repertoire = Enumerable.Range(0x20, 95).Concat(Enumerable.Range(0xa0, 96).Where(c => c != 0xad))
            .Concat([0x2013, 0x2014, 0x2018, 0x2019, 0x201c, 0x201d, 0x2022, 0x2026, 0x202f, 0x20ac, 0x2212]);
        var codepoints = (partial ? repertoire.Where(c => c == 'A') : repertoire).ToArray();
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["head"] = head, ["hhea"] = hhea, ["hmtx"] = hmtx, ["maxp"] = maxp, ["loca"] = loca, ["glyf"] = glyf,
            ["cmap"] = Cmap(codepoints, useFormat4), ["OS/2"] = os2, ["post"] = post, ["name"] = name, ["kern"] = kern
        };
        if (retainedTableBytes > 0)
            tables.Add("zzzz", new byte[retainedTableBytes]);
        return Pack(tables);
    }

    internal static int TableOffset(byte[] font, string name)
    {
        var count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (var i = 0; i < count; i++)
        {
            var record = 12 + i * 16;
            if (Encoding.ASCII.GetString(font, record, 4) == name)
                return record;
        }
        throw new InvalidOperationException("Missing fixture table.");
    }

    private static byte[] Outline((int X, int Y)[] points, ReadOnlySpan<int> offCurve = default)
    {
        var table = new byte[14 + 5 * points.Length];
        Put16(table, 0, 1);
        Put16(table, 2, points.Min(p => p.X));
        Put16(table, 4, points.Min(p => p.Y));
        Put16(table, 6, points.Max(p => p.X));
        Put16(table, 8, points.Max(p => p.Y));
        Put16(table, 10, points.Length - 1);
        var x = 0;
        var y = 0;
        for (var i = 0; i < points.Length; i++)
        {
            table[14 + i] = offCurve.Contains(i) ? (byte)0 : (byte)1;
            Put16(table, 14 + points.Length + 2 * i, points[i].X - x);
            Put16(table, 14 + 3 * points.Length + 2 * i, points[i].Y - y);
            (x, y) = points[i];
        }
        return table;
    }

    private static byte[] Cmap(int[] codepoints, bool useFormat4)
    {
        var bmp = CmapSubtable(codepoints, format4: true);
        var full = useFormat4 ? [] : CmapSubtable(codepoints, format4: false);
        var headerSize = useFormat4 ? 12 : 20;
        var data = new byte[headerSize + bmp.Length + full.Length];
        Put16(data, 2, useFormat4 ? 1 : 2);
        Put16(data, 4, 3);
        Put16(data, 6, 1);
        Put32(data, 8, (uint)headerSize);
        if (!useFormat4)
        {
            Put16(data, 12, 3);
            Put16(data, 14, 10);
            Put32(data, 16, (uint)(headerSize + bmp.Length));
        }
        bmp.CopyTo(data.AsSpan(headerSize));
        full.CopyTo(data.AsSpan(headerSize + bmp.Length));
        return data;
    }

    private static byte[] CmapSubtable(int[] codepoints, bool format4)
    {
        var segments = codepoints.Length + 1;
        var data = new byte[format4 ? 18 + 8 * segments : 16 + codepoints.Length * 12];
        var map = data.AsSpan();
        Put16(map, 0, format4 ? 4 : 12);
        if (format4)
        {
            Put16(map, 2, map.Length);
            Put16(map, 6, segments * 2);
            var power = 1 << System.Numerics.BitOperations.Log2((uint)segments);
            Put16(map, 8, power * 2);
            Put16(map, 10, System.Numerics.BitOperations.Log2((uint)segments));
            Put16(map, 12, segments * 2 - power * 2);
            for (var i = 0; i < segments; i++)
            {
                var codepoint = i == codepoints.Length ? 0xffff : codepoints[i];
                Put16(map, 14 + i * 2, codepoint);
                Put16(map, 16 + 2 * segments + i * 2, codepoint);
                Put16(map, 16 + 4 * segments + i * 2, Glyph(codepoint) - codepoint);
            }
            var firstRange = 16 + 6 * segments;
            var glyphArray = 16 + 8 * segments;
            Put16(map, firstRange, glyphArray - firstRange);
            Put16(map, glyphArray, Glyph(codepoints[0]));
            Put16(map, 16 + 4 * segments, 0);
        }
        else
        {
            Put32(map, 4, (uint)map.Length);
            Put32(map, 12, (uint)codepoints.Length);
            for (var i = 0; i < codepoints.Length; i++)
            {
                var index = 16 + 12 * i;
                Put32(map, index, (uint)codepoints[i]);
                Put32(map, index + 4, (uint)codepoints[i]);
                Put32(map, index + 8, (uint)Glyph(codepoints[i]));
            }
        }
        return data;
    }

    private static int Glyph(int cp) => cp switch
    {
        'A' => 1, 'V' => 2, 'Å' => 3, ' ' or 0xa0 or 0x202f => 5, 0xffff => 0, _ => 4
    };

    private static byte[] Pack(SortedDictionary<string, byte[]> tables)
    {
        var directoryLength = 12 + tables.Count * 16;
        var font = new byte[directoryLength + tables.Values.Sum(data => (data.Length + 3) & ~3)];
        Put32(font, 0, 0x00010000);
        Put16(font, 4, tables.Count);
        var bits = System.Numerics.BitOperations.Log2((uint)tables.Count);
        var searchRange = 16 << bits;
        Put16(font, 6, searchRange);
        Put16(font, 8, bits);
        Put16(font, 10, tables.Count * 16 - searchRange);
        var index = 12;
        var position = directoryLength;
        var head = 0;
        foreach (var (tag, data) in tables)
        {
            Encoding.ASCII.GetBytes(tag, font.AsSpan(index, 4));
            var paddedSize = (data.Length + 3) & ~3;
            data.CopyTo(font.AsSpan(position));
            Put32(font, index + 4, Checksum(font.AsSpan(position, paddedSize)));
            Put32(font, index + 8, (uint)position);
            Put32(font, index + 12, (uint)data.Length);
            if (tag == "head") head = position;
            index += 16;
            position += paddedSize;
        }
        Put32(font, head + 8, unchecked(0xB1B0AFBAu - Checksum(font)));
        return font;
    }

    private static uint Checksum(ReadOnlySpan<byte> data)
    {
        uint sum = 0;
        for (var i = 0; i < data.Length; i += 4)
            sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(data[i..]));
        return sum;
    }

    private static void Put16(Span<byte> bytes, int position, int value)
        => BinaryPrimitives.WriteUInt16BigEndian(bytes[position..], unchecked((ushort)value));

    private static void Put32(Span<byte> bytes, int position, uint value)
        => BinaryPrimitives.WriteUInt32BigEndian(bytes[position..], value);
}
