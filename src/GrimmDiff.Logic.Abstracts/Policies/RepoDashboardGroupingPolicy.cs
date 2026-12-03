using System.Security.Cryptography;
using System.Text;
using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Logic.Abstracts.Policies;

public static class RepoDashboardGroupingPolicy
{
    public const int MaximumVisibleGroups = 8;
    public const int MaximumVisibleComponents = 12;

    public static IReadOnlyList<RepoDashboardGroupModel> Build(
        IReadOnlyList<RepoDashboardModuleModel> modules, IReadOnlyList<RepoDashboardNodeModel> nodes,
        IReadOnlyList<RepoDashboardEdgeModel> edges, string language,
        IReadOnlyList<RepoDashboardGroupSuggestionModel>? suggestions = null)
    {
        var result = new List<RepoDashboardGroupModel>();
        foreach (var module in modules)
        {
            var members = nodes.Where(node => node.ModuleId == module.Id)
                .OrderBy(node => node.Id, StringComparer.Ordinal).ToList();
            if (members.Count <= MaximumVisibleComponents) continue;
            AddLevel(module, members, edges, language, null,
                suggestions?.Where(item => item.ModuleId == module.Id).ToList() ?? [], result);
        }
        return result;
    }

    private static void AddLevel(RepoDashboardModuleModel module, List<RepoDashboardNodeModel> members,
        IReadOnlyList<RepoDashboardEdgeModel> edges, string language, string? parentId,
        IReadOnlyList<RepoDashboardGroupSuggestionModel> suggestions, List<RepoDashboardGroupModel> result)
    {
        if (members.Count <= MaximumVisibleComponents) return;
        var semantic = PathBuckets(members);
        if (semantic is null) semantic = KindBuckets(members);
        var proposed = parentId is null ? ValidSuggestions(members, suggestions) : null;
        var buckets = semantic ?? proposed?.Select(item => members.Where(node =>
            item.NodeIds.Contains(node.Id, StringComparer.Ordinal)).ToList()).ToList() ??
            GraphBuckets(members, edges);
        if (buckets.Count < 2) buckets = GraphBuckets(members, edges);
        for (var index = 0; index < buckets.Count; index++)
        {
            var bucket = buckets[index];
            var ids = bucket.Select(node => node.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
            var area = CommonDirectory(bucket);
            var proposedName = proposed?.FirstOrDefault(item => item.NodeIds.Count == ids.Length &&
                item.NodeIds.OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(ids))?.Name;
            var name = string.IsNullOrWhiteSpace(proposedName)
                ? FallbackName(module, bucket, area, index, language) : proposedName.Trim();
            var id = StableId(module.Id, parentId, ids);
            result.Add(new RepoDashboardGroupModel(id, module.Id, parentId, name, area, ids));
            AddLevel(module, bucket, edges, language, id, [], result);
        }
    }

    private static List<List<RepoDashboardNodeModel>>? PathBuckets(List<RepoDashboardNodeModel> members)
    {
        var directories = members.Select(node => Directory(node.Evidence.Path).Split('/',
            StringSplitOptions.RemoveEmptyEntries)).ToArray();
        var prefix = 0;
        while (directories.All(parts => parts.Length > prefix) &&
               directories.Select(parts => parts[prefix]).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
            prefix++;
        var buckets = members.Select((node, index) => (node,
                key: directories[index].Length > prefix ? directories[index][prefix] : "."))
            .GroupBy(item => item.key, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Select(item => item.node).ToList()).ToList();
        return UsefulBuckets(buckets, members.Count);
    }

    private static List<List<RepoDashboardNodeModel>>? KindBuckets(List<RepoDashboardNodeModel> members)
    {
        var buckets = members.GroupBy(node => node.Kind.Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.ToList()).ToList();
        return UsefulBuckets(buckets, members.Count);
    }

    private static List<List<RepoDashboardNodeModel>>? UsefulBuckets(
        List<List<RepoDashboardNodeModel>> buckets, int count)
    {
        if (buckets.Count < 2 || buckets.Max(bucket => bucket.Count) > count * 0.85) return null;
        if (buckets.Count <= MaximumVisibleGroups) return buckets;
        return Enumerable.Range(0, MaximumVisibleGroups)
            .Select(index => buckets.Where((_, position) =>
                    position * MaximumVisibleGroups / buckets.Count == index)
                .SelectMany(bucket => bucket).ToList())
            .Where(bucket => bucket.Count > 0).ToList();
    }

    private static List<RepoDashboardGroupSuggestionModel>? ValidSuggestions(
        List<RepoDashboardNodeModel> members, IReadOnlyList<RepoDashboardGroupSuggestionModel> suggestions)
    {
        if (suggestions.Count is < 2 or > MaximumVisibleGroups) return null;
        var known = members.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        var assigned = new HashSet<string>(StringComparer.Ordinal);
        foreach (var suggestion in suggestions)
        {
            if (suggestion.NodeIds is null || suggestion.NodeIds.Count == 0 ||
                string.IsNullOrWhiteSpace(suggestion.Name) || suggestion.Name.Length > 60 ||
                suggestion.Name.Contains('\n') || suggestion.Name.Contains('\r')) return null;
            foreach (var id in suggestion.NodeIds)
                if (!known.Contains(id) || !assigned.Add(id)) return null;
        }
        return assigned.Count == members.Count ? suggestions.ToList() : null;
    }

    private static List<List<RepoDashboardNodeModel>> GraphBuckets(List<RepoDashboardNodeModel> members,
        IReadOnlyList<RepoDashboardEdgeModel> edges)
    {
        var byId = members.ToDictionary(node => node.Id, StringComparer.Ordinal);
        var neighbors = members.ToDictionary(node => node.Id,
            _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (var edge in edges)
        {
            if (!neighbors.ContainsKey(edge.SourceId) || !neighbors.ContainsKey(edge.TargetId)) continue;
            neighbors[edge.SourceId].Add(edge.TargetId);
            neighbors[edge.TargetId].Add(edge.SourceId);
        }
        var groupCount = Math.Min(MaximumVisibleGroups,
            (int)Math.Ceiling(members.Count / (double)MaximumVisibleComponents));
        var target = (int)Math.Ceiling(members.Count / (double)groupCount);
        var remaining = members.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        var result = new List<List<RepoDashboardNodeModel>>();
        while (remaining.Count > 0)
        {
            var bucket = new List<RepoDashboardNodeModel>();
            var queue = new Queue<string>();
            while (bucket.Count < target && remaining.Count > 0)
            {
                if (queue.Count == 0)
                    queue.Enqueue(remaining.OrderByDescending(id => neighbors[id].Count)
                        .ThenBy(id => id, StringComparer.Ordinal).First());
                var id = queue.Dequeue();
                if (!remaining.Remove(id)) continue;
                bucket.Add(byId[id]);
                foreach (var neighbor in neighbors[id].OrderBy(value => value, StringComparer.Ordinal))
                    if (remaining.Contains(neighbor)) queue.Enqueue(neighbor);
            }
            result.Add(bucket);
        }
        return result;
    }

    private static string Directory(string path)
    {
        var normalized = path.Replace('\\', '/');
        var slash = normalized.LastIndexOf('/');
        return slash < 0 ? "." : normalized[..slash];
    }

    private static string CommonDirectory(List<RepoDashboardNodeModel> members)
    {
        var parts = members.Select(node => Directory(node.Evidence.Path).Split('/',
            StringSplitOptions.RemoveEmptyEntries)).ToArray();
        var count = 0;
        while (parts.All(path => path.Length > count) &&
               parts.Select(path => path[count]).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
            count++;
        return count == 0 ? "." : string.Join('/', parts[0].Take(count));
    }

    private static string FallbackName(RepoDashboardModuleModel module,
        List<RepoDashboardNodeModel> members, string area, int index, string language)
    {
        if (area != "." && !area.Equals(module.RootPath, StringComparison.OrdinalIgnoreCase))
            return area.Split('/')[^1];
        var kinds = members.Select(node => node.Kind.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (kinds.Length == 1 && !string.IsNullOrWhiteSpace(kinds[0])) return kinds[0];
        return (language == "de" ? "Funktionsbereich " : "Functional area ") + (index + 1);
    }

    private static string StableId(string moduleId, string? parentId, IReadOnlyList<string> ids)
    {
        var input = moduleId + "\0" + parentId + "\0" + string.Join("\0", ids);
        return moduleId + ":" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)))[..16];
    }
}
