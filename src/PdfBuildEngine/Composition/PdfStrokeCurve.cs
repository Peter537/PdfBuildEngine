using System.Numerics;

namespace PdfBuildEngine;

internal readonly record struct VectorPoint(double X, double Y)
{
    internal double Length => double.Hypot(X, Y);
    internal VectorPoint Unit => this == default ? default : this * (1 / Length);
    internal VectorPoint MicroPoints => new(Math.Round(X * 1_000_000), Math.Round(Y * 1_000_000));
    internal static VectorPoint Lerp(VectorPoint a, VectorPoint b, double t)
        => t <= 0.5 ? a + (b - a) * t : b + (a - b) * (1 - t);
    internal static double Cross(VectorPoint a, VectorPoint b) => a.X * b.Y - a.Y * b.X;
    public static VectorPoint operator +(VectorPoint a, VectorPoint b) => new(a.X + b.X, a.Y + b.Y);
    public static VectorPoint operator -(VectorPoint a, VectorPoint b) => new(a.X - b.X, a.Y - b.Y);
    public static VectorPoint operator *(VectorPoint a, double scale) => new(a.X * scale, a.Y * scale);
}

internal sealed class PdfStrokeCurve(VectorPoint start, VectorPoint first, VectorPoint second, VectorPoint end,
    CancellationToken token)
{
    private readonly VectorPoint _edge0 = (first.MicroPoints - start.MicroPoints) * 0.000001;
    private readonly VectorPoint _edge1 = (second.MicroPoints - first.MicroPoints) * 0.000001;
    private readonly VectorPoint _edge2 = (end.MicroPoints - second.MicroPoints) * 0.000001;

    internal VectorPoint StartTangent => EndpointTangent(_edge0, _edge1, _edge2);
    internal VectorPoint EndTangent => EndpointTangent(_edge2, _edge1, _edge0);

    internal double Height(double b, double d, double translation, double radius, bool fill, PdfDashPattern? dash,
        double phase, out double length)
    {
        length = 0;
        if (StartTangent == default)
            return 0;

        var candidates = new List<double> { 0, 1 };
        var projectedRoots = new List<double>();
        var scale = Math.Max(_edge0.Length, Math.Max(_edge1.Length, _edge2.Length));
        var u = _edge0 * (1 / scale);
        var v = _edge1 * (1 / scale);
        var w = _edge2 * (1 / scale);
        AddRoots([b * u.X + d * u.Y, b * v.X + d * v.Y, b * w.X + d * w.Y], projectedRoots);
        candidates.AddRange(projectedRoots);
        if (radius == 0)
            return candidates.Max(t => Y(PointAt(t)));
        var x = new[] { u.X, v.X, w.X };
        var y = new[] { u.Y, v.Y, w.Y };
        var e0 = first.MicroPoints - start.MicroPoints;
        var e1 = second.MicroPoints - first.MicroPoints;
        var e2 = end.MicroPoints - second.MicroPoints;
        var curved = MicroCross(e0, e1) != 0 || MicroCross(e0, e2) != 0 || MicroCross(e1, e2) != 0;
        if (dash is not null || curved)
        {
            // Include zero-speed points. Component roots also partition arc integration near cusps.
            AddRoots(x, candidates);
            AddRoots(y, candidates);
        }
        candidates.Sort();
        var intervals = dash is null ? [] : candidates.Distinct().ToArray();
        if (curved)
            AddOffsetRoots(x, y, radius / (3 * scale), candidates);

        var height = 0.0;
        var firstInk = 0.0;
        var lastInk = 0.0;
        var stationaryChecked = false;
        double? stationaryParameter = null;
        var arcLengths = new double[intervals.Length];
        if (dash is not null)
        {
            for (var i = 1; i < intervals.Length; i++)
                arcLengths[i] = arcLengths[i - 1] + ArcLength(intervals[i - 1], intervals[i]);
            length = !curved && intervals.Length == 2 ? (end.MicroPoints - start.MicroPoints).Length
                : PdfDashPattern.NormalizeIntegratedLength(phase, arcLengths[^1]);
            arcLengths[^1] = length;
            firstInk = dash.ToNextInk(phase);
            lastInk = length - dash.ToPreviousInk(dash.Advance(phase, length));
            if (firstInk < lastInk)
            {
                StrokeAt(ParameterAt(firstInk, length));
                StrokeAt(ParameterAt(lastInk, length));
            }
        }

        foreach (var t in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (fill)
                height = Math.Max(height, Y(PointAt(t)));
            if (dash is null)
                StrokeAt(t, projectedRoots.Contains(t));
            else if (firstInk < lastInk)
            {
                var at = LengthAt(t);
                if (at <= firstInk || at >= lastInk)
                    continue;
                var local = dash.Advance(phase, PdfDashPattern.NormalizeIntegratedLength(phase, at));
                var before = dash.ToPreviousInk(local);
                var after = dash.ToNextInk(local);
                if (before == 0 || after == 0)
                    StrokeAt(t, projectedRoots.Contains(t));
                else
                {
                    if (at - before > firstInk)
                        StrokeAt(ParameterAt(at - before, length));
                    if (at + after < lastInk)
                        StrokeAt(ParameterAt(at + after, length));
                }
            }
        }
        return height;

        double Y(VectorPoint point) => b * point.X + d * point.Y + translation;

        void StrokeAt(double t, bool projectedRoot = false)
        {
            var velocity = Velocity(t);
            var stationary = false;
            if (curved && t is > 0 and < 1 && velocity.Length <= scale * 1e-14)
            {
                if (!stationaryChecked)
                {
                    stationaryParameter = FindStationaryParameter(e0, e1, e2);
                    stationaryChecked = true;
                }
                stationary = stationaryParameter is { } root && Math.Abs(root - t) <= 2e-15;
            }
            if (projectedRoot && !stationary && curved)
            {
                // At a regular extremum of the projected centerline the normal is aligned with the projection axis.
                height = Math.Max(height, Y(PointAt(t)) + radius * double.Hypot(b, d));
                return;
            }
            var tangent = !curved || t == 0 ? StartTangent.Unit : t == 1 ? EndTangent.Unit : stationary
                ? VectorPoint.Lerp(_edge1 - _edge0, _edge2 - _edge1, stationaryParameter!.Value).Unit : velocity.Unit;
            var normalY = d * tangent.X - b * tangent.Y;
            height = Math.Max(height, Y(PointAt(t)) + radius * Math.Abs(normalY));
        }

        double LengthAt(double t)
        {
            var index = Array.BinarySearch(intervals, t);
            if (index >= 0)
                return arcLengths[index];
            var previous = ~index - 1;
            return arcLengths[previous] + ArcLength(intervals[previous], t);
        }

        double ArcLength(double lo, double hi)
            => 1_000_000 * (curved ? Integrate(lo, hi, Quadrature(lo, hi), 0) : (PointAt(hi) - PointAt(lo)).Length);

        double ParameterAt(double target, double total)
        {
            if (target <= 0 || target >= total)
                return target <= 0 ? 0 : 1;
            double lo = 0, hi = 1;
            var t = target / total;
            for (var iteration = 0; iteration < 52; iteration++)
            {
                var distance = LengthAt(t);
                var error = distance - target;
                if (Math.Abs(error) <= 2e-6 || hi - lo <= 4e-16)
                    break;
                if (error > 0)
                    hi = t;
                else
                    lo = t;
                var candidate = t - error / (3_000_000 * Velocity(t).Length);
                t = candidate > lo && candidate < hi ? candidate : (lo + hi) / 2;
            }
            return t;
        }
    }

    private VectorPoint PointAt(double t)
    {
        var a = VectorPoint.Lerp(start, first, t);
        var b = VectorPoint.Lerp(first, second, t);
        var c = VectorPoint.Lerp(second, end, t);
        return VectorPoint.Lerp(VectorPoint.Lerp(a, b, t), VectorPoint.Lerp(b, c, t), t);
    }

    private VectorPoint Velocity(double t)
        => VectorPoint.Lerp(VectorPoint.Lerp(_edge0, _edge1, t), VectorPoint.Lerp(_edge1, _edge2, t), t);

    private static VectorPoint EndpointTangent(VectorPoint first, VectorPoint second, VectorPoint third)
        => first != default ? first : second != default ? second : third;

    private static Int128 MicroCross(VectorPoint a, VectorPoint b)
        => (Int128)(long)a.X * (long)b.Y - (Int128)(long)a.Y * (long)b.X;

    private static double? FindStationaryParameter(VectorPoint e0, VectorPoint e1, VectorPoint e2)
    {
        // Eliminate t² from the two velocity components. Test the resulting rational root
        // exactly in emitted micro-points to distinguish a cusp from a very slow regular turn.
        var a = e0 - e1 * 2 + e2;
        var b = (e1 - e0) * 2;
        var ax = new BigInteger(a.X);
        var ay = new BigInteger(a.Y);
        var bx = new BigInteger(b.X);
        var by = new BigInteger(b.Y);
        var cx = new BigInteger(e0.X);
        var cy = new BigInteger(e0.Y);
        var divisor = ay * bx - ax * by;
        if (divisor.IsZero)
            return null;
        var numerator = ax * cy - ay * cx;
        var square = numerator * numerator;
        var product = numerator * divisor;
        var divisorSquared = divisor * divisor;
        if (ax * square + bx * product + cx * divisorSquared != 0 ||
            ay * square + by * product + cy * divisorSquared != 0)
            return null;
        return (double)numerator / (double)divisor;
    }

    private double Integrate(double a, double b, double estimate, int depth)
    {
        token.ThrowIfCancellationRequested();
        var mid = (a + b) / 2;
        var left = Quadrature(a, mid);
        var right = Quadrature(mid, b);
        var sum = left + right;
        return depth == 14 || Math.Abs(sum - estimate) <= Math.Max(2e-13, sum * 4e-15)
            ? sum : Integrate(a, mid, left, depth + 1) + Integrate(mid, b, right, depth + 1);
    }

    // Eight-point Gauss–Legendre quadrature of the speed in path coordinates.
    private double Quadrature(double a, double b)
    {
        var midpoint = (a + b) / 2;
        var radius = (b - a) / 2;
        return 3 * radius * (
            Pair(0.1834346424956498, 0.3626837833783620) + Pair(0.5255324099163290, 0.3137066458778873) +
            Pair(0.7966664774136267, 0.2223810344533745) + Pair(0.9602898564975363, 0.1012285362903763));

        double Pair(double abscissa, double weight)
        {
            var offset = radius * abscissa;
            return weight * (Velocity(midpoint - offset).Length + Velocity(midpoint + offset).Length);
        }
    }

    private static void AddOffsetRoots(double[] x, double[] y, double scale, List<double> candidates)
    {
        // The two offset edges have tangents proportional to (1 ± radius * curvature).
        // With u = P'/3, the curvature is cross(u,u') / (3 |u|³).
        // Squaring includes the stationary points of both edges in one polynomial.
        var dx = new[] { 2 * (x[1] - x[0]), 2 * (x[2] - x[1]) };
        var dy = new[] { 2 * (y[1] - y[0]), 2 * (y[2] - y[1]) };
        var cross = Product(x, dy);
        var otherCross = Product(y, dx);
        for (var i = 0; i < cross.Length; i++)
            cross[i] = (cross[i] - otherCross[i]) * scale;
        var speed = Product(x, x);
        var otherSpeed = Product(y, y);
        for (var i = 0; i < speed.Length; i++)
            speed[i] += otherSpeed[i];
        var speedCubed = Product(Product(speed, speed), speed);
        var crossSquared = Product(Product(cross, cross), [1, 1, 1, 1, 1, 1, 1]);
        for (var i = 0; i < speedCubed.Length; i++)
            speedCubed[i] -= crossSquared[i];
        AddRoots(speedCubed, candidates);
    }

    private static double[] Product(double[] left, double[] right)
    {
        // Multiply in Bernstein form so subdivision can isolate roots without power-basis cancellation.
        var leftDegree = left.Length - 1;
        var rightDegree = right.Length - 1;
        var degree = leftDegree + rightDegree;
        var product = new double[degree + 1];
        for (var i = 0; i <= leftDegree; i++)
        for (var j = 0; j <= rightDegree; j++)
            product[i + j] += left[i] * right[j] * Binomial[leftDegree, i] * Binomial[rightDegree, j] /
                Binomial[degree, i + j];
        return product;
    }

    private static void AddRoots(ReadOnlySpan<double> controls, List<double> roots, double lo = 0, double hi = 1, int depth = 0)
    {
        var changes = 0;
        var sign = 0;
        foreach (var control in controls)
        {
            var next = Math.Sign(control);
            if (next == 0)
                continue;
            if (sign != 0 && sign != next)
                changes++;
            sign = next;
        }
        // The Bernstein sign variation bounds the number of interior roots.
        if (changes == 0)
            return;
        var middle = (lo + hi) / 2;
        if (depth == 49)
        {
            roots.Add(middle);
            return;
        }

        Span<double> row = stackalloc double[controls.Length];
        Span<double> left = stackalloc double[controls.Length];
        Span<double> right = stackalloc double[controls.Length];
        controls.CopyTo(row);
        left[0] = row[0];
        right[^1] = row[^1];
        for (var level = 1; level < controls.Length; level++)
        {
            for (var i = 0; i < controls.Length - level; i++)
                row[i] = (row[i] + row[i + 1]) / 2;
            left[level] = row[0];
            right[^(level + 1)] = row[controls.Length - level - 1];
        }
        if (row[0] == 0)
            roots.Add(middle);
        AddRoots(left, roots, lo, middle, depth + 1);
        AddRoots(right, roots, middle, hi, depth + 1);
    }

    private static readonly int[,] Binomial = CreateBinomial();

    private static int[,] CreateBinomial()
    {
        var result = new int[13, 13];
        for (var n = 0; n <= 12; n++)
        {
            result[n, 0] = result[n, n] = 1;
            for (var k = 1; k < n; k++)
                result[n, k] = result[n - 1, k - 1] + result[n - 1, k];
        }
        return result;
    }
}
