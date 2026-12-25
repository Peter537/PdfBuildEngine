using System.Collections.Immutable;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateArchiveProofCases(StressAssets assets)
    {
        var variants = new[]
        {
            ArchiveRenewals("archive-renewals-zero", 0, longNote: false),
            ArchiveRenewals("archive-renewals-one", 1, longNote: false),
            ArchiveRenewals("archive-renewals-one-english", 1, longNote: false, culture: "en-GB"),
            ArchiveRenewals("archive-renewals-long-note", 1, longNote: true),
            ArchiveRenewals("archive-renewals-many", 64, longNote: false),
            PromptBook(assets, "archive-prompt-cast", crew: false),
            PromptBook(assets, "archive-prompt-crew", crew: true)
        };
        foreach (var variant in variants)
        {
            yield return variant;
            yield return variant with { Id = variant.Id + "-replay", FreshReplay = true };
        }

        yield return PromptBook(assets, "archive-prompt-pruned-target", crew: false, dangling: true);
    }

    private static StressCase ArchiveRenewals(string id, int count, bool longNote, string culture = "da-DK")
    {
        var table = new PdfTable("renewals", ["Renewal ID", "Account note", "Balance"], [], [
            PdfColumn.Fixed(76), PdfColumn.Weight(), PdfColumn.Fixed(72)]) { StyleName = "matrix" };
        var skeleton = Document("Renewal review", BookFlow(Size(455, 418), "Synthetic account services",
        [
            Heading("report-title", "Renewal review"),
            Text("review-note", "Account notes"),
            new PdfParagraph("translation", [new("Reference translation: "), new("Dossier approuvé.", "fr-FR"),
                new(" "), new("Fornyelse godkendt.", "da-DK")]),
            Text("date", "Review date"),
            Text("amount", "Current balance"),
            new PdfStack("empty-state", [Text("no-rows", "No renewals in this edition.")]),
            table,
            Text("closing-marker", "Closing check R-99 / dispositions recorded.")
        ], 32));
        var fields = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("id", PdfTemplateType.Text)
            .Add("comment", PdfTemplateType.Text).Add("locale", PdfTemplateType.Text).Add("balance", PdfTemplateType.Decimal);
        var template = new PdfTemplate(skeleton,
        [
            new("notes", PdfTemplateType.Text), new("date", PdfTemplateType.Date),
            new("current", PdfTemplateType.Decimal, Default: new PdfTemplateNumber(-1234.5m)),
            new("empty", PdfTemplateType.Boolean), new("rows", PdfTemplateType.Rows, Fields: fields)
        ],
        [
            new PdfBindText("review-note", "notes"), new PdfBindText("date", "date", "dd MMMM yyyy", Prefix: "Review date: "),
            new PdfBindText("amount", "current", "#,##0.00", Prefix: "Current balance: "),
            new PdfBindCondition("empty-state", "empty"),
            new PdfBindRows("renewals", "rows", [new("id"), new("comment") { LanguageField = "locale" }, new("balance", "0.00")])
        ], culture);
        var note = longNote
            ? string.Join('\n', Enumerable.Range(1, 56).Select(i => i % 2 != 0
                ? FormattableString.Invariant($"Révision {i:00} : la date de renouvellement reste à confirmer.")
                : FormattableString.Invariant($"Fornyelse {i:00}: datoen afventer bekræftelse.")))
            : "Short review note: awaiting confirmation.";
        var rows = Enumerable.Range(1, count).Select(i => ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("id", new PdfTemplateText(FormattableString.Invariant($"REN-{i:000}")))
            .Add("comment", new PdfTemplateText(i % 2 == 0 ? "Bekræftet" : "Prêt à vérifier"))
            .Add("locale", new PdfTemplateText(i % 2 == 0 ? "da-DK" : "fr-FR"))
            .Add("balance", new PdfTemplateNumber(i % 2 == 0 ? i * 1.25m : -i * 1.25m)));
        var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("notes", new PdfTemplateText(note)).Add("date", new PdfTemplateDate(new DateOnly(2026, 9, 17)))
            .Add("empty", new PdfTemplateFlag(count == 0)).Add("rows", new PdfTemplateRows([.. rows])));
        return new(id, "Saved localized renewal brief with a controlled row count, multilingual data and an exact closing marker.",
            skeleton, MinimumPages: longNote ? 3 : count > 1 ? 2 : 1, Template: template, Data: data);
    }

    private static StressCase PromptBook(StressAssets assets, string id, bool crew, bool dangling = false)
    {
        var coverItems = new List<PdfBlock>
        {
            Heading("prompt-index", "Rehearsal prompt book"),
            new PdfParagraph("prompt-scenes", [new("Entrance after the bell. "), new("Entrée après la cloche.", "fr-FR")]),
            Text("prompt-evening", "Act 1 / The station at dusk."),
            new PdfStack("cue-index", [new PdfLink("open-cue", "Open the crew cue sequence", "cue-title")])
        };
        if (dangling)
            coverItems.Add(new PdfLink("pruned-link", "An unguarded link to the removed cue", "cue-title"));
        var cuePage = BookFlow(Size(487, 420), "Rehearsal / Working copy",
        [
            Heading("prompt-dialogue", "Scene instructions", 2),
            Text("dialogue", "Pause for the signal before crossing the stage."),
            new PdfStack("crew-cues",
            [
                Heading("cue-title", "Crew cue sequence", 3),
                new PdfParagraph("crew-signal", [new("LX 21 / "), new("Ambiance bleue.", "fr-FR")]),
                new PdfImage("cue-image", "placeholder", PdfImageFormat.RawRgb, "Blue and gold crew cue swatch.",
                    "Cue color reference", Width: 2, Height: 1, FlowHeight: 36),
                new PdfLink("return-cue-index", "Return to the prompt book index", "prompt-index")
            ])
        ], 31);
        var skeleton = Document("Rehearsal prompt book",
            BookFlow(Size(408, 361), "Rehearsal / Stage packet", [.. coverItems], 31), cuePage);
        var template = new PdfTemplate(skeleton,
        [
            new("crew", PdfTemplateType.Boolean, Default: new PdfTemplateFlag(false)),
            new("swatch", PdfTemplateType.Asset, Required: false)
        ],
        [
            new PdfBindCondition("cue-index", "crew"), new PdfBindCondition("crew-cues", "crew"),
            new PdfBindImage("cue-image", "swatch")
        ]);
        var values = ImmutableDictionary<string, PdfTemplateValue>.Empty;
        if (crew)
            values = values.Add("crew", new PdfTemplateFlag(true))
                .Add("swatch", new PdfTemplateAsset(assets.Hash("prompt-cue-swatch")));
        return new(id, "A saved prompt book whose crew edition adds a conditionally linked cue sheet and unique swatch.",
            skeleton, MinimumPages: 2, Template: template, Data: new(values), ExpectedDiagnostic: dangling ? "DEF007" : null);
    }
}
