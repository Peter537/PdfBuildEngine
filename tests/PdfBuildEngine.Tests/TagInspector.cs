namespace PdfBuildEngine.Tests;

// Checks the tag and content relationships independently of the writer's semantic model.
internal static class TagInspector
{
    internal static IReadOnlyList<string> Validate(PdfInspector file, ICollection<(int Page, int Mark)>? logicalOrder = null)
    {
        Require(file.Catalog["Lang"] is byte[] { Length: > 0 });
        Require(PdfInspector.Dictionary(file.Catalog["MarkInfo"])["Marked"] is true);
        Require(PdfInspector.Dictionary(file.Catalog["ViewerPreferences"])["DisplayDocTitle"] is true);
        var rootRef = PdfInspector.Reference(file.Catalog["StructTreeRoot"]);
        var root = PdfInspector.Dictionary(file.Resolve(rootRef));
        Require(root["Type"] is "/StructTreeRoot");
        var pageTree = PdfInspector.Dictionary(file.Resolve(file.Catalog["Pages"]));
        var pageIds = PdfInspector.Array(pageTree["Kids"]).Select(PdfInspector.Reference).ToArray();
        var visited = new HashSet<PdfInspector.Ref>();
        var roles = new List<string>();
        var marks = new Dictionary<(PdfInspector.Ref Page, int Id), PdfInspector.Ref>();
        var objects = new Dictionary<PdfInspector.Ref, (PdfInspector.Ref Page, PdfInspector.Ref Owner)>();
        var linkContentPages = new HashSet<(PdfInspector.Ref Owner, PdfInspector.Ref Page)>();
        var structureNamespace = file.Header == "%PDF-2.0"
            ? PdfInspector.Reference(PdfInspector.Array(root["Namespaces"]).Single()) : null;
        if (structureNamespace is not null)
        {
            var ns = PdfInspector.Dictionary(file.Resolve(structureNamespace));
            Require(ns["Type"] is "/Namespace");
            Require(System.Text.Encoding.ASCII.GetString((byte[])ns["NS"]) == "http://iso.org/pdf2/ssn");
        }
        else
        {
            Require(!root.ContainsKey("Namespaces"));
        }
        Walk(PdfInspector.Reference(PdfInspector.Array(root["K"]).Single()), rootRef, null);

        var inv = PdfInspector.Dictionary(file.Resolve(root["ParentTree"]));
        var nums = PdfInspector.Array(inv["Nums"]);
        Require(nums.Count == (pageIds.Length + objects.Count) * 2);
        Require(PdfInspector.Number(root["ParentTreeNextKey"]) == pageIds.Length + objects.Count);
        var consumed = 0;
        var objectCount = 0;
        var seenObjects = new HashSet<PdfInspector.Ref>();
        for (var i = 0; i < pageIds.Length; i++)
        {
            Require(PdfInspector.Number(file.Pages[i]["StructParents"]) == i);
            Require(PdfInspector.Number(nums[i * 2]) == i);
            var mappings = PdfInspector.Array(nums[i * 2 + 1]);
            if (file.Pages[i].TryGetValue("Annots", out var pageAnnotations))
            {
                Require(Equals(file.Pages[i].GetValueOrDefault("Tabs"), "/S"));
                foreach (var item in PdfInspector.Array(pageAnnotations))
                {
                    var annotation = PdfInspector.Reference(item);
                    Require(seenObjects.Add(annotation));
                    var entry = PdfInspector.Dictionary(file.Resolve(annotation));
                    var key = pageIds.Length + objectCount++;
                    Require(Equals(entry.GetValueOrDefault("P"), pageIds[i]) &&
                        Equals(entry.GetValueOrDefault("Subtype"), "/Link") &&
                        PdfInspector.Number(entry["StructParent"]) == key);
                    Require(objects.TryGetValue(annotation, out var association) && Equals(association.Page, pageIds[i]));
                    Require(linkContentPages.Contains((association.Owner, pageIds[i])));
                    Require(PdfInspector.Number(nums[2 * key]) == key &&
                        Equals(PdfInspector.Reference(nums[2 * key + 1]), association.Owner));
                }
            }
            var activeMark = false;
            var nextId = 0;
            var graphicsDepth = 0;
            foreach (var operation in file.Operations(i))
            {
                if (operation.Name == "BDC")
                {
                    Require(!activeMark && operation.Operands.Length == 2);
                    var props = PdfInspector.Dictionary(operation.Operands[1]);
                    if (operation.Operands[0] is "/Artifact")
                    {
                        Require(props.GetValueOrDefault("Type") is "/Pagination" && props.GetValueOrDefault("Subtype") is "/Header" or "/Footer");
                        activeMark = true;
                        continue;
                    }
                    var id = PdfInspector.Number(props["MCID"]);
                    Require(id == nextId && nextId < mappings.Count);
                    Require(marks.TryGetValue((pageIds[i], nextId), out var owner) &&
                        Equals(PdfInspector.Reference(mappings[nextId]), owner));
                    var role = PdfInspector.Dictionary(file.Resolve(mappings[nextId]))["S"];
                    Require(Equals(role, operation.Operands[0]));
                    nextId++;
                    consumed++;
                    activeMark = true;
                }
                else if (operation.Name == "BMC")
                {
                    Require(!activeMark && operation.Operands is ["/Artifact"]);
                    activeMark = true;
                }
                else if (operation.Name == "EMC")
                {
                    Require(activeMark && graphicsDepth == 0);
                    activeMark = false;
                }
                else if (operation.Name == "q")
                {
                    Require(activeMark);
                    graphicsDepth++;
                }
                else if (operation.Name == "Q")
                {
                    Require(activeMark && graphicsDepth > 0);
                    graphicsDepth--;
                }
                else if (operation.Name is "Tj" or "TJ" or "f" or "f*" or "S" or "B" or "B*" or "Do")
                {
                    Require(activeMark);
                }
            }
            Require(!activeMark && nextId == mappings.Count && graphicsDepth == 0);
        }
        Require(consumed == marks.Count && objectCount == objects.Count);
        return roles;

        void Walk(PdfInspector.Ref reference, PdfInspector.Ref parent, string? parentRole)
        {
            Require(visited.Add(reference));
            var entry = PdfInspector.Dictionary(file.Resolve(reference));
            Require(entry["Type"] is "/StructElem" && Equals(entry["P"], parent));
            Require(Equals(entry.GetValueOrDefault("NS"), structureNamespace));
            var role = (string)entry["S"];
            Require(parentRole switch
            {
                null => role == "/Document",
                "/Document" or "/Sect" => role is "/Sect" or "/P" or "/H1" or "/H2" or "/H3" or "/H4" or "/H5" or "/H6" or "/L" or "/Table" or "/Figure",
                "/P" => role is "/Link" or "/Span",
                "/H1" or "/H2" or "/H3" or "/H4" or "/H5" or "/H6" => role == "/Span",
                "/L" => role == "/LI",
                "/LI" => role is "/Lbl" or "/LBody",
                "/LBody" => role == "/P",
                "/Table" => role == "/TR",
                "/TR" => role is "/TH" or "/TD",
                "/Figure" => role == "/Caption",
                _ => false
            });
            if (role == "/TH")
            {
                var attributes = PdfInspector.Dictionary(entry["A"]);
                Require(attributes["O"] is "/Table" && attributes["Scope"] is "/Column");
            }
            if (role == "/L")
            {
                Require(entry.ContainsKey("A"));
                var attributes = PdfInspector.Dictionary(entry["A"]);
                Require(attributes.GetValueOrDefault("O") is "/List" &&
                    attributes.GetValueOrDefault("ListNumbering") is "/Disc" or "/Circle" or "/Square" or "/Decimal" or
                        "/UpperRoman" or "/LowerRoman" or "/UpperAlpha" or "/LowerAlpha");
            }
            roles.Add(role);
            foreach (var child in PdfInspector.Array(entry["K"]))
            {
                if (child is PdfInspector.Ref sub)
                {
                    Walk(sub, reference, role);
                }
                else
                {
                    var mark = PdfInspector.Dictionary(child);
                    if (mark["Type"] is "/OBJR")
                    {
                        Require(role == "/Link");
                        var annotation = PdfInspector.Reference(mark["Obj"]);
                        var annotationPage = PdfInspector.Reference(mark["Pg"]);
                        Require(pageIds.Contains(annotationPage) && objects.TryAdd(annotation, (annotationPage, reference)));
                        continue;
                    }
                    Require(mark["Type"] is "/MCR");
                    var page = PdfInspector.Reference(mark["Pg"]);
                    var id = PdfInspector.Number(mark["MCID"]);
                    Require(id >= 0 && id <= int.MaxValue && id == Math.Truncate(id) && pageIds.Contains(page));
                    Require(marks.TryAdd((page, (int)id), reference));
                    Require(role is "/P" or "/H1" or "/H2" or "/H3" or "/H4" or "/H5" or "/H6" or
                        "/Lbl" or "/TH" or "/TD" or "/Figure" or "/Caption" or "/Span" or "/Link");
                    if (role == "/Link")
                        linkContentPages.Add((reference, page));
                    logicalOrder?.Add((Array.IndexOf(pageIds, page), (int)id));
                }
            }
        }
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidDataException("The tagged structure and visible content disagree.");
    }
}
