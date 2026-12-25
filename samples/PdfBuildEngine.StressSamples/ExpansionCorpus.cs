using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateExpansionCorpus()
    {
        for (var edition = 0; edition < Districts.Length; edition++)
        {
            var district = Districts[edition];
            yield return new($"amortization-{district}", "Drawdown, row-by-row interest and a zero remaining balance.", Amortization(edition), 2);
            yield return new($"packing-{district}", "Package counts and gross carton weights with linked loading instructions.", PackingList(edition), 2);
            yield return new($"tolerance-certificate-{district}", "Borderline readings, inclusive tolerances and a clipped inspection mark.", ToleranceCertificate(edition));
            yield return new($"duplex-renewal-{district}", "Duplex packet with an intentionally reserved second leaf and running folios.", DuplexRenewal(edition), 4);
            yield return new($"setup-guide-{district}", "Paired translations and multiline setup steps across successive cards.", SetupGuide(edition), 3);
            yield return new($"change-order-{district}", "Unit prices with calculated amount and percentage deltas.", ChangeOrder(edition), 2);
            yield return new($"palette-cards-{district}", "Equivalent raw and PNG bands over different grounds with an opacity control.", PaletteCards(edition), 2);
            yield return new($"type-proof-{district}", "Guaranteed font fallback, kerning across language spans and ink-aware link bounds.", TypeProof(edition), 2);
            yield return new($"museum-index-{district}", "Image references, typed save/load and deterministic reproduction.", MuseumIndex(edition), 2, VerifyArchive: true);
            yield return new($"biannual-card-{district}", "Tiny asymmetric folios wrapping around the one-to-two digit transition.", BiannualCards(edition), 10);
        }
        yield return new("arch-footprint", "Fill-only cubic whose control handles extend past its exact painted height.", ArchFootprint());
        foreach (var slope in new[] { -0.5, 0.5 })
        foreach (var direction in new[] { -1, 1 })
        {
            var id = $"clip-axis-{(slope > 0 ? "rise" : "fall")}-{(direction > 0 ? "upright" : "reflected")}";
            yield return new(id, "Flowing fill with a local clip and signed vertical transform coefficients.",
                ClippedAxis(slope, direction));
        }
    }

    private static PdfDocument Amortization(int edition)
    {
        var title = CampaignTitle("Equipment repayment schedule", edition);
        var balance = 4230.73m + edition * 1127m;
        var periodCount = 32 + edition * 7;
        var installment = decimal.Round(balance / periodCount, 2);
        var rate = .003m + edition * .00035m;
        var rows = new List<string[]>();
        for (var period = 1; period <= periodCount; period++)
        {
            var principal = period == periodCount ? balance : installment;
            var interest = decimal.Round(balance * rate, 2);
            balance -= principal;
            rows.Add([Label(period), Money(principal), Money(interest), Money(principal + interest), Money(balance)]);
        }
        var amounts = PdfColumn.Weight() with { Alignment = PdfTextAlignment.Right };
        return Document(title, BookFlow(Size(400 + 13 * edition, 424), "Repayment schedule", [
            Heading("title", "Equipment repayment schedule"), Text("terms",
                $"District {Districts[edition]}. EUR interest is calculated on the opening balance."),
            Rows("schedule", ["Period", "Principal", "Interest", "Payment", "Balance"], rows, PdfColumn.Fixed(54),
                amounts, amounts, amounts, amounts), Text("closing", "The final installment repays the outstanding principal.")
        ], 27));
    }

    private static PdfDocument PackingList(int edition)
    {
        var title = CampaignTitle("Carton manifest", edition);
        var rows = Enumerable.Range(1, 6 + edition).Select(i => new[]
        {
            "BX-" + Label(i), Label(3 + (i + edition) % 6), Money(1.25m + .45m * i + .12m * edition)
        }).ToArray();
        var cover = Sheet(Landscape,
            TicketTitle("index", title, 35, 25, 720, 25),
            At(Rows("counts", ["Carton", "Packages", "Gross kg"], rows), 36, 83, 720, 284),
            At(new PdfLink("next", "Open the loading notes", "instructions"), 36, 402, 700, 33));
        var notice = Sheet(A5, TicketTitle("instructions", "Loading notes", 34, 35, 350, 22),
            At(new PdfList("steps", [new("1", "Scan each carton label.\nMatch the carton ID to the manifest."),
                new("2", "Put the first carton by the loading door."),
                new("3", "Record any carton missing a seal.")], PdfListNumbering.Decimal), 34, 93, 350, 185),
            At(new PdfLink("back", "Return to the manifest", "index"), 34, 323, 346, 28));
        return Document(title, cover with { Label = "Manifest" }, notice with { Label = "Loading" });
    }

    private static PdfDocument ToleranceCertificate(int edition)
    {
        var title = CampaignTitle("Inspection certificate", edition);
        var readings = new[] { 9.8m, 10.2m, 10.203m, 9.799m, 10.00m, 9.84m + .02m * edition };
        var rows = readings.Select((value, i) => new[] { "TC-" + Label(101 + i),
            FormattableString.Invariant($"{value:F3}"), value is >= 9.8m and <= 10.2m ? "Accept" : "Hold" });
        var size = Size(372 + edition * 15, 490);
        var width = size.Width.Points - 64;
        var mark = new PdfVectorPath([PdfVectorStep.Move(3, 4), PdfVectorStep.Line(54, 4), PdfVectorStep.Line(54, 26),
            PdfVectorStep.Line(3, 26), PdfVectorStep.Close()], Fill: Pale, Stroke: Teal, StrokeWidth: 2,
            Transform: new PdfTransform(1, .13, .1, -1, 4, 37), Clip: new PdfBox(5, 0, 48, 36));
        return Document(title, Sheet(size, TicketTitle("title", title, 31, 28, width, 19),
            At(Text("limits", "Acceptable dimension: 9.800 through 10.200 mm inclusive."), 32, 81, width, 34),
            At(Rows("results", ["Serial", "mm", "Disposition"], rows, PdfColumn.Weight(), PdfColumn.Weight(),
                PdfColumn.Weight()), 32, 136, width, 175),
            At(new PdfFigure("seal", mark, "An inset inspection mark with a reflected edge.",
                "Inspection complete") { Style = Compact }, 33, 342, 160, 80)));
    }

    private static PdfDocument DuplexRenewal(int edition)
    {
        var title = CampaignTitle("Member renewal", edition);
        var content = new List<PdfBlock>
        {
            Heading("title", title), Text("member", "Return this renewal slip to the service desk."),
            new PdfPageBreak("reserved-leaf"), new PdfPageBreak("face"),
            Heading("changes", "Account changes"),
            Text("directions", "Check the spelling of your display name. Record corrections on the reverse of the completed slip.")
        };
        for (var i = 0; i <= edition; i++)
        {
            content.Add(new PdfPageBreak($"attachments-{i}"));
            content.Add(Heading($"attach-{i}", $"Attachment {Label(i + 1)}"));
            content.Add(Text($"details-{i}", "Record the date and the desk that received this attachment."));
        }
        return Document(title, BookFlow(Size(358 + 12 * edition, 488), "Renewal packet", content, 30));
    }

    private static PdfDocument SetupGuide(int edition)
    {
        var title = CampaignTitle("Fixture assembly", edition);
        var width = 338 + 18 * edition;
        var steps = new (string English, string Danish)[]
        {
            ("Place the base on a flat surface.\nKeep the open edge facing you.", "Sæt foden på et fladt underlag.\nVend den åbne kant mod dig."),
            ("Attach the left rail.\nCheck both holes before tightening.", "Fastgør den venstre skinne.\nSe efter begge huller før tilspænding."),
            ("Fit the front plate.\nCheck that the tab sits flush.", "Montér frontpladen.\nSe efter, at tappen flugter.")
        };
        return Document(title, [.. steps.Select((step, i) => Sheet(Size(width, 346),
            TicketTitle($"stage-{i}", $"Assembly step {Label(i + 1)}", 28, 24, width - 56, 18),
            Band($"panel-{i}", 28, 78, width - 56, 122, Pale),
            At(new PdfParagraph($"instruction-{i}", [new(step.English), new("\n\n" + step.Danish, "da-DK")]), 39, 92,
                width - 78, 90),
            At(Text($"reference-{i}", $"Installation group {Districts[edition]} / Step {Label(i + 1)}"), 28, 244, width - 56, 41)))]);
    }

    private static PdfDocument ChangeOrder(int edition)
    {
        var title = CampaignTitle("Change order estimate", edition);
        var lines = Enumerable.Range(1, 20 + edition * 9).Select(i =>
        {
            var original = 5 + (i * 2) % 13;
            var revised = original + (i + edition) % 7 - 3;
            var unit = 17.25m + .5m * i;
            var percentage = decimal.Round(100m * (revised - original) / original, 2);
            return new[] { "Line " + Label(i), Label(original), Label(revised), Money(unit),
                Money((revised - original) * unit), Money(percentage) + "%" };
        });
        var right = PdfColumn.Weight() with { Alignment = PdfTextAlignment.Right };
        return Document(title, BookFlow(Size(414 + 10 * edition, 430), "Revision by line", [
            Heading("title", title), Text("budget", "A negative change reduces the base estimate. Units remain unchanged."),
            Rows("revisions", ["Line", "Before", "Revised", "Unit EUR", "Delta EUR", "Change"], lines,
                PdfColumn.Weight(1.4), right, right, right, right, right),
            Text("approval", "Approval requires comparison to the original work order.")
        ], 25));
    }

    private static PdfDocument PaletteCards(int edition)
    {
        var title = CampaignTitle("Opacity comparison", edition);
        var width = 435 + edition * 22;
        var half = (width - 82) / 2;
        var grounds = new[] { Warm, new PdfColor(46, 66, 79) };
        return Document(title, [.. grounds.Select((ground, i) => Sheet(Size(width, 404),
            TicketTitle($"title-{i}", i == 0 ? "Light ground" : "Dark ground", 25, 30, width - 50, 21),
            Band($"back-{i}", 24, 83, width - 48, 170, ground),
            At(Image($"raw-{i}", "alpha-bands-raw", PdfImageFormat.RawRgba), 36, 94, half, 138),
            At(Image($"png-{i}", "alpha-bands-png", PdfImageFormat.Png), 46 + half, 94, half, 138),
            At(Text($"legend-{i}", "Left: raw RGBA. Right: PNG. Each tile has transparent, half-opaque and opaque stripes."),
                26, 269, width - 52, 45),
            At(new PdfArtifact($"glaze-{i}", BoxPath(120, 18, Blue) with { Opacity = (edition + 1) / 8.0 }),
                26, 337, 120, 18),
            Band($"control-{i}", 153, 337, 120, 18, Blue)))]);
    }

    private static PdfDocument TypeProof(int edition)
    {
        var title = CampaignTitle("Letterpress proof", edition);
        var width = 360 + 15 * edition;
        var front = Sheet(Size(width, 390),
            TicketTitle("title", title, 30, 26, width - 60, 20),
            At(new PdfParagraph("fallback", [new("AÅ A\u030A AV"), new("\nDesk: AÅ", "da-DK")])
                { Style = new PdfStyle { Font = "partial", FontSize = 33 } }, 36, 81, width - 72, 94),
            At(new PdfParagraph("kern", [new("A"), new("V", "da-DK")])
            {
                Style = new PdfStyle { Font = "overhang", FontSize = 10 }
            }, 36, 194, 11, 20),
            At(new PdfLink("overhang", "A\n\nA", "reverse")
            {
                Style = new PdfStyle { Font = edition == 5 ? "zero-advance" : "overhang", FontSize = 28, LineSpacing = 1 }
            }, 36, 234, width - 72, 87),
            At(Text("caption", "The two large proof marks link to the reverse."), 38, 335, width - 76, 28));
        var reverse = Sheet(Size(width, 214), TicketTitle("reverse", "Proof details", 30, 26, width - 60, 17),
            At(Text("legend", "The sample uses an outline with visible ink outside its nominal advance."), 30, 72, width - 59, 56),
            At(new PdfLink("back", "Return to the proof", "title"), 30, 147, width - 59, 28));
        return Document(title, front, reverse);
    }

    private static PdfDocument MuseumIndex(int edition)
    {
        var title = CampaignTitle("Conservation archive", edition);
        var width = 440 + 24 * edition;
        var cover = Sheet(Size(width, 428),
            TicketTitle("title", title, 30, 29, width - 60, 21),
            At(new PdfLink("open", "Open the object record", "record"), 30, 96, width - 60, 29),
            At(Image("thumbnail", "raster-png-copy", PdfImageFormat.Png, "Archive thumbnail"),
                30, 153, width - 60, 220));
        var leaf = Sheet(A5, TicketTitle("record", "Object record", 30, 27, 350, 21),
            At(Image("image", "raster-png", PdfImageFormat.Png, "The same source image\nReference scale retained."), 30, 84, 350, 230),
            At(new PdfLink("back", "Return to the archive", "title"), 30, 356, 350, 30));
        return Document(title, cover with { Label = "Index" }, leaf with { Label = "Object" });
    }

    private static PdfDocument BiannualCards(int edition)
    {
        var title = CampaignTitle("Gate folios", edition);
        var blocks = new List<PdfBlock>();
        for (var i = 1; i <= 10 + edition; i++)
        {
            if (i != 1)
                blocks.Add(new PdfPageBreak($"start-{i}"));
            blocks.Add(Text($"id-{i}", "G" + Label(i)));
        }
        return Document(title, new PdfPage(Size(74 + edition, 60), [],
            Flow: new PdfPageFlow([.. blocks], new PdfInsets(3, 17, 4, 25), "Gate {page}", "F {pages}"))) with
        {
            Theme = Theme with { Defaults = Theme.Defaults! with { LineSpacing = 1 } }
        };
    }

    private static PdfDocument ArchFootprint()
    {
        var arch = new PdfVectorPath([PdfVectorStep.Move(10, 0), PdfVectorStep.Cubic(10, 100, 110, 100, 110, 0),
            PdfVectorStep.Close()], Fill: Teal);
        var flow = new PdfPageFlow([new PdfFigure("arch", arch, "A teal arch reaches its maximum at the midpoint.")],
            new PdfInsets(10));
        return Document("Arch footprint", new PdfPage(Size(200, 100), [
            At(Text("label", "Arch footprint / 75 pt") with { Style = new PdfStyle { FontSize = 7, LineSpacing = 1 } },
                10, 1, 170, 8)
        ], Flow: flow));
    }

    private static PdfDocument ClippedAxis(double slope, double direction)
    {
        var diagram = BoxPath(96, 84, Teal) with
        {
            Transform = new PdfTransform(1, slope, 0, direction, 4, 85),
            Clip = new PdfBox(10, 10, 50, 45)
        };
        var formula = FormattableString.Invariant($"Vertical transform: B = {slope}, D = {direction}");
        return Document("Clipped axis board", BookFlow(Size(328, 336), "Transform detail",
            [Heading("title", "Clipped axis board"), Text("axis", formula),
                new PdfFigure("board", diagram, "Only the part of the plate inside the transformed local window is visible."),
                Text("end", "End of clipped drawing.")], 27));
    }
}
