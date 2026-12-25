using System.Globalization;
using System.Text;

namespace PdfBuildEngine.Tests;

public sealed class TagCalibrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IndependentTaggedStructureCalibratesBothVersions(bool pdf20)
    {
        Assert.Equal(["/Document", "/P"], TagInspector.Validate(new PdfInspector(Fixture(pdf20))));
        Assert.Throws<InvalidDataException>(() => TagInspector.Validate(new PdfInspector(Fixture(pdf20, role: "Q"))));
        Assert.Throws<InvalidDataException>(() => TagInspector.Validate(new PdfInspector(Fixture(pdf20, nestParagraph: true))));
        Assert.Throws<InvalidDataException>(() => TagInspector.Validate(new PdfInspector(Fixture(pdf20, duplicate: true))));
        Assert.Throws<InvalidDataException>(() => TagInspector.Validate(new PdfInspector(Fixture(pdf20, unmarked: true))));
        Assert.Throws<InvalidDataException>(() => TagInspector.Validate(new PdfInspector(Fixture(pdf20, orphan: true))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HandAuthoredLinksCalibratePageAndParentAssociations(bool pdf20)
    {
        Assert.Equal(["/Document", "/P", "/Link"], TagInspector.Validate(new PdfInspector(LinkFixture(pdf20))));
        Assert.Throws<InvalidDataException>(() => TagInspector.Validate(new PdfInspector(LinkFixture(pdf20, "missing object"))));
        Assert.Throws<InvalidDataException>(() => TagInspector.Validate(new PdfInspector(LinkFixture(pdf20, "wrong page"))));
        Assert.Throws<InvalidDataException>(() => TagInspector.Validate(new PdfInspector(LinkFixture(pdf20, "moved annotation"))));
        Assert.Throws<InvalidDataException>(() => TagInspector.Validate(new PdfInspector(LinkFixture(pdf20, "wrong parent"))));
    }

    private static byte[] LinkFixture(bool pdf20, string? fault = null)
    {
        var ns = pdf20 ? " /NS 12 0 R" : "";
        var namespaceEntry = pdf20 ? " /Namespaces [12 0 R]" : "";
        const string content = "/Link << /MCID 0 >> BDC\n10 10 20 20 re\nf\nEMC";
        const string mark = "<< /Type /MCR /Pg 3 0 R /MCID 0 >>";
        var move = fault == "moved annotation";
        var annotationPage = move ? "4 0 R" : "3 0 R";
        var objrPage = fault == "wrong page" ? "4 0 R" : annotationPage;
        var objr = fault == "missing object" ? "" : $" << /Type /OBJR /Obj 11 0 R /Pg {objrPage} >>";
        var owner = fault == "wrong parent" ? "9 0 R" : "10 0 R";
        const string annotationFields = " /Tabs /S /Annots [11 0 R]";
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 7 0 R /Lang (en-GB) " +
                "/MarkInfo << /Marked true >> /ViewerPreferences << /DisplayDocTitle true >> >>",
            "<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources <<>> /Contents 5 0 R " +
                $"/StructParents 0{(move ? "" : annotationFields)} >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources <<>> /Contents 6 0 R " +
                $"/StructParents 1{(move ? annotationFields : "")} >>",
            FormattableString.Invariant($"<< /Length {content.Length} >>\nstream\n{content}\nendstream"),
            "<< /Length 0 >>\nstream\n\nendstream",
            $"<< /Type /StructTreeRoot /K [8 0 R] /ParentTree 13 0 R /ParentTreeNextKey 3{namespaceEntry} >>",
            $"<< /Type /StructElem /S /Document /P 7 0 R /K [9 0 R]{ns} >>",
            $"<< /Type /StructElem /S /P /P 8 0 R /K [10 0 R]{ns} >>",
            $"<< /Type /StructElem /S /Link /P 9 0 R /K [{mark}{objr}]{ns} >>",
            $"<< /Type /Annot /Subtype /Link /P {annotationPage} /Rect [10 10 30 30] /StructParent 2 " +
                "/A << /S /URI /URI (https://example.com) >> >>",
            "<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>",
            $"<< /Nums [0 [10 0 R] 1 [] 2 {owner}] >>"
        ];
        return Assemble(pdf20, objects, objects.Length);
    }

    private static byte[] Fixture(bool pdf20, string role = "P", bool nestParagraph = false,
        bool duplicate = false, bool unmarked = false, bool orphan = false)
    {
        var ns = pdf20 ? " /NS 9 0 R" : "";
        var namespaces = pdf20 ? " /Namespaces [9 0 R]" : "";
        var record = "<< /Type /MCR /Pg 3 0 R /MCID 0 >>";
        var marks = orphan ? record + " << /Type /MCR /Pg 3 0 R /MCID 1 >>" : record;
        var owners = orphan ? "7 0 R 7 0 R" : nestParagraph ? "10 0 R" : "7 0 R";
        var semantic = $"/{role} << /MCID 0 >> BDC\n10 10 20 20 re\nf\nEMC";
        var decoration = unmarked ? "30 30 8 8 re\nf" : "/Artifact BMC\n30 30 8 8 re\nf\nEMC";
        var content = semantic + "\n" + (duplicate ? semantic + "\n" : "") + decoration;
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /Lang (en-GB) " +
                "/MarkInfo << /Marked true >> /ViewerPreferences << /DisplayDocTitle true >> >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources <<>> /Contents 4 0 R /StructParents 0 >>",
            FormattableString.Invariant($"<< /Length {content.Length} >>\nstream\n{content}\nendstream"),
            $"<< /Type /StructTreeRoot /K [6 0 R] /ParentTree 8 0 R /ParentTreeNextKey 1{namespaces} >>",
            $"<< /Type /StructElem /S /Document /P 5 0 R /K [7 0 R]{ns} >>",
            $"<< /Type /StructElem /S /{role} /P 6 0 R /K [{(nestParagraph ? "10 0 R" : marks)}]{ns} >>",
            $"<< /Nums [0 [{owners}]] >>",
            pdf20 ? "<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>" : "<<>>",
            $"<< /Type /StructElem /S /P /P 7 0 R /K [{marks}]{ns} >>"
        ];

        var count = nestParagraph ? objects.Length : pdf20 ? 9 : 8;
        return Assemble(pdf20, objects, count);
    }

    private static byte[] Assemble(bool pdf20, string[] objects, int count)
    {
        var body = new StringBuilder(pdf20 ? "%PDF-2.0\n" : "%PDF-1.7\n");
        var offsets = new List<int>();
        for (var i = 0; i < count; i++)
        {
            offsets.Add(body.Length);
            body.Append(FormattableString.Invariant($"{i + 1} 0 obj\n{objects[i]}\nendobj\n"));
        }
        var xref = body.Length;
        body.Append(FormattableString.Invariant($"xref\n0 {count + 1}\n0000000000 65535 f \n"));
        foreach (var offset in offsets)
            body.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        body.Append(FormattableString.Invariant($"trailer\n<< /Size {count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        return Encoding.ASCII.GetBytes(body.ToString());
    }
}
