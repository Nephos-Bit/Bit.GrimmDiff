using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Gui.Models;

public static class RepoDashboardGraphLayout
{
    public static IReadOnlyList<RepoDashboardGraphNodeModel> Arrange(
        IReadOnlyList<RepoDashboardNodeModel> nodes, IReadOnlyList<RepoDashboardEdgeModel> connections,
        string? selectedNodeId, bool isModule, int maximumColumns = int.MaxValue)
    {
        var byId = nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        var ids = byId.Keys.OrderBy(id => byId[id].Label, StringComparer.OrdinalIgnoreCase)
            .ThenBy(id => id, StringComparer.Ordinal).ToArray();
        var outgoing = ids.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal));
        var incoming = ids.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal));
        foreach (var edge in connections)
        {
            if (edge.SourceId == edge.TargetId || !outgoing.ContainsKey(edge.SourceId) ||
                !incoming.ContainsKey(edge.TargetId)) continue;
            outgoing[edge.SourceId].Add(edge.TargetId);
            incoming[edge.TargetId].Add(edge.SourceId);
        }

        var finished = new List<string>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        void VisitForward(string id)
        {
            if (!visited.Add(id)) return;
            foreach (var next in outgoing[id].OrderBy(value => value, StringComparer.Ordinal))
                VisitForward(next);
            finished.Add(id);
        }
        foreach (var id in ids) VisitForward(id);

        visited.Clear();
        var groups = new List<List<string>>();
        void VisitReverse(string id, List<string> group)
        {
            if (!visited.Add(id)) return;
            group.Add(id);
            foreach (var previous in incoming[id].OrderBy(value => value, StringComparer.Ordinal))
                VisitReverse(previous, group);
        }
        foreach (var id in finished.AsEnumerable().Reverse())
        {
            if (visited.Contains(id)) continue;
            var group = new List<string>();
            VisitReverse(id, group);
            groups.Add(group.OrderBy(value => byId[value].Label, StringComparer.OrdinalIgnoreCase)
                .ThenBy(value => value, StringComparer.Ordinal).ToList());
        }

        var groupById = groups.SelectMany((group, index) => group.Select(id => (id, index)))
            .ToDictionary(item => item.id, item => item.index, StringComparer.Ordinal);
        var groupEdges = connections.Where(edge => groupById.ContainsKey(edge.SourceId) &&
                                                   groupById.ContainsKey(edge.TargetId))
            .Select(edge => (Source: groupById[edge.SourceId], Target: groupById[edge.TargetId]))
            .Where(edge => edge.Source != edge.Target).Distinct().ToArray();
        var indegree = new int[groups.Count];
        var rank = new int[groups.Count];
        foreach (var edge in groupEdges) indegree[edge.Target]++;
        var ready = new SortedSet<int>(Comparer<int>.Create((left, right) =>
        {
            var order = StringComparer.OrdinalIgnoreCase.Compare(byId[groups[left][0]].Label,
                byId[groups[right][0]].Label);
            return order != 0 ? order : left.CompareTo(right);
        }));
        for (var index = 0; index < groups.Count; index++)
            if (indegree[index] == 0) ready.Add(index);
        while (ready.Count > 0)
        {
            var source = ready.Min;
            ready.Remove(source);
            foreach (var edge in groupEdges.Where(edge => edge.Source == source))
            {
                rank[edge.Target] = Math.Max(rank[edge.Target], rank[source] + 1);
                if (--indegree[edge.Target] == 0) ready.Add(edge.Target);
            }
        }

        var connected = ids.Where(id => outgoing[id].Count > 0 || incoming[id].Count > 0)
            .ToHashSet(StringComparer.Ordinal);
        var positions = new Dictionary<string, (double X, double Y)>(StringComparer.Ordinal);
        var rowById = new Dictionary<string, int>(StringComparer.Ordinal);
        var columns = Math.Max(1, maximumColumns);
        var bandRows = Enumerable.Range(0, groups.Count).Where(index => groups[index].Any(connected.Contains))
            .GroupBy(index => rank[index] / columns)
            .ToDictionary(band => band.Key, band => band.GroupBy(index => rank[index])
                .Max(layer => layer.Sum(index => groups[index].Count)));
        var bandOffsets = new Dictionary<int, double>();
        var offset = 0.0;
        foreach (var band in bandRows.OrderBy(item => item.Key))
        {
            bandOffsets[band.Key] = offset;
            offset += band.Value * 112 + 80;
        }
        foreach (var layer in Enumerable.Range(0, groups.Count).Where(index =>
                     groups[index].Any(connected.Contains)).GroupBy(index => rank[index]).OrderBy(layer => layer.Key))
        {
            var orderedGroups = layer.OrderBy(index =>
                groupEdges.Where(edge => edge.Target == index)
                    .SelectMany(edge => groups[edge.Source])
                    .Where(rowById.ContainsKey)
                    .Select(id => (double)rowById[id]).DefaultIfEmpty(double.MaxValue).Average())
                .ThenBy(index => byId[groups[index][0]].Label, StringComparer.OrdinalIgnoreCase);
            var row = 0;
            foreach (var index in orderedGroups)
                foreach (var id in groups[index])
                {
                    positions[id] = (24 + layer.Key % columns * 340,
                        24 + bandOffsets[layer.Key / columns] + row * 112);
                    rowById[id] = row++;
                }
        }
        var isolated = ids.Where(id => !connected.Contains(id)).ToArray();
        var isolatedTop = positions.Count == 0 ? 24 : positions.Values.Max(position => position.Y) + 160;
        for (var index = 0; index < isolated.Length; index++)
            positions[isolated[index]] = (24 + index % 3 * 340, isolatedTop + index / 3 * 112);

        return ids.Select(id => new RepoDashboardGraphNodeModel(byId[id], positions[id].X, positions[id].Y,
            isModule, id == selectedNodeId)).ToList();
    }
}
