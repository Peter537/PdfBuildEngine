using System.Collections.Immutable;
using PdfBuildEngine;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateBusinessReaderCases()
    {
        yield return PickupAccount(swapSigns: false);
        yield return PickupAccount(swapSigns: true);
        yield return ShipmentFoldout(swapAmounts: false, clipNote: false);
        yield return ShipmentFoldout(swapAmounts: true, clipNote: false);
        yield return ShipmentFoldout(swapAmounts: false, clipNote: true);
        yield return NeighboringTables();
        yield return NeighboringTables(overfull: true);
        yield return PositionedTables(collapse: false);
        yield return PositionedTables(collapse: true);
        yield return PageEdgeCollision();
    }

    private static StressCase PageEdgeCollision()
    {
        const double width = 300.0000003;
        var fill = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id) => new(id, [""], []) { Style = fill };
        var edge = new PdfSection("wrapper", [At(Table("edge"), 0, 0, .0000006, 18)]);
        return new("business-table-page-edge-collision", "A right-edge table cannot borrow paint from another table across a wrapper.",
            Document("Page-edge table collision", new PdfPage(Size(width, 50), [
                At(Table("left"), 20, 0, 279.99999965, 18), At(edge, 299.99999965, 0, .0000006, 18)
            ])), ExpectedDiagnostic: "LAY005");
    }

    private static StressCase PositionedTables(bool collapse)
    {
        var fill = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id, PdfColor color, double size = 10) =>
            new(id, [""], []) { Style = fill with { FontSize = size, TableHeaderFill = color } };
        double middle = collapse ? .0000006 : .000001;
        double last = collapse ? .0000012 : .000002;
        var colored = new PdfSection("colored", [
            At(Table("red", new(230, 40, 40)), 0, 0, middle, 18),
            At(Table("green", new(40, 200, 40)), middle, 0, last - middle, 18),
            At(Table("blue", new(40, 40, 230)), last, 0, .000004 - last, 18)
        ]);
        var narrow = new PdfPage(Size(.000004, 40), [At(colored, 0, 0, .000004, 40)]);
        if (collapse)
            return new("business-positioned-table-collision", "Two adjoining authored anchors collapse to one emitted coordinate.",
                Document("Positioned table collision", narrow), ExpectedDiagnostic: "LAY005");

        var vertical = new PdfStack("vertical", [.. Enumerable.Range(1, 7).Select(row =>
        {
            var table = Table(Invariant($"row-{row}"), new(0, 0, 0), 18.00000075);
            return row == 6 ? (PdfBlock)new PdfSection("positioned-sixth", [At(table, 0, 0, 300, 18.00000075)]) : table;
        })]);
        var tall = new PdfPage(Size(300, 300), [At(vertical, 0, 0, 300, 300)]);
        const double cellWidth = 18.0000005;
        const double rowHeight = 18.00000075;
        var red = new PdfColor(230, 40, 40);
        var green = new PdfColor(40, 200, 40);
        PdfPage Horizontal(string id, double x, bool nested = false, double offset = 18.00000075, double slot = cellWidth)
        {
            var right = Table(id + "-right", green);
            var pair = new PdfSection(id, [At(Table(id + "-left", red), x, 0, slot, 18), nested
                ? At(new PdfSection(id + "-inside", [At(right, slot, 0, 24, 18)]), x, 0, 50, 18)
                : At(right, x + slot, 0, 24, 18)]);
            return new(Size(300, 50), [At(pair, offset, 0, 200, 50)]);
        }
        PdfPage Vertical(string id, bool nested = false)
        {
            var lower = Table(id + "-lower", green, rowHeight);
            var pair = new PdfSection(id, [At(Table(id + "-upper", red, rowHeight), 0, 54.00000225, 300, rowHeight), nested
                ? At(new PdfSection(id + "-inside", [At(lower, 0, rowHeight, 300, rowHeight)]), 0, 54.00000225, 300, 50)
                : At(lower, 0, 54.00000225 + rowHeight, 300, rowHeight)]);
            return new(Size(300, 300), [At(pair, 0, 36.0000015, 300, 200)]);
        }
        const double edgeWidth = 300.0000003;
        PdfPlacement Edge(string id) => At(Table(id, red), 299.99999965, 0, .0000006, 18);
        var edgeWithOtherRow = new PdfPage(Size(edgeWidth, 50), [Edge("edge"), At(Table("other-row", green), 20, 25, 120, 18)]);
        var edgeBesideSection = new PdfPage(Size(edgeWidth, 50), [Edge("edge-by-section"),
            At(new PdfSection("disjoint-section", [At(Table("disjoint-green", green), 20, 25, 120, 18)]), 0, 0, edgeWidth, 50)]);
        var edgeInRow = new PdfPage(Size(edgeWidth, 50), [At(new PdfRow("full-width-row", [new(PdfColumn.Weight(),
            new PdfSection("row-edge-section", [Edge("edge-in-row")]))]), 0, 0, edgeWidth, 50)]);
        const double bleed = 18.0000025;
        var fullBleed = new PdfPage(Size(bleed, bleed), [At(Table("full-bleed", red, bleed), 0, 0, bleed, bleed)]);
        var bleedRow = new PdfPage(Size(bleed, bleed), [At(new PdfRow("bleed-row",
            [new(PdfColumn.Weight(), Table("bleed-row-cell", red, bleed))]), 0, 0, bleed, bleed)]);
        const double rowX = 12.00000024995, fixedWidth = 18.000001;
        var positionedRow = new PdfRow("translated-row", [new(PdfColumn.Fixed(fixedWidth), Table("fixed-row-cell", red))]);
        var rowNeighbor = new PdfSection("translated-row-neighbor", [At(Table("row-neighbor-cell", green), fixedWidth, 0, 24, 18)]);
        var rowContact = new PdfPage(Size(300, 50), [At(new PdfSection("translated-row-pair", [
            At(positionedRow, rowX, 0, 50, 18), At(rowNeighbor, rowX, 0, 50, 18)
        ]), 18.00000025, 0, 200, 50)]);
        PdfPage TightEdge(string id, Func<PdfTable, PdfBlock> wrap) => new(Size(edgeWidth, 50), [
            At(wrap(Table(id + "-edge", red)), 299.99999965, 0, .0000006, 18), At(Table(id + "-left", green), 20, 0, 120, 18)
        ]);
        PdfPage PositionedContact(string id, double start, double increment, bool horizontal,
            bool wrap = false, double trailingWidth = 24, bool reverse = false)
        {
            var width = 48 + increment;
            var height = 18 + increment;
            var first = horizontal ? At(Table(id + "-a", red), start, 0, width, 18)
                : At(Table(id + "-a", red, height), 0, start, 300, height);
            var second = horizontal ? At(Table(id + "-b", green), start + width, 0, trailingWidth, 18)
                : At(Table(id + "-b", green), 0, start + height, 300, 18);
            if (wrap)
                second = At(new PdfSection(id + "-wrapper", [second]), 0, 0, 300, 50);
            return new(Size(300, 50), reverse ? [second, first] : [first, second]);
        }
        var separated = new PdfPage(Size(300, 60), [At(Table("separated-strip", red), 47.9999999, 0, .00000060002, 18),
            At(Table("separated-table", green), 48.00000049998, 25, 24, 18)]);
        return new("business-positioned-table-edges", "Positioned tables keep distinct horizontal and shared vertical edges.",
            Document("Positioned table edges", narrow, tall, Horizontal("shifted-gap", 12.00000225),
                Horizontal("shifted-overlap", 54.00000225), Vertical("shifted-vertical"), edgeWithOtherRow, edgeBesideSection, edgeInRow,
                Horizontal("nested-gap", 12.00000225, nested: true), Horizontal("nested-overlap", 54.00000225, nested: true),
                Vertical("nested-vertical", nested: true), Horizontal("near-midpoint", 12.0000002499, nested: true,
                    offset: 18.00000025, slot: 18.000001), fullBleed, bleedRow, rowContact,
                TightEdge("tight-section", table => new PdfSection("tight-section", [At(table, 0, 0, .0000006, 18)])),
                TightEdge("tight-stack", table => new PdfStack("tight-stack", [table])),
                TightEdge("tight-row", table => new PdfRow("tight-row", [new(PdfColumn.Weight(), table)])),
                PositionedContact("below-x", .00000049999999, .000001, horizontal: true),
                PositionedContact("above-x", .00000050000001, 0, horizontal: true),
                PositionedContact("below-y", .00000049999999, .000001, horizontal: false),
                PositionedContact("above-y", .00000050000001, 0, horizontal: false),
                PositionedContact("wrapped-below-x", .00000049999999, .000001, horizontal: true, wrap: true),
                PositionedContact("wrapped-above-x", .00000050000001, 0, horizontal: true, wrap: true),
                PositionedContact("wrapped-below-y", .00000049999999, .000001, horizontal: false, wrap: true),
                PositionedContact("wrapped-above-y", .00000050000001, 0, horizontal: false, wrap: true),
                PositionedContact("narrow-after", .00000050000001, 0, horizontal: true, wrap: true, trailingWidth: .0000006),
                PositionedContact("narrow-before", .00000050000001, 0, horizontal: true, wrap: true, trailingWidth: .0000006, reverse: true),
                PositionedContact("shared-edge-after", .0000005000100001, 0, horizontal: true, wrap: true, trailingWidth: .0000006),
                PositionedContact("shared-edge-before", .0000005000100001, 0, horizontal: true, wrap: true, trailingWidth: .0000006, reverse: true), separated), MinimumPages: 31,
            AuthoredPages: [new(.000004, 40, ""), new(300, 300, ""), new(300, 50, "", HasInk: true), new(300, 50, "", HasInk: true),
                new(300, 300, "", HasInk: true), new(300, 50, "", HasInk: true), new(300, 50, "", HasInk: true), new(300, 50, null),
                new(300, 50, "", HasInk: true), new(300, 50, "", HasInk: true), new(300, 300, "", HasInk: true),
                new(300, 50, "", HasInk: true), new(18.000003, 18.000003, "", HasInk: true),
                new(18.000003, 18.000003, "", HasInk: true), .. Enumerable.Repeat(new AuthoredPage(300, 50, "", HasInk: true), 16),
                new(300, 60, "", HasInk: true)],
            InkRegions: [new(2, new(20, 20, 2, 2))],
            RasterSamples: [new(3, 37, 5, red), new(3, 55, 5, green), new(4, 80, 5, red), new(4, 92, 5, green),
                new(5, 20, 95, red), new(5, 20, 120, green), new(6, 25, 30, green), new(6, 25, 20, new(255, 255, 255)),
                new(7, 25, 30, green), new(7, 25, 20, new(255, 255, 255)), new(9, 37, 5, red), new(9, 55, 5, green),
                new(10, 80, 5, red), new(10, 92, 5, green), new(11, 20, 95, red), new(11, 20, 120, green),
                new(12, 38, 5, red), new(12, 55, 5, green), new(13, 9, 9, red), new(14, 9, 9, red),
                new(15, 38, 5, red), new(15, 55, 5, green), new(16, 25, 5, green), new(17, 25, 5, green), new(18, 25, 5, green),
                new(19, 12, 5, red), new(19, 55, 5, green), new(20, 12, 5, red), new(20, 55, 5, green),
                new(21, 20, 5, red), new(21, 20, 25, green), new(22, 20, 5, red), new(22, 20, 25, green),
                new(23, 12, 5, red), new(23, 55, 5, green), new(24, 12, 5, red), new(24, 55, 5, green),
                new(25, 20, 5, red), new(25, 20, 25, green), new(26, 20, 5, red), new(26, 20, 25, green),
                new(27, 12, 5, red), new(27, 49, 5, new(255, 255, 255)),
                new(28, 12, 5, red), new(28, 49, 5, new(255, 255, 255)),
                new(29, 12, 5, red), new(29, 49, 5, new(255, 255, 255)),
                new(30, 12, 5, red), new(30, 49, 5, new(255, 255, 255)),
                new(31, 55, 30, green), new(31, 48, 21, new(255, 255, 255))]);
    }

    private static StressCase NeighboringTables(bool overfull = false)
    {
        var fill = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        var narrow = Size(.000004, 40);
        var tall = Size(300, 300);
        PdfRow Row(string id, PdfColumn third, bool wrap = false, bool wrapInRow = false) => new(id, [
            new(PdfColumn.Fixed(.0000006), Table(id + "-red", new(230, 40, 40))),
            new(PdfColumn.Fixed(.0000006), Wrap(Table(id + "-green", new(40, 200, 40)), wrap, wrapInRow)),
            new(third, Table(id + "-blue", new(40, 40, 230)))
        ]);
        PdfTable Table(string id, PdfColor color, double size = 10) =>
            new(id, [""], []) { Style = fill with { FontSize = size, TableHeaderFill = color } };
        static PdfBlock Wrap(PdfTable table, bool wrap, bool wrapInRow = false)
        {
            if (!wrap)
                return table;
            return wrapInRow ? new PdfRow(table.Id + "-row", [new(PdfColumn.Weight(), table)])
                : new PdfStack(table.Id + "-stack", [table]);
        }
        ImmutableArray<PdfBlock> Tables(string prefix, bool wrap = false, bool wrapInRow = false) =>
            [.. Enumerable.Range(1, 7).Select(i =>
                Wrap(Table(Invariant($"{prefix}-{i}"), new(0, 0, 0), 18.00000075), wrap && i == 6, wrapInRow))];
        if (overfull)
        {
            var sheet = new PdfPage(narrow, [
                At(Row("overfull-row", PdfColumn.Fixed(.0000006)), 0, 0, .0000018, 40),
                At(Table("adjacent-manual-box", new(0, 0, 0)), .0000018, 0, .0000022, 40)
            ]);
            return new("business-table-slot-overflow", "An overfilled row cannot paint into a neighboring manual box.",
                Document("Overfilled table slots", sheet), ExpectedDiagnostic: "LAY005");
        }
        var standardRow = new PdfRow("standard-width-row", [.. Enumerable.Range(1, 7).Select(i =>
            new PdfRowCell(PdfColumn.Fixed(18.00000125), Wrap(Table(Invariant($"standard-{i}"), new(0, 0, 0)), i == 6)))]);
        var positioned = Row("positioned-row", PdfColumn.Fixed(.0000028));
        var middle = positioned.Cells[1];
        positioned = positioned with { Cells = positioned.Cells.SetItem(1, middle with
        {
            Content = new PdfSection("positioned-table", [At(middle.Content, 0, 0, .0000006, 18)])
        }) };
        PdfPage PaddedRow(string id, double width, bool flowing)
        {
            var stack = new PdfStack(id + "-stack", [Table(id + "-table", new(0, 0, 0))])
                { Style = new PdfStyle { Padding = new PdfInsets(0, 12.0000006, 0, 12.0000006) } };
            var row = new PdfRow(id, [new(PdfColumn.Weight(), stack)]);
            return flowing ? new PdfPage(Size(width, 40), [], Flow: new PdfPageFlow([row], new PdfInsets(0)))
                : new PdfPage(Size(300, 40), [At(row, 0, 0, width, 40)]);
        }
        var document = Document("Adjoining table fills",
            new PdfPage(narrow, [At(Row("fixed-row", PdfColumn.Fixed(.0000028)), 0, 0, .000004, 40)]),
            new PdfPage(narrow, [], Flow: new PdfPageFlow([Row("flow-row", PdfColumn.Weight())], new PdfInsets(0))),
            new PdfPage(narrow, [], Flow: new PdfPageFlow([new PdfStack("row-stack", [Row("nested-row", PdfColumn.Fixed(.0000028))])], new PdfInsets(0))),
            new PdfPage(tall, [At(new PdfStack("fixed-stack", Tables("fixed")), 0, 0, 300, 300)]),
            new PdfPage(tall, [], Flow: new PdfPageFlow([new PdfStack("flow-stack", Tables("flow"))], new PdfInsets(0))),
            new PdfPage(tall, [], Flow: new PdfPageFlow(Tables("direct"), new PdfInsets(0))),
            new PdfPage(narrow, [At(Row("wrapped-fixed-row", PdfColumn.Fixed(.0000028), wrap: true), 0, 0, .000004, 40)]),
            new PdfPage(narrow, [], Flow: new PdfPageFlow([Row("wrapped-flow-row", PdfColumn.Weight(), wrap: true, wrapInRow: true)], new PdfInsets(0))),
            new PdfPage(narrow, [], Flow: new PdfPageFlow([new PdfStack("wrapped-row-stack",
                [Row("wrapped-nested-row", PdfColumn.Fixed(.0000028), wrap: true)])], new PdfInsets(0))),
            new PdfPage(tall, [At(new PdfStack("wrapped-fixed-stack", Tables("wrapped-fixed", wrap: true)), 0, 0, 300, 300)]),
            new PdfPage(tall, [], Flow: new PdfPageFlow([new PdfStack("wrapped-flow-stack",
                Tables("wrapped-flow", wrap: true, wrapInRow: true))], new PdfInsets(0))),
            new PdfPage(tall, [], Flow: new PdfPageFlow(Tables("wrapped-direct", wrap: true), new PdfInsets(0))),
            new PdfPage(tall, [At(standardRow, 0, 0, 300, 300)]),
            new PdfPage(narrow, [At(positioned, 0, 0, .000004, 40)]),
            PaddedRow("fractional-padding", 24.0000022, flowing: false),
            PaddedRow("normal-width-padded", 25.0000012, flowing: true));
        int[] narrowPages = [1, 2, 3, 7, 8, 9, 14];
        int[] paintedSheets = [4, 5, 6, 10, 11, 12, 13];
        return new("business-neighboring-table-fills", "Independently placed table fills share emitted boundaries.",
            document, MinimumPages: 16,
            AuthoredPages: [.. Enumerable.Range(1, 14).Select(page => narrowPages.Contains(page)
                ? new AuthoredPage(.000004, 40, "") : new AuthoredPage(300, 300, "")),
                new(300, 40, ""), new(25.000001, 40, "")],
            InkRegions: [.. paintedSheets.Select(page => new RasterInkRegion(page, new(20, page == 13 ? 9 : 20, 2, 2))),
                new(16, new(12.1, 9, .5, 2))]);
    }

    private static StressCase PickupAccount(bool swapSigns)
    {
        var table = new PdfTable("pickup-entries", ["Reference", "Entry", "EUR"],
            [["F-017", "Pickup fee", swapSigns ? "−4.88" : "+4.88"],
             ["CN-017", "Fee cancellation", swapSigns ? "+4.88" : "−4.88"],
             ["RC-017", "Receipt", "−10.00"]],
            [PdfColumn.Fixed(67), PdfColumn.Weight(), PdfColumn.Fixed(58) with { Alignment = PdfTextAlignment.Right }])
        { StyleName = "matrix" };
        var page = new PdfPage(Size(288, 360),
        [
            At(Heading("pickup-index", "Pickup account correction"), 18, 18, 252, 29),
            At(Text("pickup-opening", "Opening EUR 10.00"), 18, 58, 252, 18),
            At(table, 18, 90, 252, 88),
            At(new PdfLink("pickup-balance-link", "Go to the balance", "pickup-balance"), 18, 185, 240, 24),
            At(Heading("pickup-balance", "Pickup balance", 2), 18, 248, 252, 22),
            At(Text("pickup-due", "Amount due EUR 0.00"), 18, 278, 252, 18),
            At(new PdfLink("pickup-return", "Return to the pickup account", "pickup-index"), 18, 313, 246, 26)
        ]) { Label = "Pickup account" };
        const string pageText = "Pickup account correctionOpening EUR 10.00ReferenceEntryEUR"
            + "F-017Pickup fee+4.88CN-017Fee cancellation−4.88RC-017Receipt−10.00"
            + "Go to the balancePickup balanceAmount due EUR 0.00Return to the pickup account";
        var text = swapSigns ? pageText.Replace("fee+4.88", "fee−4.88", StringComparison.Ordinal)
            .Replace("cancellation−4.88", "cancellation+4.88", StringComparison.Ordinal) : pageText;
        var probe = new VerificationProbe(Fault: swapSigns ? "signed-text" : null, PageText: "CN-017Fee cancellation−4.88");
        return new(swapSigns ? "business-pickup-sign-fault" : "business-pickup-account",
            "A reader verifies signed pickup adjustments by reference and returns from the reconciled balance.",
            Document("Pickup account correction", page), Probe: probe, AuthoredPages: [new(288, 360, text, "Pickup account")]);
    }

    private static StressCase ShipmentFoldout(bool swapAmounts, bool clipNote)
    {
        var cover = Page(
            At(Heading("foldout-cover", "Shipment foldout"), 30, 36, 540, 30),
            At(new PdfLink("foldout-table-link", "Open the shipment foldout", "foldout-table"), 30, 90, 530, 24),
            At(new PdfLink("foldout-release-link", "Open the approved review", "foldout-approved"), 30, 130, 530, 24),
            At(new PdfLink("foldout-review-link", "Open the held review", "foldout-held"), 30, 170, 530, 24),
            At(Text("foldout-cover-folio", "Print 1/4"), 30, 740, 540, 22)) with { Label = "Cover A" };
        var rows = Enumerable.Range(1, 12).Select(i => ImmutableArray.Create(Invariant($"W-{i:00}"),
            Invariant($"A-{i:00}"), Invariant($"{i}"), FoldoutAmount(swapAmounts && i is (4 or 9) ? 13 - i : i),
            i % 2 == 0 ? "Held" : "Posted", Invariant($"N-{i:00}"))).ToImmutableArray();
        var table = new PdfTable("foldout-table", ["Ref", "Account", "Units", "Amount", "State", "Note"], rows,
            [PdfColumn.Fixed(100), PdfColumn.Fixed(154), PdfColumn.Fixed(110),
                PdfColumn.Fixed(120) with { Alignment = PdfTextAlignment.Right }, PdfColumn.Fixed(160), PdfColumn.Fixed(308)])
        {
            StyleName = "matrix",
            Style = new PdfStyle { FontSize = 9, LineSpacing = 1, Padding = new PdfInsets(2) },
            CellLanguages = [new(5, 5, "fr-FR"), new(9, 5, "da-DK")]
        };
        var wide = new PdfPage(Size(1000, 240),
        [
            Band("foldout-scale", 24, 17.5, 283.464567, 1, Ink),
            At(Text("foldout-scale-label", "100 mm") with { Style = Small }, 314, 12, 80, 14)
        ], Flow: new PdfPageFlow([table], new PdfInsets(36, 24, 36, 24), Footer: "Print {page}/{pages}"))
        { Label = "Foldout B" };
        var closing = Page(
            At(Heading("foldout-approved", "Review", 2), 30, 100, 245, 24),
            At(Text("foldout-approved-marker", "Approved A-103"), 30, 136, 245, 20),
            At(Heading("foldout-held", "Review", 2), 320, 100, 245, 24),
            At(Text("foldout-held-marker", "Hold H-204"), 320, 136, 245, 20),
            At(Text("foldout-total", "Total EUR 550.55"), 30, 225, 540, 22),
            At(new PdfLink("foldout-return", "Return to the shipment cover", "foldout-cover"), 30, 275, 530, 24),
            At(Text("foldout-closing-folio", "Print 4/4"), 30, 740, 540, 22)) with { Label = "Review Z" };
        var document = Document("Shipment foldout", cover, wide, closing) with
        { Theme = Theme with { Roles = Theme.Roles!.SetItem("Footer", new PdfStyle { FontSize = 9, LineSpacing = 1 }) } };
        var probe = new VerificationProbe(Fault: clipNote ? "clip" : swapAmounts ? "middle-text" : null,
            Ink: new(670, 75.5, 25, 8), ClipTextOrigin: new(3, 670, 157),
            TextPage: 2, PageText: "W-04A-04440.04HeldN-04",
            ScaleMark: new(2, new(22, 17, 288, 2)));
        const string header = "RefAccountUnitsAmountStateNote";
        const string note = "Open the shipment foldoutOpen the approved reviewOpen the held review";
        string Record(int i)
        {
            var n = Invariant($"{i:00}");
            var value = FoldoutAmount(swapAmounts && i is (4 or 9) ? 13 - i : i);
            return Invariant($"W-{n}A-{n}{i}{value}{(i % 2 == 0 ? "Held" : "Posted")}N-{n}");
        }

        return new(clipNote ? "business-foldout-clip-fault" : swapAmounts ? "business-foldout-amount-fault" : "business-shipment-foldout",
            "A wide printed register carries signed, zero and blank values through a genuine foldout continuation.",
            document, MinimumPages: 4, Uncompressed: true, Probe: probe,
            AuthoredPages:
            [
                new(612, 792, "Shipment foldout" + note + "Print 1/4", "Cover A"),
                new(1000, 240, "100 mm" + header + string.Concat(Enumerable.Range(1, 7).Select(Record)) + "Print 2/4", "Foldout B"),
                new(1000, 240, header + string.Concat(Enumerable.Range(8, 5).Select(Record)) + "Print 3/4", "3"),
                new(612, 792, "ReviewApproved A-103ReviewHold H-204Total EUR 550.55Return to the shipment coverPrint 4/4", "Review Z")
            ],
            InkRegions:
            [
                new(2, new(25, 17.4, 280, 1.2)),
                new(2, new(310, 17.4, 2, 1.2), HasInk: false),
                new(2, new(506, 29, 1, 1), HasInk: false),
                new(2, new(670, 145, 22, 8)),
                new(3, new(670, 128, 22, 8))
            ]);
    }

    private static string FoldoutAmount(int row) => row switch
    {
        5 => "−50.05",
        6 => "0.00",
        7 => "",
        _ => Invariant($"{row * 10.01m:0.00}")
    };

    private static string Invariant(FormattableString value) => FormattableString.Invariant(value);
}
