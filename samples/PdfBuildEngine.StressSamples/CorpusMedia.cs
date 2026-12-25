using System.Collections.Immutable;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static PdfDocument ParcelLabel()
    {
        var stripes = new List<PdfPlacement>();
        var x = 25.0;
        for (var i = 0; i < 33; i++)
        {
            var width = 1 + i % 5;
            stripes.Add(Band($"sort-stripe-{i}", x, 271, width, 53, Ink));
            x += width + 3;
        }
        return Document("Parcel label P-006", Sheet(Size(288, 432), [
            Band("parcel-band", 15, 15, 258, 39, Pale),
            TicketTitle("parcel", "SORT P-006", 25, 23, 237, 19),
            At(Text("parcel-sender", "FROM\nFictional despatch unit"), 24, 73, 236, 47),
            Divider("parcel-rule", 24, 124, 236),
            At(Text("parcel-receiver", "TO\nExample receiving dock\nNorth gate, staging area 4\nSynthetic route N-04") with
                { Style = new PdfStyle { FontSize = 14, LineSpacing = 1.2 } }, 24, 139, 236, 106),
            .. stripes,
            At(Text("parcel-token", "P-006 / N-04\nRouting stripe is illustrative.") with { Style = Compact }, 24, 343, 236, 53)]));
    }

    private static PdfDocument DispatchSheet()
    {
        var items = new List<PdfPlacement>
        {
            TicketTitle("dispatch-title", "Warehouse dispatch plan", 37, 32, 700, 23),
            Band("dispatch-ground", 37, 92, 713, 390, Dust)
        };
        for (var row = 0; row < 4; row++)
        for (var col = 0; col < 11; col++)
            items.Add(Band($"shelf-{row}-{col}", 71 + 57 * col, 131 + 73 * row, 36, 47, row % 2 == 0 ? Pale : Warm));
        var route = new PdfVectorPath([PdfVectorStep.Move(-50, 250), PdfVectorStep.Line(435, 250),
            PdfVectorStep.Cubic(480, 250, 490, 205, 490, 168), PdfVectorStep.Line(730, 168)], Stroke: Blue,
            StrokeWidth: 5, Dashes: [12, 5], Clip: new PdfBox(0, 0, 676, 320));
        items.Add(At(new PdfFigure("dispatch-route", route, "The outgoing route bends north after passing shelf row three.",
            "Outbound lane: dispatch gate north."), 56, 113, 676, 354));
        items.Add(At(new PdfLink("dispatch-index", "Open manifest", "dispatch-manifest"), 38, 509, 680, 35));
        return Document("Warehouse dispatch plan", Sheet(Landscape, [.. items]),
            Sheet(Landscape, At(Heading("dispatch-manifest", "Outbound manifest", 2), 43, 35, 693, 32),
                At(Rows("dispatch-rows", ["Load", "Gate", "Pallets", "Status"], Enumerable.Range(1, 18).Select(i =>
                    new[] { "LOAD-" + Label(i), i % 2 == 0 ? "North" : "East", Label(2 + i % 4), "Ready" })),
                    43, 96, 694, 420)),
            Sheet(Landscape, At(Heading("dispatch-balances", "Throughput by gate", 2), 43, 34, 690, 35),
                At(new PdfChart("dispatch-chart", PdfChartKind.Bar, "Return and issue balance",
                    "Returns are below zero and outgoing pallets are above zero at all three gates.",
                    ["North", "East", "South"], [new("Return", [-5, -2, -3]), new("Outgoing", [12, 8, 11])], "pallets",
                    AxisMinimum: -8, AxisMaximum: 15) { Style = Small }, 44, 87, 693, 468)));
    }

    private static PdfDocument MaintenanceManual()
    {
        var titles = new[] { "Prepare", "Isolate", "Inspect", "Replace", "Reassemble", "Verify" };
        var pages = new List<PdfPage>();
        for (var i = 0; i < titles.Length; i++)
        {
            var guide = new PdfVectorPath([PdfVectorStep.Move(17, 142), PdfVectorStep.Line(114, 42),
                PdfVectorStep.Line(216, 142), PdfVectorStep.Line(330, 30)], Stroke: Amber, StrokeWidth: 3 + i);
            pages.Add(Sheet(PdfPageSize.A4,
                Band($"manual-band-{i}", 39, 38, 516, 65, Pale),
                TicketTitle($"manual-title-{i}", $"{i + 1}. {titles[i]} drive unit", 51, 53, 490, 23),
                At(new PdfFigure($"manual-guide-{i}", guide, "The orange guide marks the three supports from left to right.",
                    "Inspect the supports in order.\nKeep the marked side facing up."), 55, 123, 470, 207),
                At(new PdfList($"manual-steps-{i}", [new("1", "Check that the unit is secure."),
                    new("2", "Mark the orientation of the housing."), new("3", "Record the condition on the service sheet.")],
                    PdfListNumbering.Decimal), 55, 363, 476, 112),
                At(Rows($"manual-parts-{i}", ["Part", "Reference", "Count"], [
                    ["Drive housing", $"DH-{Label(i + 1)}", "1"], ["Support screw", "SS-02", Label(i + 2)],
                    ["Gasket", "GK-01", "1"]]), 55, 511, 475, 156),
                At(Text($"manual-folio-{i}", $"MAN-{Label(i + 1)} / 06") with { Style = Amount }, 355, 744, 176, 26)));
        }
        return Document("Drive unit maintenance manual", [.. pages]);
    }

    private static PdfDocument EngineeringPlate()
    {
        var sheet = MetricSize(1189, 841);
        var graph = ImmutableArray.CreateBuilder<PdfVectorStep>();
        for (var i = 0; i < 52; i++)
        {
            graph.Add(PdfVectorStep.Move(i * 43, 0));
            graph.Add(PdfVectorStep.Line(i * 43, 1535));
        }
        for (var i = 0; i < 38; i++)
        {
            graph.Add(PdfVectorStep.Move(0, i * 41));
            graph.Add(PdfVectorStep.Line(2193, i * 41));
        }
        var grid = new PdfVectorPath(graph.ToImmutable(), Stroke: new PdfColor(147, 172, 189), StrokeWidth: 1.5);
        var outline = new PdfVectorPath([PdfVectorStep.Move(12, 100), PdfVectorStep.Line(579, 100),
            PdfVectorStep.Cubic(721, 100, 803, 300, 901, 410), PdfVectorStep.Line(1760, 410),
            PdfVectorStep.Line(1760, 1140), PdfVectorStep.Line(12, 1140), PdfVectorStep.Close()],
            Fill: new PdfColor(178, 219, 210), Stroke: Teal, StrokeWidth: 9, Opacity: 0.78);
        return Document("A0 engineering plate E-90", Sheet(sheet,
            TicketTitle("engineering", "Retaining wall profile E-90", 119, 118, 2991, 86),
            At(Text("engineering-legend", "Grid spacing: 41 by 43 points on this drawing. Synthetic dimensions.")
                with { Style = new PdfStyle { FontSize = 34 } }, 124, 264, 2880, 120),
            At(new PdfArtifact("engineering-grid", grid), 125, 454, 2213, 1580),
            At(new PdfFigure("engineering-wall", outline, "The north wall curves inward at the west access ramp.",
                "Striped grid with the wall profile superimposed.") with { Style = new PdfStyle { FontSize = 28 } },
                235, 509, 2000, 1530),
            Band("engineering-inset", 2550, 1095, 595, 596, Dust),
            At(Heading("engineering-detail", "Inset A", 2) with { Style = new PdfStyle { FontSize = 50 } }, 2591, 1143, 510, 91),
            At(Text("engineering-id", "E-90 / scale detail\nWestern access ramp\nRevision 03") with
                { Style = new PdfStyle { FontSize = 36 } }, 2593, 1273, 501, 270)));
    }

    private static PdfDocument MuseumCatalogue()
    {
        var titles = new[] { "Shoreline", "Lens study", "Corner light", "Two tides", "Night crossing", "Thin ice", "Glass wall", "Departure" };
        var pages = new List<PdfPage>();
        for (var i = 0; i < titles.Length; i++)
        {
            var aspect = i % 2 == 0;
            var image = new PdfImage($"catalogue-image-{i}", aspect ? "catalogue-wide" : "catalogue-tall",
                aspect ? PdfImageFormat.RawRgb : PdfImageFormat.RawRgba,
                aspect ? "An abstract panoramic landscape shifts from dark blue toward green."
                    : "A narrow transparent panel fades from its left edge toward opaque green.",
                "Collection study " + Label(i + 1) + ".\nSynthetic raster with original proportions.",
                Width: aspect ? 360 : 96, Height: aspect ? 128 : 256);
            var reuse = i < titles.Length - 2
                ? "The same source reappears in a later folio." : "This is the final folio using this source.";
            pages.Add(Sheet(PdfPageSize.A4,
                TicketTitle($"catalogue-title-{i}", titles[i], 43, 48, 503, 29),
                Band($"catalogue-ground-{i}", 45, 126, 504, 527, aspect ? Dust : Warm),
                At(image, 61, 157, 471, 455),
                At(Image($"catalogue-key-{i}", "raster-png", PdfImageFormat.Png, "Alpha reference"),
                    46, 678, 92, 105),
                At(Text($"catalogue-record-{i}", $"Accession MC-{Label(i + 1)}. {reuse}"), 163, 713, 381, 51)));
        }
        return Document("Museum catalogue of abstract studies", [.. pages]);
    }

    private static PdfDocument GraphicProofs()
    {
        var size = Size(432, 432);
        var pages = new List<PdfPage>();
        for (var i = 0; i < 3; i++)
        {
            var skew = -0.16 + i * 0.13;
            var curve = new PdfVectorPath([
                PdfVectorStep.Move(-40, 20), PdfVectorStep.Cubic(53, 205, 139, -35, 227, 165),
                PdfVectorStep.Line(115, 227), PdfVectorStep.Line(65, 78), PdfVectorStep.Close()],
                Fill: new PdfColor(105, 174, 172), Stroke: Blue, StrokeWidth: 10, Dashes: [15, 4, 3],
                Opacity: 0.66, Transform: new PdfTransform(0.95, skew, -skew, 1, 34, 30), Clip: new PdfBox(0, 0, 246, 222));
            pages.Add(Sheet(size,
                TicketTitle($"proof-title-{i}", $"Graphic proof {i + 1}", 26, 27, 372, 21),
                Band($"proof-background-{i}", 27, 102, 374, 257, i == 1 ? Warm : Pale),
                At(new PdfFigure($"proof-figure-{i}", curve,
                    "A blue dashed boundary follows a translucent blue-green shape clipped at the rectangle.",
                    "Clipped transform study."), 42, 86, 341, 293),
                At(Text($"proof-token-{i}", "PROOF-" + Label(i + 1)), 27, 392, 340, 23)));
        }
        return Document("Square graphic proof set", [.. pages]);
    }

    private static PdfDocument EventTickets()
    {
        var pages = Enumerable.Range(1, 3).Select(i =>
        {
            var size = i == 2 ? Size(250, 398) : Size(420, 195);
            var width = size.Width.Points - 44;
            var counterfoilId = "AD-" + Label(i);
            return Sheet(size, TicketTitle($"ticket-title-{i}", $"{counterfoilId} Admission ticket", 22, 20, width, 19),
                Band($"ticket-band-{i}", 22, 62, width, 16, i == 2 ? Amber : Teal),
                At(Text($"ticket-seat-{i}", $"Gate B / Row {i} / Seat {Label(12 + i)}"), 22, 89, width, 32),
                Divider($"ticket-detach-{i}", 22, 128, width, dashed: true),
                At(Text($"ticket-token-{i}", $"Counterfoil {counterfoilId}"), 22, 146, width, 26));
        });
        return Document("Three event admission tickets", [.. pages]);
    }

    private static PdfDocument LabPoster()
    {
        var study = new PdfChart("lab-chart", PdfChartKind.Line, "Calibration drift",
            "Channel A rises above baseline by the final observation while channel B falls below.",
            ["Base", "15 min", "30 min", "45 min", "60 min", "75 min"],
            [new("Channel A", [0, 0.1, 0.4, 0.6, 0.5, 0.8]), new("Channel B", [0, -0.2, -0.1, -0.4, -0.6, -0.9])],
            "mV", AxisMinimum: -1, AxisMaximum: 1) { Style = new PdfStyle { FontSize = 20 } };
        return Document("A2 calibration research poster", Sheet(MetricSize(420, 594),
            Band("lab-title-strip", 53, 45, 1081, 169, Pale),
            TicketTitle("lab-title", "Measuring calibration drift", 76, 72, 1012, 51),
            At(Text("lab-byline", "Synthetic laboratory series / Calibration set LC-09") with
                { Style = new PdfStyle { FontSize = 22 } }, 76, 155, 1012, 42),
            At(study, 73, 281, 1040, 848),
            At(Heading("lab-methods", "Method and reference values", 2) with
                { Style = new PdfStyle { FontSize = 28 } }, 73, 1170, 1040, 54),
            At(Text("lab-comment", "Compare channels measured at the same time and under the same reference voltage. "
                + "The final two observations move in opposite directions.") with { Style = new PdfStyle { FontSize = 19 } },
                74, 1262, 1020, 115))) with
        {
            Theme = Theme with { Roles = Theme.Roles!.SetItem("Table", new PdfStyle { FontSize = 18 }) }
        };
    }

    private static PdfDocument SiteNotebook()
    {
        var pages = new List<PdfPage>
        {
            Sheet(A5, TicketTitle("site-title", "Site notebook", 30, 48, 355, 27),
                At(Text("site-project", "Fictional site DS-15\nThree inspection records and a foldout."), 31, 121, 349, 67),
                At(new PdfLink("site-open", "Open the foldout map", "site-map"), 31, 228, 349, 35))
        };
        for (var i = 1; i <= 3; i++)
            pages.Add(Sheet(A5, At(Heading($"site-heading-{i}", "Inspection " + Label(i), 2), 31, 43, 349, 35),
                At(Image($"site-tile-{i}", i % 2 == 0 ? "raster-alpha" : "raster-rgb",
                    i % 2 == 0 ? PdfImageFormat.RawRgba : PdfImageFormat.RawRgb, "Evidence panel\nGrid reference Q-" + Label(i)),
                    32, 99, 350, 235),
                At(Text($"site-comment-{i}", $"Record DS-15-{Label(i)}. Retain this panel with the corresponding grid reference."),
                    32, 379, 350, 70)));
        pages.Add(Sheet(A3Wide, TicketTitle("site-map", "Grid reference foldout", 50, 44, 1060, 32),
            Band("site-foldout-field", 51, 134, 1081, 527, Pale),
            At(Rows("site-index", ["Reference", "Evidence", "Condition"], [
                ["Q-01", "DS-15-01", "Clear"], ["Q-02", "DS-15-02", "Monitor"], ["Q-03", "DS-15-03", "Clear"]]),
                84, 170, 1010, 124),
            At(new PdfFigure("site-grid", new PdfVectorPath([
                PdfVectorStep.Move(0, 10), PdfVectorStep.Line(966, 10), PdfVectorStep.Line(966, 187),
                PdfVectorStep.Line(0, 187), PdfVectorStep.Close(),
                PdfVectorStep.Move(322, 10), PdfVectorStep.Line(322, 187),
                PdfVectorStep.Move(644, 10), PdfVectorStep.Line(644, 187)
            ], Stroke: Teal, StrokeWidth: 2.5), "From west to east the survey cells are Q-01, Q-02 and Q-03.",
                "West to east survey grid"), 84, 306, 1010, 282),
            At(Text("site-grid-west", "Q-01  West gate"), 112, 353, 270, 28),
            At(Text("site-grid-middle", "Q-02  Service yard"), 435, 353, 270, 28),
            At(Text("site-grid-east", "Q-03  Depot"), 757, 353, 270, 28),
            At(new PdfLink("site-return", "Return to the notebook cover", "site-title"), 53, 710, 1040, 35)));
        return Document("Site evidence notebook", [.. pages]);
    }

    private static PdfDocument WideWayfinding()
    {
        const double width = 14_112;
        var trail = new PdfVectorPath([PdfVectorStep.Move(0, 273), PdfVectorStep.Line(4_220, 273),
            PdfVectorStep.Line(6_244, 110), PdfVectorStep.Line(9_800, 110), PdfVectorStep.Line(13_717, 273)],
            Stroke: Teal, StrokeWidth: 25, Dashes: [154, 42, 12, 42]);
        return Document("Near-limit wayfinding strip", Sheet(Size(width, 432),
            Band("wayfinding-base", 20, 18, width - 40, 396, Pale),
            TicketTitle("wayfinding-title", "WEST ENTRANCE", 85, 49, 3100, 91),
            At(new PdfFigure("wayfinding-route", trail, "The eastbound corridor jogs north between the western entrance and the ferry hall."),
                100, 30, 13_800, 340),
            At(Text("wayfinding-crossing", "TRANSFER") with { Style = new PdfStyle { FontSize = 66 } }, 6322, 252, 1700, 100),
            At(Text("wayfinding-end", "EAST FERRY HALL") with { Style = new PdfStyle { FontSize = 85 } }, 10_850, 49, 2900, 126)));
    }

    private static PdfDocument InventoryEnvelopes()
    {
        var pages = Enumerable.Range(1, 9).Select(i =>
        {
            var transferId = "INV-" + Label(i);
            return new PdfPage(Size(448, 266), [
                Band($"envelope-window-{i}", 21, 56, 135, 152, Dust),
                At(Text($"window-label-{i}", $"{transferId}\nWindow copy\nExample storeroom"), 32, 72, 112, 64)
            ], Flow: new PdfPageFlow([
                Heading($"envelope-heading-{i}", $"{transferId} Stock transfer") with { Style = new PdfStyle { FontSize = 16 } },
                Text($"envelope-body-{i}", $"Envelope {transferId}. Keep with the matching transfer form."),
                Rows($"envelope-table-{i}", ["Rack", "Count"], [["R-" + Label(i), Label(i + 9)]])
            ], new PdfInsets(24, 24, 21, 172), "Internal transfer", "INV-{page}"));
        });
        return Document("Inventory transfer envelopes", [.. pages]);
    }
}
