using System.Globalization;

namespace PdfBuildEngine.Tests;

public sealed class FoundationTests
{
    [Fact]
    public void LengthsAndPageOrientationHaveKnownSizes()
    {
        Assert.Equal(72, PdfLength.FromInches(1).Points);
        Assert.Equal(72, PdfLength.FromCentimetres(2.54).Points, 10);
        Assert.Equal(72, PdfLength.FromMillimetres(25.4).Points, 10);
        Assert.Equal(612, PdfPageSize.Letter.Width.Points);
        Assert.Equal(792, PdfPageSize.Letter.Rotate().Width.Points);
        Assert.Equal(595.275590551, PdfPageSize.A4.Width.Points, 9);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonFiniteDistancesAreRejected(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>("points", () => PdfLength.FromPoints(value));
        Assert.Throws<ArgumentOutOfRangeException>("inches", () => PdfLength.FromInches(value));
        Assert.Throws<ArgumentOutOfRangeException>("centimetres", () => PdfLength.FromCentimetres(value));
        Assert.Throws<ArgumentOutOfRangeException>("millimetres", () => PdfLength.FromMillimetres(value));
    }

    [Fact]
    public void PageSizeAndLimitsRejectZeroOrNegativeValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PdfPageSize(default, PdfLength.FromPoints(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PdfPageSize(PdfLength.FromPoints(1), PdfLength.FromPoints(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PdfEngineOptions(limits: new() { MaxPdfBytes = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfLength.FromInches(double.MaxValue));
    }

    [Theory]
    [InlineData("da-DK")]
    [InlineData("en-US")]
    public void PdfOperandIsInvariantAndNormalizesRoundedZero(string culture)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.Equal("72.125", PdfNumber.Format(72.125));
            Assert.Equal("0", PdfNumber.Format(-0.0000001));
            Assert.Equal("0.007812", PdfNumber.Format(0.0078125));
            Assert.Equal("0.023438", PdfNumber.Format(0.0234375));
            Assert.Equal("1000000", PdfNumber.Format(1e6));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData(0.00006549999999999999, "0.000065")]
    [InlineData(0.00016450000000000001, "0.000165")]
    [InlineData(100.00003650000001, "100.000037")]
    [InlineData(-0.00006549999999999999, "-0.000065")]
    [InlineData(-100.00003650000001, "-100.000037")]
    public void OperandsAdjacentToMidpointsRoundOnTheirActualSide(double value, string expected)
        => Assert.Equal(expected, PdfNumber.Format(value));

    [Fact]
    public void FileVersionDefaultsTo17AndRejectsUnsupportedValues()
    {
        Assert.Equal(PdfVersion.Pdf17, new PdfEngineOptions().Version);
        Assert.Equal(PdfVersion.Pdf20, new PdfEngineOptions(PdfVersion.Pdf20).Version);
        Assert.Throws<ArgumentOutOfRangeException>("version", () => new PdfEngineOptions((PdfVersion)42));
    }

    [Fact]
    public void OptionsSnapshotFallbacksAndHoldImmutableLimits()
    {
        var source = new List<string> { "font-first", "font-second" };
        var requested = new PdfLimits { MaxPages = 5 };
        var options = new PdfEngineOptions(limits: requested, fallbackFonts: source);
        source[0] = "changed";
        source.Clear();
        var other = requested with { MaxPages = 1 };

        Assert.Equal(["font-first", "font-second"], options.FallbackFonts.AsEnumerable());
        Assert.Equal(5, options.Limits.MaxPages);
        Assert.Equal(1, other.MaxPages);
        Assert.Equal(64 * 1024 * 1024, options.Limits.MaxPdfBytes);
        Assert.Throws<ArgumentException>(() => new PdfEngineOptions(fallbackFonts: ["../secret"]));
    }

    [Fact]
    public void DiagnosticExposesStableFieldsAndGenericText()
    {
        const string path = "pages[0].blocks[1].asset";
        var first = Assert.Throws<PdfValidationException>(
            () => PdfAssetIdentifier.Validate("path/sensitive-one", path)).Diagnostic;
        var second = Assert.Throws<PdfValidationException>(
            () => PdfAssetIdentifier.Validate("path/sensitive-two", path)).Diagnostic;

        Assert.Equal(first, second);
        Assert.Equal("AST001", first.Id);
        Assert.Equal(PdfDiagnosticSeverity.Error, first.Severity);
        Assert.Equal(PdfDiagnosticStage.Assets, first.Stage);
        Assert.Equal(path, first.Path);
        Assert.DoesNotContain("sensitive", first.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AssetIdentifierHasAnExplicitLengthAndAlphabet()
    {
        Assert.True(PdfAssetIdentifier.IsValid("font.family-v1_primary"));
        Assert.True(PdfAssetIdentifier.IsValid(new string('a', 128)));
        Assert.False(PdfAssetIdentifier.IsValid(new string('a', 129)));
        Assert.False(PdfAssetIdentifier.IsValid("asset..name"));
        Assert.False(PdfAssetIdentifier.IsValid("https:asset"));
        Assert.False(PdfAssetIdentifier.IsValid("æ"));
    }
}
