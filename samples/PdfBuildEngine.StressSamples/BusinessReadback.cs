using System.Text;
using PdfBuildEngine;
using PdfBuildEngine.Tests;
using PdfBuildEngine.Verification;
using static PdfBuildEngine.Tests.PdfInspector;

namespace PdfBuildEngine.StressSamples;

internal sealed class BusinessReadback
{
    internal sealed record Cell(string Text, string? Language, int[] Pages);
    internal sealed record Node(string Role, string? Language, Cell Value, Node[] Children)
    {
        internal IEnumerable<Node> Descendants(string role)
        {
            if (Role == role)
                yield return this;
            foreach (var child in Children)
                foreach (var match in child.Descendants(role))
                    yield return match;
        }
    }

    internal BusinessReadback(PdfInspector pdf)
    {
        var marks = new Dictionary<(int Page, int Mark), StringBuilder>();
        Pages = BrowserExpectation.ReadText(pdf, (page, mark, text) =>
        {
            if (!marks.TryGetValue((page, mark), out var buffer))
                marks.Add((page, mark), buffer = new StringBuilder());
            buffer.Append(text);
        });
        var pageIndices = Array(Dictionary(pdf.Resolve(pdf.Catalog["Pages"]))["Kids"])
            .Select((reference, index) => (Reference(reference), index)).ToDictionary(pair => pair.Item1, pair => pair.index);
        var structure = Dictionary(pdf.Resolve(pdf.Catalog["StructTreeRoot"]));
        Root = Read(Reference(Array(structure["K"]).Single()), Encoding.ASCII.GetString((byte[])pdf.Catalog["Lang"]));

        Node Read(Ref reference, string? inherited)
        {
            var item = Dictionary(pdf.Resolve(reference));
            var language = item.TryGetValue("Lang", out var lang) ? Encoding.ASCII.GetString((byte[])lang) : null;
            var effective = language ?? inherited;
            var text = new StringBuilder();
            var children = new List<Node>();
            var pages = new HashSet<int>();
            foreach (var member in Array(item["K"]))
            {
                if (member is Ref child)
                {
                    var node = Read(child, effective);
                    children.Add(node);
                    text.Append(node.Value.Text);
                    pages.UnionWith(node.Value.Pages);
                    continue;
                }
                var mark = Dictionary(member);
                if (mark["Type"] is "/MCR")
                {
                    var page = pageIndices[Reference(mark["Pg"])];
                    if (marks.TryGetValue((page, (int)Number(mark["MCID"])), out var buffer))
                        text.Append(buffer);
                    pages.Add(page);
                }
            }
            return new((string)item["S"], language, new Cell(text.ToString(), effective, [.. pages.Order()]), [.. children]);
        }
    }

    internal string[] Pages { get; }
    internal Node Root { get; }
}
