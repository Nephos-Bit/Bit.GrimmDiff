using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Logic.UseCases;

public static class RepoDashboardHierarchyBuilder
{
    private static readonly HashSet<string> ManifestNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "package.json", "pyproject.toml", "Cargo.toml", "go.mod", "pom.xml", "build.gradle",
        "build.gradle.kts", "Gemfile", "composer.json", "Package.swift"
    };

    public static RepoDashboardInventoryModel Prepare(RepoDashboardInventoryModel inventory)
    {
        var files = inventory.Files.Select(file => file.Path.Replace('\\', '/')).ToArray();
        var manifests = files.Where(IsManifest).Select(DirectoryOf)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var rootsByFile = files.ToDictionary(path => path, path => FindRoot(path, manifests),
            StringComparer.OrdinalIgnoreCase);
        var modules = rootsByFile.Values.GroupBy(root => root, StringComparer.OrdinalIgnoreCase)
            .Select(group => new RepoDashboardModuleModel(group.Key,
                group.Key == "." ? RepositoryName(inventory.RepositoryPath) : group.Key.Split('/')[^1],
                group.Key, group.Count()) { IsManifestBased = manifests.Contains(group.Key, StringComparer.OrdinalIgnoreCase) })
            .OrderBy(module => module.Label, StringComparer.OrdinalIgnoreCase).ToList();
        var duplicatedLabels = modules.GroupBy(module => module.Label, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1).Select(group => group.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        modules = modules.Select(module => duplicatedLabels.Contains(module.Label)
            ? module with { Label = module.RootPath } : module).ToList();

        return inventory with
        {
            Files = inventory.Files.Select(file => file with
            {
                ModuleId = rootsByFile[file.Path.Replace('\\', '/')]
            }).ToList(),
            Modules = modules
        };
    }

    public static RepoDashboardResultModel Attach(RepoDashboardInventoryModel inventory,
        RepoDashboardResultModel result)
    {
        var prepared = inventory.Modules.Count == 0 ? Prepare(inventory) : inventory;
        var rootsByFile = prepared.Files.ToDictionary(file => file.Path.Replace('\\', '/'),
            file => file.ModuleId, StringComparer.OrdinalIgnoreCase);
        var names = result.ModuleNames.Where(name => !string.IsNullOrWhiteSpace(name.Name))
            .GroupBy(name => name.ModuleId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Name, StringComparer.OrdinalIgnoreCase);
        var purposes = result.ModuleNames.Where(name => !string.IsNullOrWhiteSpace(name.Purpose))
            .GroupBy(name => name.ModuleId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Purpose, StringComparer.OrdinalIgnoreCase);
        var modules = prepared.Modules.Select(module => module with
        {
            Label = names.GetValueOrDefault(module.Id, module.Label),
            Purpose = purposes.GetValueOrDefault(module.Id, string.Empty)
        }).ToList();

        var nodes = result.Nodes.Select(node => node with
        {
            ModuleId = IsExternal(node.Kind) ? "@external" :
                rootsByFile.GetValueOrDefault(node.Evidence.Path.Replace('\\', '/'), ".")
        }).ToList();
        if (nodes.Any(node => node.ModuleId == "@external"))
            modules.Add(new RepoDashboardModuleModel("@external", "External systems", "@external", 0, true));
        return result with { Nodes = nodes, Modules = modules };
    }

    public static bool IsManifest(string path)
    {
        var name = path.Split('/')[^1];
        return ManifestNames.Contains(name) || name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ||
               name.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase) ||
               name.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase);
    }

    private static string DirectoryOf(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash < 0 ? "." : path[..slash];
    }

    private static string FindRoot(string path, IReadOnlyList<string> manifests)
    {
        var match = manifests.Where(root => root == "." ||
                                            path.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(root => root.Length).FirstOrDefault();
        if (match is not null && match != ".") return match;
        var segments = path.Split('/');
        if (segments.Length < 2) return ".";
        if (segments.Length >= 3 && new[] { "src", "lib", "app", "apps", "packages", "services", "tests" }
                .Contains(segments[0], StringComparer.OrdinalIgnoreCase))
            return segments[0] + "/" + segments[1];
        return segments[0];
    }

    private static bool IsExternal(string kind) =>
        new[] { "external", "sink", "database", "data store", "filesystem", "file system",
            "process boundary", "outbound process" }
            .Any(term => kind.Contains(term, StringComparison.OrdinalIgnoreCase));

    private static string RepositoryName(string path) =>
        Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } name ? name : "Repository";
}
