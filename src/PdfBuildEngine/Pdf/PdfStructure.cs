using System.Runtime.CompilerServices;

namespace PdfBuildEngine;

internal sealed class PdfStructure
{
    private readonly PdfFile _file;
    private readonly PdfReference _root;
    private readonly PdfReference? _namespace;
    private readonly Element _document;
    private readonly Dictionary<int, Element> _elements = [];
    private readonly List<PageContent> _pages = [];
    private readonly List<PdfReference> _annotationParents = [];

    internal PdfStructure(PdfFile file, PdfSemanticNode source, PdfEngineOptions options)
    {
        _file = file;
        _root = file.Reserve();
        if (options.Version == PdfVersion.Pdf20)
            _namespace = file.Add(new PdfDictionary(("Type", new PdfName("Namespace")),
                ("NS", new PdfText("http://iso.org/pdf2/ssn"))));
        if (source.Role != "Document")
            throw Invalid("The root semantic element must be a document.");
        // The Document wrapper and list-generated LI, LBody and P elements are outside the authored depth.
        _document = Bind(source, _root, null, PdfLimits.SupportedDefinitionDepth + 4);
    }

    internal PageContent AddPage(PdfReference page)
    {
        var content = new PageContent(this, page, _pages.Count);
        _pages.Add(content);
        return content;
    }

    internal PdfReference Complete()
    {
        var numbers = new List<PdfValue>();
        foreach (var page in _pages)
        {
            numbers.Add(page.Index);
            numbers.Add(new PdfArray(page.Parents.ToArray()));
        }
        for (var index = 0; index < _annotationParents.Count; index++)
        {
            numbers.Add(_pages.Count + index);
            numbers.Add(_annotationParents[index]);
        }

        var parentTree = _file.Add(new PdfDictionary(("Nums", new PdfArray(numbers.ToArray()))));
        foreach (var element in _elements.Values)
        {
            var children = element.Children.Select(child => (child.Node.LogicalOrder, Reference: (PdfValue)child.Id));
            var marks = element.Marks.AsEnumerable();
            var ordered = (element.Node.Role == "Figure" ? marks.Concat(children) : children.Concat(marks))
                .OrderBy(item => item.Item1 ?? int.MaxValue).Select(item => item.Reference);
            var data = new PdfDictionary(("Type", new PdfName("StructElem")), ("S", new PdfName(element.Node.Role)),
                ("P", element.Parent), ("K", new PdfArray(ordered.Concat(element.Objects).ToArray())));
            if (element.Node.Role == "TH")
                data.Add("A", new PdfDictionary(("O", new PdfName("Table")), ("Scope", new PdfName("Column"))));
            if (element.Node.ListNumbering is { } numbering)
                data.Add("A", new PdfDictionary(("O", new PdfName("List")), ("ListNumbering", new PdfName(numbering.ToString()))));
            if (_namespace is not null)
                data.Add("NS", _namespace);
            if (element.Node.Language is { } language)
                data.Add("Lang", new PdfText(language));
            if (element.Node.Alternative is { } alternative)
                data.Add("Alt", new PdfText(alternative));
            _file.Set(element.Id, data);
        }

        var root = new PdfDictionary(("Type", new PdfName("StructTreeRoot")),
            ("K", new PdfArray(_document.Id)), ("ParentTree", parentTree),
            ("ParentTreeNextKey", _pages.Count + _annotationParents.Count));
        if (_namespace is not null)
            root.Add("Namespaces", new PdfArray(_namespace));
        _file.Set(_root, root);
        return _root;
    }

    internal PdfReference AddLink(PdfResolvedLink link, PdfReference page, double height, PdfResolvedDocument document,
        IReadOnlyList<PdfReference> pageReferences)
    {
        if (!_elements.TryGetValue(link.Key, out var owner) || owner.Node.Role != "Link")
            throw Invalid("An annotation has no link structure element.");
        PdfDictionary action;
        if (link.IsExternal)
        {
            action = new PdfDictionary(("S", new PdfName("URI")), ("URI", new PdfBytes(System.Text.Encoding.ASCII.GetBytes(link.Target))));
        }
        else
        {
            if (document.Destinations is null || !document.Destinations.TryGetValue(link.Target, out var target) ||
                !_elements.TryGetValue(target.Key, out var structure))
                throw Invalid("An annotation references a missing destination.");
            var top = document.Pages[target.Page].Size.Height.Points - target.Y;
            action = new PdfDictionary(("S", new PdfName("GoTo")),
                ("D", new PdfArray(pageReferences[target.Page], new PdfName("XYZ"), target.X, top, 0)));
            if (_namespace is not null)
                action.Add("SD", new PdfArray(structure.Id, new PdfName("XYZ"), target.X, top, 0));
        }
        var lines = link.Lines;
        var left = lines.Min(line => line.X);
        var right = lines.Max(line => line.X + line.Width);
        var bottom = height - lines.Max(line => line.Y + line.Height);
        var topEdge = height - lines.Min(line => line.Y);
        var parent = _pages.Count + _annotationParents.Count;
        var annotation = new PdfDictionary(("Type", new PdfName("Annot")), ("Subtype", new PdfName("Link")),
            ("Rect", new PdfArray(left, bottom, right, topEdge)),
            ("P", page), ("StructParent", parent), ("Border", new PdfArray(0, 0, 0)),
            ("Contents", new PdfText(link.Caption)), ("A", action));
        if (lines.Length > 1)
        {
            var quadrilaterals = new List<PdfValue>(lines.Length * 8);
            foreach (var line in lines)
            {
                var upper = height - line.Y;
                var lower = height - (line.Y + line.Height);
                var end = line.X + line.Width;
                quadrilaterals.AddRange([line.X, lower, end, lower, end, upper, line.X, upper]);
            }
            annotation.Add("QuadPoints", new PdfArray(quadrilaterals.ToArray()));
        }
        var reference = _file.Add(annotation);
        _annotationParents.Add(owner.Id);
        owner.Objects.Add(new PdfDictionary(("Type", new PdfName("OBJR")), ("Obj", reference), ("Pg", page)));
        return reference;
    }

    private Element Bind(PdfSemanticNode node, PdfReference parent, string? parentRole, int depth)
    {
        if (depth <= 0 || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw Invalid("The semantic tree exceeds its supported nesting depth.");
        if (!CanContain(parentRole, node.Role))
            throw Invalid("The semantic role or its children are outside the supported tagged subset.");
        if (_elements.ContainsKey(node.Key))
            throw Invalid("A semantic element key is duplicated.");
        var element = new Element(node, _file.Reserve(), parent);
        _elements.Add(node.Key, element);
        foreach (var child in node.Children)
        {
            if (child.LogicalOrder is int order && (order < 0 || !element.ExplicitOrders.Add(order)))
                throw Invalid("A semantic child has an invalid logical order.");
            element.Children.Add(Bind(child, element.Id, node.Role, depth - 1));
        }
        return element;
    }

    private static bool CanContain(string? parent, string role) => parent switch
    {
        null => role == "Document",
        "Document" or "Sect" => role is "Sect" or "P" or "H1" or "H2" or "H3" or "H4" or "H5" or "H6" or "L" or "Table" or "Figure",
        "P" => role is "Span" or "Link",
        "H1" or "H2" or "H3" or "H4" or "H5" or "H6" => role == "Span",
        "L" => role == "LI",
        "LI" => role is "Lbl" or "LBody",
        "LBody" => role == "P",
        "Table" => role == "TR",
        "TR" => role is "TH" or "TD",
        "Figure" => role == "Caption",
        _ => false
    };

    private static PdfValidationException Invalid(string message) => PdfValidationException.Error(
        "TAG001", PdfDiagnosticStage.Semantics, message);

    private sealed record Element(PdfSemanticNode Node, PdfReference Id, PdfReference Parent)
    {
        internal List<Element> Children { get; } = [];
        internal List<(int? Order, PdfValue Reference)> Marks { get; } = [];
        internal List<PdfValue> Objects { get; } = [];
        internal HashSet<int> ExplicitOrders { get; } = [];
    }

    internal sealed class PageContent(PdfStructure owner, PdfReference page, int index)
    {
        internal int Index { get; } = index;
        internal List<PdfReference> Parents { get; } = [];

        internal void Write(PdfPaint command, Stream output, double pageHeight, PdfPageResources resources)
        {
            if (command is PdfSemanticPaint tagged)
            {
                if (!owner._elements.TryGetValue(tagged.Key, out var element))
                    throw Invalid("A drawing command references a missing semantic element.");
                if (element.Node.Role is "Document" or "Sect" or "L" or "LI" or "LBody" or "Table" or "TR" ||
                    (tagged.LogicalOrder is int order &&
                    (order < 0 || !element.ExplicitOrders.Add(order))))
                    throw Invalid("A drawing command has an invalid semantic placement or order.");
                var identifier = Parents.Count;
                Parents.Add(element.Id);
                var mark = new PdfDictionary(("Type", new PdfName("MCR")), ("Pg", page), ("MCID", identifier));
                element.Marks.Add((tagged.LogicalOrder, mark));
                PdfPaint.Operation(output, "BDC", new PdfName(element.Node.Role), new PdfDictionary(("MCID", identifier)));
            }
            else if (command is PdfArtifactPaint artifact)
            {
                if (artifact.Pagination is { } kind)
                    PdfPaint.Operation(output, "BDC", new PdfName("Artifact"),
                        new PdfDictionary(("Type", new PdfName("Pagination")), ("Subtype", new PdfName(kind))));
                else
                    PdfPaint.Operation(output, "BMC", new PdfName("Artifact"));
            }
            else
            {
                throw Invalid("A drawing command has no semantic or artifact designation.");
            }
            command.Write(output, pageHeight, resources);
            PdfPaint.Operation(output, "EMC");
        }
    }
}
