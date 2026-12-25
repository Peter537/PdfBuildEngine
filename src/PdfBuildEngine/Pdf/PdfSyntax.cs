using System.Globalization;
using System.Text;

namespace PdfBuildEngine;

internal abstract record PdfValue
{
    internal abstract void Write(Stream output);

    public static implicit operator PdfValue(int value) => new PdfInteger(value);
    public static implicit operator PdfValue(double value) => new PdfReal(value);
    public static implicit operator PdfValue(bool value) => new PdfBoolean(value);
}

internal sealed record PdfInteger(int Value) : PdfValue
{
    internal override void Write(Stream output) => output.Ascii(Value.ToString(CultureInfo.InvariantCulture));
}

internal sealed record PdfReal(double Value) : PdfValue
{
    // Keep real operands within the common range of the supported file versions.
    internal const double MaxMagnitude = 32767;

    internal override void Write(Stream output)
    {
        if (!double.IsFinite(Value) || Math.Abs(Value) > MaxMagnitude)
            throw PdfValidationException.Error("PDF002", PdfDiagnosticStage.Output,
                "A drawing operand is outside the supported PDF range.");

        output.Ascii(PdfNumber.Format(Value));
    }
}

internal sealed record PdfBoolean(bool Value) : PdfValue
{
    internal override void Write(Stream output) => output.Ascii(Value ? "true" : "false");
}

internal sealed record PdfName(string Value) : PdfValue
{
    internal override void Write(Stream output)
    {
        var name = new StringBuilder("/");
        foreach (var b in Encoding.UTF8.GetBytes(Value))
        {
            if (b == 0)
                throw new ArgumentException("PDF names cannot contain a null byte.", nameof(Value));

            var c = (char)b;
            if (c is < '!' or > '~' || "#()<>[]{}/%".Contains(c, StringComparison.Ordinal))
            {
                name.Append('#');
                name.Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
            else
            {
                name.Append(c);
            }
        }

        output.Ascii(name.ToString());
    }
}

internal sealed record PdfText(string Value) : PdfValue
{
    private static readonly UnicodeEncoding StrictBigEndianUnicode = new(true, false, true);

    internal override void Write(Stream output)
    {
        if (Value.AsSpan().IndexOfAnyExceptInRange(' ', '~') >= 0)
        {
            try
            {
                output.Ascii("<FEFF");
                var encoder = StrictBigEndianUnicode.GetEncoder();
                var input = Value.AsSpan();
                Span<byte> encoded = stackalloc byte[512];
                while (!input.IsEmpty)
                {
                    encoder.Convert(input, encoded, flush: true, out var consumed, out var written, out _);
                    PdfBytes.WriteHex(output, encoded[..written]);
                    input = input[consumed..];
                }
                output.Ascii(">");
                return;
            }
            catch (EncoderFallbackException)
            {
                throw PdfValidationException.Error("PDF003", PdfDiagnosticStage.Output,
                    "A PDF string contains invalid Unicode.");
            }
        }

        output.Ascii("(");
        Span<byte> literal = stackalloc byte[512];
        var used = 0;
        foreach (var c in Value)
        {
            if (used >= literal.Length - 1)
            {
                output.Write(literal[..used]);
                used = 0;
            }
            if (c is '(' or ')' or '\\')
                literal[used++] = (byte)'\\';
            literal[used++] = (byte)c;
        }
        output.Write(literal[..used]);
        output.Ascii(")");
    }
}

internal sealed record PdfBytes(ReadOnlyMemory<byte> Value) : PdfValue
{
    internal override void Write(Stream output)
    {
        output.Ascii("<");
        WriteHex(output, Value.Span);
        output.Ascii(">");
    }

    internal static void WriteHex(Stream output, ReadOnlySpan<byte> input)
    {
        var alphabet = "0123456789ABCDEF"u8;
        Span<byte> digits = stackalloc byte[512];
        while (!input.IsEmpty)
        {
            var count = Math.Min(digits.Length / 2, input.Length);
            for (var index = 0; index < count; index++)
            {
                var value = input[index];
                digits[2 * index] = alphabet[value >> 4];
                digits[2 * index + 1] = alphabet[value & 15];
            }
            output.Write(digits[..(2 * count)]);
            input = input[count..];
        }
    }
}

internal sealed record PdfReference(int Number) : PdfValue
{
    internal override void Write(Stream output) => output.Ascii(FormattableString.Invariant($"{Number} 0 R"));
}

internal sealed record PdfArray(params PdfValue[] Values) : PdfValue
{
    internal override void Write(Stream output)
    {
        output.Ascii("[");
        foreach (var value in Values)
        {
            output.Ascii(" ");
            value.Write(output);
        }
        output.Ascii(" ]");
    }
}

internal sealed record PdfDictionary : PdfValue
{
    private readonly List<(string Key, PdfValue Value)> _values;

    internal PdfDictionary(params (string Key, PdfValue Value)[] entries)
    {
        _values = [.. entries];
    }

    internal void Add(string key, PdfValue value)
    {
        _values.Add((key, value));
    }

    internal override void Write(Stream output)
    {
        output.Ascii("<<");
        foreach (var (key, value) in _values)
        {
            output.Ascii(" ");
            new PdfName(key).Write(output);
            output.Ascii(" ");
            value.Write(output);
        }
        output.Ascii(" >>");
    }
}

internal sealed record PdfStream(PdfDictionary Dictionary, ReadOnlyMemory<byte> Bytes) : PdfValue
{
    internal override void Write(Stream output)
    {
        Dictionary.Write(output);
        output.Ascii("\nstream\n");
        output.Write(Bytes.Span);
        output.Ascii("\nendstream");
    }
}
