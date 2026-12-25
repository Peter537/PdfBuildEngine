using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static readonly string[] OrganisationRegions =
        ["Alder Quay", "Bellmere", "Cedar Vale", "Dunewick", "East Reach", "Fern Basin"];

    private const int OrganisationProfiles = 8;

    private readonly record struct OrganisationEdition(int Region, int Profile)
    {
        internal int Number => Region * OrganisationProfiles + Profile + 1;
        internal string Key => Label(Number, "000");
        internal string RegionName => OrganisationRegions[Region];
        internal string Firm(string business) => $"{RegionName} {business}";
    }

    internal static IEnumerable<StressCase> CreateOrganisationCorpus()
    {
        foreach (var sample in CreateCompanyCorpus())
            yield return sample;

        foreach (var sample in CreateNavigationCases())
            yield return sample;

        for (var region = 0; region < OrganisationRegions.Length; region++)
        for (var profile = 0; profile < OrganisationProfiles; profile++)
        {
            var edition = new OrganisationEdition(region, profile);
            foreach (var sample in CreateMinistryCases(edition)
                .Concat(CreateCommunityCases(edition))
                .Concat(CreateClientDataCases(edition))
                .Concat(CreateBusinessCases(edition)))
                yield return sample;
            if (profile is 0 or 2 or 4 or 7)
                foreach (var sample in CreateOrganisationBoundaryCases(edition))
                    yield return sample;
        }

        OrganisationEdition[] longEditions = [new(0, 0), new(OrganisationRegions.Length - 1, OrganisationProfiles - 1)];
        foreach (var edition in longEditions)
            foreach (var sample in CreateLongHistoryCases(edition)
                .Concat(CreateLongAccountCases(edition))
                .Concat(CreateLongMergeCases(edition))
                .Concat(CreateLongCorrectionCases(edition)))
                yield return sample;

        OrganisationEdition[] wideEditions = [new(0, 0), new(2, 1), new(4, 0), new(5, 7)];
        foreach (var edition in wideEditions)
            foreach (var sample in CreateWideCommerceCases(edition)
                .Concat(CreateWideServiceCases(edition))
                .Concat(CreateWidePublicCases(edition))
                .Concat(CreateWideOperationsCases(edition))
                .Append(CreateWideMergeCase(edition)))
                yield return sample;

        yield return CreateCenturyCommerceCase(new(0, 0));
        yield return CreateCenturyServiceCase(new(2, 1));
        yield return CreateCenturyPublicCase(new(4, 0));
        yield return CreateCenturyOperationsCase(new(5, 7));
    }

    private static StressCase OrganisationCase(string family, string purpose, OrganisationEdition e,
        PdfDocument document, int minimumPages = 1, bool verifyArchive = false) =>
        new($"org-{family}-{e.Key}", purpose, document with { Title = $"{document.Title} / Edition {e.Key}" },
            minimumPages, VerifyArchive: verifyArchive);
}
