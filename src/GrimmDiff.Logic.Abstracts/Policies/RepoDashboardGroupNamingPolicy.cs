using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Logic.Abstracts.Policies;

public static class RepoDashboardGroupNamingPolicy
{
    public static IReadOnlyList<RepoDashboardGroupModel> Apply(
        IReadOnlyList<RepoDashboardGroupModel> groups,
        IReadOnlyList<RepoDashboardModuleModel> modules,
        IReadOnlyList<RepoDashboardNodeModel> nodes,
        IReadOnlyList<RepoDashboardGroupSuggestionModel> suggestions)
    {
        var modulesById = modules.ToDictionary(module => module.Id, StringComparer.Ordinal);
        var nodesById = nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var siblings in groups.GroupBy(group => (group.ModuleId, group.ParentId)))
        {
            if (!modulesById.TryGetValue(siblings.Key.ModuleId, out var module)) continue;
            var peers = siblings.ToArray();
            var proposed = peers.ToDictionary(group => group.Id, group =>
            {
                var match = suggestions.FirstOrDefault(item => item.ModuleId == group.ModuleId &&
                    SameMembers(item.NodeIds, group.NodeIds));
                var name = match?.Name?.Trim();
                return IsUseful(name) ? name! : IsUseful(group.Label) ? group.Label.Trim() : string.Empty;
            }, StringComparer.Ordinal);
            foreach (var group in peers)
            {
                var name = proposed[group.Id];
                if (name.Length == 0 || proposed.Values.Count(value =>
                        value.Equals(name, StringComparison.OrdinalIgnoreCase)) > 1)
                    name = Describe(group, module, peers, nodesById);
                labels[group.Id] = name;
            }
            var duplicateLabels = peers.GroupBy(group => labels[group.Id], StringComparer.OrdinalIgnoreCase)
                .Where(set => set.Count() > 1).ToArray();
            foreach (var duplicate in duplicateLabels)
                foreach (var group in duplicate)
                    labels[group.Id] += " · " + group.NodeIds.OrderBy(id => id, StringComparer.Ordinal).First();
        }
        return groups.Select(group => labels.TryGetValue(group.Id, out var label)
            ? group with { Label = label } : group).ToArray();
    }

    private static bool SameMembers(IReadOnlyList<string> left, IReadOnlyList<string> right) =>
        left.Count == right.Count && left.ToHashSet(StringComparer.Ordinal).SetEquals(right);

    private static bool IsUseful(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 60 || name.Contains('\n') || name.Contains('\r'))
            return false;
        var value = name.Trim();
        return !new[] { "ViewModel", "ViewModels", "Service", "Services", "Adapter", "Adapters",
            "Module", "Modul", "Group", "Gruppe", "Component", "Komponente" }
            .Contains(value, StringComparer.OrdinalIgnoreCase) &&
            !value.StartsWith("Funktionsbereich ", StringComparison.OrdinalIgnoreCase) &&
            !value.StartsWith("Functional area ", StringComparison.OrdinalIgnoreCase);
    }

    private static string Describe(RepoDashboardGroupModel group, RepoDashboardModuleModel module,
        IReadOnlyList<RepoDashboardGroupModel> peers,
        IReadOnlyDictionary<string, RepoDashboardNodeModel> nodes)
    {
        var area = group.Area.Replace('\\', '/');
        var root = module.RootPath.Replace('\\', '/').TrimEnd('/');
        var relative = area.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase)
            ? area[(root.Length + 1)..] : area == root ? string.Empty : area;
        var parts = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 0 && peers.Count(peer =>
                peer.Area.Equals(group.Area, StringComparison.OrdinalIgnoreCase)) == 1)
        {
            for (var length = 1; length <= parts.Length; length++)
            {
                var suffix = string.Join('/', parts.TakeLast(length));
                if (!IsUseful(suffix)) continue;
                if (peers.All(peer => peer.Id == group.Id ||
                    !peer.Area.Replace('\\', '/').EndsWith("/" + suffix, StringComparison.OrdinalIgnoreCase)))
                    return suffix;
            }
            return relative;
        }
        var components = group.NodeIds.Select(id => nodes.GetValueOrDefault(id)?.Label)
            .Where(label => !string.IsNullOrWhiteSpace(label))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
        if (components.Length > 0)
            return string.Join(" · ", components);
        return relative.Length > 0 ? relative : group.NodeIds.OrderBy(id => id, StringComparer.Ordinal).First();
    }
}
