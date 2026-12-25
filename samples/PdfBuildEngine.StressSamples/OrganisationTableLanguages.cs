using System.Collections.Immutable;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static PdfTable WithRowLanguages(PdfTable table, IEnumerable<string> languages, params int[] columns)
    {
        var tags = languages.ToArray();
        if (tags.Length != table.Rows.Length)
            throw new ArgumentException("A language is required for every table row.", nameof(languages));

        return table with
        {
            CellLanguages = [.. (table.CellLanguages.IsDefault ? ImmutableArray<PdfTableCellLanguage>.Empty : table.CellLanguages), .. table.Rows.SelectMany((row, index) =>
                row.Select((cell, column) => (cell, column))
                    .Where(item => columns.Contains(item.column) && !string.IsNullOrEmpty(item.cell))
                    .Select(item => new PdfTableCellLanguage(index + 1, item.column, tags[index])))]
        };
    }
}
