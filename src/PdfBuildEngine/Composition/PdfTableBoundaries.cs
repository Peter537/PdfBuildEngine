namespace PdfBuildEngine;

internal sealed partial class PdfFixedLayout
{
    internal enum TableSide { Left, Right, Bottom, Top }
    internal readonly record struct TableBoundary(int Page, string Path, TableSide Side, double Coordinate);

    private readonly record struct TableBoundaryCandidate(TableBoundary Boundary, long LowerUnit,
        double AcrossStart, double AcrossEnd, long Units, long Minimum, long Maximum)
    {
        internal bool Vertical => Boundary.Side is TableSide.Bottom or TableSide.Top;
        internal bool EndsInterval => Boundary.Side is TableSide.Right or TableSide.Top;
    }

    private readonly record struct ExactTableSlot(TableBoundary Left, TableBoundary Right,
        long Start, long Width, long Minimum, long Maximum);
    private readonly record struct TableGridContact(TableBoundary Grid, TableBoundary Edge, long Offset);

    private readonly List<TableBoundaryCandidate> _tableBoundaryCandidates = [];
    private readonly List<ExactTableSlot> _exactTableSlots = [];
    private readonly HashSet<TableGridContact> _tableGridContacts = [];
    private readonly IReadOnlyDictionary<TableBoundary, long>? _sharedTableBoundaries;

    private long SharedTableBoundary(string path, TableSide side, double coordinate, long units) =>
        _sharedTableBoundaries?.GetValueOrDefault(new(_page, path, side, coordinate), units) ?? units;

    private bool RecordTableBoundary(string path, TableSide side, double coordinate, double acrossStart, double acrossEnd,
        long units, long minimum, long maximum)
    {
        var scaled = coordinate / PdfOperand;
        var lower = (long)Math.Floor(scaled);
        if (units < lower || units > lower + 1 || Math.Abs(scaled - lower - 0.5) > 2 * LayoutTolerance / PdfOperand)
            return false;
        _tableBoundaryCandidates.Add(new(new(_page, path, side, coordinate), lower, acrossStart, acrossEnd, units, minimum, maximum));
        return true;
    }

    private void RecordExactTableSlot(string path, double left, double right, long start, long width, bool keepUnambiguous = false)
    {
        if (NearPaintMidpoint(left, out var first) && NearPaintMidpoint(right, out var last))
            _exactTableSlots.Add(new(new(_page, path, TableSide.Left, left), new(_page, path, TableSide.Right, right),
                start, width, Math.Max(0, Math.Max(first, last - width)),
                Math.Min(MicroPoints(_pageWidth) - width, Math.Min(first, last - width) + 1)));
        else if (keepUnambiguous)
            _exactTableSlots.Add(new(new(_page, path, TableSide.Left, left), new(_page, path, TableSide.Right, right),
                start, width, start, start));
    }

    private void RecordTableGridBoundary(TableGrid grid, string path, TableSide side, double coordinate,
        double acrossStart, double acrossEnd, long units, bool tracksGrid)
    {
        if (!RecordTableBoundary(path, side, coordinate, acrossStart, acrossEnd, units, units, units) || !tracksGrid)
            return;

        // A table's painted contact can sit inside the row. Preserve its offset from the same grid origin.
        var gridStart = new TableBoundary(_page, grid.Path, TableSide.Left, grid.X);
        var edge = new TableBoundary(_page, path, side, coordinate);
        if (_tableGridContacts.Add(new(gridStart, edge, units - grid.Start)))
            RecordExactTableSlot(grid.Path, grid.X, grid.Right, grid.Start, grid.Width, keepUnambiguous: true);
    }

    private static bool NearPaintMidpoint(double coordinate, out long lower)
    {
        var units = coordinate / PdfOperand;
        lower = (long)Math.Floor(units);
        return Math.Abs(units - lower - 0.5) <= LayoutTolerance / PdfOperand;
    }

    internal Dictionary<TableBoundary, long> SharedTableBoundaries()
    {
        Dictionary<TableBoundary, long> shared = [];
        var groups = ConnectedTableBoundaries();
        var exact = ShareExactTableSlots(groups, shared);
        foreach (var group in groups)
        {
            token.ThrowIfCancellationRequested();
            var edges = group.Select(edge =>
            {
                if (!exact.Contains(edge.Boundary))
                    return edge;
                var units = shared.GetValueOrDefault(edge.Boundary, edge.Units);
                return edge with { Units = units, Minimum = units, Maximum = units };
            }).ToArray();
            var first = edges[0];
            if (edges.All(edge => edge.Units == first.Units))
                continue;
            var lower = first.LowerUnit;
            var minimum = Math.Max(lower, edges.Max(edge => edge.Minimum));
            var maximum = Math.Min(lower + 1, edges.Min(edge => edge.Maximum));
            if (minimum > maximum)
                throw Overflow(first.Boundary.Path);
            var position = Math.Clamp(lower + (lower & 1), minimum, maximum);
            foreach (var edge in edges)
                shared[edge.Boundary] = position;
        }
        return shared;
    }

    private List<TableBoundaryCandidate[]> ConnectedTableBoundaries()
    {
        List<TableBoundaryCandidate[]> connected = [];
        var exactBins = _exactTableSlots.SelectMany(slot => new[] { Bin(slot.Left), Bin(slot.Right) })
            .Concat(_tableGridContacts.Select(contact => Bin(contact.Edge))).ToHashSet();
        long comparisons = 0;
        foreach (var group in _tableBoundaryCandidates.GroupBy(edge => (edge.Boundary.Page, edge.Vertical, edge.LowerUnit)))
        {
            token.ThrowIfCancellationRequested();
            var lower = group.Key.LowerUnit;
            if (!exactBins.Contains(group.Key) &&
                (!group.Any(edge => edge.Units == lower) || !group.Any(edge => edge.Units == lower + 1)))
                continue;

            var edges = group.OrderBy(edge => edge.Boundary.Coordinate).ToArray();
            var parents = Enumerable.Range(0, edges.Length).ToArray();
            Dictionary<TableBoundary, int> repeated = [];
            for (var index = 0; index < edges.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var edge = edges[index];
                if (repeated.TryGetValue(edge.Boundary, out var same))
                    parents[Root(index)] = Root(same);
                else
                    repeated.Add(edge.Boundary, index);
                for (var other = index + 1; other < edges.Length &&
                    edges[other].Boundary.Coordinate - edge.Boundary.Coordinate <= LayoutTolerance; other++)
                {
                    token.ThrowIfCancellationRequested();
                    if (++comparisons > options.Limits.MaxOperations)
                        throw DrawingLimit(edge.Boundary.Path);
                    var neighbor = edges[other];
                    if (edge.EndsInterval != neighbor.EndsInterval &&
                        Math.Min(edge.AcrossEnd, neighbor.AcrossEnd) - Math.Max(edge.AcrossStart, neighbor.AcrossStart) > LayoutTolerance)
                        parents[Root(other)] = Root(index);
                }
            }
            foreach (var component in Enumerable.Range(0, edges.Length).GroupBy(Root))
                connected.Add(component.Select(index => edges[index]).ToArray());

            int Root(int index)
            {
                while (parents[index] != index)
                {
                    parents[index] = parents[parents[index]];
                    index = parents[index];
                }
                return index;
            }
        }
        return connected;

        static (int Page, bool Vertical, long LowerUnit) Bin(TableBoundary boundary) =>
            (boundary.Page, false, (long)Math.Floor(boundary.Coordinate / PdfOperand));
    }

    private HashSet<TableBoundary> ShareExactTableSlots(List<TableBoundaryCandidate[]> groups,
        Dictionary<TableBoundary, long> shared)
    {
        if (_exactTableSlots.Count == 0)
            return [];

        var slots = _exactTableSlots.DistinctBy(slot => slot.Left).OrderBy(slot => slot.Left.Coordinate).ToArray();
        var limits = slots.Select(slot => (slot.Minimum, slot.Maximum)).ToArray();
        var contacts = new List<(int Index, long Offset)>?[slots.Length];
        Dictionary<TableBoundary, (int Index, long Offset)> endpoints = [];
        Dictionary<TableBoundary, int> gridIndices = [];
        for (var index = 0; index < slots.Length; index++)
        {
            gridIndices.Add(slots[index].Left, index);
            endpoints.Add(slots[index].Left, (index, 0));
            endpoints.Add(slots[index].Right, (index, slots[index].Width));
        }
        foreach (var contact in _tableGridContacts)
        {
            var link = (gridIndices[contact.Grid], contact.Offset);
            if (!endpoints.TryAdd(contact.Edge, link) && endpoints[contact.Edge] != link)
                throw Overflow(contact.Edge.Path);
        }

        // All edges in a contact group share one position, including paths through wider tables.
        foreach (var edges in groups)
        {
            token.ThrowIfCancellationRequested();
            (int Index, long Offset)? first = null;
            var minimum = long.MinValue;
            var maximum = long.MaxValue;
            foreach (var edge in edges)
            {
                if (!endpoints.TryGetValue(edge.Boundary, out var next))
                {
                    minimum = Math.Max(minimum, edge.Minimum);
                    maximum = Math.Min(maximum, edge.Maximum);
                }
                else if (first is not { } prior)
                    first = next;
                else if (prior != next)
                {
                    (contacts[prior.Index] ??= []).Add((next.Index, prior.Offset - next.Offset));
                    (contacts[next.Index] ??= []).Add((prior.Index, next.Offset - prior.Offset));
                }
            }
            if (first is not { } origin)
                continue;
            ref var range = ref limits[origin.Index];
            if (minimum != long.MinValue)
                range.Minimum = Math.Max(range.Minimum, minimum - origin.Offset);
            if (maximum != long.MaxValue)
                range.Maximum = Math.Min(range.Maximum, maximum - origin.Offset);
        }

        var offsets = new long?[slots.Length];
        var positions = new long[slots.Length];
        for (var root = 0; root < slots.Length; root++)
        {
            if (offsets[root].HasValue)
                continue;
            offsets[root] = 0;
            List<int> component = [root];
            var minimum = long.MinValue;
            var maximum = long.MaxValue;
            for (var cursor = 0; cursor < component.Count; cursor++)
            {
                token.ThrowIfCancellationRequested();
                var index = component[cursor];
                var offset = offsets[index]!.Value;
                minimum = Math.Max(minimum, limits[index].Minimum - offset);
                maximum = Math.Min(maximum, limits[index].Maximum - offset);
                if (contacts[index] is not { } neighbors)
                    continue;
                foreach (var (other, difference) in neighbors)
                {
                    var assigned = offset + difference;
                    if (offsets[other] is { } prior)
                    {
                        if (prior != assigned)
                            throw Overflow(slots[index].Left.Path);
                        continue;
                    }
                    offsets[other] = assigned;
                    component.Add(other);
                }
            }
            if (minimum > maximum)
                throw Overflow(slots[root].Left.Path);
            var start = Math.Clamp(slots[root].Start, minimum, maximum);
            foreach (var index in component)
                positions[index] = start + offsets[index]!.Value;
        }
        foreach (var (edge, (index, offset)) in endpoints)
            if (positions[index] != slots[index].Start)
                shared[edge] = positions[index] + offset;
        return endpoints.Keys.ToHashSet();
    }
}
