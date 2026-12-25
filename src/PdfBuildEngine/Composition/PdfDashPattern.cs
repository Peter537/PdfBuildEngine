using System.Collections.Immutable;

namespace PdfBuildEngine;

// Store boundaries as integral millionths of a point, the precision of PDF dash operands.
internal sealed class PdfDashPattern
{
    private readonly List<(long Start, long End)> _ink = [];
    private readonly long _period;

    internal PdfDashPattern(ImmutableArray<double> dashes, CancellationToken token)
    {
        var count = dashes.Length * (dashes.Length % 2 == 0 ? 1L : 2L);
        for (long index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            var dash = dashes[(int)(index % dashes.Length)];
            if (!(dash is >= 0 and <= PdfReal.MaxMagnitude))
                throw InvalidDash();
            var length = (long)Math.Round(PdfNumber.EmittedValue(dash) * 1_000_000);
            if (index % 2 == 0 && length != 0)
                _ink.Add((_period, _period + length));
            _period += length;
        }
        if (_period == 0)
            throw InvalidDash();
    }

    internal double Advance(double phase, double length)
    {
        var next = phase + length;
        return next >= _period ? next % _period : next;
    }

    internal static double NormalizeIntegratedLength(double phase, double length)
    {
        // An arc-length integral can land a few floating-point units from an exact PDF dash boundary.
        var next = phase + length;
        var nearest = Math.Round(next);
        var uncertainty = Math.Max(2e-6, 8 * (Math.BitIncrement(next) - next));
        return Math.Abs(next - nearest) <= uncertainty ? Math.Max(0, nearest - phase) : length;
    }

    internal double ToNextInk(double phase)
    {
        var index = Search(phase, byEnd: true);
        return index < _ink.Count ? Math.Max(0, _ink[index].Start - phase) :
            _ink.Count > 0 ? _period - phase + _ink[0].Start : double.PositiveInfinity;
    }

    internal double ToPreviousInk(double phase)
    {
        var index = Search(phase, byEnd: false) - 1;
        return index >= 0 ? Math.Max(0, phase - _ink[index].End) :
            _ink.Count > 0 ? phase + (_period - _ink[^1].End) : double.PositiveInfinity;
    }

    internal bool WithinInk(double phase)
    {
        var index = Search(phase, byEnd: true);
        return index < _ink.Count && _ink[index].Start < phase;
    }

    private int Search(double phase, bool byEnd)
    {
        var low = 0;
        var high = _ink.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            var boundary = byEnd ? _ink[middle].End : _ink[middle].Start;
            if (boundary < phase || byEnd && boundary == phase)
                low = middle + 1;
            else
                high = middle;
        }
        return low;
    }

    private static PdfValidationException InvalidDash()
        => PdfValidationException.Error("VEC001", PdfDiagnosticStage.Layout, "The vector path is invalid.");
}
