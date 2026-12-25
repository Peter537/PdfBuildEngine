using System.Globalization;
using PdfBuildEngine;
using PdfBuildEngine.Tests;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal static class BusinessDataChecks
{
    internal static IReadOnlyDictionary<int, List<string>>? Verify(StressCase item, PdfDocument document, PdfInspector file)
    {
        var correction = item.Id.StartsWith("org-long-customer-corrections-", StringComparison.Ordinal);
        var shipment = item.Id.StartsWith("org-wide-shipment-merge-", StringComparison.Ordinal);
        var ledger = item.Id.StartsWith("business-ledger-", StringComparison.Ordinal);
        if (!correction && !shipment && !ledger)
            return null;

        var reading = new BusinessReadback(file);
        var source = BrowserExpectation.SourceBlocks(document).OfType<PdfTable>().ToArray();
        var actual = reading.Root.Descendants("/Table").ToArray();
        Require(source.Length == actual.Length, "The number of tagged tables differs from the source.");
        var visibleRows = new Dictionary<int, List<string>>();
        foreach (var (expected, found) in source.Zip(actual))
        {
            var languages = expected.CellLanguages.IsDefault ? [] : expected.CellLanguages.ToArray();
            var byCell = languages.ToDictionary(cell => (cell.Row, cell.Column), cell => cell.Language);
            var rows = expected.Rows.Insert(0, expected.Headers);
            Require(rows.Length == found.Children.Length, $"Wrong row count in {expected.Id}.");
            var header = RemoveBreaks(string.Concat(expected.Headers));
            foreach (var page in found.Value.Pages)
            {
                var text = reading.Pages[page];
                var first = text.IndexOf(header, StringComparison.Ordinal);
                Require(first >= 0 && text.LastIndexOf(header, StringComparison.Ordinal) == first,
                    $"Expected exactly one printed header for {expected.Id} on page {page + 1}.");
            }
            for (var row = 0; row < rows.Length; row++)
            {
                var cells = found.Children[row].Children;
                Require(cells.Length == rows[row].Length, $"Wrong column count in {expected.Id}, row {row}.");
                for (var col = 0; col < cells.Length; col++)
                {
                    var cell = cells[col];
                    var lang = byCell.GetValueOrDefault((row, col));
                    Require(cell.Value.Text == RemoveBreaks(rows[row][col]) && cell.Language == lang &&
                        cell.Value.Language == (lang ?? document.Language),
                        $"Cell value or language differs in {expected.Id}, row {row}, column {col}.");
                    Require(cell.Role == (row == 0 ? "/TH" : "/TD"), $"Wrong cell role in {expected.Id}, row {row}.");
                }
                var index = found.Children[row].Value.Pages;
                Require(index.Length <= 1, $"A row in {expected.Id} was split.");
                if (index.Length == 1)
                {
                    if (!visibleRows.TryGetValue(index[0], out var markers))
                        visibleRows.Add(index[0], markers = []);
                    markers.Add(string.Concat(rows[row]));
                }
            }
        }

        if (correction)
            VerifyCorrections(item, document, reading, actual);
        else if (shipment)
            VerifyShipments(item, document.Language, actual);
        else
            VerifyLedger(item, actual.Single());
        return visibleRows;
    }

    private static void VerifyCorrections(StressCase item, PdfDocument document, BusinessReadback reading,
        BusinessReadback.Node[] tables)
    {
        var edition = item.Id[^3..];
        var paragraphs = reading.Root.Descendants("/P").ToArray();
        var records = document.Pages.Where(page => page.Label?.StartsWith("IN-", StringComparison.Ordinal) == true).ToArray();
        Require(records.Length == 288, "The source must contain 288 intakes.");

        var groups = new[] { "Intake ID ", "Synthetic account ", "Field: ", "Source reference:", "Submitting office note: " };
        var decoded = groups.ToDictionary(prefix => prefix,
            prefix => paragraphs.Where(node => node.Value.Text.StartsWith(prefix, StringComparison.Ordinal)).ToArray());
        foreach (var prefix in groups)
            Require(decoded[prefix].Length == 288, $"The {prefix.Trim()} text is incomplete.");

        var statusTotals = new SortedDictionary<string, (int Count, decimal Amount)>(StringComparer.Ordinal);
        var masterAmounts = new decimal[264];
        var links = BrowserExpectation.SourceBlocks(document).OfType<PdfLink>().ToDictionary(link => link.Id);
        var repeats = Rows(tables.Single(table => FirstCell(table) == "Repeat intake"));
        Require(repeats.Length == 24, "Wrong repeat-intake count.");
        for (var index = 0; index < records.Length; index++)
        {
            var source = records[index].Flow!.Content.OfType<PdfParagraph>().ToArray();
            foreach (var prefix in groups)
            {
                var authored = source.Single(p => p.Runs[0].Text.StartsWith(prefix, StringComparison.Ordinal));
                var node = decoded[prefix][index];
                Require(node.Value.Text == RemoveBreaks(string.Concat(authored.Runs.Select(run => run.Text))),
                    $"A record field differs at intake {index + 1}.");
                var languages = authored.Runs.Select(run => run.Language)
                    .Where(lang => lang is not null && !string.Equals(lang, document.Language, StringComparison.OrdinalIgnoreCase));
                Require(node.Descendants("/Span").Select(span => span.Language).SequenceEqual(languages),
                    $"A record language differs at intake {index + 1}.");
            }

            var number = index + 1;
            var canonical = number <= 264 ? number : number - 264;
            var intakeId = FormattableString.Invariant($"IN-{edition}-{number:0000}");
            var caseId = FormattableString.Invariant($"CR-{edition}-{canonical:000}");
            var meta = decoded["Intake ID "][index].Value.Text;
            Require(meta.StartsWith($"Intake ID {intakeId}Case ID {caseId}Submitted ", StringComparison.Ordinal),
                $"Unexpected intake or canonical case identity at {index + 1}.");
            var status = meta[(meta.LastIndexOf(" / Status: ", StringComparison.Ordinal) + " / Status: ".Length)..];
            var money = decoded["Source reference:"][index].Value.Text;
            var amount = Parse(money[(money.LastIndexOf("EUR ", StringComparison.Ordinal) + 4)..], CultureInfo.InvariantCulture);
            if (number <= 264)
            {
                masterAmounts[index] = amount;
                var total = statusTotals.GetValueOrDefault(status);
                statusTotals[status] = (total.Count + 1, total.Amount + amount);
                continue;
            }

            var originalIntake = FormattableString.Invariant($"IN-{edition}-{canonical:0000}");
            Require(repeats[number - 265].Take(3).SequenceEqual(new[] { intakeId, caseId, originalIntake }) &&
                amount == masterAmounts[canonical - 1] && status == "Repeat intake — compare with original",
                $"Repeat intake {index + 1} lost its link to the canonical record.");
            var link = links[FormattableString.Invariant($"correction-duplicate-source-{number}")];
            Require(link.Destination == FormattableString.Invariant($"correction-intake-{canonical}-{edition}"),
                $"Repeat intake {index + 1} links to the wrong original.");
        }

        var closing = Rows(tables.Single(table => FirstCell(table) == "Canonical status"));
        Require(closing.Length == statusTotals.Count, "The closing reconciliation is missing a status.");
        foreach (var (displayed, expected) in closing.Zip(statusTotals))
        {
            Require(displayed[0] == expected.Key && Parse(displayed[1], CultureInfo.InvariantCulture) == expected.Value.Count &&
                Parse(displayed[2], CultureInfo.InvariantCulture) == expected.Value.Amount, "Status count or total differs.");
        }
        var cover = Rows(tables.Single(table => FirstCell(table) == "Measure"));
        var totalAmount = masterAmounts.Sum();
        Require(Parse(cover.Single(row => row[0] == "Amount attached to distinct cases")[1], CultureInfo.InvariantCulture) ==
            totalAmount, "The cover total must count each canonical case once.");
        Require(Parse(cover.Single(row => row[0] == "Distinct correction case IDs")[1], CultureInfo.InvariantCulture) == 264 &&
            Parse(cover.Single(row => row[0] == "Repeat intake records")[1], CultureInfo.InvariantCulture) == 24,
            "The cover counts differ from the distinct and repeated intake counts.");
        var closingNote = paragraphs.Single(node => node.Value.Text.StartsWith("Distinct case count ", StringComparison.Ordinal));
        var displayTotal = totalAmount.ToString("N2", CultureInfo.InvariantCulture).Replace('-', '−');
        Require(closingNote.Value.Text == $"Distinct case count 264 / repeat intake count 24 / distinct-case EUR total {displayTotal}.",
            "The closing grand total must count each canonical case once.");
    }

    private static void VerifyShipments(StressCase item, string language, BusinessReadback.Node[] tables)
    {
        var edition = int.Parse(item.Id.AsSpan(item.Id.Length - 3), CultureInfo.InvariantCulture);
        var culture = CultureInfo.GetCultureInfo(language);
        var rows = Rows(tables[0]);
        var data = (PdfTemplateRows)item.Data!.Values["shipments"];
        Require(rows.Length == 1180 + 5 * edition && data.Value.Length == rows.Length, "Wrong shipment count.");
        var totals = new long[5];
        for (var index = 0; index < rows.Length; index++)
        {
            var row = index + 1;
            var cells = rows[index];
            var expected = data.Value[index];
            string SourceText(string name) => RemoveBreaks(((PdfTemplateText)expected[name]).Value);
            Require(cells.Length == 20 && cells[0] == FormattableString.Invariant($"WMR-{edition:000}-{row:0000}"),
                $"Wrong shipment identity or column count at row {row}.");
            Require(cells[1] == SourceText("account") && cells[2] == SourceText("depot") && cells[3] == SourceText("locale") &&
                cells[6] == SourceText("item") && cells[7] == SourceText("lot") && cells[8] == SourceText("channel") &&
                cells[9] == SourceText("route") && cells[18] == SourceText("state") && cells[19] == SourceText("review"),
                $"Shipment source text differs at row {row}.");
            var tagged = tables[0].Children[row].Children;
            Require(tagged[1].Language == cells[3] && tagged[2].Language == cells[3],
                $"Shipment cell language differs at row {row}.");

            var dateFormat = language == "en-GB" ? "yyyy-MM-dd" : "dd/MM/yyyy";
            var posted = new DateOnly(2027, 1, 1).AddDays(edition + index / 4);
            Require(cells[4] == posted.ToString(dateFormat, culture) &&
                cells[5] == posted.AddDays(14 + row % 3 * 7).ToString(dateFormat, culture),
                $"Shipment dates differ at row {row}.");

            long units = (row % 11 == 0 ? -1 : 1) * (row % 37 + 1);
            long price = 1234 + (row * 137 + edition * 53) % 72400;
            var discount = row % 5 == 0 ? units * 125 : 0;
            var net = units * price - discount;
            var rate = row % 4 == 0 ? 0 : row % 3 == 0 ? 5 : 20;
            // Integer minor units give an independent midpoint-away-from-zero calculation.
            var tax = RoundRatio(net * rate, 100);
            var gross = net + tax;
            var balance = row % 7 == 0 ? 0 : row % 7 == 1 ? RoundRatio(gross, 2) : gross;
            long[] cents = [price, discount, net, tax, gross, balance];
            int[] columns = [11, 12, 13, 15, 16, 17];
            Require(cells[10] == units.ToString("0", culture) && cells[14] == rate.ToString("0", culture) &&
                columns.Zip(cents).All(pair => cells[pair.First] == Money(pair.Second, culture)),
                $"Shipment units, rates or money differ at row {row}.");

            totals[0] += units;
            totals[1] += net;
            totals[2] += tax;
            totals[3] += gross;
            totals[4] += balance;
        }
        var closing = Rows(tables[1]).Single();
        Require(closing[0] == totals[0].ToString("0", culture) &&
            closing.Skip(1).SequenceEqual(totals.Skip(1).Select(cents => Money(cents, culture))),
            "The shipment reconciliation differs from the independently calculated row totals.");
    }

    private static void VerifyLedger(StressCase item, BusinessReadback.Node table)
    {
        var rows = Rows(table);
        var version = item.Id[^1];
        var expected = version switch
        {
            '0' => [],
            '1' => new[] { new[] { "MO-01", "Blank", "", "0,00" } },
            _ => new[]
            {
                new[] { "MO-01", "Blank", "", "0,00" },
                new[] { "MO-0I", "Missing", "Ikke oplyst", "1.010,25" },
                new[] { "MO-O1", "Credit", "Årlig afstemning", "-1.010,25" },
                new[] { "MO-l1", "Repeated material", "Årlig afstemning", "0,05" }
            }
        };
        Require(rows.Length == expected.Length && rows.Zip(expected).All(pair => pair.First.SequenceEqual(pair.Second)),
            "The native-culture ledger differs from its authored records.");
    }

    private static string[][] Rows(BusinessReadback.Node table) =>
        table.Children.Skip(1).Select(row => row.Children.Select(cell => cell.Value.Text).ToArray()).ToArray();

    private static string FirstCell(BusinessReadback.Node table) => table.Children[0].Children[0].Value.Text;

    private static long RoundRatio(long numerator, int divisor) => Math.Sign(numerator) * ((Math.Abs(numerator) + divisor / 2) / divisor);

    private static decimal Parse(string text, CultureInfo culture) => decimal.Parse(text.Replace('−', '-'), NumberStyles.Number, culture);

    private static string Money(long cents, CultureInfo culture) => (cents / 100m).ToString("#,##0.00", culture);

    private static string RemoveBreaks(string value) => value.Replace("\r", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal);

    private static void Require(bool ok, string details)
    {
        if (!ok)
            throw new InvalidDataException(details);
    }
}
