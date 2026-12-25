using System.Collections.Immutable;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static IEnumerable<StressCase> CreateLongMergeCases(OrganisationEdition e)
    {
        // Keep the expensive editions at opposite ends of the corpus, one per locale.
        if (e.Number is not (1 or 48))
            yield break;

        const int rowCount = 3000;
        var danish = e.Number == 48;
        var title = danish ? $"Fiktivt kunderegister / Udgave {e.Key}" : $"Synthetic customer merge register / Edition {e.Key}";
        var identity = danish
            ? "Søren Åberg / Øresund Kundeservice / CAFE\u0301-048 / den fiktive forening for omfattende kontoadministration og afstemning af kundernes ydelser"
            : "Émile Laurent / Alder Customer Services / CAFE\u0301-001 / the fictional association for exceptionally long account administration and service reconciliation";
        var subjects = danish
            ? new[] { "Serviceeftersyn", "Kreditregulering", "Kontoopdatering", "Leveringstjek", "Årlig kontrol", "Særlige vilkår" }
            : new[] { "Service review", "Credit adjustment", "Account update", "Delivery check", "Rôle révisé", "Annual review" };
        var states = danish ? new[] { "Bogført", "Afventer", "Kontrolleret", "Tilbageholdt" }
            : new[] { "Posted", "Pending", "Reviewed", "Held" };
        var values = Enumerable.Range(1, rowCount).Select(i =>
        {
            // Midpoints of both signs exercise the formatter; the summary reconciles displayed values.
            var amount = (i % 2 == 0 ? -1m : 1m) * (i % 7 == 0 ? 0m : (i % 250) + (i % 4 == 0 ? .005m : .015m));
            var subject = subjects[(i + e.Region) % subjects.Length];
            if (i % 11 == 0)
                subject += danish ? "\nOpfølgning påkrævet" : "\nFollow-up required";
            return ImmutableDictionary<string, PdfTemplateValue>.Empty
                .Add("reference", new PdfTemplateText($"M{e.Key}-{i:0000}"))
                .Add("subject", new PdfTemplateText(subject))
                .Add("subject-language", new PdfTemplateText(danish ? "da-DK" : subject == "Rôle révisé" ? "fr-FR" : ""))
                .Add("amount", new PdfTemplateNumber(amount))
                .Add("state", new PdfTemplateText(states[(i + e.Profile) % states.Length]));
        }).ToArray();
        var total = values.Sum(row => decimal.Round(((PdfTemplateNumber)row["amount"]).Value, 2, MidpointRounding.AwayFromZero));
        var document = Document(title,
            new PdfPage(Size(460, 330), [], Flow: new PdfPageFlow([
                Heading("merge-title", danish ? $"Kundeoversigt / {e.Key}" : $"Customer merge / {e.Key}"),
                Text("merge-identity", "Customer identity"),
                Text("merge-date", "Statement date"),
                Text("merge-total", "Reconciled total"),
                Text("merge-default", "Default status"),
                new PdfStack("merge-note", [
                    Heading("merge-note-heading", danish ? "Kontonote" : "Account note", 2),
                    Text("merge-note-body", "Optional account note"),
                    Text("merge-optional", "Optional text")
                ]),
                Rows("merge-records", danish ? ["Reference", "Kundepost", "Beløb", "Status"] : ["Reference", "Customer entry", "Amount", "Status"], [],
                    PdfColumn.Fixed(78), PdfColumn.Weight(3), PdfColumn.Fixed(73), PdfColumn.Fixed(78)) with
                { CellLanguages = danish ? [new(0, 1, "da-DK"), new(0, 2, "da-DK")] : [] },
                Text("merge-end", danish ? $"END-MERGE-{e.Key} / {rowCount} fiktive poster" : $"END-MERGE-{e.Key} / {rowCount} synthetic rows")
            ], new PdfInsets(25), danish ? $"FIKTIV KUNDEOVERSIGT {e.Key}" : $"SYNTHETIC MERGE {e.Key}", danish ? "Side {page} af {pages}" : "Page {page} of {pages}")))
            with { Language = danish ? "da-DK" : "en-GB" };
        var fields = ImmutableDictionary<string, PdfTemplateType>.Empty
            .Add("reference", PdfTemplateType.Text).Add("subject", PdfTemplateType.Text).Add("subject-language", PdfTemplateType.Text)
            .Add("amount", PdfTemplateType.Decimal).Add("state", PdfTemplateType.Text);
        var template = new PdfTemplate(document, [
            new("identity", PdfTemplateType.Text), new("date", PdfTemplateType.Date),
            new("total", PdfTemplateType.Decimal), new("show-note", PdfTemplateType.Boolean),
            new("note", PdfTemplateType.Text, Required: false),
            new("optional", PdfTemplateType.Text, Required: false),
            new("status", PdfTemplateType.Text, Default: new PdfTemplateText(danish ? "Standardstatus: ikke klassificeret" : "Default status: unclassified")),
            new("records", PdfTemplateType.Rows, Fields: fields)
        ], [
            new PdfBindText("merge-identity", "identity", Prefix: danish ? "Konto: " : "Account: "),
            new PdfBindText("merge-date", "date", "dd MMMM yyyy", Prefix: danish ? "Opgørelsesdato: " : "Statement date: "),
            new PdfBindText("merge-total", "total", "#,##0.00", Prefix: danish ? "Sum af viste poster: " : "Total of displayed entries: "),
            new PdfBindText("merge-default", "status"), new PdfBindText("merge-optional", "optional"),
            new PdfBindCondition("merge-note", "show-note"), new PdfBindText("merge-note-body", "note"),
            new PdfBindRows("merge-records", "records", [new("reference"), new("subject") { LanguageField = "subject-language" },
                new("amount", "0.00") { Language = danish ? "da-DK" : "en-GB" }, new("state") { Language = danish ? "da-DK" : null }])
        ], danish ? "da-DK" : "en-GB");
        var data = ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("identity", new PdfTemplateText(identity))
            .Add("date", new PdfTemplateDate(new DateOnly(2026, danish ? 12 : 1, danish ? 15 : 16)))
            .Add("total", new PdfTemplateNumber(total))
            .Add("show-note", new PdfTemplateFlag(danish))
            .Add("records", new PdfTemplateRows([.. values]));
        if (danish)
            data = data.Add("note", new PdfTemplateText("Fiktiv kontrolnote for udgave 048."))
                .Add("optional", new PdfTemplateText("Yderligere fiktive kontooplysninger er angivet."));
        yield return new StressCase($"org-long-customer-merge-{e.Key}",
            $"Long typed customer merge: {rowCount} deterministic signed entries, locale formatting, optional data and archive replay.",
            document, MinimumPages: 200, Template: template, Data: new PdfTemplateData(data), VerifyArchive: true);
    }
}
