namespace PdfBuildEngine;

internal static class PdfStyles
{
    internal static PdfStyle Resolve(string font, PdfEngineOptions options, PdfTheme? theme, string role, PdfBlock? block, string path)
    {
        var style = new PdfStyle
        {
            Font = font,
            FontSize = 10,
            TextColor = role == "Link" ? new PdfColor(24, 74, 133) : new PdfColor(0, 0, 0),
            Alignment = PdfTextAlignment.Left,
            LineSpacing = 1.25,
            ParagraphSpacing = 2,
            Padding = default(PdfInsets),
            TableFill = new PdfColor(245, 245, 245),
            TableHeaderFill = new PdfColor(220, 230, 245),
            BorderColor = new PdfColor(50, 50, 50),
            BorderWidth = 0
        };
        style = Merge(style, options.DefaultStyle);
        style = Merge(style, theme?.Defaults);
        if (role is "H1" or "H2" or "H3" or "H4" or "H5" or "H6")
            style = style with { FontSize = 16 };
        if (role == "Table")
            style = style with { Padding = new PdfInsets(2, 3, 0, 3) };
        style = Merge(style, theme?.Roles?.GetValueOrDefault(role));
        if (block?.StyleName is { } name)
        {
            if (theme?.Named is not { } named || !named.TryGetValue(name, out var selection) || selection is null)
                throw PdfValidationException.Error("STY001", PdfDiagnosticStage.Definition, "A named style does not exist.", path);
            style = Merge(style, selection);
        }
        style = Merge(style, block?.Style);
        var size = style.FontSize!.Value;
        var border = style.BorderWidth!.Value;
        if (!(size > 0 && size <= PdfReal.MaxMagnitude) || PdfNumber.Format(size) == "0" ||
            !Enum.IsDefined(style.Alignment!.Value) || !Within(style.LineSpacing!.Value, 1, 10) ||
            !Within(style.ParagraphSpacing!.Value, 0, 14400) || !Within(border, 0, 14400) || border is > 0 and <= 0.0000005 ||
            !ValidInsets(style.Padding!.Value))
            throw PdfValidationException.Error("STY002", PdfDiagnosticStage.Definition, "A style value is outside the supported range.", path);
        PdfAssetIdentifier.Validate(style.Font, path);
        return style;
    }

    internal static bool ValidInsets(PdfInsets value) => Within(value.Top, 0, 14400) &&
        Within(value.Right, 0, 14400) && Within(value.Bottom, 0, 14400) && Within(value.Left, 0, 14400);

    private static bool Within(double value, double min, double max) => value >= min && value <= max;

    private static PdfStyle Merge(PdfStyle basis, PdfStyle? value)
    {
        if (value is null)
            return basis;
        return new PdfStyle
        {
            Font = value.Font ?? basis.Font,
            FontSize = value.FontSize ?? basis.FontSize,
            TextColor = value.TextColor ?? basis.TextColor,
            Alignment = value.Alignment ?? basis.Alignment,
            LineSpacing = value.LineSpacing ?? basis.LineSpacing,
            ParagraphSpacing = value.ParagraphSpacing ?? basis.ParagraphSpacing,
            Padding = value.Padding ?? basis.Padding,
            TableFill = value.TableFill ?? basis.TableFill,
            TableHeaderFill = value.TableHeaderFill ?? basis.TableHeaderFill,
            BorderColor = value.BorderColor ?? basis.BorderColor,
            BorderWidth = value.BorderWidth ?? basis.BorderWidth
        };
    }
}
