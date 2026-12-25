using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace PdfBuildEngine;

internal sealed class PdfFile(PdfEngineOptions options, CancellationToken cancellationToken)
{
    private readonly List<PdfValue?> _objects = [];
    private readonly Dictionary<double, PdfReference> _opacity = [];
    private readonly Dictionary<string, PdfFontResource> _fonts = new(StringComparer.Ordinal);
    private readonly HashSet<uint> _fontSubsetTags = [];
    private readonly Dictionary<string, PdfReference> _images = new(StringComparer.Ordinal);
    private int _payloadBytes;

    internal PdfReference Reserve()
    {
        EnsureObjectBudget(_objects.Count + 1L, options.Limits.MaxPdfBytes);
        _objects.Add(null);
        return new PdfReference(_objects.Count);
    }

    internal static void EnsureObjectBudget(long count, int maxPdfBytes)
    {
        // An object has at least eight bytes each for its header and terminator, plus a twenty-byte xref record.
        if (count > maxPdfBytes / 36)
            throw PdfValidationException.Error("PDF001", PdfDiagnosticStage.Output,
                "The staged output exceeds the configured byte limit.");
    }

    internal void Set(PdfReference id, PdfValue value) => _objects[id.Number - 1] = value;

    internal PdfReference Add(PdfValue value)
    {
        var id = Reserve();
        Set(id, value);
        return id;
    }

    internal PdfReference AddStream(PdfDictionary dictionary, ReadOnlyMemory<byte> bytes, bool compress = true)
    {
        if (compress && options.CompressStreams && !bytes.IsEmpty)
        {
            using var buffer = new PdfBuffer(options.Limits.MaxPdfBytes - _payloadBytes, cancellationToken);
            using (var compressor = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
                compressor.Write(bytes.Span);
            bytes = buffer.ToArray();
            dictionary.Add("Filter", new PdfName("FlateDecode"));
        }

        EnsureStreamPayloadCapacity(bytes.Length, compress: false);
        _payloadBytes += bytes.Length;
        dictionary.Add("Length", bytes.Length);
        return Add(new PdfStream(dictionary, bytes));
    }

    internal void EnsureStreamPayloadCapacity(int length, bool compress = true)
    {
        if ((!compress || !options.CompressStreams) && length > options.Limits.MaxPdfBytes - _payloadBytes)
            throw PdfValidationException.Error("PDF001", PdfDiagnosticStage.Output,
                "The staged output exceeds the configured byte limit.");
    }

    internal PdfReference AddPageContent(Action<Stream> write, PdfDictionary? dictionary = null)
    {
        using var content = new PdfBuffer(options.Limits.MaxPdfBytes - _payloadBytes, cancellationToken);
        dictionary ??= new PdfDictionary();
        if (options.CompressStreams)
        {
            using (var compressor = new ZLibStream(content, CompressionLevel.Optimal, leaveOpen: true))
                write(compressor);
            // Some runtimes emit no zlib member for an unwritten compressor.
            if (content.Length > 0)
                dictionary.Add("Filter", new PdfName("FlateDecode"));
        }
        else
        {
            write(content);
        }

        return AddStream(dictionary, content.ToArray(), compress: false);
    }

    internal PdfReference Opacity(double alpha)
    {
        if (_opacity.TryGetValue(alpha, out var reference))
            return reference;

        reference = Add(new PdfDictionary(("Type", new PdfName("ExtGState")), ("ca", alpha), ("CA", alpha)));
        _opacity.Add(alpha, reference);
        return reference;
    }

    internal PdfFontResource UseFont(TrueTypeFont face)
    {
        if (_fonts.TryGetValue(face.Identity, out var font))
            return font;
        font = new PdfFontResource(face, Reserve());
        _fonts.Add(face.Identity, font);
        return font;
    }

    internal string ReserveFontSubsetTag(ReadOnlySpan<byte> digest)
    {
        const uint combinations = 308_915_776; // 26 to the sixth power
        var index = BinaryPrimitives.ReadUInt32BigEndian(digest) % combinations;
        while (!_fontSubsetTags.Add(index))
            index = (index + 1) % combinations;
        Span<char> tag = stackalloc char[6];
        for (var i = tag.Length - 1; i >= 0; i--)
        {
            tag[i] = (char)('A' + index % 26);
            index /= 26;
        }
        return new string(tag);
    }

    internal PdfReference UseImage(PdfImageData image)
    {
        if (_images.TryGetValue(image.Identity, out var reference))
            return reference;
        var dictionary = ImageDictionary(image.Channels == 1 ? "DeviceGray" : "DeviceRGB");
        if (!image.Alpha.IsEmpty)
            dictionary.Add("SMask", AddStream(ImageDictionary("DeviceGray"), image.Alpha));
        if (image.JpegTransform is int transform)
        {
            dictionary.Add("Filter", new PdfName("DCTDecode"));
            dictionary.Add("DecodeParms", new PdfDictionary(("ColorTransform", transform)));
        }
        reference = AddStream(dictionary, image.Colors, compress: image.JpegTransform is null);
        _images.Add(image.Identity, reference);
        return reference;

        PdfDictionary ImageDictionary(string colorSpace) => new(("Type", new PdfName("XObject")),
            ("Subtype", new PdfName("Image")), ("Width", image.Width), ("Height", image.Height),
            ("ColorSpace", new PdfName(colorSpace)), ("BitsPerComponent", 8));
    }

    internal PdfBuffer Write(PdfReference catalog)
    {
        foreach (var font in _fonts.Values)
            font.Populate(this, cancellationToken);
        var value = options.Version == PdfVersion.Pdf17 ? "1.7" : "2.0";
        var output = new PdfBuffer(options.Limits.MaxPdfBytes, cancellationToken);
        output.Ascii($"%PDF-{value}\n%");
        output.Write([0xE2, 0xE3, 0xCF, 0xD3, 0x0A]);
        var offsets = new long[_objects.Count];
        for (var index = 0; index < _objects.Count; index++)
        {
            offsets[index] = output.Length;
            output.Ascii(FormattableString.Invariant($"{index + 1} 0 obj\n"));
            (_objects[index] ?? throw new InvalidOperationException("A PDF object has no value.")).Write(output);
            output.Ascii("\nendobj\n");
        }

        var xrefOffset = output.Length;
        output.Ascii(FormattableString.Invariant($"xref\n0 {_objects.Count + 1}\n0000000000 65535 f \n"));
        foreach (var offset in offsets)
            output.Ascii(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");

        output.Ascii("trailer\n");
        var identity = new PdfBytes(output.Digest().AsMemory(0, 16));
        new PdfDictionary(("Size", _objects.Count + 1), ("Root", catalog),
            ("ID", new PdfArray(identity, identity))).Write(output);
        output.Ascii(FormattableString.Invariant($"\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return output;
    }

    internal PdfReference AddMetadata(string title)
    {
        XNamespace rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
        XNamespace dc = "http://purl.org/dc/elements/1.1/";
        XNamespace xmp = "adobe:ns:meta/";
        var xml = new XElement(xmp + "xmpmeta",
            new XAttribute(XNamespace.Xmlns + "x", xmp),
            new XElement(rdf + "RDF",
                new XAttribute(XNamespace.Xmlns + "rdf", rdf),
                new XElement(rdf + "Description", new XAttribute(rdf + "about", ""),
                    new XAttribute(XNamespace.Xmlns + "dc", dc),
                    new XElement(dc + "title", new XElement(rdf + "Alt",
                        new XElement(rdf + "li", new XAttribute(XNamespace.Xml + "lang", "x-default"), title))))));
        using var output = new PdfBuffer(options.Limits.MaxPdfBytes, cancellationToken);
        try
        {
            var settings = new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false, true),
                OmitXmlDeclaration = true,
                NewLineHandling = NewLineHandling.Entitize
            };
            using var writer = XmlWriter.Create(output, settings);
            writer.WriteProcessingInstruction("xpacket", "begin=\"\uFEFF\" id=\"W5M0MpCehiHzreSzNTczkc9d\"");
            xml.WriteTo(writer);
            writer.WriteProcessingInstruction("xpacket", "end=\"w\"");
        }
        catch (ArgumentException)
        {
            throw PdfValidationException.Error("DEF002", PdfDiagnosticStage.Definition,
                "The document title contains characters that XML metadata cannot represent.", "metadata.title");
        }

        return AddStream(new PdfDictionary(("Type", new PdfName("Metadata")), ("Subtype", new PdfName("XML"))),
            output.ToArray(), compress: false);
    }
}

internal sealed class PdfPageResources(PdfFile file, PdfBox frame = default)
{
    private readonly Dictionary<PdfReference, PdfName> _opacityNames = [];
    private readonly Dictionary<PdfReference, PdfName> _fontNames = [];
    private readonly Dictionary<PdfReference, PdfName> _imageNames = [];
    private readonly Dictionary<PdfReference, PdfName> _protectedInkNames = [];
    private readonly Dictionary<PdfReference, PdfName> _vectorNames = [];
    private readonly Dictionary<PdfPathPaint, PdfReference?> _sharedVectors = new(ReferenceEqualityComparer.Instance);

    internal void PrepareSharedVectors(IEnumerable<PdfPaint> commands, CancellationToken token)
    {
        foreach (var command in commands)
        {
            token.ThrowIfCancellationRequested();
            var paint = command switch
            {
                PdfArtifactPaint artifact => artifact.Paint,
                PdfSemanticPaint semantic => semantic.Paint,
                _ => command
            };
            if (paint is not PdfRectanglePaint rectangle || rectangle.ProtectedText.IsDefaultOrEmpty)
                continue;
            foreach (var text in rectangle.ProtectedText)
            foreach (var occluder in text.Occluders)
            {
                token.ThrowIfCancellationRequested();
                if (occluder is PdfPathPaint path)
                    _sharedVectors.TryAdd(path, null);
            }
        }
    }

    internal PdfName? SharedVector(PdfPathPaint path) => _sharedVectors.ContainsKey(path) ? UseVector(VectorForm(path)) : null;

    private PdfReference VectorForm(PdfPathPaint path)
    {
        if (_sharedVectors[path] is { } existing)
            return existing;

        // The visible drawing and the coverage mask use the same path stream.
        var resources = new PdfPageResources(file);
        var form = new PdfDictionary(("Type", new PdfName("XObject")), ("Subtype", new PdfName("Form")),
            ("BBox", new PdfArray(0, 0, frame.Width, frame.Height)));
        var reference = file.AddPageContent(content => path.Write(content, frame.Height, resources), form);
        form.Add("Resources", resources.AsDictionary());
        _sharedVectors[path] = reference;
        return reference;
    }

    private PdfName UseVector(PdfReference reference)
    {
        if (!_vectorNames.TryGetValue(reference, out var name))
        {
            name = new PdfName(FormattableString.Invariant($"V{_vectorNames.Count + 1}"));
            _vectorNames.Add(reference, name);
        }
        return name;
    }

    internal PdfName UseImage(PdfImageData image)
    {
        var reference = file.UseImage(image);
        if (!_imageNames.TryGetValue(reference, out var name))
        {
            name = new PdfName(FormattableString.Invariant($"Im{_imageNames.Count + 1}"));
            _imageNames.Add(reference, name);
        }
        return name;
    }

    internal (PdfName Name, PdfFontResource Font) UseFont(TrueTypeFont face)
    {
        var font = file.UseFont(face);
        if (!_fontNames.TryGetValue(font.Reference, out var name))
        {
            name = new PdfName(FormattableString.Invariant($"F{_fontNames.Count + 1}"));
            _fontNames.Add(font.Reference, name);
        }
        return (name, font);
    }

    internal PdfName Opacity(double alpha) => GraphicsState(file.Opacity(alpha));

    internal PdfName ProtectedInk(PdfRectanglePaint rectangle, double pageHeight)
    {
        var left = PdfNumber.EmittedValue(rectangle.X);
        var bottom = PdfNumber.EmittedValue(PdfRectanglePaint.BottomY(pageHeight, rectangle.Y, rectangle.Height));
        var width = PdfNumber.EmittedValue(rectangle.Width);
        var height = PdfNumber.EmittedValue(rectangle.Height);
        var bounds = new PdfArray(left, bottom, left + width, bottom + height);
        var overlay = new PdfPageResources(file);
        var form = FormDictionary();
        var reference = file.AddPageContent(content =>
        {
            // Paint only the protected glyph's color inside the table rectangle.
            // The glyph itself lives in a mask, so it is absent from page text extraction.
            foreach (var protectedText in rectangle.ProtectedText)
            {
                var text = protectedText.Text;
                var maskResources = new PdfPageResources(file);
                var maskForm = FormDictionary();
                maskForm.Add("Group", TransparencyGroup());
                var group = file.AddPageContent(mask =>
                {
                    (text with { Red = 255, Green = 255, Blue = 255 }).Write(mask, pageHeight, maskResources);
                    foreach (var occluder in protectedText.Occluders)
                        BlackCoverage(occluder, mask, maskResources);
                }, maskForm);
                maskForm.Add("Resources", maskResources.AsDictionary());
                var mask = new PdfDictionary(("S", new PdfName("Luminosity")), ("G", group));
                var state = overlay.GraphicsState(file.Add(new PdfDictionary(("Type", new PdfName("ExtGState")), ("SMask", mask))));
                PdfPaint.Operation(content, "q");
                PdfPaint.Operation(content, "gs", state);
                PdfPaint.Operation(content, "rg", text.Red / 255.0, text.Green / 255.0, text.Blue / 255.0);
                PdfPaint.Operation(content, "re", left, bottom, width, height);
                PdfPaint.Operation(content, "f");
                PdfPaint.Operation(content, "Q");
            }
        }, form);
        form.Add("Resources", overlay.AsDictionary());
        var name = new PdfName(FormattableString.Invariant($"PI{_protectedInkNames.Count + 1}"));
        _protectedInkNames.Add(reference, name);
        return name;

        PdfDictionary FormDictionary() => new(("Type", new PdfName("XObject")), ("Subtype", new PdfName("Form")), ("BBox", bounds));

        void BlackCoverage(PdfPaint paint, Stream output, PdfPageResources resources)
        {
            PdfPaint? black = paint switch
            {
                PdfTextPaint text => text with { Red = 0, Green = 0, Blue = 0 },
                PdfRectanglePaint fill => fill with { Red = 0, Green = 0, Blue = 0, ProtectedText = default },
                _ => null
            };
            if (black is not null)
            {
                black.Write(output, pageHeight, resources);
                return;
            }
            var shape = AlphaCoverage(paint);
            var alpha = new PdfDictionary(("S", new PdfName("Alpha")), ("G", shape));
            var state = resources.GraphicsState(file.Add(new PdfDictionary(("Type", new PdfName("ExtGState")), ("SMask", alpha))));
            PdfPaint.Operation(output, "q");
            PdfPaint.Operation(output, "gs", state);
            PdfPaint.Operation(output, "g", 0);
            PdfPaint.Operation(output, "re", left, bottom, width, height);
            PdfPaint.Operation(output, "f");
            PdfPaint.Operation(output, "Q");
        }

        PdfReference AlphaCoverage(PdfPaint paint)
        {
            var resources = new PdfPageResources(file);
            var form = FormDictionary();
            form.Add("Group", TransparencyGroup());
            var shape = file.AddPageContent(content =>
            {
                if (paint is PdfPathPaint path)
                    PdfPaint.Operation(content, "Do", resources.UseVector(VectorForm(path)));
                else
                    paint.Write(content, pageHeight, resources);
            }, form);
            form.Add("Resources", resources.AsDictionary());
            return shape;
        }
    }

    private static PdfDictionary TransparencyGroup() =>
        new(("S", new PdfName("Transparency")), ("I", true), ("CS", new PdfName("DeviceGray")));

    private PdfName GraphicsState(PdfReference reference)
    {
        if (_opacityNames.TryGetValue(reference, out var name))
            return name;

        name = new PdfName(FormattableString.Invariant($"GS{_opacityNames.Count + 1}"));
        _opacityNames.Add(reference, name);
        return name;
    }

    internal PdfDictionary AsDictionary()
    {
        var result = new PdfDictionary();
        if (_fontNames.Count != 0)
        {
            var fonts = new PdfDictionary();
            foreach (var (reference, name) in _fontNames)
                fonts.Add(name.Value, reference);
            result.Add("Font", fonts);
        }
        if (_opacityNames.Count != 0)
        {
            var states = new PdfDictionary();
            foreach (var (reference, name) in _opacityNames)
                states.Add(name.Value, reference);
            result.Add("ExtGState", states);
        }
        if (_imageNames.Count != 0 || _protectedInkNames.Count != 0 || _vectorNames.Count != 0)
        {
            var xobjects = new PdfDictionary();
            foreach (var (reference, name) in _imageNames)
                xobjects.Add(name.Value, reference);
            foreach (var (reference, name) in _protectedInkNames)
                xobjects.Add(name.Value, reference);
            foreach (var (reference, name) in _vectorNames)
                xobjects.Add(name.Value, reference);
            result.Add("XObject", xobjects);
        }
        return result;
    }
}
