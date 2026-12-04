using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Gui.Services;

public sealed class RepoDashboardCacheService
{
    private const int FormatVersion = 3;
    private const long MaximumCacheBytes = 8_000_000;
    private readonly string _directory;

    public RepoDashboardCacheService(string? storageDirectory = null)
    {
        _directory = storageDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GrimmDiff", "RepoDashboards");
    }

    public string StorageDirectory => _directory;

    public async Task<RepoDashboardResultModel?> LoadAsync(string repositoryPath,
        CancellationToken cancellationToken = default)
    {
        var path = CachePath(repositoryPath);
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > MaximumCacheBytes) return null;
            var json = await File.ReadAllTextAsync(path, cancellationToken);
            var cache = JsonSerializer.Deserialize<CacheEntry>(json);
            var result = cache?.Result;
            return cache?.Version == FormatVersion && result is not null && IsValid(result)
                ? result : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
                                   NotSupportedException)
        {
            return null;
        }
    }

    public async Task SaveAsync(string repositoryPath, RepoDashboardResultModel result,
        CancellationToken cancellationToken = default)
    {
        var path = CachePath(repositoryPath);
        Directory.CreateDirectory(_directory);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var json = JsonSerializer.Serialize(new CacheEntry(FormatVersion, result));
            await File.WriteAllTextAsync(temporary, json, cancellationToken);
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private string CachePath(string repositoryPath)
    {
        var repository = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repositoryPath));
        var directory = Path.GetFullPath(_directory);
        var repositoryPrefix = Path.EndsInDirectorySeparator(repository)
            ? repository : repository + Path.DirectorySeparatorChar;
        if (directory.Equals(repository, StringComparison.OrdinalIgnoreCase) ||
            directory.StartsWith(repositoryPrefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Dashboard cache must be outside the repository.");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(repository.ToUpperInvariant()));
        return Path.Combine(directory, Convert.ToHexString(hash) + ".json");
    }

    private static bool IsValid(RepoDashboardResultModel result)
    {
        if (string.IsNullOrWhiteSpace(result.SnapshotId) || result.Nodes is null ||
            result.Edges is null || result.Insights is null || result.Modules is null ||
            result.Exclusions is null || result.Groups is null) return false;
        if (result.Nodes.Any(node => node is null || string.IsNullOrWhiteSpace(node.Id) ||
                                     node.Label is null || node.Kind is null || node.ModuleId is null ||
                                     node.Evidence is null || node.Evidence.Path is null) ||
            result.Modules.Any(module => module is null || string.IsNullOrWhiteSpace(module.Id) ||
                                          module.Label is null || module.RootPath is null) ||
            result.Edges.Any(edge => edge is null || edge.Evidence is null) ||
            result.Insights.Any(insight => insight is null || insight.Evidence is null)) return false;
        if (result.Nodes.Select(node => node.Id).Distinct(StringComparer.Ordinal).Count() !=
            result.Nodes.Count || result.Modules.Select(module => module.Id)
            .Distinct(StringComparer.Ordinal).Count() != result.Modules.Count) return false;
        var nodeModules = result.Nodes.ToDictionary(node => node.Id, node => node.ModuleId,
            StringComparer.Ordinal);
        var moduleIds = result.Modules.Select(module => module.Id).ToHashSet(StringComparer.Ordinal);
        if (result.Groups.Any(group => group is null || string.IsNullOrWhiteSpace(group.Id) ||
                                       string.IsNullOrWhiteSpace(group.Label) || group.NodeIds is null ||
                                       !moduleIds.Contains(group.ModuleId) ||
                                       group.NodeIds.Count == 0 ||
                                       group.NodeIds.Distinct(StringComparer.Ordinal).Count() != group.NodeIds.Count ||
                                       group.NodeIds.Any(id => !nodeModules.TryGetValue(id, out var owner) ||
                                                               owner != group.ModuleId))) return false;
        if (result.Groups.Select(group => group.Id).Distinct(StringComparer.Ordinal).Count() !=
            result.Groups.Count) return false;
        var groups = result.Groups.ToDictionary(group => group.Id, StringComparer.Ordinal);
        if (result.Groups.Any(group => group.ParentId is not null &&
                (!groups.TryGetValue(group.ParentId, out var parent) || parent.ModuleId != group.ModuleId)))
            return false;
        foreach (var module in result.Modules)
        {
            var roots = result.Groups.Where(group => group.ModuleId == module.Id && group.ParentId is null)
                .ToArray();
            if (roots.Length == 0) continue;
            if (roots.Length is < 2 or > 8 || !SameMembers(roots.SelectMany(group => group.NodeIds),
                    result.Nodes.Where(node => node.ModuleId == module.Id).Select(node => node.Id))) return false;
            foreach (var group in result.Groups.Where(group => group.ModuleId == module.Id))
            {
                var children = result.Groups.Where(child => child.ParentId == group.Id).ToArray();
                if (children.Length == 0)
                {
                    if (group.NodeIds.Count > 12) return false;
                }
                else if (children.Length > 8 ||
                         !SameMembers(children.SelectMany(child => child.NodeIds), group.NodeIds)) return false;
            }
        }
        return true;
    }

    private static bool SameMembers(IEnumerable<string> left, IEnumerable<string> right)
    {
        var first = left.ToArray();
        var second = right.ToArray();
        return first.Length == second.Length && first.ToHashSet(StringComparer.Ordinal).SetEquals(second);
    }

    private sealed record CacheEntry(int Version, RepoDashboardResultModel Result);
}
