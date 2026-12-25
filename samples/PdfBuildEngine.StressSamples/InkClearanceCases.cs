using System.Collections.Immutable;
using PdfBuildEngine;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateInkClearanceCases()
    {
        var white = new PdfColor(255, 255, 255);
        yield return new("pagination-visible-space-wrap", "Visible space glyphs wrap inside the six-point column.", SpaceInk(140),
            AuthoredPages: [new(612, 792, "A        ", Baselines: [757, 744.5, 732, 719.5, 707, 694.5, 682, 669.5, 657])],
            RasterSamples: [.. Enumerable.Range(0, 8).SelectMany(line => new RasterSample[]
            {
                new(1, 22.25, 46.25 + 12.5 * line, Ink), new(1, 26.25, 46.25 + 12.5 * line, white)
            })]);
        yield return new("pagination-visible-space-overflow", "The visible spaces cannot fit into one short line.", SpaceInk(12.5),
            ExpectedDiagnostic: "LAY005");
        yield return new("pagination-ordinary-space-fit", "Unpainted spaces still fit on the ordinary one-line control.",
            SpaceInk(12.5, visible: false), AuthoredPages: [new(612, 792, "A        ", Baselines: [757])],
            InkRegions: [new(1, new(20, 28, 6, 8)), new(1, new(26, 25, 30, 120), HasInk: false),
                new(1, new(20, 40, 6, 110), HasInk: false)]);
        yield return new("pagination-descender-fixed", "A fixed paragraph keeps the complete descender at the physical page edge.",
            FixedDescender(780), RasterSamples: [new(1, 72.25, 791, Ink), new(1, 83, 791, white)]);
        yield return new("pagination-descender-overflow", "A fixed baseline at the physical edge would clip a descender.", FixedDescender(782),
            ExpectedDiagnostic: "LAY005");
        yield return new("pagination-descender-flow", "A tight flowing page keeps the descender on a separate physical page.", FlowDescender(), 2,
            AuthoredPages: [new(100, 20, "A"), new(100, 20, "A")],
            RasterSamples: [new(1, 1.25, 10.75, Ink), new(2, 1.25, 10.75, Ink)]);
        yield return new("pagination-header-ink", "Raised original and repeated table headers stay inside a fitting page.", RaisedHeader(46), 2,
            RasterSamples: [new(1, 2.75, 4.25, Ink), new(2, 2.75, 4.25, Ink), new(2, 8, 4.25, new(220, 230, 245))]);
        yield return new("pagination-header-overflow", "The raised table header plus body row exceeds the shorter page.", RaisedHeader(36),
            ExpectedDiagnostic: "LAY005");
        yield return new("pagination-heading-ink-clearance", "The heading moves with the first line and its descender.",
            FlowInk("Heading and following ink", 30,
                new PdfHeading("kept-heading", 1, "V") { Style = DescenderStyle }, new PdfParagraph("kept-text", "A") { Style = DescenderStyle }), 2,
            AuthoredPages: [new(100, 30, "V"), new(100, 30, "VA")]);
        yield return new("pagination-nested-ink-clearance", "An atomic stack moves intact when its paragraph ink exceeds the remaining page.",
            FlowInk("Atomic paragraph ink", 20,
                new PdfStack("kept-stack", [new PdfParagraph("nested-text", "A") { Style = DescenderStyle }])), 2,
            AuthoredPages: [new(100, 20, "V"), new(100, 20, "A")]);
        yield return new("pagination-footer-table-clearance", "The table moves to a physical page with room above raised footer ink.",
            RaisedFooterTable(41, seed: true), 2, AuthoredPages: [new(100, 41, "VA"), new(100, 41, "VA")]);
        yield return new("pagination-footer-table-overlap", "No physical page can hold both the table and the raised footer ink.",
            RaisedFooterTable(31, seed: false), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-footer-table-repeated", "An original or repeated header and its body row clear a raised footer at contact.",
            RaisedFooterTable(58.1, seed: false, repeated: true), 2,
            AuthoredPages: [new(100, 58.1, "VVA", Baselines: [48.1, 30.1, 2.5]),
                new(100, 58.1, "VVA", Baselines: [48.1, 30.1, 2.5])],
            InkRegions: [new(1, new(0, 5, 7, 4)), new(1, new(0, 23, 7, 4)), new(1, new(0, 38, 7, 5)),
                new(2, new(0, 5, 7, 4)), new(2, new(0, 23, 7, 4)), new(2, new(0, 38, 7, 5)),
                new(2, new(0, 30, 7, 5), HasInk: false)]);
        yield return new("pagination-footer-table-repeated-overlap", "A header and one row cannot fit when the raised footer encroaches.",
            RaisedFooterTable(58.099999, seed: false, repeated: true), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-soft-line-budget", "Soft wrapping preserves the existing operation budget for explicit breaks.",
            BudgetLines("A A A"), Limits: new() { MaxOperations = 6 });
        yield return new("pagination-hard-line-budget", "Equivalent painted letters with explicit hard breaks exceed the operation budget.",
            BudgetLines("A \nA \nA"), Limits: new() { MaxOperations = 6 }, ExpectedDiagnostic: "LAY003");
        yield return new("pagination-decoration-ink", "Physical page edges and the first body line preserve decoration and body glyphs.",
            DecorationInk(), 3,
            AuthoredPages: [new(100, 40, "AVA", Baselines: [20.4, 20, 1.9]), new(100, 36, "VA", Baselines: [26, 6.4]),
                new(100, 40, "A", Baselines: [20.4])],
            InkRegions: [new(1, new(0, 0, 7, 4)), new(1, new(0, 37, 7, 3)), new(2, new(0, 12, 7, 5)), new(3, new(5, 0, 7, 4))]);
        yield return new("pagination-footer-contact", "Actual ink clears the footer at contact even when nominal leading is larger.",
            FooterContact(34.6), AuthoredPages: [new(100, 34.6, "VA", Baselines: [24.6, 5])],
            InkRegions: [new(1, new(0, 4, 7, 5)), new(1, new(0, 11, 7, 5))]);
        yield return new("pagination-footer-contact-overflow", "A page just below the exact ink separation rejects before writing.",
            FooterContact(34.599999), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-adjacent-ink", "An opaque table after a paragraph leaves the complete descender intact.",
            AdjacentInk(), AuthoredPages: [new(100, 40, "AV")],
            InkRegions: [new(1, new(5, 10.5, 4, 1.3)), new(1, new(12, 10.5, 4, 1.3), HasInk: false)]);
        yield return new("pagination-table-after-blank", "A blank spacer preserves the paint that still reaches the table surface.",
            AdjacentTableVariant(includeBlank: true), AuthoredPages: [new(100, 40, "AV", Baselines: [30, 19])],
            InkRegions: [new(1, new(5, 11.1, 4, .55)), new(1, new(12, 11.1, 4, .55), HasInk: false)]);
        yield return new("pagination-nested-table-underlay", "A stack preserves its preceding descender when it paints a table background.",
            AdjacentTableVariant(nested: true), AuthoredPages: [new(100, 40, "AV", Baselines: [30, 20])],
            InkRegions: [new(1, new(5, 10.5, 4, 1.3)), new(1, new(12, 10.5, 4, 1.3), HasInk: false)]);
        yield return new("pagination-heading-table-exact", "A heading and table fit exactly when the header glyph has clearance.",
            AdjacentTableVariant(heading: true), AuthoredPages: [new(100, 28, "AV", Baselines: [18, 8])],
            InkRegions: [new(1, new(5, 10.5, 4, 1.3)), new(1, new(12, 10.5, 4, 1.3), HasInk: false)]);
        yield return new("pagination-list-footer-exact", "A raised footer clears the bottom of a list label at the minimum page height.",
            ListFooter(43.4), AuthoredPages: [new(100, 43.4, "AVA", Baselines: [23.4, 0])],
            RasterSamples: [new(1, 7.94, 21.5, new(220, 0, 20), Tolerance: 6)]);
        yield return new("pagination-list-footer-overlap", "A page just below the list and footer ink contact rejects without writing.",
            ListFooter(43.399999), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-adjacent-link-ink", "An opaque table preserves the preceding link's descender.",
            AdjacentInk(new PdfLink("ink-before-fill", "A", "https://example.com", true) { Style = DescenderStyle }),
            AuthoredPages: [new(100, 40, "AV", Baselines: [30, 20])],
            InkRegions: [new(1, new(5, 10.5, 4, 1.3)), new(1, new(12, 10.5, 4, 1.3), HasInk: false)]);
        yield return new("pagination-adjacent-stack-ink", "An opaque table preserves the preceding stack's descender.",
            AdjacentInk(new PdfStack("preceding-stack", [new PdfParagraph("ink-before-fill", "A") { Style = DescenderStyle }])),
            AuthoredPages: [new(100, 40, "AV", Baselines: [30, 20])],
            InkRegions: [new(1, new(5, 10.5, 4, 1.3)), new(1, new(12, 10.5, 4, 1.3), HasInk: false)]);
        yield return new("pagination-adjacent-list-ink", "An opaque table preserves the preceding list item's descender.",
            AdjacentInk(new PdfList("preceding-list", [new PdfListItem("V", "A")], PdfListNumbering.Disc)
                { Style = DescenderStyle with { FontSize = 20 } }),
            AuthoredPages: [new(100, 40, "VAV", Baselines: [20, 9.1])],
            InkRegions: [new(1, new(30, 21, 3, 2)), new(1, new(45, 21, 4, 2), HasInk: false)]);
        yield return new("pagination-heading-between-ink", "Heading and raised follower move together when their physical ink needs clearance.",
            Document("Heading and follower clearance", new PdfPage(Size(100, 35), [], Flow: new PdfPageFlow(
                [new PdfParagraph("seed", "V") { Style = DescenderStyle }, new PdfHeading("kept-heading", 1, "A") { Style = DescenderStyle },
                    new PdfParagraph("raised-follower", "A") { Style = DescenderStyle with { Font = "raised-table" } }],
                new PdfInsets(0, 0, 0, 5)))), 2,
            AuthoredPages: [new(100, 35, "V", Baselines: [25]), new(100, 35, "AA", Baselines: [25, 3.5])]);
        yield return new("pagination-footer-link-contact", "A link underline clears the raised footer at exact separation.",
            FooterContact(36.2, link: true), AuthoredPages: [new(100, 36.2, "VA", Baselines: [26.2, 5])],
            RasterSamples: [new(1, 2.25, 11, new(220, 0, 20), Tolerance: 6)]);
        yield return new("pagination-footer-link-overflow", "A tighter page cannot place both the underline and raised footer.",
            FooterContact(36.199999, link: true), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-repeated-underlay", "Both table header surfaces preserve the adjacent page-header descender.",
            RepeatedUnderlay(), 2, AuthoredPages: [new(100, 50, "AVV", Baselines: [40, 30, 12]), new(100, 50, "AVV", Baselines: [40, 30, 12])],
            InkRegions: [new(1, new(6.25, 10.3, 1.5, .7)), new(2, new(6.25, 10.3, 1.5, .7))]);
        yield return new("pagination-horizontal-ink", "Flow shifts a line inward at either physical page edge.",
            Document("Horizontal paragraph ink", HorizontalFlow(0, "left"), HorizontalFlow(94, "right")), 2,
            AuthoredPages: [new(100, 40, "A", Baselines: [25]), new(100, 40, "A", Baselines: [25])],
            InkRegions: [new(1, new(0, 15.8, 2, 1.1)), new(2, new(98, 14.3, 2, .8))]);
        yield return new("pagination-left-ink-overflow", "A fixed left-edge paragraph would clip its outline.", HorizontalFixed(0),
            ExpectedDiagnostic: "LAY005");
        yield return new("pagination-right-ink-overflow", "A fixed right-edge paragraph would clip its outline.", HorizontalFixed(94),
            ExpectedDiagnostic: "LAY005");
        yield return new("pagination-horizontal-heading-ink", "Flow keeps the complete heading outline inside either physical edge.",
            Document("Horizontal heading ink", HorizontalFlow(0, "left", heading: true), HorizontalFlow(94, "right", heading: true)), 2,
            AuthoredPages: [new(100, 40, "A", Baselines: [25]), new(100, 40, "A", Baselines: [25])],
            InkRegions: [new(1, new(0, 15.8, 2, 1.1)), new(2, new(98, 14.3, 2, .8))]);
        yield return new("pagination-left-heading-overflow", "A fixed left-edge heading would clip its outline.",
            HorizontalFixed(0, heading: true), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-right-heading-overflow", "A fixed right-edge heading would clip its outline.",
            HorizontalFixed(94, heading: true), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-horizontal-table-ink", "Original flow headers keep their complete outline at either page edge.",
            Document("Horizontal table ink", HorizontalTable(0, "table-left"), HorizontalTable(94, "table-right")), 2,
            AuthoredPages: [new(100, 40, "A", Baselines: [25]), new(100, 40, "A", Baselines: [25])],
            InkRegions: [new(1, new(0, 15.8, 2, 1.1)), new(2, new(98, 14.3, 2, .8))]);
        yield return new("pagination-heading-wrapped-table-exact", "Wrapping a fitting table in a stack preserves its actual ink clearance.",
            WrappedTable(28), AuthoredPages: [new(100, 28, "AV", Baselines: [18, 8])],
            InkRegions: [new(1, new(5, 10.5, 4, 1.3)), new(1, new(12, 10.5, 4, 1.3), HasInk: false)]);
        yield return new("pagination-heading-wrapped-table-overflow", "A wrapped table and its kept heading reject just below exact fit.",
            WrappedTable(27.999999), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-stack-raised-table", "A raised header moves clear of the previous descender inside a stack.",
            StackedRaisedHeader(), AuthoredPages: [new(100, 40, "AA", Baselines: [30, 8.5])],
            RasterSamples: [new(1, 7.5, 10, new(220, 0, 20), Tolerance: 6),
                new(1, 7.5, 15, new(0, 0, 180), Tolerance: 6), new(1, 13, 14, new(220, 230, 245))]);
        yield return new("pagination-table-blank-row-underlay", "Both blank table surfaces preserve the earlier large descender.",
            BlankTableUnderlay(), AuthoredPages: [new(200, 200, "A", Baselines: [60])],
            RasterSamples: [new(1, 12, 160, Ink), new(1, 25, 175, new(245, 245, 245))]);
        yield return new("pagination-neighboring-cell-ink", "A neighboring cell fill does not cover original, repeated or fixed header ink.",
            NeighboringCellInk(), 3,
            AuthoredPages: [new(100, 60, "AV"), new(100, 60, "AV"), new(100, 60, "AV")],
            InkRegions: [new(1, new(16, 17, 1, 4)), new(2, new(16, 17, 1, 4)), new(3, new(16, 17, 1, 4)),
                new(1, new(18, 17, 1, 4), HasInk: false)]);
        yield return new("pagination-curve-page-edge", "The curve fits the physical page even when its control point lies outside.",
            CurvedInkEdge("curve-edge"), 2,
            AuthoredPages: [new(100, 40, "A", Baselines: [18]), new(102, 40, "A", Baselines: [18])],
            InkRegions: [new(1, new(99, 1, 1, 9)), new(2, new(99, 1, 1, 9)),
                new(2, new(100, 1, 1, 9), HasInk: false)]);
        yield return new("pagination-compound-curve-page-edge", "An unhinted identity component preserves the curve and its fit.",
            CurvedInkEdge("compound-curve-edge"), 2,
            AuthoredPages: [new(100, 40, "A", Baselines: [18]), new(102, 40, "A", Baselines: [18])],
            InkRegions: [new(1, new(99, 1, 1, 9)), new(2, new(99, 1, 1, 9)),
                new(2, new(100, 1, 1, 9), HasInk: false)]);
        yield return new("pagination-dense-curve-page-edge", "The same curve fits on either side of the raw point count boundary.",
            CurvedInkEdge("curve-256", "curve-257"), 4, AuthoredPages: [.. OutlinePages(2)],
            InkRegions: [.. OutlineRegions(2, 99)]);
        yield return new("pagination-retraced-page-edge", "Unpainted straight and quadratic retraces leave the visible glyph inside the page.",
            CurvedInkEdge("retrace-straight", "retrace-split", "retrace-quadratic"), 6, AuthoredPages: [.. OutlinePages(3)],
            InkRegions: [.. OutlineRegions(3, 98)]);
        yield return new("pagination-table-successor-footprint", "Flat and nested tables allow the same raised following glyph without shrinking footer clearance.",
            TableSuccessorFootprint(), 6,
            AuthoredPages: [.. Enumerable.Repeat(new AuthoredPage(100, 28, "A", Baselines: [0]), 3),
                .. Enumerable.Repeat(new AuthoredPage(100, 29.6, "VA", Baselines: [19.6, 0]), 3)],
            InkRegions: [.. Enumerable.Range(1, 6).Select(page => new RasterInkRegion(page, new(40, 10, 4, 9)))]);
        yield return new("pagination-table-successor-surface", "A raised paragraph clears the earlier opaque table in flat and stacked flow.",
            OpaqueTablePredecessor(37.6, includeDirect: true), 2,
            AuthoredPages: [new(100, 37.6, "VA", Baselines: [29.6, 0]), new(100, 37.6, "VA", Baselines: [29.6, 0])],
            InkRegions: [new(1, new(39, 19, 8, 8)), new(2, new(39, 19, 8, 8)),
                new(1, new(50, 19, 8, 8), HasInk: false), new(2, new(50, 19, 8, 8), HasInk: false)]);
        yield return new("pagination-table-successor-surface-overflow", "The atomic pair rejects when its following text would cross the painted surface.",
            OpaqueTablePredecessor(37.599999, includeDirect: false), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-table-separated-ink", "The table clears two independent glyphs and the transparent corner of one outline.",
            SeparatedRaisedInk(), 6,
            AuthoredPages: [.. Enumerable.Repeat(new AuthoredPage(100, 28, "VA", Baselines: [0]), 2),
                .. Enumerable.Repeat(new AuthoredPage(100, 28, "V                A", Baselines: [0]), 2),
                .. Enumerable.Repeat(new AuthoredPage(100, 33, "A", Baselines: [0]), 2)],
            InkRegions: [new(1, new(40, 8, 6, 10)), new(2, new(40, 8, 6, 10)),
                new(3, new(45, 8, 7, 10)), new(4, new(45, 8, 7, 10)),
                new(5, new(7, 19, 6, 5)), new(6, new(7, 19, 6, 5))]);
        yield return new("pagination-table-clamped-ink", "Clearance accounts for the text origin after it moves inward from a physical edge.",
            ClampedInkAfterTable(), 3,
            AuthoredPages: [new(100, 28, "A", Baselines: [0]), new(100, 37.6, "A", Baselines: [0]), new(100, 37.6, "A", Baselines: [0])],
            InkRegions: [new(1, new(94.4, 8, 5.6, 10)), new(2, new(94.4, 18.5, 5.6, 9)), new(3, new(94.4, 18.5, 5.6, 9))]);
        yield return new("pagination-retraced-dense-edge", "Adding vertices outside the ink does not restore a canceled spur at the page edge.",
            CurvedInkEdge("retrace-255", "retrace-257"), 4, AuthoredPages: [.. OutlinePages(2)], InkRegions: [.. OutlineRegions(2, 98)]);
        yield return new("pagination-serialized-ink-fit", "Canonical text origins keep the full glyph inside each physical page edge.",
            Document("Serialized glyph fit", [.. Enumerable.Range(0, 4).Select(index => SerializedInkPage(index, fitting: true))]), 4,
            AuthoredPages: [new(100, 40.000001, "A", Baselines: [1.9]), new(100, 40, "A", Baselines: [20.4]),
                new(100, 50, "A", Baselines: [27.999998]), new(100, 50, "A", Baselines: [27.999998])]);
        string[] axes = ["bottom", "top", "left", "right"];
        for (var index = 0; index < axes.Length; index++)
            yield return new("pagination-serialized-ink-overflow-" + axes[index], "A rounded text origin would put glyph ink outside the physical page.",
                Document("Serialized glyph overflow", SerializedInkPage(index, fitting: false)), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-serialized-flow", "A paragraph or continuation whose emitted origin would clip moves to the next page.",
            SerializedFlow(), 6,
            AuthoredPages: [new(100, 40.000001, "V", Baselines: [30.000001]), new(100, 40.000001, "A", Baselines: [29.999999]),
                new(100, 21.900003, "A", Baselines: [11.900002]), new(100, 21.900003, "A", Baselines: [11.900002]),
                new(100, 40.000001, "VA", Baselines: [30.000001, 1.900001]),
                new(100, 21.900003, "AA", Baselines: [11.900002, 1.900001])],
            InkRegions: [new(2, new(5, 10.2, 4, 1.3)), new(4, new(5, 10.2, 4, 1.3)),
                new(5, new(0, 38.5, 3, 1.5)), new(6, new(0, 20.4, 3, 1.5))]);
        yield return new("pagination-serialized-footer", "A zero-margin footer chooses the nearest safe emitted text baseline.",
            SerializedFooter(),
            AuthoredPages: [new(100, 40, "VA", Baselines: [30, 1.900001])],
            InkRegions: [new(1, new(0, 38.5, 3, 1.5)), new(1, new(12, 38.5, 4, 1.5), HasInk: false)]);
        yield return new("pagination-serialized-contact", "A rounded glyph may fit exactly and raised text moves inward when needed.",
            SerializedContact(), 6,
            AuthoredPages: [new(100, 40, "A", Baselines: [1.9]), new(100, 40, "VA", Baselines: [30, 1.9]),
                new(100, 40, "A", Baselines: [20.399974]), new(100, 40, "A", Baselines: [20.399974]),
                new(100, 19.6, "A", Baselines: [0]), new(100, 19.6, "A", Baselines: [0])],
            InkRegions: [new(1, new(0, 38.5, 3, 1.5)), new(2, new(0, 38.5, 3, 1.5)),
                new(3, new(1, 1, 4, 6)), new(4, new(1, 1, 4, 6)),
                new(5, new(1, 1, 4, 6)), new(6, new(1, 1, 4, 6))]);
        yield return new("pagination-serialized-top-flow-overflow", "The page below exact emitted top contact has no safe flow placement.",
            Document("Rounded top without space", SerializedTopContact("top-short", 9.5999994, nested: false)), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-serialized-table", "Tables and repeated headers follow the row that cannot be painted at the rounded baseline.",
            SerializedTable(), 6,
            AuthoredPages: [new(100, 50, "V", Baselines: [40]), new(100, 50, "A", Baselines: [31.999999]),
                new(100, 50, "V", Baselines: [40]), new(100, 50, "A", Baselines: [31.999999]),
                new(100, 80, "VVV", Baselines: [70, 39.420002, 21.420001]),
                new(100, 80, "VA", Baselines: [61.999999, 43.999998])],
            InkRegions: [new(2, new(3, 18, 8, 3)), new(4, new(3, 18, 8, 3)), new(6, new(3, 36, 8, 3))]);
        yield return new("pagination-serialized-footer-clear", "Emitted body and footer ink remain separate when their geometry fits.",
            SerializedFooterContact(1.49999656), AuthoredPages: [new(100, 38, "AA", Baselines: [26.500001, 5])],
            InkRegions: [new(1, new(1, 15, 5, 5)), new(1, new(11, 15, 4, 5), HasInk: false)]);
        yield return new("pagination-serialized-footer-overlap", "An emitted body contour that meets the footer cannot fit.",
            SerializedFooterContact(1.49999756), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-serialized-stack", "Adjacent glyphs in a nested flow group clear each other at the emitted origins.",
            SerializedStackContact(), 4,
            AuthoredPages: [.. Enumerable.Repeat(new AuthoredPage(100, 40, "AA", Baselines: [29.999998, 8.499997]), 4)],
            InkRegions: [.. Enumerable.Range(1, 4).SelectMany(page => new RasterInkRegion[]
            {
                new(page, new(5, 6, 3, 5)), new(page, new(1, 14, 4, 5))
            })]);
        yield return new("pagination-serialized-table-surface", "The emitted table fill clears the raised footer on direct and nested pages.",
            SerializedTableSurface(fitting: true), 2,
            AuthoredPages: [.. Enumerable.Repeat(new AuthoredPage(100, 51, "VA", Baselines: [32.600005, 5.000001]), 2)],
            RasterSamples: [new(1, 94, 24, new(220, 230, 245)), new(2, 94, 24, new(220, 230, 245)),
                new(1, 94, 28, white), new(2, 94, 28, white)]);
        yield return new("pagination-serialized-table-surface-overlap", "The rounded table fill would occupy the raised footer's ink zone.",
            SerializedTableSurface(fitting: false), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-serialized-surface-ink", "Raised glyph ink clears blank table fill and the preceding painted table heading.",
            SerializedSurfaceInk(), 4,
            AuthoredPages: [new(100, 60, "A", Baselines: [22.399974]), new(100, 60, "A", Baselines: [22.399974]),
                new(100, 60, "AA", Baselines: [41.999999, 18.979973]), new(100, 60, "AA", Baselines: [41.999999, 18.979973])],
            InkRegions: [new(1, new(1, 20, 5, 7)), new(2, new(1, 20, 5, 7)), new(3, new(1, 23, 5, 7)), new(4, new(1, 23, 5, 7)),
                new(1, new(15, 20, 4, 7), HasInk: false)]);
        yield return new("pagination-serialized-kept-heading", "A heading moves with its first paragraph when their emitted separation cannot fit.",
            SerializedKeptHeading(), 6,
            AuthoredPages: [new(100, 40, "V", Baselines: [32]), new(100, 40, "AA", Baselines: [29.999998, 8.499997]),
                new(100, 31.500003, "V", Baselines: [23.500003]), new(100, 31.500003, "AA", Baselines: [21.500001, 0]),
                new(100, 52.400002, "A", Baselines: [32.400002]), new(100, 52.400002, "AA", Baselines: [42.4, 20.899999])]);
        yield return new("pagination-serialized-underlay", "Only a table fill or border that touches earlier ink paints behind it.",
            SerializedUnderlay(), 4,
            AuthoredPages: [.. Enumerable.Repeat(new AuthoredPage(100, 40, "A", Baselines: [29.999998]), 4)],
            InkRegions: [.. Enumerable.Range(1, 4).Select(page => new RasterInkRegion(page, new(5, 6, 3, 5)))]);
        yield return new("pagination-serialized-group-underlay", "Natural rows and positioned sections preserve neighboring descender paint.",
            SerializedGroupUnderlay(), 6,
            AuthoredPages: [new(100, 40, "AV", Baselines: [30, 20]), new(100, 40, "A", Baselines: [30]),
                new(100, 40, "AV", Baselines: [30, 27]), new(101, 40, "AV", Baselines: [30, 10]),
                new(100, 40, "VA", Baselines: [30, 12]), new(100, 40, "VA", Baselines: [30])],
            InkRegions: [new(1, new(5, 10.1, 2, 1.5)), new(2, new(10.95, 9.2, 1.1, 1.7)),
                new(3, new(11.6, 9.5, .4, 1.2)), new(4, new(10.95, 9.2, 1.1, 1.7)),
                new(5, new(17, 27.1, .9, 1.1)), new(6, new(10.15, 10.7, .8, 1.5))]);
        var foreground = new PdfColor(230, 32, 54);
        yield return new("pagination-serialized-unrelated-surface-color", "A table in an empty glyph corner cannot reorder overlapping letters.",
            SerializedUnrelatedSurfaceColor(foreground), 4,
            AuthoredPages: [new(1000, 400, "AA", Baselines: [300]), new(1000, 400, "AA", Baselines: [300]),
                new(1000, 400, "AA", Baselines: [280, 300]), new(1000, 400, "AA", Baselines: [280, 300])],
            RasterSamples: [new(1, 112, 101, foreground), new(2, 112, 101, foreground),
                new(3, 112, 111, foreground), new(4, 112, 111, foreground)]);
        var cover = new PdfColor(4, 215, 100);
        var dark = new PdfColor(24, 43, 59);
        yield return new("pagination-section-paint-order", "A table protects visible outside ink and preserves prior occlusions in a positioned section.",
            SectionPaintOrder(cover), 8,
            AuthoredPages: [new(500, 300, "V"), new(500, 300, "A"), new(500, 300, "VA"), new(500, 300, "AA"),
                new(500, 300, "V"), new(500, 300, "A"), new(500, 300, "VA"), new(500, 300, "AA")],
            RasterSamples: [new(1, 112, 99, cover), new(2, 112, 99, dark), new(3, 112, 99, cover), new(4, 112, 99, dark),
                new(5, 112, 99, cover), new(6, 112, 99, cover), new(7, 112, 99, cover), new(8, 112, 99, cover),
                new(1, 160, 50, cover), new(2, 160, 50, cover), new(3, 187, 50, cover), new(4, 187, 50, cover),
                new(5, 130, 50, cover), new(6, 130, 50, cover), new(7, 137, 50, cover), new(8, 137, 50, cover)]);
        yield return new("pagination-serialized-table-row-contact", "Fixed, stacked and flowing tables preserve emitted header ink at the first body row.",
            SerializedTableRowContact(), 6,
            AuthoredPages: [.. Enumerable.Repeat(new AuthoredPage(100, 100, "A", Baselines: [79.999998]), 6)],
            InkRegions: [.. Enumerable.Range(1, 6).SelectMany(page => new RasterInkRegion[]
            {
                new(page, new(page <= 3 ? 5 : 10, 11, 6, 8)),
                new(page, new(page <= 3 ? 5 : 10, 21, 2, 2.33))
            })]);
        var pageEdges = TablePageEdges();
        var black = new PdfColor(0, 0, 0);
        yield return new("pagination-table-page-edges", "Rounded table borders and fills stay inside the physical page.",
            pageEdges, 11, Probe: new VerificationProbe(ScaleMark: new(7, new(5, 40, 10, 10))),
            AuthoredPages: [new(100, 40, "A"), new(100, 40, "A"), new(.000001, 40, null),
                new(.000004, 40, null), new(.000004, 40, null), new(.000004, 40, null), new(20, 60, "", HasInk: true),
                new(.000001, 40, null), .. Enumerable.Repeat(new AuthoredPage(20, 300, "", HasInk: true), 3)],
            RasterSamples: [new(7, 10, 9, black, 0), new(7, 10, 27, black, 0), new(7, 10, 45, black, 0), new(7, 10, 58, white, 0),
                .. Enumerable.Range(9, 3).SelectMany(page => new RasterSample[]
                {
                    new(page, 10, 9, black, 0), new(page, 10, 27, black, 0), new(page, 10, 45, black, 0),
                    new(page, 10, 63, black, 0), new(page, 10, 81, black, 0), new(page, 10, 99, black, 0),
                    new(page, 10, 117, black, 0), new(page, 10, 150, white, 0),
                })]);
        var shortEdge = pageEdges.Pages[6];
        var shortFlow = shortEdge.Flow!;
        var rowTable = (PdfTable)shortFlow.Content[0];
        var hiddenEdge = shortEdge with
        {
            Flow = shortFlow with { Content = [rowTable with { Style = rowTable.Style! with { TableFill = white } }] },
        };
        yield return new("verification-edge-table-paint", "Table paint is visible above the clear paper margin.",
            Document("Table paint and clear margin", shortEdge),
            Probe: new VerificationProbe(Ink: new(5, 40, 10, 10), ScaleMark: new(1, new(5, 40, 10, 10))),
            AuthoredPages: [new(20, 60, "", HasInk: true)],
            RasterSamples: [new(1, 10, 45, black, 0), new(1, 10, 58, white, 0)]);
        yield return new("verification-edge-table-paint-hidden", "White table body fill keeps the same narrow-sheet geometry and visible header.",
            Document("Table paint and clear margin", hiddenEdge),
            Probe: new VerificationProbe(Fault: "paint", Ink: new(5, 40, 10, 10)),
            AuthoredPages: [new(20, 60, "", HasInk: true)],
            RasterSamples: [new(1, 10, 45, white, 0), new(1, 10, 58, white, 0)]);
        yield return new("pagination-serialized-last-cell-edge", "Independently rounded cell widths determine whether the table underlays neighboring ink.",
            SerializedLastCellEdge(), 6,
            AuthoredPages: [.. Enumerable.Repeat(new AuthoredPage(100, 40, "A", Baselines: [30]), 6)],
            InkRegions: [.. Enumerable.Range(1, 6).Select(page => new RasterInkRegion(page, new(11.5, 10.8, 1.7, 1.1)))]);
        yield return new("pagination-serialized-last-cell-reflow", "A paragraph clears the last emitted cell or advances to the following page.",
            SerializedLastCellReflow(), 5,
            AuthoredPages: [new(100, 28, ""), new(100, 28, "A"), new(100, 28, ""), new(100, 28, "A"), new(100, 28, "A")]);
        var exactEmpty = EmptyBodyPage("Reserved exact", 40, body: false);
        var nearEmpty = EmptyBodyPage("Reserved above", 40.000001, body: false);
        var fractionalEmpty = new PdfPage(Size(120, 20.5), [], Flow: new PdfPageFlow([new PdfPageBreak("reserved-break")],
            new PdfInsets(.4, 5, .1, 5), Header: "V", Footer: "V")) { Label = "Fractional reserve" };
        yield return new("pagination-empty-body-fit", "An empty reserved leaf permits its two decorations to use the available height.",
            EmptyBodyDocument(exactEmpty, nearEmpty, fractionalEmpty), 4,
            AuthoredPages: [new(120, 40, "AV", "Reserved exact"), new(120, 40.000001, "AV", "Reserved above"),
                new(120, 20.5, "VV", "Fractional reserve"), new(120, 20.5, "VV", "4")]);
        yield return new("pagination-empty-body-below", "The reserved leaf rejects when its decorations exceed the available height.",
            EmptyBodyDocument(EmptyBodyPage("Reserved below", 39.999999, body: false)), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-nonempty-body-no-space", "A real body line requires room beyond the decorations.",
            EmptyBodyDocument(EmptyBodyPage("No body room", 40.000001, body: true)), ExpectedDiagnostic: "LAY005");
        var emptyHeight = new PdfPage(Size(120, 20), [], Flow: new PdfPageFlow([], new PdfInsets(10))) { Label = "Empty height" };
        var emptyWidth = new PdfPage(Size(20, 120), [], Flow: new PdfPageFlow([new PdfPageBreak("empty-break")], new PdfInsets(10)))
        { Label = "Empty width" };
        yield return new("pagination-empty-inset-fit", "An exact empty body can reserve a blank page or add a blank continuation.",
            Document("Exact blank insets", emptyHeight, emptyWidth), 3,
            AuthoredPages: [new(120, 20, "", "Empty height"), new(20, 120, "", "Empty width"), new(20, 120, "", "3")]);
        yield return new("pagination-empty-inset-below", "Blank-page margins cannot use more than the page height.",
            Document("Out-of-range blank insets", emptyHeight with { Size = Size(120, 19.999999) }), ExpectedDiagnostic: "LAY005");
        yield return new("pagination-raised-table-predecessor", "Raised table ink clears each actual preceding cell surface in fixed and flowing placements.",
            RaisedTablePredecessor(), 7, AuthoredPages: [.. Enumerable.Repeat(new AuthoredPage(120, 100, "A"), 7)],
            InkRegions: [.. Enumerable.Range(1, 7).Select(page => new RasterInkRegion(page, new(5, 19, 3, 5)))]);
        yield return new("pagination-serialized-nested-heading", "A kept heading and stack fit together at the final emitted origin.",
            SerializedNestedHeading(64.300030), AuthoredPages: [new(100, 64.30003, "AAA")],
            Probe: new VerificationProbe(LinkTarget: "nested-heading", BookmarkPoint: new(1, 5, 64.30003)));
        yield return new("pagination-serialized-nested-heading-overflow", "A kept heading cannot occupy a page without its nested follower.",
            SerializedNestedHeading(64.30002925), ExpectedDiagnostic: "LAY005");
    }

    private static PdfDocument SerializedFlow()
    {
        PdfPage SeparateParagraphs(string id, double height)
        {
            var seed = new PdfParagraph(id + "-seed", "V") { Style = DescenderStyle with { ParagraphSpacing = 18.09999862 } };
            var next = new PdfParagraph(id + "-line", "A") { Style = DescenderStyle with { FontSize = 10.000002 } };
            return new PdfPage(Size(100, height), [], Flow: new PdfPageFlow([seed, next], new PdfInsets(0)));
        }

        PdfPage Continuation(string id, double height)
        {
            var text = new PdfParagraph(id, "A\nA") { Style = DescenderStyle with { FontSize = 10.000001, LineSpacing = 1.00000004 } };
            return new PdfPage(Size(100, height), [], Flow: new PdfPageFlow([text], new PdfInsets(0)));
        }

        return Document("Serialized flow origins", SeparateParagraphs("first", 40.00000051), Continuation("continuation", 21.9000027),
            SeparateParagraphs("neighbor", 40.00000149), Continuation("neighbor-continuation", 21.90000299));
    }

    private static PdfDocument SerializedFooter()
    {
        var body = new PdfParagraph("body", "V") { Style = DescenderStyle };
        var page = new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([body], new PdfInsets(0), Footer: "A"));
        var footer = DescenderStyle with { FontSize = 10.000001 };
        return Document("Serialized footer origin", page) with
        {
            Theme = new PdfTheme { Roles = ImmutableDictionary<string, PdfStyle>.Empty.Add("Footer", footer) }
        };
    }

    private static PdfDocument SerializedContact()
    {
        var single = new PdfParagraph("single", "A") { Style = DescenderStyle };
        var seed = new PdfParagraph("seed", "V") { Style = DescenderStyle with { ParagraphSpacing = 18.10000031 } };
        var next = new PdfParagraph("next", "A") { Style = DescenderStyle };
        var raised = DescenderStyle with { Font = "raised-table", FontSize = 10.000013 };
        return Document("Serialized contacts",
            new PdfPage(Size(100, 40.00000049), [], Flow: new PdfPageFlow([single], new PdfInsets(28.10000031, 0, 0, 0))),
            new PdfPage(Size(100, 40.00000049), [], Flow: new PdfPageFlow([seed, new PdfStack("stack", [next])], new PdfInsets(0))),
            new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([new PdfParagraph("raised-text", "A") { Style = raised }], new PdfInsets(0))),
            new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([new PdfTable("raised-row", ["A"], []) { Style = raised }], new PdfInsets(0))),
            SerializedTopContact("tip-direct", 9.5999997, nested: false), SerializedTopContact("tip-stack", 9.5999997, nested: true));
    }

    private static PdfPage SerializedTopContact(string id, double top, bool nested)
    {
        var paragraph = new PdfParagraph(id, "A") { Style = DescenderStyle with { Font = "raised-table" } };
        PdfBlock block = nested ? new PdfStack(id + "-group", [paragraph]) : paragraph;
        return new PdfPage(Size(100, top + 10), [], Flow: new PdfPageFlow([block], new PdfInsets(top, 0, 0, 0)));
    }

    private static PdfDocument SerializedTable()
    {
        var rowStyle = DescenderStyle with { FontSize = 18.000001 };
        PdfPage FirstRow(string id, bool nested)
        {
            var seed = new PdfParagraph(id + "-seed", "V") { Style = DescenderStyle with { ParagraphSpacing = 18.57999875 } };
            var table = new PdfTable(id + "-table", ["A"], []) { Style = rowStyle };
            PdfBlock block = nested ? new PdfStack(id + "-stack", [table]) : table;
            return new PdfPage(Size(100, 50), [], Flow: new PdfPageFlow([seed, block], new PdfInsets(0)));
        }

        var repeated = new PdfPage(Size(100, 80), [], Flow: new PdfPageFlow(
            [new PdfParagraph("repeat-seed", "V") { Style = DescenderStyle with { ParagraphSpacing = 12.57999675 } },
             new PdfTable("repeated", ["V"], [["V"], ["A"]]) { Style = rowStyle }], new PdfInsets(0)));
        return Document("Serialized table origins", FirstRow("direct", nested: false), FirstRow("nested", nested: true), repeated);
    }

    private static PdfDocument SerializedFooterContact(double margin)
    {
        var body = new PdfParagraph("body", "A") { Style = DescenderStyle with { FontSize = 10.000002, Padding = new PdfInsets(0, 0, 0, 3.85) } };
        var page = new PdfPage(Size(100, 38), [], Flow: new PdfPageFlow([body], new PdfInsets(margin, 0, 0, 0), Footer: "A"));
        var footer = DescenderStyle with { Font = "raised-table", LineSpacing = 1.5 };
        return Document("Serialized footer clearance", page) with
        { Theme = new PdfTheme { Roles = ImmutableDictionary<string, PdfStyle>.Empty.Add("Footer", footer) } };
    }

    private static PdfDocument SerializedStackContact()
    {
        PdfPage Placement(int variant)
        {
            var id = FormattableString.Invariant($"stack-contact-{variant}");
            var first = new PdfParagraph(id + "-first", "A")
            { Style = DescenderStyle with { FontSize = 10.000002, Padding = new PdfInsets(0, 0, 0, 3.85) } };
            var second = new PdfParagraph(id + "-second", "A")
            { Style = DescenderStyle with { Font = "raised-table" } };
            var stack = new PdfStack(id + "-stack", [first, second]);
            const double inset = .00000023;
            return variant switch
            {
                0 => new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([first, second], new PdfInsets(0))),
                1 => new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([stack], new PdfInsets(0))),
                2 => new PdfPage(Size(100, 40), [At(stack, 0, inset, 100, 39)]),
                _ => new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow(
                    [new PdfRow(id + "-row", [new(PdfColumn.Weight(), stack)])], new PdfInsets(inset, 0, 0, 0)))
            };
        }

        return Document("Serialized stack clearance", Placement(0), Placement(1), Placement(2), Placement(3));
    }

    private static PdfDocument SerializedTableSurface(bool fitting)
    {
        PdfPage Placement(bool nested)
        {
            var id = nested ? "nested" : "direct";
            var table = new PdfTable(id + "-table", ["V"], []) { Style = DescenderStyle with { BorderWidth = 0 } };
            PdfBlock block = nested ? new PdfStack(id + "-stack", [table]) : table;
            return new PdfPage(Size(100, fitting ? 51 : 50.99999955), [],
                Flow: new PdfPageFlow([block], new PdfInsets(fitting ? 8.3999952 : 8.39999508, 0, 0, 0), Footer: "A"));
        }

        var footer = DescenderStyle with { Font = "raised-table", FontSize = 10.000002, LineSpacing = 1.5 };
        var document = fitting ? Document("Serialized table surface", Placement(nested: false), Placement(nested: true))
            : Document("Serialized table surface overlap", Placement(nested: false));
        return document with { Theme = new PdfTheme { Roles = ImmutableDictionary<string, PdfStyle>.Empty.Add("Footer", footer) } };
    }

    private static PdfDocument SerializedSurfaceInk()
    {
        PdfPage Placement(bool withHeader, bool nested)
        {
            var id = FormattableString.Invariant($"ink-surface-{withHeader}-{nested}");
            var table = new PdfTable(id + "-table", [withHeader ? "A" : ""], [])
            {
                Style = withHeader
                    ? DescenderStyle with { FontSize = 18, Padding = new PdfInsets(0, 0, 0, 4.650003), BorderWidth = 0 }
                    : DescenderStyle with { BorderWidth = 0, TableHeaderFill = new(0, 0, 0) }
            };
            var raised = new PdfParagraph(id + "-raised", "A")
            { Style = DescenderStyle with { Font = "raised-table", FontSize = 10.000013 } };
            return new PdfPage(Size(100, 60), [], Flow: new PdfPageFlow(
                nested ? [new PdfStack(id + "-group", [table, raised])] : [table, raised],
                new PdfInsets(withHeader ? .00000051 : 0, 0, 0, 0)));
        }

        return Document("Serialized table and subsequent ink", Placement(withHeader: false, nested: false),
            Placement(withHeader: false, nested: true), Placement(withHeader: true, nested: false), Placement(withHeader: true, nested: true));
    }

    private static PdfDocument SerializedKeptHeading()
    {
        PdfPage Placement(string id, double height, string seedText, double size, double spacing)
        {
            var seed = new PdfParagraph(id + "-seed", seedText)
            { Style = DescenderStyle with { FontSize = size, ParagraphSpacing = spacing } };
            var heading = new PdfHeading(id, 1, "A")
            { Style = DescenderStyle with { FontSize = 10.000002, Padding = new PdfInsets(0, 0, 0, 3.85) } };
            var next = new PdfParagraph(id + "-follower", "A") { Style = DescenderStyle with { Font = "raised-table" } };
            return new PdfPage(Size(100, height), [], Flow: new PdfPageFlow([seed, heading, next], new PdfInsets(0)));
        }

        return Document("A kept heading at emitted precision",
            Placement("kept-title", 40, "V", 8, .4999976),
            Placement("fresh-title", 31.5000028, "V", 8, .0000004),
            Placement("shifted-title", 52.4000018, "A", 20, 0));
    }

    private static PdfDocument SerializedUnderlay()
    {
        PdfPage Placement(int variant, double spacing, double thickness)
        {
            var id = FormattableString.Invariant($"underlay-{variant}");
            var text = new PdfParagraph(id + "-ink", "A")
            { Style = DescenderStyle with { FontSize = 10.000002, Padding = new PdfInsets(0, 0, 0, 3.85), ParagraphSpacing = spacing } };
            var table = new PdfTable(id + "-table", [""], [])
            {
                Style = DescenderStyle with
                { BorderWidth = thickness, BorderColor = new(255, 255, 255), TableHeaderFill = new(255, 255, 255) }
            };
            ImmutableArray<PdfBlock> blocks = variant switch
            {
                1 => [text, new PdfStack(id + "-table-group", [table])],
                3 => [new PdfRow(id + "-row", [new(PdfColumn.Weight(), new PdfStack(id + "-group", [text, table]))])],
                _ => [text, table]
            };
            return new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow(blocks, new PdfInsets(0)));
        }

        return Document("Serialized table underlay", Placement(0, 1.9000004, 0), Placement(1, 1.9000004, .6000006),
            Placement(2, 1.9000006, 0), Placement(3, 1.9000006, .6000006));
    }

    private static PdfDocument SerializedGroupUnderlay()
    {
        var foreground = new PdfParagraph("outside", "A") { Style = DescenderStyle };
        var header = new PdfTable("inner-table", ["V"], [])
        { Style = DescenderStyle with { TableHeaderFill = new(255, 255, 255), BorderWidth = 0 } };
        var section = new PdfSection("holder", [At(header, 0, 0, 90, 18)]);
        var beside = foreground with { Id = "inside" };
        var blank = header with { Id = "beside-table", Headers = [""] };
        var row = new PdfRow("row", [new(PdfColumn.Fixed(6), beside), new(PdfColumn.Weight(), blank)]);
        var low = new PdfParagraph("low", "V") { Style = DescenderStyle with { FontSize = 1, Padding = new PdfInsets(12, 0, 0, 0) } };
        var third = new PdfRow("three-cells", [new(PdfColumn.Fixed(6), foreground with { Id = "row-first" }),
            new(PdfColumn.Fixed(.6), low), new(PdfColumn.Weight(), blank with { Id = "third-table" })]);
        var sectionCell = new PdfSection("section-cell",
            [At(blank with { Id = "cell-table" }, 0, 0, 89, 18), At(Text("section-v", "V") with { Style = DescenderStyle }, 50, 20, 20, 12)]);
        var nestedRow = new PdfRow("section-row", [new(PdfColumn.Fixed(6), foreground with { Id = "before-section" }),
            new(PdfColumn.Weight(), sectionCell)]);
        var between = new PdfSection("between",
            [At(blank with { Id = "between-table" }, 0, 0, 6, 18),
                At(foreground with { Id = "section-letter" }, 0, 18, 6, 10)]);
        var after = blank with { Id = "after-table", Rows = [[""]], Style = blank.Style with { TableFill = new(255, 255, 255) } };
        var relocated = new PdfRow("relocated-section",
            [new(PdfColumn.Fixed(6), Text("before-letter", "V") with { Style = DescenderStyle }),
                new(PdfColumn.Fixed(6), between), new(PdfColumn.Weight(), after)]);
        var distant = new PdfSection("distant",
            [At(blank with { Id = "distant-table" }, 10, 0, 70, 18), At(foreground with { Id = "distant-letter" }, 0, 0, 6, 10)]);
        var disjoint = new PdfRow("disjoint-table", [new(PdfColumn.Fixed(6), header with { Id = "first-cell-header" }),
            new(PdfColumn.Weight(), distant)]);
        var margins = new PdfInsets(0, 0, 0, 5);
        return Document("Table surfaces in natural groups",
            new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([foreground, section], margins)),
            new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([row], margins)),
            new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([third], margins)),
            new PdfPage(Size(101, 40), [], Flow: new PdfPageFlow([nestedRow], margins)),
            new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([relocated], margins)),
            new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([disjoint], margins)));
    }

    private static PdfDocument SerializedUnrelatedSurfaceColor(PdfColor foreground)
    {
        PdfPage Placement(double firstPadding, double top)
        {
            var id = FormattableString.Invariant($"color-{top}");
            var style = DescenderStyle with { FontSize = 100, BorderWidth = 0, TableHeaderFill = new(255, 255, 255) };
            var first = new PdfTable(id + "-first", ["A"], []) { Style = style with { Padding = new PdfInsets(firstPadding, 0, 0, 0) } };
            var letter = new PdfParagraph(id + "-foreground", "A") { Style = style with { TextColor = foreground } };
            var later = new PdfTable(id + "-later", [""], []) { Style = style };
            var section = new PdfSection(id + "-holder", [At(letter, 0, 0, 60, 100), At(later, 0, top, 700, 180)]);
            var row = new PdfRow(id + "-row", [new(PdfColumn.Fixed(60), first), new(PdfColumn.Weight(), section)]);
            return new PdfPage(Size(1000, 400), [], Flow: new PdfPageFlow([row], new PdfInsets(0, 0, 0, 50)));
        }

        return Document("Keep overlapping glyph colors", Placement(0, 110), Placement(0, 200), Placement(20, 122), Placement(20, 123));
    }

    private static PdfDocument SerializedLastCellEdge()
    {
        PdfPage Placement(double left, bool stacked)
        {
            var id = FormattableString.Invariant($"cell-edge-{left}-{stacked}");
            var earlier = new PdfParagraph(id + "-earlier", "A") { Style = DescenderStyle with { Padding = new PdfInsets(0, 0, 0, left) } };
            var table = new PdfTable(id + "-table", ["", ""], [], [PdfColumn.Fixed(5.0000006), PdfColumn.Fixed(6.0000014)])
            { Style = DescenderStyle with { TableHeaderFill = new(255, 255, 255), BorderWidth = 0 } };
            ImmutableArray<PdfBlock> blocks = stacked ? [new PdfStack(id + "-group", [earlier, table])] : [earlier, table];
            return new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow(blocks, new PdfInsets(0)));
        }

        return Document("Use the last rounded table cell", [.. new[] { 12d, 12.000001, 12.000002 }.SelectMany(left => new[]
        {
            Placement(left, stacked: false), Placement(left, stacked: true)
        })]);
    }

    private static PdfDocument SectionPaintOrder(PdfColor cover)
    {
        PdfPage Placement(string glyph, int mode)
        {
            var id = FormattableString.Invariant($"paint-{glyph}-{mode}");
            var red = new PdfColor(234, 20, 40);
            var style = DescenderStyle with { FontSize = 100, BorderWidth = 0 };
            var outside = new PdfParagraph(id + "-outside", glyph) { Style = style };
            var first = mode switch
            {
                0 => At(new PdfTable(id + "-first", [""], []) { Style = style with { TableHeaderFill = red } }, 30, 0, 200, 180),
                1 => At(new PdfParagraph(id + "-first", "A") { Style = style with { TextColor = red } }, 50, 0, 80, 100),
                2 => At(new PdfArtifact(id + "-first", BoxPath(50, 180, red)), 0, 0, 50, 180),
                _ => At(new PdfParagraph(id + "-first", "A") { Style = style with { TextColor = red } }, 0, 0, 80, 100)
            };
            var second = new PdfTable(id + "-second", [""], []) { Style = style with { TableHeaderFill = cover } };
            var section = new PdfSection(id + "-section", [first, At(second, 0, 0, 250, 180)]);
            var row = new PdfRow(id + "-row", [new(PdfColumn.Fixed(60), outside), new(PdfColumn.Weight(), section)]);
            return new PdfPage(Size(500, 300), [], Flow: new PdfPageFlow([row], new PdfInsets(0, 0, 0, 50)));
        }

        return Document("Keep the positioned section's painting order",
            [.. Enumerable.Range(0, 4).SelectMany(mode => new[] { Placement("V", mode), Placement("A", mode) })]);
    }

    private static PdfPage EmptyBodyPage(string label, double height, bool body) =>
        new(Size(120, height), [], Flow: new PdfPageFlow(body ? [new PdfParagraph("body", "V") { Style = DescenderStyle }] : [],
            new PdfInsets(10), Header: "A", Footer: "V")) { Label = label };

    private static PdfDocument TablePageEdges()
    {
        var style = DescenderStyle with { BorderWidth = .0000006 };
        var fill = style with { BorderWidth = 0 };
        PdfPage Page(string id, PdfPageSize page, double x, double width, bool border) => new(page,
            [At(new PdfTable(id, [border ? "A" : ""], []) { Style = border ? style : fill },
                x, 0, width, 30)]);
        PdfTable Grid(string id) => new(id, ["", "", ""], []) { Style = fill };
        var narrow = Size(.000004, 40);
        var rows = new PdfTable("fractional-rows", [""], [[""], [""]])
        {
            Style = fill with { FontSize = 18.000000333, TableHeaderFill = new(0, 0, 0), TableFill = new(0, 0, 0) }
        };
        var wideBorder = new PdfTable("fractional-border", [""], []) { Style = style with { BorderWidth = .00000150004 } };
        PdfTable LongGrid(string id) => new(id, [""], [[""], [""], [""], [""], [""], [""]])
        {
            Style = rows.Style! with { FontSize = 18.00000075 }
        };
        var tall = Size(20, 300);
        return Document("Table edges on rounded page sizes",
            Page("right-border", Size(100.0000003, 40), 5, 95.0000002, true),
            Page("top-border", Size(100, 40.0000003), 1, 95, true),
            Page("narrow-fill", Size(.0000014, 40), .00000065, .0000006, false),
            new PdfPage(narrow, [At(Grid("fixed-columns"), 0, 0, .000004, 40)]),
            new PdfPage(narrow, [], Flow: new PdfPageFlow([Grid("flow-columns")], new PdfInsets(0))),
            new PdfPage(narrow, [], Flow: new PdfPageFlow([new PdfStack("grid-stack", [Grid("stacked-columns")])], new PdfInsets(0))),
            new PdfPage(Size(20, 60), [], Flow: new PdfPageFlow([rows], new PdfInsets(0))),
            new PdfPage(Size(.00000149996, 40), [At(wideBorder, 0, 0, .00000149996, 40)]),
            new PdfPage(tall, [At(LongGrid("fractional-fixed"), 0, 0, 20, 300)]),
            new PdfPage(tall, [], Flow: new PdfPageFlow([LongGrid("fractional-flowing")], new PdfInsets(0))),
            new PdfPage(tall, [], Flow: new PdfPageFlow([new PdfStack("fractional-stack", [LongGrid("fractional-nested")])], new PdfInsets(0))));
    }

    private static PdfDocument EmptyBodyDocument(params PdfPage[] pages) => Document("An empty reserved body", pages) with
    {
        Theme = Theme with { Roles = Theme.Roles!.SetItem("Header", DescenderStyle).SetItem("Footer", DescenderStyle) }
    };

    private static PdfDocument RaisedTablePredecessor()
    {
        PdfPage Placement(int mode)
        {
            var id = FormattableString.Invariant($"raised-predecessor-{mode}");
            var style = DescenderStyle with { Font = "raised-table", FontSize = 10.000013, BorderWidth = 0 };
            var earlier = new PdfTable(id + "-earlier", [""], []) { Style = style };
            var later = new PdfTable(id + "-later", ["A"], []) { Style = style };
            var joined = new PdfTable(id + "-joined", [""], [["A"]]) { Style = style };
            var row = new PdfRow(id + "-row", [new(PdfColumn.Weight(), joined)]) { Style = style };
            var size = Size(120, 100);
            var margin = new PdfInsets(0, 0, 0, 5);
            return mode switch
            {
                0 => new PdfPage(size, [], Flow: new PdfPageFlow([earlier, later], margin)),
                1 => new PdfPage(size, [], Flow: new PdfPageFlow([earlier, new PdfStack(id + "-stack", [later])], margin)),
                2 => new PdfPage(size, [], Flow: new PdfPageFlow([joined], margin)),
                3 => new PdfPage(size, [], Flow: new PdfPageFlow([new PdfStack(id + "-stack", [joined])], margin)),
                4 => new PdfPage(size, [At(joined, 5, 0, 115, 98)]),
                5 => new PdfPage(size, [], Flow: new PdfPageFlow([row], margin)),
                _ => new PdfPage(size, [At(row, 5, 0, 115, 98)])
            };
        }

        return Document("Raised ink near the preceding table surface", [.. Enumerable.Range(0, 7).Select(Placement)]);
    }

    private static PdfDocument SerializedTableRowContact()
    {
        PdfPage Placement(int mode, double left)
        {
            var id = FormattableString.Invariant($"row-contact-{mode}-{left}");
            var style = DescenderStyle with { FontSize = 20.000002, Padding = new PdfInsets(0, 0, 0, left), BorderWidth = 0,
                TableHeaderFill = new(255, 255, 255), TableFill = new(255, 255, 255) };
            var table = new PdfTable(id + "-table", ["A"], [[""]]) { Style = style };
            var size = Size(100, 100);
            var margin = new PdfInsets(0, 0, 0, 5);
            return mode switch
            {
                0 => new PdfPage(size, [At(table, 5, 0, 95, 80)]),
                1 => new PdfPage(size, [], Flow: new PdfPageFlow([new PdfStack(id + "-stack", [table])], margin)),
                _ => new PdfPage(size, [], Flow: new PdfPageFlow([table], margin))
            };
        }

        return Document("Preserve an exposed preceding table header",
            [.. new[] { 0d, 5d }.SelectMany(left => Enumerable.Range(0, 3).Select(mode => Placement(mode, left)))]);
    }

    private static PdfDocument SerializedLastCellReflow()
    {
        PdfPage Placement(double left)
        {
            var id = FormattableString.Invariant($"cell-reflow-{left}");
            var later = new PdfParagraph(id + "-later", "A")
            { Style = DescenderStyle with { Font = "raised-table", Padding = new PdfInsets(0, 0, 0, left) } };
            var table = new PdfTable(id + "-table", ["", ""], [], [PdfColumn.Fixed(5.0000006), PdfColumn.Fixed(6.0000014)])
            { Style = DescenderStyle with { TableHeaderFill = new(255, 255, 255), BorderWidth = 0 } };
            return new PdfPage(Size(100, 28), [], Flow: new PdfPageFlow([table, later], new PdfInsets(0)));
        }

        return Document("Reflow at the last rounded table cell", Placement(11), Placement(11.000001), Placement(11.000002));
    }

    private static PdfDocument SerializedNestedHeading(double height)
    {
        var heading = new PdfHeading("nested-heading", 1, "A") { Style = DescenderStyle with { FontSize = 30.000002 } };
        var first = new PdfParagraph("first", "A") { Style = DescenderStyle with { FontSize = 10.000002 } };
        var second = new PdfParagraph("second", "A") { Style = DescenderStyle with { Font = "raised-table", FontSize = 10.000013 } };
        return Document("A kept heading with a nested follower",
            new PdfPage(Size(100, height), [], Flow: new PdfPageFlow([heading, new PdfStack("group", [first, second])],
                new PdfInsets(.00000044, 0, 0, 5))));
    }

    private static PdfPage SerializedInkPage(int edge, bool fitting)
    {
        var (height, x, y, font, size) = edge switch
        {
            0 => (fitting ? 40.00000149 : 40.00000051, 20d, 28.10000149, "overhang", 10d),
            1 => (fitting ? 39.99999951 : 40.00000049, 20d, 9.59999951, "raised-table", 10d),
            2 => (50d, fitting ? 1.000001 : 1.0000002, 12d, "overhang", 10.000002),
            _ => (50d, fitting ? 92.999998 : 92.9999986, 12d, "overhang", 10.000002)
        };
        return new PdfPage(Size(100, height),
            [At(new PdfParagraph("emitted-" + edge, "A") { Style = DescenderStyle with { Font = font, FontSize = size } }, x, y, 6.5, 10.000002)]);
    }

    private static PdfTable BlackHeader(string id, double width) => new(id, [""], [], [PdfColumn.Fixed(width)])
        { Style = DescenderStyle with { TableHeaderFill = new(0, 0, 0) } };

    private static PdfDocument SeparatedRaisedInk()
    {
        PdfPage Placement(int variant, bool stacked)
        {
            var id = FormattableString.Invariant($"separate-{variant}-{stacked}");
            var table = BlackHeader(id + "-table", 8);
            var raised = DescenderStyle with { Font = "raised-table" };
            PdfBlock following = variant switch
            {
                0 => new PdfRow(id + "-row", [new(PdfColumn.Fixed(40), new PdfParagraph(id + "-v", "V") { Style = DescenderStyle }),
                    new(PdfColumn.Weight(), new PdfParagraph(id + "-a", "A") { Style = raised })]),
                1 => new PdfParagraph(id + "-line", "V" + new string(' ', 16) + "A") { Style = raised },
                _ => new PdfParagraph(id + "-corner", "A") { Style = raised with { Padding = new PdfInsets(5, 0, 0, 7) } }
            };
            return new PdfPage(Size(100, variant == 2 ? 33 : 28), [], Flow: new PdfPageFlow(
                stacked ? [new PdfStack(id + "-stack", [table, following])] : [table, following], new PdfInsets(0)));
        }

        return Document("Separated table ink", [.. Enumerable.Range(0, 3).SelectMany(variant => new[]
            { Placement(variant, stacked: false), Placement(variant, stacked: true) })]);
    }

    private static PdfDocument ClampedInkAfterTable()
    {
        PdfPage Placement(string id, double height, double width, bool stacked)
        {
            var table = BlackHeader(id + "-table", width);
            var raised = new PdfParagraph(id + "-raised", "A")
                { Style = DescenderStyle with { Font = "raised-edge-bearing", Alignment = PdfTextAlignment.Right } };
            return new PdfPage(Size(100, height), [], Flow: new PdfPageFlow(
                stacked ? [new PdfStack(id + "-stack", [table, raised])] : [table, raised], new PdfInsets(0)));
        }

        return Document("Clamped text and table surface", Placement("narrow", 28, 94, stacked: false),
            Placement("direct", 37.6, 100, stacked: false), Placement("atomic", 37.6, 100, stacked: true));
    }

    private static PdfDocument OpaqueTablePredecessor(double height, bool includeDirect)
    {
        PdfPage Placement(string id, bool stacked)
        {
            var table = new PdfTable(id + "-surface", ["V"], [])
            {
                Style = DescenderStyle with { FontSize = 8, TextColor = new(255, 255, 255), TableHeaderFill = new(0, 0, 0) }
            };
            var text = new PdfParagraph(id + "-after", "A")
                { Style = DescenderStyle with { Font = "raised-table", Padding = new PdfInsets(0, 0, 0, 40) } };
            PdfBlock[] content = stacked ? [new PdfStack(id + "-stack", [table, text])] : [table, text];
            return new PdfPage(Size(100, height), [], Flow: new PdfPageFlow([.. content], new PdfInsets(0)));
        }

        return Document("Opaque table predecessor", includeDirect
            ? [Placement("direct", stacked: false), Placement("atomic", stacked: true)] : [Placement("atomic", stacked: true)]);
    }

    private static IEnumerable<AuthoredPage> OutlinePages(int pairs) => Enumerable.Range(0, pairs * 2)
        .Select(index => new AuthoredPage(index % 2 == 0 ? 100 : 102, 40, "A", Baselines: [18]));

    private static IEnumerable<RasterInkRegion> OutlineRegions(int pairs, double x)
    {
        for (var index = 0; index < pairs; index++)
        {
            yield return new RasterInkRegion(2 * index + 1, new(x, 2, 100 - x, 21));
            yield return new RasterInkRegion(2 * index + 2, new(x, 2, 100 - x, 21));
            yield return new RasterInkRegion(2 * index + 2, new(100, 2, 1.5, 21), HasInk: false);
        }
    }

    private static PdfDocument TableSuccessorFootprint()
    {
        PdfPage Placement(string id, string header, double height, int wrap)
        {
            var table = new PdfTable(id + "-table", [header], [], [PdfColumn.Fixed(8)]) { Style = DescenderStyle };
            var text = new PdfParagraph(id + "-next", "A")
                { Style = DescenderStyle with { Font = "raised-table", Padding = new PdfInsets(0, 0, 0, 40) } };
            var stack = new PdfStack(id + "-stack", [table]);
            var row = new PdfRow(id + "-row", [new(PdfColumn.Weight(), stack)]);
            PdfBlock[] blocks = wrap switch { 0 => [table, text], 1 => [stack, text], _ => [new PdfStack(id + "-outer", [row, text])] };
            return new PdfPage(Size(100, height), [], Flow: new PdfPageFlow([.. blocks], new PdfInsets(0)));
        }

        return Document("Table successor footprint",
            [.. Enumerable.Range(0, 3).Select(index => Placement("blank-" + index, "", 28, index)),
             .. Enumerable.Range(0, 3).Select(index => Placement("ink-" + index, "V", 29.6, index))]);
    }

    private static PdfDocument WrappedTable(double height) => Document("Wrapped table clearance",
        new PdfPage(Size(100, height), [], Flow: new PdfPageFlow(
        [
            new PdfHeading("heading", 1, "A") { Style = DescenderStyle },
            new PdfStack("wrapper", [new PdfTable("header", ["V"], []) { Style = DescenderStyle }])
        ], new PdfInsets(0, 0, 0, 5))));

    private static PdfDocument StackedRaisedHeader() => Document("Stacked raised header",
        new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow(
        [
            new PdfStack("wrapper",
            [
                new PdfParagraph("previous", "A") { Style = DescenderStyle with { TextColor = new(220, 0, 20) } },
                new PdfTable("header", ["A"], []) { Style = DescenderStyle with { Font = "raised-table", TextColor = new(0, 0, 180) } }
            ])
        ], new PdfInsets(0, 0, 0, 5))));

    private static PdfDocument BlankTableUnderlay() => Document("Blank table underlay",
        new PdfPage(Size(200, 200), [], Flow: new PdfPageFlow(
        [
            new PdfParagraph("previous", "A") { Style = DescenderStyle with { FontSize = 140 } },
            new PdfTable("empty", [""], [[""]]) { Style = DescenderStyle }
        ], new PdfInsets(0, 0, 0, 5))));

    private static PdfDocument NeighboringCellInk()
    {
        var columns = ImmutableArray.Create(PdfColumn.Fixed(6), PdfColumn.Weight());
        PdfTable Table(string id, ImmutableArray<ImmutableArray<string>> rows) => new(id, ["A", ""], rows, columns)
            { Style = DescenderStyle };
        var flow = new PdfPage(Size(100, 60), [], Flow: new PdfPageFlow([Table("flow", [["V", ""], ["V", ""]])], new PdfInsets(10)));
        var fixedPage = new PdfPage(Size(100, 60), [At(Table("fixed", [["V", ""]]), 10, 10, 80, 36)]);
        return Document("Neighboring table cell ink", flow, fixedPage);
    }

    private static PdfDocument CurvedInkEdge(params string[] fonts)
    {
        PdfPage Placement(string font, bool narrow)
        {
            var x = font.StartsWith("retrace-", StringComparison.Ordinal) ? 98 : 96;
            return new PdfPage(Size(narrow ? 100 : 102, 40),
                [At(new PdfParagraph(font + (narrow ? "-tight" : "-wide"), "A") { Style = DescenderStyle with { Font = font } }, x, 12, 100 - x, 10)]);
        }

        return Document("Curved glyph clearance", [.. fonts.SelectMany(font => new[] { Placement(font, narrow: true), Placement(font, narrow: false) })]);
    }

    private static PdfDocument SpaceInk(double height, bool visible = true) => Document("Visible space clearance", Page(
        At(new PdfParagraph("space-test", "A" + new string(' ', 8))
        {
            Style = new PdfStyle
            {
                Font = visible ? "visible-space" : "pagination-metrics", FontSize = 10, LineSpacing = 1.25, Padding = new PdfInsets(0)
            }
        }, 20, 25, 6, height)));

    private static PdfDocument FixedDescender(double y) => Document("Fixed paragraph clearance", Page(
        At(new PdfParagraph("edge-test", "A") { Style = DescenderStyle }, 72, y, 468, 10)));

    private static PdfDocument FlowDescender() => Document("Flowing paragraph clearance",
        new PdfPage(Size(100, 20), [], Flow: new PdfPageFlow(
            [new PdfParagraph("flow-edge", "A\nA") { Style = DescenderStyle }], new PdfInsets(0))));

    private static PdfDocument FlowInk(string title, double height, params PdfBlock[] following) => Document(title,
        new PdfPage(Size(100, height), [], Flow: new PdfPageFlow(
            [new PdfParagraph("seed", "V") { Style = DescenderStyle }, .. following], new PdfInsets(0))));

    private static PdfDocument RaisedFooterTable(double height, bool seed, bool repeated = false)
    {
        var table = new PdfTable("header", ["V"], repeated ? [["V"], ["V"]] : []) { Style = DescenderStyle };
        var body = seed ? FlowInk("Raised footer table", height, table)
            : Document("Raised footer table", new PdfPage(Size(100, height), [], Flow: new PdfPageFlow([table], new PdfInsets(0))));
        var page = body.Pages[0];
        return body with
        {
            Pages = [page with { Flow = page.Flow! with { Footer = "A" } }],
            Theme = Theme with
            {
                Roles = Theme.Roles!.Add("Footer", new PdfStyle { Font = "raised-table", FontSize = 10, LineSpacing = 1.25 })
            }
        };
    }

    private static PdfDocument BudgetLines(string text)
    {
        var style = DescenderStyle with { Font = "pagination-metrics" };
        return Document("Hard and soft line accounting", new PdfPage(Size(6, 100), [], Flow: new PdfPageFlow(
            [new PdfParagraph("letters", text) { Style = style }, new PdfParagraph("breaks", "\n\n\n\n") { Style = style }], new PdfInsets(0))));
    }

    private static PdfDocument DecorationInk()
    {
        var raised = DescenderStyle with { Font = "raised-table" };
        var first = new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow(
            [new PdfParagraph("between", "V") { Style = raised }], new PdfInsets(0), Header: "A", Footer: "A"));
        var second = new PdfPage(Size(100, 36), [], Flow: new PdfPageFlow(
            [new PdfParagraph("under-header", "A") { Style = raised }], new PdfInsets(0), Header: "V"));
        var third = new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow(
            [new PdfHeading("raised-heading", 1, "A") { Style = raised }], new PdfInsets(0, 0, 0, 5)));
        return Document("Decoration ink", first, second, third) with
        {
            Theme = Theme with { Roles = Theme.Roles!.Add("Header", raised).Add("Footer", DescenderStyle) }
        };
    }

    private static PdfDocument FooterContact(double height, bool link = false)
    {
        var raised = DescenderStyle with { Font = "raised-table", LineSpacing = 1.5 };
        PdfBlock body = link
            ? new PdfLink("just-clear", "V", "https://example.com", true) { Style = raised with { TextColor = new(220, 0, 20) } }
            : new PdfParagraph("just-clear", "V") { Style = raised };
        return Document("Exact footer separation", new PdfPage(Size(100, height), [], Flow: new PdfPageFlow(
            [body], new PdfInsets(0), Footer: "A"))) with
        {
            Theme = Theme with { Roles = Theme.Roles!.Add("Footer", raised) }
        };
    }

    private static PdfDocument AdjacentInk(PdfBlock? preceding = null) =>
        Document("Adjacent ink", new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow(
        [preceding ?? new PdfParagraph("ink-before-fill", "A") { Style = DescenderStyle }, new PdfTable("fill-after-ink", ["V"], [])
            { Style = DescenderStyle }], new PdfInsets(0, 0, 0, 5))));

    private static PdfDocument RepeatedUnderlay()
    {
        var table = new PdfTable("underlay-rows", ["V"], [["V"], ["V"]]) { Style = DescenderStyle };
        return Document("Repeated table surface", new PdfPage(Size(100, 50), [],
            Flow: new PdfPageFlow([table], new PdfInsets(0, 0, 0, 5), Header: "A"))) with
        {
            Theme = Theme with { Roles = Theme.Roles!.Add("Header", DescenderStyle) }
        };
    }

    private static PdfDocument AdjacentTableVariant(bool includeBlank = false, bool nested = false, bool heading = false)
    {
        PdfBlock leading = heading
            ? new PdfHeading("ink-before-fill", 1, "A") { Style = DescenderStyle }
            : new PdfParagraph("ink-before-fill", "A") { Style = DescenderStyle };
        var table = new PdfTable("fill-after-ink", ["V"], []) { Style = DescenderStyle };
        ImmutableArray<PdfBlock> content = nested ? [new PdfStack("container", [leading, table])]
            : includeBlank ? [leading, new PdfParagraph("blank", "") { Style = DescenderStyle with { FontSize = 1 } }, table]
            : [leading, table];
        return Document("Adjacent table and preceding ink", new PdfPage(Size(100, heading ? 28 : 40), [],
            Flow: new PdfPageFlow(content, new PdfInsets(0, 0, 0, 5))));
    }

    private static PdfDocument ListFooter(double height)
    {
        var list = new PdfList("edge-list", [new PdfListItem("A", "V")], PdfListNumbering.Disc)
        { Style = DescenderStyle with { FontSize = 20, TextColor = new(220, 0, 20) } };
        var footer = DescenderStyle with { Font = "raised-table", TextColor = new(0, 0, 180) };
        return Document("List ink and a raised footer", new PdfPage(Size(100, height), [],
            Flow: new PdfPageFlow([list], new PdfInsets(0, 0, 0, 5), Footer: "A"))) with
        { Theme = Theme with { Roles = Theme.Roles!.Add("Footer", footer) } };
    }

    private static PdfPage HorizontalTable(double x, string id) => new(Size(100, 40), [], Flow: new PdfPageFlow(
        [new PdfTable(id, ["A"], []) { Style = DescenderStyle }], new PdfInsets(5, 94 - x, 0, x)));

    private static PdfPage HorizontalFlow(double x, string id, bool heading = false) => new(Size(100, 40), [], Flow: new PdfPageFlow(
        [HorizontalText(id, heading)], new PdfInsets(5, 94 - x, 0, x)));

    private static PdfDocument HorizontalFixed(double x, bool heading = false) => Document("Horizontal fixed text rejection",
        new PdfPage(Size(100, 40), [At(HorizontalText("fixed-edge", heading), x, 5, 6, 10)]));

    private static PdfBlock HorizontalText(string id, bool heading) => heading
        ? new PdfHeading(id, 1, "A") { Style = DescenderStyle }
        : new PdfParagraph(id, "A") { Style = DescenderStyle };

    private static PdfStyle DescenderStyle => new()
    {
        Font = "overhang", FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0)
    };

    private static PdfDocument RaisedHeader(double height)
    {
        var table = new PdfTable("raised-header", ["A"], [["V"], ["V"]], [PdfColumn.Weight()])
        {
            Style = new PdfStyle { Font = "raised-table", FontSize = 10, Padding = new PdfInsets(0) }
        };
        return Document("Visible repeated header", new PdfPage(Size(120, height), [],
            Flow: new PdfPageFlow([table], new PdfInsets(0))));
    }
}
