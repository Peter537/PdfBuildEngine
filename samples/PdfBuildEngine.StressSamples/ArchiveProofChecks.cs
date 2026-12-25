using PdfBuildEngine.Tests;
using static PdfBuildEngine.Tests.PdfInspector;

namespace PdfBuildEngine.StressSamples;

internal static class ArchiveProofChecks
{
    internal static void Verify(StressCase item, PdfInspector pdf)
    {
        var id = item.Id.EndsWith("-replay", StringComparison.Ordinal) ? item.Id[..^7] : item.Id;
        if (!id.StartsWith("archive-", StringComparison.Ordinal))
            return;
        var reading = new BusinessReadback(pdf);
        var rawText = string.Concat(reading.Pages);
        if (id.StartsWith("archive-renewals-", StringComparison.Ordinal))
            VerifyRenewals(id, reading, rawText);
        else
            VerifyPromptBook(id == "archive-prompt-crew", pdf, reading, rawText);
    }

    private static void VerifyRenewals(string id, BusinessReadback reading, string rawText)
    {
        var rows = id switch
        {
            "archive-renewals-zero" => 0,
            "archive-renewals-many" => 64,
            _ => 1
        };
        var longNote = id == "archive-renewals-long-note";
        var english = id == "archive-renewals-one-english";
        var culture = System.Globalization.CultureInfo.GetCultureInfo(english ? "en-GB" : "da-DK");
        var expectedPages = rows == 64 ? 5 : longNote ? 3 : 1;
        Require(reading.Pages.Length == expectedPages, "The renewal edition has the wrong number of physical pages.");
        var table = reading.Root.Descendants("/Table").Single();
        Require(table.Children.Length == rows + 1 &&
            table.Children[0].Children.Select(cell => cell.Value.Text).SequenceEqual(["Renewal ID", "Account note", "Balance"]),
            "The renewal table has phantom or missing rows or a changed header.");
        for (var i = 1; i <= rows; i++)
        {
            var cells = table.Children[i].Children;
            var french = i % 2 != 0;
            var amount = (i * (french ? -1.25m : 1.25m)).ToString("0.00", culture);
            Require(cells.Select(cell => cell.Value.Text)
                .SequenceEqual([FormattableString.Invariant($"REN-{i:000}"), french ? "Prêt à vérifier" : "Bekræftet", amount]) &&
                cells[1].Language == (french ? "fr-FR" : "da-DK"), "The renewal list has changed content, order, or tags.");
        }
        Require(rawText.Contains("No renewals in this edition.", StringComparison.Ordinal) == (rows == 0) &&
            rawText.Contains(english ? "Review date: 17 September 2026" : "Review date: 17 september 2026", StringComparison.Ordinal) &&
            rawText.Contains(english ? "Current balance: -1,234.50" : "Current balance: -1.234,50", StringComparison.Ordinal) &&
            reading.Pages[^1].Contains("Closing check R-99 / dispositions recorded.", StringComparison.Ordinal),
            "The localized renewal brief or its empty state changed.");
        Require(rawText.Contains("Short review note: awaiting confirmation.", StringComparison.Ordinal) != longNote,
            "The compact or long renewal note changed.");
        if (longNote)
        {
            var offset = 0;
            for (var line = 1; line <= 56; line++)
            {
                var text = line % 2 != 0
                    ? FormattableString.Invariant($"Révision {line:00} : la date de renouvellement reste à confirmer.")
                    : FormattableString.Invariant($"Fornyelse {line:00}: datoen afventer bekræftelse.");
                var match = rawText.IndexOf(text, offset, StringComparison.Ordinal);
                Require(match >= offset, "The bilingual renewal note lost or reordered a line.");
                offset = match + text.Length;
            }
            Require(reading.Pages.All(page => page.Contains("Révision ", StringComparison.Ordinal) &&
                    page.Contains("Fornyelse ", StringComparison.Ordinal)) &&
                reading.Pages.Take(2).All(page => !page.Contains("Renewal ID", StringComparison.Ordinal)) &&
                reading.Pages[2].Contains("Renewal ID", StringComparison.Ordinal) &&
                reading.Pages[2].Contains("REN-001", StringComparison.Ordinal),
                "The bound bilingual note did not continue across its page boundaries.");
        }
        Require(reading.Root.Descendants("/Span").Any(span => span.Language == "fr-FR" && span.Value.Text == "Dossier approuvé.") &&
            reading.Root.Descendants("/Span").Any(span => span.Language == "da-DK" && span.Value.Text == "Fornyelse godkendt."),
            "The renewal language switches changed.");
    }

    private static void VerifyPromptBook(bool crew, PdfInspector pdf, BusinessReadback reading, string rawText)
    {
        Require(reading.Pages.Length == 2 && reading.Pages[0].Contains("Rehearsal prompt book", StringComparison.Ordinal) &&
            reading.Pages[1].Contains("Scene instructions", StringComparison.Ordinal) &&
            reading.Root.Descendants("/Span").Any(span => span.Language == "fr-FR" && span.Value.Text == "Entrée après la cloche."),
            "The shared cast and crew content changed.");
        var figures = reading.Root.Descendants("/Figure").ToArray();
        Require(figures.Length == (crew ? 1 : 0) &&
            rawText.Contains("Crew cue sequence", StringComparison.Ordinal) == crew &&
            rawText.Contains("Cue color reference", StringComparison.Ordinal) == crew &&
            pdf.Pages.Sum(page => page.TryGetValue("Annots", out var values) ? Array(values).Count : 0) == (crew ? 2 : 0),
            "The conditional cues, caption, or links disagree with the edition.");
        var images = pdf.Pages.Select(page => Dictionary(page["Resources"]))
            .Where(resources => resources.ContainsKey("XObject")).SelectMany(resources => Dictionary(resources["XObject"]).Values)
            .Distinct().ToArray();
        Require(images.Length == (crew ? 1 : 0), "The conditional image resource appears in the wrong edition.");
        if (crew)
            Require(pdf.Payload(images[0]).SequenceEqual(new byte[] { 43, 80, 254, 247, 183, 31 }),
                "The crew edition substituted the cue swatch.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }
}
