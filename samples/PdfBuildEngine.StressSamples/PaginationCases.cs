using System.Collections.Immutable;
using PdfBuildEngine;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static readonly PdfTheme PaginationTheme = new()
    {
        Defaults = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0 }
    };

    internal static IEnumerable<StressCase> CreatePaginationCases(bool hasProofFonts)
    {
        foreach (var count in new[] { 1, 2, 9, 10, 11, 99, 100, 101, 999, 1000, 1001, 1023, 1024, 1025 })
        {
            var result = NaturalPagination(FormattableString.Invariant($"pagination-{count:0000}"), 110,
                Enumerable.Repeat(4, count).ToArray(), "F{page}/{pages}", "body");
            if (count == 1025)
            {
                yield return result with { Id = "pagination-default-cap", MinimumPages = 1, ExpectedDiagnostic = "LAY002",
                    AuthoredPages = default };
                result = result with { Limits = new PdfLimits { MaxPages = 1025 } };
            }
            yield return result;
        }

        // With the authored fixture font at 10 pt, the folio is 52.5 pt until p. 10 and 57.5 pt after.
        yield return NaturalPagination("pagination-wrapping-folio", 76, [4, 4, 4, 4, 4, 4, 4, 4, 4, 2, 2],
            "Page {page} of {pages}", "pagination-metrics");

        yield return PhysicalSizes();
        yield return PhysicalLimitEndpoints();
        yield return MixedContinuations();
        foreach (var (axis, width) in new[] { ("width", true), ("height", false) })
        {
            foreach (var (bound, outside) in new[] { ("min", .0000009), ("max", 14400.000001) })
            {
                var size = width ? Size(outside, 72) : Size(72, outside);
                yield return new($"pagination-{axis}-{bound}-reject", "A physical box outside the supported range.",
                    Document("Outside page geometry", new PdfPage(size, [])), ExpectedDiagnostic: "LAY004");
            }
        }

        foreach (var (position, delta) in new[] { ("below", -.000001), ("exact", 0), ("above", .000001) })
        {
            var headings = new[] { Heading("lead", "LEAD"), Heading("sub", "SECTION", 2) }
                .Select(heading => heading with { Style = new PdfStyle { FontSize = 10 } }).Cast<PdfBlock>();
            yield return FitCase("heading", position, 80 + delta, "R01\nR02\nR03", [.. headings, Text("body", "FIRST")],
                "LEADSECTIONFIRST", delta < 0);
            var table = new PdfTable("table", ["ITEM\nCODE", "QTY"], [["ONE\nTWO\nTHREE", "1"]],
                [PdfColumn.Fixed(42), PdfColumn.Weight() with { Alignment = PdfTextAlignment.Right }])
            {
                Style = new PdfStyle { LineSpacing = 1.2, Padding = new PdfInsets(0), BorderWidth = .25 }
            };
            yield return FitCase("table", position, 100 + delta, "R01\nR02", [table], "ITEMCODEQTYONETWOTHREE1", delta < 0);
            table = table with { Rows = [["ONE\nTWO", "1"]] };
            var after = Text("after", "FOLLOW");
            yield return FitCase("following", position, 78 + delta, "",
                [table, after], delta < 0 ? "FOLLOW" : "ITEMCODEQTYONETWO1FOLLOW", delta < 0,
                before: delta < 0 ? "ITEMCODEQTYONETWO1" : "");
            var group = new PdfStack("outer", [Text("group-title", "GROUP"),
                new PdfRow("row", [new(PdfColumn.Fixed(35), Text("left", "LEFT")),
                    new(PdfColumn.Weight(), Text("right", "RIGHT"))]),
                new PdfStack("inner", [Text("end", "END")])]);
            yield return FitCase("nested", position, 80 + delta, "R01\nR02\nR03", [group], "GROUPLEFTRIGHTEND", delta < 0);
        }

        yield return RejectAtomic("table", new PdfTable("oversize", ["HEADER"], [["ONE\nTWO\nTHREE\nFOUR\nFIVE"]]));
        yield return RejectAtomic("group", new PdfStack("oversize", [Text("text", "ONE\nTWO\nTHREE\nFOUR\nFIVE")]));
        yield return RejectAtomic("word", Text("text", new string('W', 32)));
        if (hasProofFonts)
        {
            yield return ValveAudit(298);
            yield return ValveAudit(299);
            yield return ValveAudit(299, swapAmounts: true);
            yield return ValveAudit(299, swapRows: true);
            yield return ValveAudit(299, displaceDestination: true);
        }
    }

    private static StressCase NaturalPagination(string id, double width, int[] lineCounts, string footer, string font)
    {
        var records = Enumerable.Range(1, lineCounts.Sum()).Select(index => FormattableString.Invariant($"R{index:0000}")).ToArray();
        var source = new PdfDocument("Automatic record pagination", "en", font,
            [new(Size(width, 70), [], Flow: new PdfPageFlow([Text("records", string.Join('\n', records))],
                new PdfInsets(10), Footer: footer)) { Label = "Start sheet" }], PaginationTheme);
        var offset = 0;
        var expected = lineCounts.Select((lines, index) =>
        {
            var folio = footer.Replace("{page}", NumberText(index + 1), StringComparison.Ordinal)
                .Replace("{pages}", NumberText(lineCounts.Length), StringComparison.Ordinal);
            var text = string.Concat(records.AsSpan(offset, lines).ToArray()) + folio;
            offset += lines;
            var bottom = font == "pagination-metrics" && index >= 9 ? new double[] { 20, 10 } : [10];
            var matrix = Enumerable.Range(0, lines).Select(line => 50d - 10 * line).Concat(bottom).ToArray();
            return new AuthoredPage(width, 70, text, index == 0 ? "Start sheet" : NumberText(index + 1), matrix);
        }).ToImmutableArray();
        return new(id, "Numbered records continue without explicit page breaks.", source, lineCounts.Length, AuthoredPages: expected);
    }

    private static StressCase FitCase(string kind, string position, double height, string preface, ImmutableArray<PdfBlock> tail,
        string remainder, bool split, string? before = null)
    {
        var body = preface.Length == 0 ? tail : tail.Insert(0, Text("preface", preface));
        before ??= preface.Replace("\n", "", StringComparison.Ordinal);
        var pages = split ? new AuthoredPage[] { new(120, height, before), new(120, height, remainder) }
            : [new(120, height, before + remainder)];
        var source = new PdfDocument("Flow fit boundary", "en", "body",
            [new(Size(120, height), [], Flow: new PdfPageFlow(body, new PdfInsets(10)))], PaginationTheme);
        return new($"pagination-fit-{kind}-{position}", "One millionth of a point at the fit boundary.", source,
            pages.Length, AuthoredPages: [.. pages]);
    }

    private static StressCase RejectAtomic(string kind, PdfBlock block)
    {
        var page = new PdfPage(Size(120, 60), [], Flow: new PdfPageFlow([block], new PdfInsets(10)));
        var source = new PdfDocument("Oversized atomic content", "en", "body", [page], PaginationTheme);
        return new($"pagination-oversize-{kind}", "A block cannot fit on an empty page.", source, ExpectedDiagnostic: "LAY005");
    }

    private static StressCase MixedContinuations()
    {
        var sections = new (PdfPageSize Paper, double Width, double Height, string Label, string Code)[]
        {
            (PdfPageSize.A4, 595.275591, 841.889764, "Portrait intake", "P"),
            (Size(1080, 630), 1080, 630, "Foldout diagram", "F"),
            (Size(144, 360), 144, 360, "Narrow receipt", "N"),
            (PdfPageSize.Letter, 612, 792, "Portrait return", "R")
        };
        var pages = new List<PdfPage>();
        var expected = new List<AuthoredPage>();
        foreach (var (paper, width, height, label, code) in sections)
        {
            if (code == "R")
            {
                pages.Add(new(PdfPageSize.Letter, [], Flow: new PdfPageFlow([], new PdfInsets(10),
                    Header: "Reserved", Footer: "F{page}/{pages}")) { Label = "Reserved leaf" });
                expected.Add(new(612, 792, "ReservedF10/13", "Reserved leaf", [772, 10]));
            }
            var records = new[] { code + "01", "", code + "02", code + "03", code + "04", code + "05" };
            var margins = new PdfInsets(16, 29, paper.Height.Points - 56, 13);
            pages.Add(new(paper, [], Flow: new PdfPageFlow([Text(code + "-records", string.Join('\n', records))],
                margins, Header: "Register", Footer: "F{page}/{pages}")) { Label = label });
            for (var leaf = 0; leaf < 3; leaf++)
            {
                var number = expected.Count + 1;
                expected.Add(new(width, height, FormattableString.Invariant(
                    $"Register{records[leaf * 2]}{records[leaf * 2 + 1]}F{number}/13"),
                    leaf == 0 ? label : NumberText(number),
                    leaf == 0 ? [height - 26, height - 36, height - 56] : [height - 26, height - 36, height - 46, height - 56]));
            }
        }
        return new("pagination-mixed-sizes", "Portrait, foldout, and narrow sections continue around a reserved body.",
            new PdfDocument("Mixed continuation register", "en", "body", [.. pages], PaginationTheme),
            expected.Count, AuthoredPages: [.. expected]);
    }

    private static StressCase PhysicalSizes()
    {
        var pages = new List<PdfPage>();
        var expected = new List<AuthoredPage>();
        foreach (var (paper, width, height) in new (PdfPageSize, double, double)[]
        {
            (Size(144, 360), 144, 360), (Size(108, 54), 108, 54),
            (new(PdfLength.FromMillimetres(105), PdfLength.FromMillimetres(148)), 297.637795, 419.527559),
            (PdfPageSize.A4, 595.275591, 841.889764), (PdfPageSize.Letter, 612, 792),
            (new(PdfLength.FromInches(8.5), PdfLength.FromInches(14)), 612, 1008),
            (Size(1080, 630), 1080, 630), (PdfPageSize.Letter.Rotate(), 792, 612),
            (PdfPageSize.A4.Rotate(), 841.889764, 595.275591), (Size(14400, 72), 14400, 72),
            (Size(72, 14400), 72, 14400)
        })
            AddMarked(paper, width, height, 8, 12, 6, 8);

        foreach (var points in new Func<double, PdfLength>[]
        {
            PdfLength.FromPoints,
            n => PdfLength.FromInches(n / 72),
            n => PdfLength.FromCentimetres(n / 72 * 2.54),
            n => PdfLength.FromMillimetres(n / 72 * 25.4)
        })
            AddMarked(new(points(144), points(108)), 144, 108,
                points(36).Points, points(18).Points, points(72).Points, points(6).Points, new PdfBox(36, 18, 72, 6));

        pages.Add(new(Size(.000001, 72), []));
        expected.Add(new(.000001, 72, ""));
        pages.Add(new(Size(72, .000001), []));
        expected.Add(new(72, .000001, ""));

        return new("pagination-physical-sizes", "Paper sizes, rotations, unit registration, and sparse range boundaries.",
            new PdfDocument("Physical page proof", "en", "body", [.. pages], PaginationTheme), expected.Count,
            AuthoredPages: [.. expected]);

        void AddMarked(PdfPageSize page, double width, double height, double x, double y, double w, double h,
            PdfBox? authored = null)
        {
            var mark = authored ?? new(x, y, w, h);
            pages.Add(new(page, [Band("mark-" + NumberText(pages.Count), x, y, w, h, Teal)]));
            expected.Add(new(width, height, "", Mark: mark));
        }
    }

    private static StressCase PhysicalLimitEndpoints()
    {
        var wide = new PdfPage(Size(14400, 72),
            [Band("wide-origin", 8, 12, 6, 8, Teal), Band("wide-end", 14386, 45, 6, 8, Amber)]);
        var tall = new PdfPage(Size(72, 14400),
            [Band("tall-origin", 8, 12, 6, 8, Teal), Band("tall-end", 52, 14386, 6, 8, Amber)]);
        var white = new PdfColor(255, 255, 255);
        return new("pagination-limit-endpoints", "Two independent registration marks on each maximal physical axis.",
            Document("Physical endpoints", wide, tall), 2,
            AuthoredPages: [new(14400, 72, ""), new(72, 14400, "")],
            RasterSamples: [new(1, 11, 16, Teal), new(1, 14389, 49, Amber), new(1, 14384, 49, white),
                new(2, 11, 16, Teal), new(2, 55, 14390, Amber), new(2, 55, 14384, white)]);
    }

    private static string NumberText(int number) => FormattableString.Invariant($"{number}");
}
