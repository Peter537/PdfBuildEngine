using PdfBuildEngine;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateDispatchReaderCases()
    {
        yield return DispatchCutSheet(wrongReleaseTarget: false);
        yield return DispatchCutSheet(wrongReleaseTarget: true);
    }

    private static StressCase DispatchCutSheet(bool wrongReleaseTarget)
    {
        const string release = "release-slip", hold = "hold-slip", order = "dispatch-order";
        const string releaseLink = "open-release";
        const double cut = 216;
        var cover = Sheet(Size(420, 320),
            At(Heading(order, "Dispatch order D-024"), 18, 18, 384, 30),
            At(Text("order-count", "Dispatch order for 24 pieces."), 18, 64, 384, 18),
            At(Text("order-maths", "Release 22 pieces. Hold 2 pieces."), 18, 105, 384, 24),
            At(new PdfLink(releaseLink, "Open the release slip", wrongReleaseTarget ? hold : release), 18, 160, 384, 22),
            At(new PdfLink("open-hold", "Open the hold slip", hold), 18, 208, 384, 22)) with { Label = "Order D-024" };
        var cutSheet = Sheet(Size(288, 432),
            At(Heading(release, "Release slip", 2), 18, 24, 252, 22),
            At(Text("sealed-lot", "Release 22 pieces"), 18, 58, 252, 18),
            At(Text("sealed-amount", "Sealed case K71: 12 pieces"), 18, 85, 252, 18),
            At(Text("loose-amount", "Loose K72: 10 pieces"), 18, 112, 252, 18),
            At(new PdfLink("release-return", "Return to the dispatch order from release", order), 18, 154, 252, 24),
            Divider("dispatch-cut", 12, cut - 1, 264, dashed: true),
            At(Heading(hold, "Hold slip", 2), 18, 246, 252, 22),
            At(Text("held-lot", "Hold 2 pieces of K72"), 18, 280, 252, 18),
            At(Text("held-disposition", "Do not release the held pieces."), 18, 309, 252, 18),
            At(new PdfLink("hold-return", "Return to the dispatch order from hold", order), 18, 354, 252, 24)) with { Label = "Cut sheet" };
        var probe = wrongReleaseTarget
            ? new VerificationProbe(Fault: "destination", LinkTarget: release, LinkId: releaseLink, ChangedLinkPoint: new(2, 18, 186))
            : null;
        return new(wrongReleaseTarget ? "dispatch-wrong-slip-fault" : "dispatch-cut-sheet",
            "A release and hold slip on a single cut sheet, with an independent return from each slip.",
            Document("Dispatch order and cut sheet", cover, cutSheet), 2, Probe: probe);
    }
}
