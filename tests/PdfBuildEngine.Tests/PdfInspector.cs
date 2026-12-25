using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace PdfBuildEngine.Tests;

// Reads the single-table, generation-zero subset exercised by the fixture corpus.
internal sealed class PdfInspector
{
    private readonly Dictionary<int, object> _objects = [];
    private readonly Dictionary<int, byte[]> _streams = [];

    internal PdfInspector(byte[] bytes)
    {
        var content = Encoding.Latin1.GetString(bytes);
        var headerEnd = content.IndexOf('\n');
        Header = content[..headerEnd];
        Require(Header is "%PDF-1.7" or "%PDF-2.0");
        var endMarker = content.LastIndexOf("\nstartxref\n", StringComparison.Ordinal);
        Require(endMarker > headerEnd);
        var end = new Cursor(content, endMarker + "\nstartxref\n".Length);
        var xrefPosition = end.DecimalLine();
        Require(endMarker > xrefPosition && xrefPosition > headerEnd);
        Require(content.AsSpan(end.Position).SequenceEqual("%%EOF\n"));
        Require(content[xrefPosition - 1] == '\n');

        var xref = new Cursor(content, xrefPosition);
        Require(xref.Fixed(7) == "xref\n0 ");
        var count = xref.DecimalLine();
        Require(count > 0 && count <= bytes.Length / 20);
        Require(xref.Fixed(20) == "0000000000 65535 f \n");
        var last = headerEnd;
        for (var id = 1; id < count; id++)
        {
            var entry = xref.Fixed(20);
            Require(entry[10..] == " 00000 n \n");
            Require(entry[..10].All(char.IsAsciiDigit));
            Require(int.TryParse(entry.AsSpan(0, 10), NumberStyles.None, CultureInfo.InvariantCulture, out var location));
            Require(location > last && location < xrefPosition);
            Require(id == 1 || location == last + 1);
            var cursor = new Cursor(content, location);
            Require(content.AsSpan(location).StartsWith(FormattableString.Invariant($"{id} 0 obj\n"), StringComparison.Ordinal));
            Require(cursor.Integer() == id && cursor.Integer() == 0);
            cursor.Expect("obj");
            var value = cursor.Value();
            _objects.Add(id, value);
            if (cursor.TryExpect("stream"))
            {
                Require(cursor.Fixed(1) == "\n");
                var entries = Dictionary(value);
                var length = Number(entries["Length"]);
                Require(length >= 0 && length <= bytes.Length && length == Math.Truncate(length));
                _streams.Add(id, Encoding.Latin1.GetBytes(cursor.Fixed((int)length)));
                Require(cursor.Fixed(1) == "\n");
                Require(cursor.Fixed(10) == "endstream\n");
            }

            cursor.Expect("endobj");
            Require(cursor.Fixed(1) == "\n");
            last = cursor.Position - 1;
        }
        Require(xrefPosition == last + 1);

        xref.Expect("trailer");
        Trailer = Dictionary(xref.Value());
        Require(Number(Trailer["Size"]) == count);
        Require(xref.Position == endMarker);
        foreach (var value in _objects.Values.Append(Trailer))
            VerifyReferences(value);
        Require(Catalog["Type"] is "/Catalog");
        var pages = Dictionary(Resolve(Catalog["Pages"]));
        Require(pages["Type"] is "/Pages");
        var seen = new HashSet<int>();
        Pages = Array(pages["Kids"]).Select(item =>
        {
            Require(seen.Add(Reference(item).Id));
            var page = Dictionary(Resolve(item));
            Require(page["Type"] is "/Page" && Equals(page["Parent"], Catalog["Pages"]));
            Require(page.GetValueOrDefault("MediaBox") is List<object> { Count: 4 });
            _ = Dictionary(page["Resources"]);
            Require(_streams.ContainsKey(Reference(page["Contents"]).Id));
            return page;
        }).ToArray();
        Require(Pages.Length > 0 && Pages.Length == Number(pages["Count"]));
    }

    internal record Ref(int Id);

    internal string Header { get; }
    internal Dictionary<string, object> Trailer { get; }
    internal Dictionary<string, object> Catalog => Dictionary(Resolve(Trailer["Root"]));
    internal Dictionary<string, object>[] Pages { get; }

    internal object Resolve(object value) => _objects[Reference(value).Id];

    internal byte[] EncodedPayload(object stream) => _streams[Reference(stream).Id];

    internal byte[] Payload(object stream)
    {
        var raw = _streams[Reference(stream).Id];
        if (!Dictionary(Resolve(stream)).TryGetValue("Filter", out var filter))
            return raw;

        Require(filter is "/FlateDecode" && raw.Length > 0);
        using var packed = new MemoryStream(raw, writable: false);
        using var decoded = new ZLibStream(packed, CompressionMode.Decompress);
        using var result = new MemoryStream();
        decoded.CopyTo(result);
        return result.ToArray();
    }

    internal IReadOnlyList<(string Name, object[] Operands)> Operations(int page)
    {
        var parser = new Cursor(Encoding.Latin1.GetString(Payload(Pages[page]["Contents"])), 0);
        var operations = new List<(string Name, object[] Operands)>();
        var arguments = new List<object>();
        while (!parser.AtEnd)
        {
            var value = parser.Value();
            if (value is string word && !word.StartsWith('/'))
            {
                operations.Add((word, [.. arguments]));
                arguments.Clear();
            }
            else
            {
                arguments.Add(value);
            }
        }

        Require(arguments.Count == 0);
        return operations;
    }

    internal static Dictionary<string, object> Dictionary(object value) => (Dictionary<string, object>)value;
    internal static List<object> Array(object value) => (List<object>)value;
    internal static double Number(object value) => (double)value;
    internal static Ref Reference(object value) => (Ref)value;

    private void VerifyReferences(object value)
    {
        if (value is Ref reference)
            Require(_objects.ContainsKey(reference.Id));
        else if (value is Dictionary<string, object> dictionary)
            foreach (var member in dictionary.Values)
                VerifyReferences(member);
        else if (value is List<object> array)
            foreach (var member in array)
                VerifyReferences(member);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidDataException("The fixture does not match the supported PDF syntax.");
    }

    private sealed class Cursor(string input, int start)
    {
        internal int Position { get; private set; } = start;
        internal bool AtEnd { get { SkipSpace(); return Position == input.Length; } }

        internal string Fixed(int size)
        {
            Require(size >= 0 && size <= input.Length - Position);
            var text = input.Substring(Position, size);
            Position += size;
            return text;
        }

        internal int Integer()
        {
            Require(int.TryParse(Word(), NumberStyles.None, CultureInfo.InvariantCulture, out var result));
            return result;
        }

        internal int DecimalLine()
        {
            var lineEnd = input.IndexOf('\n', Position);
            Require(lineEnd > Position);
            var digits = Fixed(lineEnd - Position);
            Require(digits.All(char.IsAsciiDigit));
            Require(int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var result));
            _ = Fixed(1);
            return result;
        }

        internal void Expect(string text) => Require(TryExpect(text));

        internal bool TryExpect(string text)
        {
            var saved = Position;
            SkipSpace();
            var end = Position + text.Length;
            if (input.AsSpan(Position).StartsWith(text, StringComparison.Ordinal) &&
                (!char.IsAsciiLetterOrDigit(text[^1]) || end == input.Length ||
                    char.IsWhiteSpace(input[end]) || "()<>[]{}/%".Contains(input[end], StringComparison.Ordinal)))
            {
                Position += text.Length;
                return true;
            }

            Position = saved;
            return false;
        }

        internal object Value()
        {
            SkipSpace();
            Require(Position < input.Length);
            if (TryExpect("<<"))
            {
                var map = new Dictionary<string, object>(StringComparer.Ordinal);
                while (!TryExpect(">>"))
                    Require(map.TryAdd(Name()[1..], Value()));
                return map;
            }
            if (TryExpect("["))
            {
                var items = new List<object>();
                while (!TryExpect("]"))
                    items.Add(Value());
                return items;
            }
            if (TryExpect("<"))
            {
                var end = input.IndexOf('>', Position);
                Require(end >= Position);
                var hex = Fixed(end - Position);
                Expect(">");
                return Convert.FromHexString(hex);
            }
            if (TryExpect("("))
            {
                using var text = new MemoryStream();
                var depth = 1;
                while (depth != 0)
                {
                    Require(Position < input.Length);
                    var c = input[Position++];
                    if (c == '\\')
                    {
                        Require(Position < input.Length);
                        text.WriteByte((byte)input[Position++]);
                        continue;
                    }
                    if (c == '(') depth++;
                    if (c == ')') depth--;
                    if (depth != 0) text.WriteByte((byte)c);
                }
                return text.ToArray();
            }
            if (input[Position] == '/')
                return Name();

            var token = Word();
            if (token is "true" or "false")
                return token == "true";
            if (!double.TryParse(token, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var numeric))
                return token;

            var afterNumber = Position;
            if (int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var id) &&
                TryExpect("0") && TryExpect("R"))
                return new Ref(id);

            Position = afterNumber;
            return numeric;
        }

        private string Name()
        {
            Expect("/");
            var word = Word();
            using var bytes = new MemoryStream();
            for (var i = 0; i < word.Length; i++)
            {
                if (word[i] == '#')
                {
                    Require(i + 2 < word.Length);
                    bytes.WriteByte(byte.Parse(word.AsSpan(i + 1, 2), NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture));
                    i += 2;
                }
                else
                    bytes.WriteByte((byte)word[i]);
            }

            return "/" + Encoding.UTF8.GetString(bytes.ToArray());
        }

        private string Word()
        {
            SkipSpace();
            var first = Position;
            while (Position < input.Length && !char.IsWhiteSpace(input[Position]) &&
                !"()<>[]{}/%".Contains(input[Position], StringComparison.Ordinal))
                Position++;
            Require(Position > first);
            return input[first..Position];
        }

        private void SkipSpace()
        {
            while (Position < input.Length && input[Position] is '\x00' or '\t' or '\r' or '\n' or '\f' or ' ')
                Position++;
        }
    }
}
