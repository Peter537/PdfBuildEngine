using System.Collections.Immutable;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private sealed record ClientRecipe(string Family, string Title, string Intro, string[] Headers,
        string[] Subjects, string[] Statuses, string Unit, string Footer, bool SignedValues = false);

    private static IEnumerable<StressCase> CreateClientDataCases(OrganisationEdition e)
    {
        ClientRecipe[] recipes = [
            new("client-account-statement", "Client account statement",
                "Entries reconcile a synthetic account; a negative amount represents a credit.",
                ["Reference", "Account entry", "EUR", "Posting"],
                ["Opening balance", "Monthly service", "Credit adjustment", "Additional support"],
                ["Posted", "Reconciled", "Under review"], "Account balance EUR ",
                "The account balance is the sum of the displayed, individually rounded entries.", true),
            new("client-credit-note", "Client credit adjustment",
                "This adjustment records returned services and their agreed credits.",
                ["Credit ref", "Adjustment reason", "EUR", "Disposition"],
                ["Duplicate charge", "Service unavailable", "Returned material", "Courtesy adjustment"],
                ["Approved", "Applied", "Awaiting allocation"], "Total credit EUR ",
                "Negative values reduce the synthetic account balance; displayed credits are rounded individually.", true),
            new("client-contact-directory", "Customer contact directory",
                "A directory of fictitious roles and availability for account administration.",
                ["Contact ref", "Role", "Hours", "Availability"],
                ["Account coordinator", "Delivery contact", "Invoice reviewer", "Access liaison"],
                ["Weekdays", "By appointment", "Rotating cover"], "Listed hours ",
                "Contact references are fictional; no personal contact details are recorded."),
            new("client-onboarding", "Customer onboarding checklist",
                "Track administrative tasks before a synthetic service starts.",
                ["Task ref", "Onboarding step", "Days", "Progress"],
                ["Confirm account name", "Review access needs", "Prepare service profile", "Schedule welcome"],
                ["Complete", "Scheduled", "Pending"], "Planned days ",
                "A pending step is carried forward to the next administrative review."),
            new("client-consent-register", "Communication preferences register",
                "Record synthetic communication choices and their next review interval.",
                ["Choice ref", "Communication channel", "Months", "Preference"],
                ["Service notices", "Invoice notices", "Research invitation", "Product update"],
                ["Allowed", "Not requested", "Review due"], "Next review interval in months ",
                "Preferences apply to this fictional account only."),
            new("client-usage-summary", "Customer usage summary",
                "Count service activity by category for the reporting period.",
                ["Usage ref", "Service category", "Units", "Quality check"],
                ["Scheduled visits", "Remote requests", "Equipment checks", "Follow-up calls"],
                ["Counted", "Verified", "Estimated"], "Total units ",
                "A zero count means no activity was recorded for that line."),
            new("client-renewal-schedule", "Client renewal schedule",
                "List the components due for review before a service renewal.",
                ["Schedule ref", "Renewal component", "EUR", "Review state"],
                ["Core service", "Extended hours", "Site access", "Support allowance"],
                ["Confirmed", "For discussion", "Not selected"], "Schedule total EUR ",
                "The schedule is a planning record and does not authorise a purchase."),
            new("client-correction-queue", "Customer data correction queue",
                "Track requests to correct fictional account records without reproducing private data.",
                ["Request ref", "Field to review", "Days", "Queue state"],
                ["Display name", "Delivery instructions", "Account label", "Contact role"],
                ["Open", "Checked", "Resolved"], "Total elapsed days ",
                "The queue contains synthetic field names, not real customer records.")
        ];

        foreach (var recipe in recipes)
            yield return ClientDataCase(e, recipe);
    }

    private static StressCase ClientDataCase(OrganisationEdition e, ClientRecipe recipe)
    {
        var title = $"{recipe.Title} / Edition {e.Key}";
        var identities = new[] {
            "Asta Møller, account services", "Émile Laurent, client desk", "Søren Åberg, account team",
            "Zoë Müller, service coordinator", "Anaïs Delacroix, account support",
            "The fictional Association for Regional Customer Services and Long Identity Verification"
        };
        var rowCount = new[] { 0, 1, 3, 6, 12, 20, 30, 42 }[e.Profile];
        var values = Enumerable.Range(1, rowCount).Select(i =>
        {
            var status = recipe.Statuses[(i + e.Number) % recipe.Statuses.Length];
            decimal amount = recipe.SignedValues
                ? (i % 3 == 0 || recipe.Family == "client-credit-note" ? -1 : 1) * (i % 5 == 0 ? 0m : 4.125m + i * .375m)
                : recipe.Family switch
                {
                    "client-onboarding" when status == "Complete" => 0m,
                    "client-consent-register" when status == "Review due" => 0m,
                    "client-usage-summary" when status == "Estimated" => i + .5m,
                    "client-renewal-schedule" when status == "Not selected" => 0m,
                    _ => i % 5 == 0 ? 0m : i
                };
            var subject = recipe.Subjects[(i + e.Region) % recipe.Subjects.Length];
            if (recipe.Family == "client-account-statement" && subject == "Credit adjustment")
                subject = amount switch { > 0 => "Debit adjustment", 0 => "Balance adjustment", _ => subject };
            return ImmutableDictionary<string, PdfTemplateValue>.Empty
                .Add("reference", new PdfTemplateText($"C{e.Key}-{i:000}"))
                .Add("subject", new PdfTemplateText(subject))
                .Add("amount", new PdfTemplateNumber(amount))
                .Add("status", new PdfTemplateText(status));
        }).ToArray();
        var amounts = values.Select(row => decimal.Round(((PdfTemplateNumber)row["amount"]).Value, 2,
            MidpointRounding.AwayFromZero)).ToArray();
        var total = recipe.Family == "client-consent-register" && amounts.Length > 0 ? amounts.Min() : amounts.Sum();
        var showNote = e.Number % 2 == 0;
        var guide = recipe.Family switch
        {
            "client-account-statement" => new[] { "Match references to posted entries.", "Review any credit before the next statement." },
            "client-credit-note" => new[] { "Confirm the adjustment reason.", "Allocate approved credits to the account." },
            "client-contact-directory" => new[] { "Use the listed role for routing.", "Update availability during the next review." },
            "client-onboarding" => new[] { "Complete the account profile.", "Schedule the first service after pending tasks." },
            "client-consent-register" => new[] { "Record each channel separately.", "Review choices when the interval reaches zero." },
            "client-usage-summary" => new[] { "Check estimates against source counts.", "Carry verified counts to the period summary." },
            "client-renewal-schedule" => new[] { "Discuss unconfirmed components.", "Record the agreed scope before renewal." },
            _ => new[] { "Review each requested field.", "Record resolution without copying private values." }
        };
        var instructions = new PdfList("client-guide", [new("1", guide[0]), new("2", guide[1])], PdfListNumbering.Decimal);
        PdfBlock[] detail = recipe.Family switch
        {
            "client-account-statement" or "client-credit-note" => [Text("client-intro", recipe.Intro),
                Rows("client-records", recipe.Headers, [], PdfColumn.Fixed(75), PdfColumn.Weight(3), PdfColumn.Fixed(64), PdfColumn.Weight(2)),
                Text("client-total", "Total"), instructions],
            "client-contact-directory" or "client-onboarding" or "client-correction-queue" => [Text("client-intro", recipe.Intro), instructions,
                Rows("client-records", recipe.Headers, [], PdfColumn.Fixed(75), PdfColumn.Weight(3), PdfColumn.Fixed(64), PdfColumn.Weight(2)),
                Text("client-total", "Total")],
            _ => [Text("client-intro", recipe.Intro), Text("client-total", "Total"),
                Rows("client-records", recipe.Headers, [], PdfColumn.Fixed(75), PdfColumn.Weight(3), PdfColumn.Fixed(64), PdfColumn.Weight(2)), instructions]
        };
        var document = Document(title,
            new PdfPage(Size(460 + e.Region * 12, e.Profile >= 6 ? 640 : 560), [], Flow: new PdfPageFlow([
                Heading("client-title", recipe.Title),
                Text("client-account", "Synthetic account"),
                Text("client-date", "Review date"),
                new PdfStack("client-note", [
                    Heading("client-note-heading", "Administrative note", 2),
                    Text("client-note-body", "Optional note")
                ]),
                .. detail,
                Text("client-empty", "Record availability"),
                Text("client-footer", recipe.Footer)
            ], new PdfInsets(30), "SYNTHETIC CLIENT SERVICES", "Page {page} of {pages}")));
        var rowFields = ImmutableDictionary<string, PdfTemplateType>.Empty
            .Add("reference", PdfTemplateType.Text).Add("subject", PdfTemplateType.Text)
            .Add("amount", PdfTemplateType.Decimal).Add("status", PdfTemplateType.Text);
        var template = new PdfTemplate(document, [
            new("identity", PdfTemplateType.Text), new("date", PdfTemplateType.Date),
            new("total", PdfTemplateType.Decimal), new("show-note", PdfTemplateType.Boolean),
            new("note", PdfTemplateType.Text, Required: false),
            new("availability", PdfTemplateType.Text, Default: new PdfTemplateText("Entries are listed above.")),
            new("records", PdfTemplateType.Rows, Fields: rowFields)
        ], [
            new PdfBindText("client-account", "identity", Prefix: "Account: "),
            new PdfBindText("client-date", "date", "dd MMMM yyyy", Prefix: "Review date: "),
            new PdfBindRows("client-records", "records", [new("reference"), new("subject"), new("amount", "0.00"), new("status")]),
            new PdfBindText("client-total", "total", "#,##0.00", Prefix: recipe.Unit),
            new PdfBindCondition("client-note", "show-note"), new PdfBindText("client-note-body", "note"),
            new PdfBindText("client-empty", "availability")
        ], e.Region % 2 == 0 ? "en-GB" : "da-DK");
        var data = ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("identity", new PdfTemplateText($"{identities[e.Region]} / {e.RegionName} / AC-{e.Key}"))
            .Add("date", new PdfTemplateDate(new DateOnly(2024 + e.Region % 3, 1 + e.Profile, 1 + e.Number % 27)))
            .Add("total", new PdfTemplateNumber(total))
            .Add("show-note", new PdfTemplateFlag(showNote))
            .Add("records", new PdfTemplateRows([.. values]));
        if (showNote)
            data = data.Add("note", new PdfTemplateText("Confirm the fictional account label before the next scheduled review."));
        if (rowCount == 0)
            data = data.Add("availability", new PdfTemplateText("No entries are recorded for this edition."));
        return new StressCase($"org-{recipe.Family}-{e.Key}",
            $"{recipe.Title}: typed synthetic data, {rowCount} rows, optional notes, formatted totals and locale-specific dates.",
            document, Template: template, Data: new PdfTemplateData(data));
    }
}
