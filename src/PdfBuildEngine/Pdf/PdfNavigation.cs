namespace PdfBuildEngine;

internal static class PdfNavigation
{
    private sealed record Outline(PdfBookmark Bookmark, PdfReference Reference)
    {
        internal List<Outline> Children { get; } = [];
    }

    internal static void Write(PdfFile file, PdfDictionary catalog, PdfResolvedDocument document,
        PdfReference[] pages, CancellationToken token)
    {
        WriteLabels();
        if (document.Bookmarks.IsDefaultOrEmpty)
            return;
        var root = file.Reserve();
        var outlines = new List<Outline>();
        var ancestors = new Stack<Outline>();
        foreach (var bookmark in document.Bookmarks)
        {
            token.ThrowIfCancellationRequested();
            while (ancestors.TryPeek(out var previous) && previous.Bookmark.Level >= bookmark.Level)
                ancestors.Pop();
            var outline = new Outline(bookmark, file.Reserve());
            (ancestors.TryPeek(out var parent) ? parent.Children : outlines).Add(outline);
            ancestors.Push(outline);
        }

        var count = WriteItems(outlines, root);
        file.Set(root, new PdfDictionary(("Type", new PdfName("Outlines")),
            ("Count", count), ("First", outlines[0].Reference), ("Last", outlines[^1].Reference)));
        catalog.Add("Outlines", root);

        int WriteItems(List<Outline> items, PdfReference parent)
        {
            var count = items.Count;
            for (var i = 0; i < items.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var item = items[i];
                var dest = item.Bookmark.Destination;
                var top = document.Pages[dest.Page].Size.Height.Points - dest.Y;
                var data = new PdfDictionary(("Title", new PdfText(item.Bookmark.Title)), ("Parent", parent),
                    ("Dest", new PdfArray(pages[dest.Page], new PdfName("XYZ"), dest.X, top, 0)));
                if (i > 0)
                    data.Add("Prev", items[i - 1].Reference);
                if (i + 1 < items.Count)
                    data.Add("Next", items[i + 1].Reference);
                if (item.Children.Count > 0)
                {
                    var children = WriteItems(item.Children, item.Reference);
                    count += children;
                    data.Add("Count", children);
                    data.Add("First", item.Children[0].Reference);
                    data.Add("Last", item.Children[^1].Reference);
                }
                file.Set(item.Reference, data);
            }
            return count;
        }

        void WriteLabels()
        {
            if (!document.Pages.Any(page => page.Label is not null))
                return;
            var numbers = new List<PdfValue>();
            var previousHadLabel = false;
            for (var i = 0; i < pages.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var label = document.Pages[i].Label;
                if (label is not null)
                {
                    numbers.Add(i);
                    numbers.Add(new PdfDictionary(("P", new PdfText(label))));
                }
                else if (i == 0 || previousHadLabel)
                {
                    numbers.Add(i);
                    numbers.Add(new PdfDictionary(("S", new PdfName("D")), ("St", i + 1)));
                }
                previousHadLabel = label is not null;
            }
            catalog.Add("PageLabels", new PdfDictionary(("Nums", new PdfArray(numbers.ToArray()))));
        }
    }
}
