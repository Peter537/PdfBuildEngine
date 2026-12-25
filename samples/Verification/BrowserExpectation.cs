using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PdfBuildEngine;
using PdfBuildEngine.Tests;
using static PdfBuildEngine.Tests.PdfInspector;

namespace PdfBuildEngine.Verification;

internal sealed record VerificationPoint(int Page, double X, double Y);

internal sealed record VerificationProbe(string? Fault = null, string? FirstAmount = null, string? SecondAmount = null,
    string? ExactText = null, string? CellLanguage = null, string? LinkTarget = null, PdfBox? Ink = null,
    VerificationPoint? LinkPoint = null, VerificationPoint? BookmarkPoint = null,
    string? PageText = null, int TextPage = 1, PdfBox? ClearArea = null, double? LinkRight = null,
    string? LinkId = null, VerificationPoint? ChangedLinkPoint = null, VerificationPoint? ClipTextOrigin = null,
    VerificationScaleMark? ScaleMark = null, VerificationQuad? Quad = null,
    VerificationContrast? Contrast = null);
internal sealed record VerificationScaleMark(int Page, PdfBox Search);
internal sealed record VerificationQuad(int Page, string Label, double[] Rect, double[] Points);
internal sealed record VerificationContrast(int Page, PdfBox Crop, VerificationPoint TextOrigin);

internal sealed record AuthoredPage(double Width, double Height, string? Text, string? Label = null,
    double[]? Baselines = null, PdfBox? Mark = null, bool? HasInk = null);

internal sealed record RasterSample(int Page, double X, double Y, PdfColor Color, byte Tolerance = 2);
internal sealed record RasterInkRegion(int Page, PdfBox Bounds, bool HasInk = true);

internal static partial class BrowserExpectation
{
    internal const double QuadFaultExtension = 20;
    private sealed record Point(int Page, double X, double Y);
    private sealed record Outline(int Depth, string Title, Point Target);
    private sealed record Link(int Page, string Label, PdfBox Placement, Point? Target, string? TargetMarker,
        string? Uri, string? LandingMarker = null);
    private sealed record Page(double Width, double Height, string[] SourceMarkers, string[] ExtractionMarkers,
        string? Label, bool HasInk, string? TextSequence, PdfBox? Mark);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static IEnumerable<PdfBlock> SourceBlocks(PdfDocument document) => document.Pages.SelectMany(page =>
        Flatten(page.Content.Select(placement => placement.Block).Concat(page.Flow is null ? [] : page.Flow.Content), page.ReadingOrder));

    internal static int VerifySourcePlacements(PdfDocument document, PdfLayoutResult layout)
    {
        var present = layout.Items.Select(item => item.ElementId).ToHashSet(StringComparer.Ordinal);
        var required = SourceBlocks(document).Where(block => block switch
        {
            PdfParagraph paragraph => paragraph.Runs.Any(run => !string.IsNullOrWhiteSpace(run.Text)),
            PdfList list => !list.Items.IsEmpty,
            PdfHeading or PdfLink or PdfTable or PdfFigure or PdfImage or PdfArtifact or PdfChart => true,
            _ => false
        }).ToArray();
        foreach (var block in required)
            Require(present.Contains(block.Id), $"An authored block has no placed fragment: {block.Id}");
        return required.Length;
    }

    internal static int VerifyExistingPlacements(string path, PdfDocument document, PdfLayoutResult layout,
        PdfEngine engine, VerificationProbe? probe = null)
    {
        var bytes = File.ReadAllBytes(path);
        var pdf = new PdfInspector(bytes);
        Require(layout.Diagnostics.IsEmpty && layout.Pages.Length == pdf.Pages.Length,
            "The authored source placement replay differs from the existing PDF.");
        using var replay = new MemoryStream();
        Require(engine.Render(document, replay).Succeeded &&
                ApplyControl(replay.ToArray(), probe).AsSpan().SequenceEqual(bytes),
            "The existing PDF differs from the deterministic source replay.");
        var placements = VerifySourcePlacements(document, layout);
        return placements;
    }

    internal static byte[] ApplyControl(byte[] bytes, VerificationProbe? probe) => probe?.Fault switch
    {
        "clip" => AddClipControl(bytes, probe?.ClipTextOrigin),
        "precision" => ChangeAnnotation(bytes, destination: true),
        "hit-area" => ChangeAnnotation(bytes, destination: false),
        "quad" => ChangeQuad(bytes, probe.Quad!),
        "header-contrast" => HideHeaderPaint(bytes, probe.Contrast!.TextOrigin),
        _ => bytes
    };

    private static byte[] HideHeaderPaint(byte[] bytes, VerificationPoint origin)
    {
        var pdf = new PdfInspector(bytes);
        var contents = pdf.Pages[origin.Page - 1]["Contents"];
        Require(!Dictionary(pdf.Resolve(contents)).ContainsKey("Filter"), "The header control requires an uncompressed stream.");
        var stream = pdf.EncodedPayload(contents);
        var streamOffset = bytes.AsSpan().IndexOf(stream);
        Require(streamOffset >= 0 && bytes.AsSpan(streamOffset + stream.Length).IndexOf(stream) < 0,
            "The repeated header stream must occur once.");
        var matrix = Encoding.ASCII.GetBytes(FormattableString.Invariant($"1 0 0 1 {origin.X:0.######} {origin.Y:0.######} Tm\n"));
        var anchor = stream.AsSpan().IndexOf(matrix);
        Require(anchor >= 0 && stream.AsSpan(anchor + matrix.Length).IndexOf(matrix) < 0,
            "The repeated title must have one authored origin.");
        var block = stream.AsSpan(0, anchor).LastIndexOf("BT\n"u8);
        ReadOnlySpan<byte> color = "1 1 1 rg\n"u8;
        var colorOffset = block - color.Length;
        Require(colorOffset >= 0 && stream.AsSpan(colorOffset, color.Length).SequenceEqual(color) &&
                stream.AsSpan(block, anchor - block).IndexOf("ET\n"u8) < 0,
            "The repeated title must start with white text in one paint packet.");
        var changed = (byte[])bytes.Clone();
        "0 0 0 rg\n"u8.CopyTo(changed.AsSpan(streamOffset + colorOffset));
        return changed;
    }

    private static byte[] ChangeAnnotation(byte[] bytes, bool destination)
    {
        var pdf = new PdfInspector(bytes);
        var annotation = Dictionary(pdf.Resolve(Array(pdf.Pages.Single()["Annots"]).Single()));
        string before, after;
        if (destination)
        {
            var action = Dictionary(annotation["A"]);
            var point = Array(action["D"]);
            var page = Reference(point[0]).Id;
            Require(Number(point[2]) == 0.000001, "The coordinate control must start at one emitted unit.");
            var y = Number(point[3]).ToString("0.######", CultureInfo.InvariantCulture);
            before = $"/D [ {page} 0 R /XYZ 0.000001 {y} 0 ]";
            after = $"/D [ {page} 0 R /XYZ 0.000002 {y} 0 ]";
        }
        else
        {
            var box = Array(annotation["Rect"]).Select(Number)
                .Select(value => value.ToString("0.######", CultureInfo.InvariantCulture)).ToArray();
            before = "/Rect [ " + string.Join(' ', box) + " ]";
            Require(box[2].Length >= 3, "The right edge must leave space for the widened operand.");
            box[2] = "196".PadRight(box[2].Length);
            after = "/Rect [ " + string.Join(' ', box) + " ]";
        }
        return ReplaceOperandOnce(bytes, before, after);
    }

    private static byte[] ChangeQuad(byte[] bytes, VerificationQuad witness)
    {
        var pdf = new PdfInspector(bytes);
        var annotation = Array(pdf.Pages[witness.Page - 1]["Annots"])
            .Select(reference => Dictionary(pdf.Resolve(reference)))
            .Single(candidate => Decode(candidate["Contents"]) == witness.Label);
        var original = Array(annotation["QuadPoints"]).Select(Number).ToArray();
        Require(original.SequenceEqual(witness.Points) &&
            Array(annotation["Rect"]).Select(Number).SequenceEqual(witness.Rect),
            "The original wrapped link hit area differs from the authored points.");
        var widened = (double[])original.Clone();
        widened[2] += QuadFaultExtension;
        widened[4] += QuadFaultExtension;
        return ReplaceOperandOnce(bytes, Operands(original), Operands(widened));

        static string Operands(double[] points) => "/QuadPoints [ " + string.Join(' ',
            points.Select(value => value.ToString("0.######", CultureInfo.InvariantCulture))) + " ]";
    }

    private static byte[] ReplaceOperandOnce(byte[] bytes, string before, string after)
    {
        var source = Encoding.ASCII.GetBytes(before);
        var index = bytes.AsSpan().IndexOf(source);
        Require(index >= 0 && before.Length == after.Length &&
                bytes.AsSpan(index + source.Length).IndexOf(source) < 0,
            "The calibration annotation operand must occur once at the original length.");
        var changed = (byte[])bytes.Clone();
        Encoding.ASCII.GetBytes(after).CopyTo(changed.AsSpan(index));
        return changed;
    }

    private static byte[] AddClipControl(byte[] bytes, VerificationPoint? origin)
    {
        var pdf = new PdfInspector(bytes);
        var page = origin is null ? pdf.Pages.Single() : pdf.Pages[origin.Page - 1];
        var contents = page["Contents"];
        var payload = pdf.EncodedPayload(contents);
        Require(!Dictionary(pdf.Resolve(contents)).ContainsKey("Filter"), "The calibration stream must be uncompressed.");
        var text = Encoding.Latin1.GetString(bytes);
        const string xrefMarker = "\nstartxref\n";
        var footer = text.LastIndexOf(xrefMarker, StringComparison.Ordinal);
        var trailerOffset = footer + xrefMarker.Length;
        var trailerEnd = text.IndexOf('\n', trailerOffset);
        var xref = int.Parse(text.AsSpan(trailerOffset, trailerEnd - trailerOffset), CultureInfo.InvariantCulture);
        var entriesStart = text.IndexOf('\n', xref + "xref\n".Length) + 1;
        int ObjectOffset(int id) => int.Parse(text.AsSpan(entriesStart + id * 20, 10), CultureInfo.InvariantCulture);
        var streamObject = ObjectOffset(Reference(contents).Id);
        var streamStart = text.IndexOf("\nstream\n", streamObject, StringComparison.Ordinal) + "\nstream\n".Length;
        Require(bytes.AsSpan(streamStart, payload.Length).SequenceEqual(payload), "The recorded calibration stream differs.");
        const string clip = "0 0 1 1 re\nW\nn\n";
        var insertion = streamStart + TextOffset();
        var oldLength = payload.Length.ToString(CultureInfo.InvariantCulture);
        var newLength = (payload.Length + clip.Length).ToString(CultureInfo.InvariantCulture);
        var lengthStart = text.IndexOf("/Length " + oldLength + " >>", streamObject, StringComparison.Ordinal) + "/Length ".Length;
        Require(lengthStart >= streamObject && lengthStart < streamStart, "The calibration stream length is missing.");
        var shift = clip.Length + newLength.Length - oldLength.Length;
        var patched = new StringBuilder();
        patched.Append(text.AsSpan(0, lengthStart)).Append(newLength)
            .Append(text.AsSpan(lengthStart + oldLength.Length, insertion - lengthStart - oldLength.Length))
            .Append(clip).Append(text.AsSpan(insertion, entriesStart + 20 - insertion));
        var count = (int)Number(pdf.Trailer["Size"]);
        for (var id = 1; id < count; id++)
        {
            var oldOffset = ObjectOffset(id);
            patched.Append((oldOffset < streamStart ? oldOffset : oldOffset + shift).ToString("D10", CultureInfo.InvariantCulture))
                .Append(" 00000 n \n");
        }
        patched.Append(text.AsSpan(entriesStart + count * 20, trailerOffset - entriesStart - count * 20))
            .Append((xref + shift).ToString(CultureInfo.InvariantCulture)).Append(text.AsSpan(trailerEnd));
        return Encoding.Latin1.GetBytes(patched.ToString());

        int TextOffset()
        {
            if (origin is { } point)
            {
                var matrix = Encoding.ASCII.GetBytes(FormattableString.Invariant($"1 0 0 1 {point.X:0.######} {point.Y:0.######} Tm\n"));
                var anchor = payload.AsSpan().IndexOf(matrix);
                Require(anchor >= 0 && payload.AsSpan(anchor + matrix.Length).IndexOf(matrix) < 0,
                    "The clipping control must match one authored text origin.");
                var start = payload.AsSpan(0, anchor).LastIndexOf("BT\n"u8);
                Require(start >= 0 && payload.AsSpan(start, anchor - start).IndexOf("ET\n"u8) < 0,
                    "The clipping control must stay within one paint packet.");
                return start;
            }
            var color = new[] { 103 / 255d, 101 / 255d, 43 / 255d };
            var ink = pdf.Operations(0).Single(operation => operation.Name == "rg" &&
                operation.Operands.Select(Number).Zip(color).All(pair => Near(pair.First, pair.Second)));
            var colorLine = Encoding.ASCII.GetBytes(string.Join(' ',
                ink.Operands.Select(value => Number(value).ToString("0.######", CultureInfo.InvariantCulture))) + " rg\nBT\n");
            var offset = payload.AsSpan().IndexOf(colorLine);
            Require(offset >= 0 && payload.AsSpan(offset + colorLine.Length).IndexOf(colorLine) < 0,
                "The clipping control must follow one unique text color.");
            return offset + colorLine.Length - "BT\n".Length;
        }
    }

    internal static async Task Write(string directory, string id, string filename, byte[] bytes, PdfDocument document,
        PdfLayoutResult layout, VerificationProbe? probe = null, PdfInspector? inspection = null,
        ImmutableArray<AuthoredPage> authoredPages = default, IReadOnlyDictionary<int, List<string>>? tableRows = null,
        ImmutableArray<RasterSample> rasterSamples = default,
        IReadOnlyDictionary<string, VerificationPoint>? navigationWitnesses = null,
        ImmutableArray<RasterInkRegion> inkRegions = default)
    {
        var pdf = inspection ?? new PdfInspector(bytes);
        var items = layout.Items.ToLookup(item => item.ElementId);
        VerifySourcePlacements(document, layout);
        var blocks = SourceBlocks(document).ToArray();
        var definitions = blocks.ToDictionary(block => block.Id);
        PdfLayoutItem First(string id) => items[id].OrderBy(item => item.PageIndex).ThenBy(item => item.DrawingOrder).First();
        Point Target(string id, bool bookmark = false)
        {
            if (navigationWitnesses is not null)
            {
                Require(navigationWitnesses.TryGetValue(id, out var witness), "A legacy navigation target lacks its authored point: " + id);
                return new(witness!.Page, witness.X, witness.Y);
            }
            VerificationPoint? authored = null;
            if (authored is null && probe?.LinkTarget == id)
                authored = bookmark ? probe.BookmarkPoint : probe.LinkPoint;
            if (authored is not null)
                return new(authored.Page, authored.X, authored.Y);
            var item = First(id);
            var padding = bookmark ? item.Style.Padding!.Value : default;
            return new(item.PageIndex + 1, Emitted(item.Bounds.X + padding.Left),
                Emitted(layout.Pages[item.PageIndex].Height.Points - (item.Bounds.Y + padding.Top)));
        }
        static double Emitted(double value) => double.Parse(value.ToString("F6", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

        var levels = new Stack<int>();
        var outlines = new List<Outline>();
        foreach (var heading in blocks.OfType<PdfHeading>().Where(heading => !string.IsNullOrWhiteSpace(heading.Text)))
        {
            while (levels.TryPeek(out var level) && level >= heading.Level)
                levels.Pop();
            levels.Push(heading.Level);
            outlines.Add(new(levels.Count, string.Join(' ', heading.Text.Split((char[]?)null,
                StringSplitOptions.RemoveEmptyEntries)), Target(heading.Id, bookmark: true)));
        }
        var links = blocks.OfType<PdfLink>().Select(link =>
        {
            var placement = First(link.Id);
            var destination = probe?.LinkTarget is { } target && (probe.LinkId is null || probe.LinkId == link.Id)
                ? target : link.Destination;
            var marker = link.IsExternal ? null : definitions[destination] switch
            {
                PdfTable table => Compact(navigationWitnesses is null ? string.Concat(table.Headers) : table.Headers[0]),
                PdfHeading heading => Compact(heading.Text),
                _ => null
            };
            var landingMarker = link.IsExternal ? null : definitions[destination] switch
            {
                PdfTable table => table.Headers.FirstOrDefault(header => !string.IsNullOrWhiteSpace(header)),
                PdfHeading heading => heading.Text,
                _ => null
            };
            return new Link(placement.PageIndex + 1, link.Text, placement.Bounds,
                link.IsExternal ? null : Target(destination), marker,
                link.IsExternal ? new Uri(link.Destination).AbsoluteUri : null, landingMarker);
        }).ToArray();

        var injectedDestination = probe?.ChangedLinkPoint is { } changed ? new Point(changed.Page, changed.X, changed.Y) : probe?.Fault switch
        {
            "destination" => new Point(1, 36, 692),
            "precision" => new Point(1, 0.000002, 636),
            _ => null
        };
        var changedLinkLabel = probe?.LinkId is { } changedId
            ? blocks.OfType<PdfLink>().Single(link => link.Id == changedId).Text : "Second Entry";
        VerifyDestinations(pdf, outlines, links, injectedDestination, changedLinkLabel);
        var text = ReadText(pdf);
        var independentChecks = probe is null ? null : VerifyControl(pdf, text, probe);
        var labels = ReadLabels(pdf);
        if (!authoredPages.IsDefault)
            Require(authoredPages.Length == pdf.Pages.Length, "The physical page count differs from the authored count.");
        var sourceLabels = document.Pages.Where(page => page.Label is not null).Select(page => page.Label);
        Require(sourceLabels.SequenceEqual(ReadCustomLabels(pdf)), "The emitted custom labels differ from the source.");
        if (labels is not null && document.Pages.All(page => page.Flow is null))
            Require(document.Pages.Select((page, index) => page.Label ?? FormattableString.Invariant($"{index + 1}"))
                .SequenceEqual(labels), "A fixed page label differs from its source position.");
        var sourceMarkers = Enumerable.Range(0, text.Length).Select(_ => new HashSet<string>(StringComparer.Ordinal)).ToArray();
        if (tableRows is not null)
            foreach (var (page, rows) in tableRows)
                sourceMarkers[page].UnionWith(rows.Select(Compact));
        foreach (var block in blocks)
        {
            var fragments = items[block.Id].Select(item => item.PageIndex).Distinct().Order().ToArray();
            if (fragments.Length == 0)
                continue;
            switch (block)
            {
                case PdfTable table:
                    var header = Compact(string.Concat(table.Headers));
                    foreach (var page in fragments)
                        if (header.Length != 0)
                            sourceMarkers[page].Add(header);
                    break;
                // A source excerpt can cross a page boundary. The authored sequence checks every page of this text.
                case PdfParagraph when fragments.Length > 1 && !authoredPages.IsDefault:
                    break;
                case PdfParagraph paragraph:
                    var markers = Markers(Compact(string.Concat(paragraph.Runs.Select(run => run.Text))));
                    if (markers.Length != 0)
                    {
                        sourceMarkers[fragments[0]].Add(markers[0]);
                        sourceMarkers[fragments[^1]].Add(markers[^1]);
                    }
                    break;
                case PdfHeading heading when Compact(heading.Text) is { Length: > 0 } title:
                    sourceMarkers[fragments[0]].Add(title);
                    break;
                case PdfLink link when Compact(link.Text) is { Length: > 0 } label:
                    sourceMarkers[fragments[0]].Add(label);
                    break;
            }
        }
        var pictured = layout.Items.Where(item => item.Bounds.Width > 2 && item.Bounds.Height > 2 &&
            definitions[item.ElementId] is PdfArtifact or PdfFigure or PdfImage or PdfChart)
            .Select(item => item.PageIndex).ToHashSet();
        if (!inkRegions.IsDefaultOrEmpty)
            pictured.UnionWith(inkRegions.Where(region => region.HasInk).Select(region => region.Page - 1));
        var pages = layout.Pages.Select((size, index) =>
        {
            var extracted = Compact(text[index]);
            foreach (var marker in sourceMarkers[index])
                Require(extracted.Contains(marker, StringComparison.Ordinal), $"Authored text is missing on page {index + 1}: {marker}");
            var authored = authoredPages.IsDefault ? null : authoredPages[index];
            return new Page(authored?.Width ?? size.Width.Points, authored?.Height ?? size.Height.Points,
                [.. sourceMarkers[index]], Markers(extracted), authored is null ? labels?[index] : authored.Label,
                authored?.HasInk ?? (extracted.Length != 0 || pictured.Contains(index)),
                authored?.Text is { } sequence ? Compact(sequence) : null, authored?.Mark);
        }).ToArray();
        for (var i = 0; i < pages.Length; i++)
        {
            var box = Array(pdf.Pages[i]["MediaBox"]).Select(Number).ToArray();
            var size = layout.Pages[i];
            Require(Near(box[0], 0) && Near(box[1], 0) &&
                Near(box[2], size.Width.Points) && Near(box[3], size.Height.Points), "The emitted page box differs from the layout.");
            if (authoredPages.IsDefault)
                continue;
            var authored = authoredPages[i];
            Require(Math.Abs(box[2] - authored.Width) < 0.0000005 && Math.Abs(box[3] - authored.Height) < 0.0000005,
                $"The emitted box differs from the authored dimensions on page {i + 1}.");
            Require((authored.Text is null || text[i] == authored.Text) && labels?[i] == authored.Label,
                $"The decoded text sequence or label differs from the authored page {i + 1}.");
            if (authored.Baselines is { } baselines)
            {
                var actual = pdf.Operations(i).Where(operation => operation.Name == "Tm")
                    .Select(operation => Number(operation.Operands[5])).Distinct().ToArray();
                Require(actual.Length == baselines.Length && actual.Zip(baselines).All(pair => Near(pair.First, pair.Second)),
                    $"Text baselines differ from the authored positions on page {i + 1}.");
            }
            if (authored.Mark is { } mark)
            {
                var ops = pdf.Operations(i);
                var transforms = ops.Where(op => op.Name == "cm").Select(op => op.Operands.Select(Number).ToArray()).ToArray();
                var vertices = ops.Where(op => op.Name is "m" or "l").SelectMany(op => op.Operands.Select(Number));
                Require(transforms.Length == 2 && transforms[0].SequenceEqual(new[] { 1, 0, 0, -1, 0, authored.Height }) &&
                    transforms[1].SequenceEqual(new[] { 1, 0, 0, 1, mark.X, mark.Y }) &&
                    vertices.SequenceEqual(new[] { 0, 0, mark.Width, 0, mark.Width, mark.Height, 0, mark.Height }),
                    $"The registration mark differs from its authored position on page {i + 1}.");
            }
        }

        var expectation = new
        {
            Id = id, File = filename, Version = pdf.Header[5..], Bytes = bytes.Length,
            Identity = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
            Pages = pages, Outlines = outlines, Links = links, Probe = probe,
            AnchoredNavigation = navigationWitnesses is not null,
            RasterSamples = rasterSamples.IsDefaultOrEmpty ? null : rasterSamples.ToArray(),
            InkRegions = inkRegions.IsDefaultOrEmpty ? null : inkRegions.ToArray(),
            IndependentChecks = independentChecks
        };
        var path = Path.Combine(directory, filename + ".json");
        var pending = path + ".tmp";
        var ownsStaging = false;
        try
        {
            await using (var stream = File.Open(pending, FileMode.CreateNew))
            {
                ownsStaging = true;
                await JsonSerializer.SerializeAsync(stream, expectation, Json);
            }
            File.Move(pending, path);
            ownsStaging = false;
        }
        finally
        {
            if (ownsStaging)
                File.Delete(pending);
        }
    }

    private static void VerifyDestinations(PdfInspector pdf, List<Outline> outlines, Link[] links,
        Point? injectedDestination, string changedLinkLabel)
    {
        var ids = Array(Dictionary(pdf.Resolve(pdf.Catalog["Pages"]))["Kids"])
            .Select((reference, index) => (Reference(reference).Id, Page: index + 1)).ToDictionary();
        Point ReadPoint(object value)
        {
            var members = Array(value);
            Require(members.Count == 5 && members[1] is "/XYZ" && Number(members[4]) == 0, "Invalid destination operands.");
            return new(ids[Reference(members[0]).Id], Number(members[2]), Number(members[3]));
        }
        var visited = new HashSet<Ref>();
        IEnumerable<Outline> ReadOutlines(Ref parentRef, int depth)
        {
            var parent = Dictionary(pdf.Resolve(parentRef));
            var count = 0;
            Ref? previous = null;
            for (var next = parent.GetValueOrDefault("First"); next is not null;)
            {
                var reference = Reference(next);
                Require(visited.Add(reference), "A bookmark object repeats in the tree.");
                var item = Dictionary(pdf.Resolve(reference));
                Require(Equals(item.GetValueOrDefault("Parent"), parentRef) &&
                    Equals(item.GetValueOrDefault("Prev"), previous), "Bookmark parent or previous sibling differs.");
                yield return new(depth, Decode(item["Title"]), ReadPoint(item["Dest"]));
                count++;
                foreach (var child in ReadOutlines(reference, depth + 1))
                {
                    count++;
                    yield return child;
                }
                previous = reference;
                next = item.GetValueOrDefault("Next");
            }
            Require(Equals(parent.GetValueOrDefault("Last"), previous) &&
                (count == 0 ? !parent.ContainsKey("Count") : parent.TryGetValue("Count", out var descendants) && Number(descendants) == count),
                "Bookmark last sibling or descendant count differs.");
        }

        var emitted = pdf.Catalog.TryGetValue("Outlines", out var root)
            ? ReadOutlines(Reference(root), 1).ToArray() : [];
        Require(emitted.Length == outlines.Count, "Bookmark count differs from the source.");
        foreach (var (actual, expected) in emitted.Zip(outlines))
            Require(actual.Depth == expected.Depth && actual.Title == expected.Title &&
                Match(actual.Target, expected.Target), "A bookmark differs from the source heading.");

        var remaining = links.ToList();
        var unmatched = 0;
        for (var i = 0; i < pdf.Pages.Length; i++)
        {
            if (!pdf.Pages[i].TryGetValue("Annots", out var annotations))
                continue;
            foreach (var reference in Array(annotations))
            {
                var annotation = Dictionary(pdf.Resolve(reference));
                var action = Dictionary(annotation["A"]);
                var label = Decode(annotation["Contents"]);
                var target = action["S"] is "/GoTo" ? ReadPoint(action["D"]) : null;
                var uri = action["S"] is "/URI" ? Decode(action["URI"]) : null;
                var index = remaining.FindIndex(link => link.Page == i + 1 && link.Label == label &&
                    link.Uri == uri && Match(link.Target, target));
                if (index >= 0)
                    remaining.RemoveAt(index);
                else
                {
                    Require(label == changedLinkLabel && target == injectedDestination,
                        "A link does not have the authored calibration fault.");
                    unmatched++;
                }
            }
        }
        var expectedUnmatched = injectedDestination is null ? 0 : 1;
        Require(remaining.Count == expectedUnmatched && unmatched == expectedUnmatched, "Internal or HTTPS link differs from the source.");
    }

    internal static string[] ReadText(PdfInspector pdf, Action<int, int, string>? observeMarkedText = null)
    {
        var maps = new Dictionary<Ref, Dictionary<ushort, string>>();
        var pages = new string[pdf.Pages.Length];
        for (var index = 0; index < pages.Length; index++)
        {
            var resources = Dictionary(pdf.Pages[index]["Resources"]);
            if (!resources.TryGetValue("Font", out var faces))
            {
                pages[index] = "";
                continue;
            }
            var fonts = Dictionary(faces).ToDictionary(pair => "/" + pair.Key, pair =>
            {
                var reference = Reference(pair.Value);
                if (!maps.TryGetValue(reference, out var mapping))
                {
                    var font = Dictionary(pdf.Resolve(reference));
                    var cmap = Encoding.ASCII.GetString(pdf.Payload(font["ToUnicode"]));
                    mapping = MappingEntries().Matches(cmap).Where(match => match.Groups[1].Value != "0000")
                        .ToDictionary(match => Convert.ToUInt16(match.Groups[1].Value, 16),
                            match => Encoding.BigEndianUnicode.GetString(Convert.FromHexString(match.Groups[2].Value)));
                    maps.Add(reference, mapping);
                }
                return mapping;
            });
            Dictionary<ushort, string>? active = null;
            var text = new StringBuilder();
            var mark = -1;
            foreach (var (name, operands) in pdf.Operations(index))
            {
                if (name == "Tf")
                    active = fonts[(string)operands[0]];
                if (observeMarkedText is not null)
                {
                    if (name == "BDC" && operands[0] is not "/Artifact")
                        mark = (int)Number(Dictionary(operands[1])["MCID"]);
                    else if (name == "EMC")
                        mark = -1;
                }
                if (name == "Tj")
                {
                    var start = text.Length;
                    var codes = (byte[])operands[0];
                    for (var offset = 0; offset < codes.Length; offset += 2)
                        text.Append(active![BinaryPrimitives.ReadUInt16BigEndian(codes.AsSpan(offset))]);
                    if (mark >= 0)
                        observeMarkedText!(index, mark, text.ToString(start, text.Length - start));
                }
            }
            pages[index] = text.ToString();
        }
        return pages;
    }

    private sealed record ControlResult(string Id, bool Passed);

    private static ControlResult[] VerifyControl(PdfInspector pdf, string[] text, VerificationProbe probe)
    {
        var checks = new List<ControlResult>();
        var joined = string.Concat(text);
        if (probe.FirstAmount is { } first && probe.SecondAmount is { } second)
        {
            var at = joined.IndexOf(first, StringComparison.Ordinal);
            Record("amount-order", at >= 0 && joined.IndexOf(second, StringComparison.Ordinal) > at, "record");
        }
        if (probe.ExactText is { } exact)
            Record("exact-unicode", joined.Contains(exact, StringComparison.Ordinal), "unicode");
        if (probe.PageText is { } pageText)
            Record("page-text", text[probe.TextPage - 1].Contains(pageText, StringComparison.Ordinal),
                probe.Fault is "locale-text" or "valve-record" or "valve-row-order" ? probe.Fault
                    : probe.TextPage == 1 ? "signed-text" : "middle-text");
        if (probe.LinkRight is { } right)
        {
            var annotations = Array(pdf.Pages[0]["Annots"]);
            var annotation = Dictionary(pdf.Resolve(annotations.Single()));
            Record("hit-area", Number(Array(annotation["Rect"])[2]) == right, "hit-area");
        }
        var root = Dictionary(pdf.Resolve(pdf.Catalog["StructTreeRoot"]));
        bool HasCellLanguage(Dictionary<string, object> node)
        {
            if (node.GetValueOrDefault("S") is "/TD" && node.TryGetValue("Lang", out var value) && Decode(value) == probe.CellLanguage)
                return true;
            return node.GetValueOrDefault("K") is List<object> children &&
                children.OfType<Ref>().Any(child => HasCellLanguage(Dictionary(pdf.Resolve(child))));
        }
        if (probe.CellLanguage is not null)
            Record("cell-language", HasCellLanguage(root), "language");
        return checks.ToArray();

        void Record(string id, bool observed, string fault)
        {
            Require(observed == (probe.Fault != fault), $"The {id} control did not calibrate.");
            checks.Add(new(id, observed));
        }
    }

    private static string[]? ReadLabels(PdfInspector pdf)
    {
        if (!pdf.Catalog.TryGetValue("PageLabels", out var labels))
            return null;
        var definitions = Array(Dictionary(labels)["Nums"]);
        var result = new string[pdf.Pages.Length];
        for (var i = 0; i < definitions.Count; i += 2)
        {
            var start = (int)Number(definitions[i]);
            var end = i + 2 < definitions.Count ? (int)Number(definitions[i + 2]) : result.Length;
            var value = Dictionary(definitions[i + 1]);
            for (var page = start; page < end; page++)
                result[page] = value.TryGetValue("P", out var literal) ? Decode(literal)
                    : FormattableString.Invariant($"{page - start + Number(value["St"])}");
        }
        return result;
    }

    private static IEnumerable<string> ReadCustomLabels(PdfInspector pdf)
    {
        if (!pdf.Catalog.TryGetValue("PageLabels", out var labels))
            yield break;
        foreach (var definition in Array(Dictionary(labels)["Nums"]).OfType<Dictionary<string, object>>())
            if (definition.TryGetValue("P", out var prefix))
                yield return Decode(prefix);
    }

    private static string Compact(string text) => new(text.Normalize(NormalizationForm.FormKC).Where(char.IsLetterOrDigit).ToArray());

    private static string[] Markers(string clean)
    {
        if (clean.Length <= 18)
            return clean.Length == 0 ? [] : [clean];
        return [clean[..12], clean.Substring((clean.Length - 12) / 2, 12), clean[^12..]];
    }

    private static IEnumerable<PdfBlock> Flatten(IEnumerable<PdfBlock> blocks, ImmutableArray<string> order)
    {
        if (!order.IsDefault)
        {
            var byId = blocks.ToDictionary(block => block.Id);
            var semantic = order.ToHashSet(StringComparer.Ordinal);
            blocks = order.Select(id => byId[id]).Concat(byId.Values.Where(block => !semantic.Contains(block.Id)));
        }
        foreach (var block in blocks)
        {
            yield return block;
            var children = block switch
            {
                PdfSection section => Flatten(section.Children.Select(placement => placement.Block), section.ReadingOrder),
                PdfStack stack => Flatten(stack.Content, stack.ReadingOrder),
                PdfRow row => Flatten(row.Cells.Select(cell => cell.Content), default),
                _ => []
            };
            foreach (var child in children)
                yield return child;
        }
    }

    internal static string Decode(object value)
    {
        var bytes = (byte[])value;
        return bytes.AsSpan().StartsWith(new byte[] { 0xfe, 0xff })
            ? Encoding.BigEndianUnicode.GetString(bytes.AsSpan(2)) : Encoding.ASCII.GetString(bytes);
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= 0.000001;
    private static bool Match(Point? a, Point? b) => a == b;

    private static void Require(bool valid, string message)
    {
        if (!valid)
            throw new InvalidDataException(message);
    }

    [GeneratedRegex(@"(?m)^<([0-9A-F]{4})> <([0-9A-F]+)>$")]
    private static partial Regex MappingEntries();
}
