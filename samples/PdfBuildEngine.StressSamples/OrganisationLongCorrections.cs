using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private const int CorrectionMasterCount = 264;
    private const int CorrectionRepeatCount = 24;
    private const int CorrectionIntakeCount = CorrectionMasterCount + CorrectionRepeatCount;
    private const int CorrectionIndexSize = 24;

    private sealed record CorrectionPacket(
        int IntakeNumber,
        int CaseNumber,
        string CaseId,
        string IntakeId,
        string AccountId,
        string AccountLabel,
        string Field,
        string CurrentValue,
        string ProposedValue,
        string Status,
        string EvidenceId,
        string EvidenceState,
        string Locale,
        DateOnly Submitted,
        decimal Amount,
        bool IsRepeat);

    private static readonly string[] CorrectionFields =
    [
        "registered display label", "invoice routing note", "service language", "delivery instruction",
        "billing contact role", "account status", "remittance allocation", "billing-cycle start"
    ];

    private static readonly string[] CorrectionOrganizations =
    [
        "Alder Quay Cooperative", "Bellmere's Archive Service", "Café des Écluses", "Sølvbro Records",
        "Münster Workshop", "Río Claro Dispatch", "Ålesund Returns", "Coopérative des Écluses",
        "East Reach's Repair Guild", "Señal Verde Logistics", "L'île des Cartes", "Crème & Grain",
        "Société des Archives", "Verde Brisa Imports", "Fjord & Fern Services", "Côte d'Aube Transit"
    ];

    private static readonly string[][] CorrectionCurrentValues =
    [
        ["Århus Service Group", "Coté d'Aube Transit", "Münster Workshop", "Café des Écluses"],
        ["Use west receiving door", "Route via the main depot", "Use the marked service entrance", "Ask for the stores desk"],
        ["English (United Kingdom)", "Dansk (Danmark)", "Français (Canada)", "Deutsch (Deutschland)"],
        ["Leave at west receiving door", "Use the main loading bay", "Hold for the morning shift", "Deliver to the records desk"],
        ["Invoice review team", "Account administration role", "Remittance review desk", "Service billing office"],
        ["Active", "Paused", "Closed after review", "Pending account check"],
        ["Unallocated", "Batch 03", "Credit ledger 07", "Invoice run 12"],
        ["First day of month", "Second business day", "Monthly close date", "Day 10 of month"]
    ];

    private static readonly string[][] CorrectionProposedValues =
    [
        ["Århus Service Group", "Côte d'Aube Transit", "Sølvbro Records", "Coopérative des Écluses"],
        ["Use the east receiving door; ask for the stores desk", "Route to secure cage 2", "Deliver after 14:00", "Hold at the north counter"],
        ["Español (España)", "Português (Portugal)", "Nederlands (Nederland)", "English (Ireland)"],
        ["Leave at east receiving door", "Use loading bay 4", "Hold for the evening shift", "Deliver to the archive counter"],
        ["Accounts payable role", "Treasury review group", "Billing operations role", "Client administration desk"],
        ["On hold pending evidence", "Active with review flag", "Suspended until reconciliation", "Closed by confirmed request"],
        ["Allocate to batch 04", "Credit ledger 11", "Invoice run 18", "Reserve account 06"],
        ["15th of month", "Third business day", "Last weekday of month", "Day 20 of month"]
    ];

    private static readonly (string Tag, string Sentence)[] CorrectionLanguageNotes =
    [
        ("en-GB", "The source note matches the submitted record; check the reference before changing the account."),
        ("da-DK", "Den vedhæftede note angiver en rettelse; kontrollér reference og dato før ændringen."),
        ("fr-CA", "La note jointe demande une correction; vérifiez la référence et la date avant toute modification."),
        ("de-DE", "Der Beleg nennt eine Änderung; prüfen Sie Referenz und Datum vor der Übernahme."),
        ("es-ES", "La nota adjunta solicita un cambio; compruebe la referencia y la fecha antes de aplicarlo."),
        ("pt-PT", "A nota anexa pede uma correção; confirme a referência e a data antes de a aplicar."),
        ("nl-NL", "De bijgevoegde notitie vraagt om een correctie; controleer de referentie en datum eerst.")
    ];

    private static IEnumerable<StressCase> CreateLongCorrectionCases(OrganisationEdition e)
    {
        if (e.Number is not (1 or 48))
            yield break;

        var packets = CreateCorrectionPackets(e);
        var pages = new List<PdfPage>
        {
            CorrectionCover(e, packets)
        };
        pages.AddRange(CorrectionIndexes(e, packets));
        pages.AddRange(packets.Select(packet => CorrectionRecordPage(e, packet)));
        pages.AddRange(CorrectionAppendices(e, packets));

        var id = $"org-long-customer-corrections-{e.Key}";
        var title = $"Customer record correction packet / Edition {e.Key}";
        var document = Document(title, [.. pages]);
        yield return new StressCase(id,
            "A 300-page synthetic correction packet with 264 distinct case IDs, 24 repeat submissions, signed and zero EUR amounts, incomplete source values, multilingual notes, mixed page sizes, linked indexes and reconciliation appendices.",
            document, MinimumPages: 300, Limits: new PdfLimits { MaxPages = 500 });
    }

    private static CorrectionPacket[] CreateCorrectionPackets(OrganisationEdition e)
    {
        var packets = new CorrectionPacket[CorrectionIntakeCount];
        for (var intakeNumber = 1; intakeNumber <= CorrectionIntakeCount; intakeNumber++)
        {
            var isRepeat = intakeNumber > CorrectionMasterCount;
            var caseNumber = isRepeat ? intakeNumber - CorrectionMasterCount : intakeNumber;
            var caseId = $"CR-{e.Key}-{Label(caseNumber, "000")}";
            var intakeId = $"IN-{e.Key}-{Label(intakeNumber, "0000")}";

            if (isRepeat)
            {
                var original = packets[caseNumber - 1];
                packets[intakeNumber - 1] = original with
                {
                    IntakeNumber = intakeNumber,
                    IntakeId = intakeId,
                    Status = "Repeat intake — compare with original",
                    EvidenceState = "Same evidence reference; retain both intake IDs",
                    IsRepeat = true
                };
                continue;
            }

            // Account and field values deliberately recur every 24 cases. The
            // case identifier and submitted replacement must still be checked
            // before two similar-looking correction requests are joined.
            var accountNumber = (caseNumber - 1) % CorrectionIndexSize + 1;
            var fieldIndex = caseNumber * 5 % CorrectionFields.Length;
            var accountId = $"AC-{e.Key}-{Label(accountNumber, "000")}";
            var accountLabel = CorrectionOrganizations[(accountNumber + e.Region) % CorrectionOrganizations.Length];
            var currentValues = CorrectionCurrentValues[fieldIndex];
            var proposedValues = CorrectionProposedValues[fieldIndex];
            var currentIndex = (caseNumber * 7 + e.Region) % currentValues.Length;
            var proposedIndex = (caseNumber * 11 + e.Profile + e.Region) % proposedValues.Length;
            var amount = CorrectionAmount(caseNumber, e);
            var currentAvailable = caseNumber % 13 != 0;
            var proposedAvailable = caseNumber % 17 != 0;
            var evidenceAvailable = caseNumber % 13 is not 0 and not 1;
            var evidenceId = evidenceAvailable ? $"EV-{e.Key}-{Label(caseNumber, "000")}" : "Not supplied";
            var dateMissing = evidenceAvailable && caseNumber % 9 == 0;
            var evidenceState = !evidenceAvailable ? "No source copy supplied"
                : dateMissing ? "Image legible; date is missing" : "Source copy received";
            var locale = CorrectionLanguageNotes[(caseNumber + e.Region) % CorrectionLanguageNotes.Length].Tag;
            var submitted = new DateOnly(2026, 1, 1).AddDays((caseNumber * 17 + e.Number) % 540);
            var current = currentAvailable ? currentValues[currentIndex] : "Current value not supplied";
            var sameValue = caseNumber % 19 == 0 && currentAvailable && proposedAvailable && evidenceAvailable && !dateMissing;
            var proposed = !proposedAvailable ? "Replacement value not supplied"
                : sameValue ? current : proposedValues[proposedIndex];
            var status = !currentAvailable || !evidenceAvailable || dateMissing
                ? "Awaiting source evidence"
                : !proposedAvailable ? "Clarification requested"
                : sameValue ? "Possible no-op; compare values"
                : CorrectionStatus(caseNumber, e);

            packets[intakeNumber - 1] = new CorrectionPacket(
                intakeNumber, caseNumber, caseId, intakeId, accountId, accountLabel,
                CorrectionFields[fieldIndex], current, proposed,
                status, evidenceId, evidenceState, locale, submitted, amount, IsRepeat: false);
        }
        return packets;
    }

    private static string CorrectionStatus(int caseNumber, OrganisationEdition e) => ((caseNumber + e.Number) % 11) switch
    {
        0 => "Awaiting source evidence",
        1 => "Ready for review",
        2 => "Approved — not applied",
        3 => "Applied; audit check due",
        4 => "Held for account reconciliation",
        5 => "Declined; no source match",
        6 => "Clarification requested",
        7 => "Withdrawn by submitting office",
        8 => "Needs value comparison",
        9 => "Approved — queued for next cycle",
        _ => "Evidence received; review pending"
    };

    private static decimal CorrectionAmount(int caseNumber, OrganisationEdition e)
    {
        if (caseNumber % 17 == 0)
            return 0m;
        if (caseNumber % 31 == 0)
            return -decimal.Round(3_250.75m + e.Number * 12.25m + caseNumber * 7.5m, 2);
        if (caseNumber % 43 == 0)
            return decimal.Round(12_500m + e.Number * 117.25m + caseNumber * 19.99m, 2);
        return decimal.Round((caseNumber % 5 == 0 ? -1m : 1m) * (caseNumber * .375m + e.Region * 2.125m), 2);
    }

    private static PdfPage CorrectionCover(OrganisationEdition e, CorrectionPacket[] packets)
    {
        var master = packets.Take(CorrectionMasterCount).ToArray();
        var duplicates = packets.Count(packet => packet.IsRepeat);
        var open = master.Count(packet => packet.Status is not "Declined; no source match"
            and not "Withdrawn by submitting office");
        var duplicateIndex = $"correction-duplicates-{e.Key}";
        var summary = Rows("correction-cover-totals", ["Measure", "Count / EUR", "Handling note"],
        [
            ["Distinct correction case IDs", Label(master.Length), "Each ID receives one canonical decision."],
            ["Repeat intake records", Label(duplicates), "New intake IDs; linked to an existing case."],
            ["Open or awaiting review", Label(open), "Excludes declined and withdrawn.\nIncludes holds, audit and queued work."],
            ["Amount attached to distinct cases", Money(master.Sum(packet => packet.Amount)), "Requested or held amount; not posted."]
        ], PdfColumn.Weight(1.3), PdfColumn.Weight(.7), PdfColumn.Weight(2));
        var blocks = new List<PdfBlock>
        {
            Heading("correction-cover", "Customer record correction packet"),
            Text("correction-edition", $"Fictional service desk / {e.RegionName} / packet edition {e.Key}"),
            Text("correction-scope", "This packet contains fictional organization accounts and invented submissions. It includes no real customer names, addresses, account credentials, or contact details."),
            summary,
            Heading("correction-controls", "Review controls", 2),
            Text("correction-id-rule", "Use the correction case ID to group a requested change and the intake ID to track each received submission. Repeated account labels or similar field text are not enough to merge two case IDs."),
            Text("correction-missing-rule", "A blank or absent source value is recorded as not supplied. Do not infer a replacement from the requested outcome or from a nearby account."),
            new PdfLink("correction-open-index", "Open the intake index", $"correction-index-1-{e.Key}"),
            new PdfLink("correction-open-duplicates", "Review the repeat-intake match log", duplicateIndex),
            new PdfLink("correction-open-reconciliation", "Open the closing reconciliation", $"correction-reconciliation-{e.Key}")
        };
        return BookFlow(Size(612, 792), $"{e.RegionName} synthetic corrections", blocks, 34) with { Label = "Cover" };
    }

    private static IEnumerable<PdfPage> CorrectionIndexes(OrganisationEdition e, CorrectionPacket[] packets)
    {
        for (var start = 0; start < packets.Length; start += CorrectionIndexSize)
        {
            var pageNumber = start / CorrectionIndexSize + 1;
            var pageId = $"correction-index-{pageNumber}-{e.Key}";
            var blocks = new List<PdfBlock>
            {
                Heading(pageId, $"Intake index {Label(pageNumber, "00")}"),
                Text($"correction-index-note-{pageNumber}", "Follow the link to open each intake sheet. A repeated case ID has a distinct intake ID and an explicit link to its earlier submission.")
            };

            foreach (var packet in packets.Skip(start).Take(CorrectionIndexSize))
            {
                var duplicateLabel = packet.IsRepeat ? " / repeat" : string.Empty;
                var amount = Money(packet.Amount);
                blocks.Add(new PdfLink($"correction-index-entry-{packet.IntakeNumber}",
                    $"{packet.IntakeId} / {packet.CaseId} / {packet.Status} / EUR {amount}{duplicateLabel}",
                    $"correction-intake-{packet.IntakeNumber}-{e.Key}"));
            }

            yield return BookFlow(Size(612, 936), $"{e.RegionName} intake index", blocks, 34)
                with { Label = $"Index {Label(pageNumber, "00")}" };
        }
    }

    private static PdfPage CorrectionRecordPage(OrganisationEdition e, CorrectionPacket packet)
    {
        var originalId = $"correction-intake-{packet.CaseNumber}-{e.Key}";
        var indexPage = (packet.IntakeNumber - 1) / CorrectionIndexSize + 1;
        var languageNote = CorrectionLanguageNotes.First(note => note.Tag == packet.Locale).Sentence;
        var sourceLine = packet.EvidenceId == "Not supplied"
            ? "Source reference: not supplied; keep the proposed value unverified."
            : $"Source reference: {packet.EvidenceId}. Evidence status: {packet.EvidenceState}.";
        var disposition = packet.IsRepeat
            ? "Compare the source fields, then attach this intake ID to the existing case without applying the correction twice."
            : packet.Status switch
            {
                "Applied; audit check due" => "Confirm the applied value against the dated source before closing the audit check.",
                "Approved — not applied" or "Approved — queued for next cycle" => "Record the scheduled application date and the source value used.",
                "Declined; no source match" => "Leave the recorded value unchanged unless a matching source is supplied.",
                "Needs value comparison" => "Compare the source and submitted values before applying a change.",
                "Possible no-op; compare values" => "Compare the normalized values and retain a no-change outcome if they match.",
                _ => "Keep the case open until the missing or conflicting detail is resolved."
            };

        var blocks = new List<PdfBlock>
        {
            Heading($"correction-intake-{packet.IntakeNumber}-{e.Key}",
                packet.IsRepeat ? $"Repeat intake {packet.IntakeId}" : $"Correction case {packet.CaseId}"),
            Text($"correction-intake-meta-{packet.IntakeNumber}",
                $"Intake ID {packet.IntakeId}\nCase ID {packet.CaseId}\nSubmitted {packet.Submitted.ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture)} / Status: {packet.Status}"),
            Text($"correction-account-{packet.IntakeNumber}",
                $"Synthetic account {packet.AccountId}\nLedger reference: CL\u00A0{Label(packet.CaseNumber, "000")}\nOrganization label: {packet.AccountLabel}"),
            Heading($"correction-field-heading-{packet.IntakeNumber}", $"Requested field change / {packet.IntakeId}", 2),
            Text($"correction-field-{packet.IntakeNumber}",
                $"Field: {packet.Field}\nRecorded value: {packet.CurrentValue}\nRequested value: {packet.ProposedValue}"),
            Text($"correction-evidence-{packet.IntakeNumber}",
                $"{sourceLine}\nAmount attached or held: EUR {Money(packet.Amount)}"),
            new PdfParagraph($"correction-language-{packet.IntakeNumber}",
            [
                new("Submitting office note: "), new(languageNote, packet.Locale),
                new("\r"), new("\nOperator follow-up: compare the intake reference before changing a billing or delivery field.")
            ]),
            Text($"correction-disposition-{packet.IntakeNumber}", $"Next action: {disposition}"),
            new PdfLink($"correction-return-index-{packet.IntakeNumber}", $"Return to intake index {Label(indexPage, "00")}",
                $"correction-index-{indexPage}-{e.Key}")
        };

        if (packet.IsRepeat)
        {
            blocks.Insert(2, new PdfLink($"correction-duplicate-source-{packet.IntakeNumber}",
                $"Compare with original intake {CorrectionOriginalIntakeId(packet.CaseNumber, e)}", originalId));
            blocks.Insert(3, Text($"correction-repeat-rule-{packet.IntakeNumber}",
                "Match decision: same correction case, account, field, proposed value, and evidence reference. Preserve both intake IDs; do not count the same EUR impact twice."));
        }
        else if (!packet.IsRepeat && packet.CaseNumber <= CorrectionMasterCount - CorrectionIndexSize)
        {
            var sibling = packet.CaseNumber + CorrectionIndexSize;
            blocks.Add(new PdfLink($"correction-similar-case-{packet.IntakeNumber}",
                $"Compare same account and field: CR-{e.Key}-{Label(sibling, "000")}",
                $"correction-intake-{sibling}-{e.Key}"));
        }

        var pageSize = CorrectionRecordPageSize(packet.IntakeNumber);
        return new PdfPage(pageSize, [], Flow: new PdfPageFlow([.. blocks], new PdfInsets(29),
            $"{e.RegionName} client corrections / {packet.AccountId}", "Page {page} of {pages}"))
            with { Label = packet.IntakeId };
    }

    private static string CorrectionOriginalIntakeId(int caseNumber, OrganisationEdition e)
    {
        var intakeId = caseNumber;
        return $"IN-{e.Key}-{Label(intakeId, "0000")}";
    }

    private static PdfPageSize CorrectionRecordPageSize(int intakeNumber) => (intakeNumber % 13) switch
    {
        0 => Size(720, 520),
        1 => Size(612, 792),
        2 => Size(432, 612),
        3 => Size(378, 595),
        _ => Size(520 + intakeNumber % 3 * 22, 700 + intakeNumber % 2 * 48)
    };

    private static IEnumerable<PdfPage> CorrectionAppendices(OrganisationEdition e, CorrectionPacket[] packets)
    {
        var repeated = packets.Where(packet => packet.IsRepeat).ToArray();
        var matchRows = repeated.Select(packet => new[]
        {
            packet.IntakeId,
            packet.CaseId,
            CorrectionOriginalIntakeId(packet.CaseNumber, e),
            "Same fields; one case decision"
        });
        var matches = BookFlow(Size(612, 792), $"{e.RegionName} duplicate intake log",
        [
            Heading($"correction-duplicates-{e.Key}", "Repeat-intake match log"),
            Text("correction-duplicate-method", "Each row has a new intake ID and an existing case ID. The match uses the same account, field, proposed value, and evidence reference; only the original case contributes to the amount reconciliation."),
            Rows("correction-duplicate-table", ["Repeat intake", "Case ID", "Original intake", "Treatment"], matchRows,
                PdfColumn.Weight(1.2), PdfColumn.Weight(), PdfColumn.Weight(1.2), PdfColumn.Weight(2)),
            new PdfLink("correction-duplicates-return", "Return to the packet cover", "correction-cover")
        ], 32) with { Label = "Repeat-intake log" };

        var distinctPairs = packets.Take(CorrectionMasterCount)
            .GroupBy(packet => (packet.AccountId, packet.Field))
            .Count(group => group.Count() > 1);
        var rules = BookFlow(Size(612, 792), $"{e.RegionName} correction handling rules",
        [
            Heading($"correction-rules-{e.Key}", "Field, status, and identity rules"),
            Text("correction-rules-identity", $"The packet contains {Label(distinctPairs)} account-and-field combinations with more than one distinct case ID. Similar labels do not establish that two requests describe the same event."),
            Text("correction-rules-missing", "Missing current values, requested values, evidence dates, or source copies remain explicitly missing. A replacement value is not inferred from adjacent records."),
            Text("correction-rules-amount", "Positive amounts are increases or pending charges; negative amounts are credits or reversals; zero means the request has no amount to apply. Amounts on repeat intakes are not added twice."),
            Text("correction-rules-status", "Applied requests remain subject to their audit status. Approval does not imply application, and a declined or withdrawn item keeps its submitted history."),
            new PdfLink("correction-rules-to-index", "Return to the first intake index", $"correction-index-1-{e.Key}")
        ], 32) with { Label = "Handling rules" };

        var masters = packets.Take(CorrectionMasterCount).ToArray();
        var byStatus = masters.GroupBy(packet => packet.Status, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new[] { group.Key, Label(group.Count()), Money(group.Sum(packet => packet.Amount)) })
            .ToArray();
        var reconciliation = BookFlow(Size(612, 792), $"{e.RegionName} correction reconciliation",
        [
            Heading($"correction-reconciliation-{e.Key}", "Closing reconciliation"),
            Text("correction-reconciliation-intro", "The amount column totals requested or held amounts on distinct cases only. The repeat-intake log preserves every received submission without counting the same attached amount twice."),
            Rows("correction-status-total", ["Canonical status", "Cases", "EUR attached"], byStatus,
                PdfColumn.Weight(2.2), PdfColumn.Weight(.6), PdfColumn.Weight()),
            Text("correction-reconciliation-total", $"Distinct case count {Label(masters.Length)} / repeat intake count {Label(repeated.Length)} / distinct-case EUR total {Money(masters.Sum(packet => packet.Amount))}."),
            new PdfLink("correction-reconciliation-cover", "Return to the packet cover", "correction-cover")
        ], 32) with { Label = "Reconciliation" };

        var evidencePage = BookFlow(Size(612, 792), $"{e.RegionName} evidence and language notes",
        [
            Heading($"correction-evidence-notes-{e.Key}", "Evidence and language notes"),
            Text("correction-evidence-meaning", "Evidence IDs are synthetic references. ‘Not supplied’ means no source was attached; it is not a value that can be copied into the account record."),
            Text("correction-evidence-read-order", "Each record page keeps the account, field change, evidence note, amount, and next action together. Language-tagged submissions include a short service-office note followed by an English handling instruction."),
            Text("correction-evidence-text", "The corpus includes composed and decomposed Latin accents, apostrophes, multiline notes, ordinary and nonbreaking spaces, euro values, zero balances, credits, and larger holds."),
            new PdfLink("correction-evidence-cover", "Return to the packet cover", "correction-cover")
        ], 32) with { Label = "Evidence notes" };

        return [matches, rules, reconciliation, evidencePage];
    }
}
