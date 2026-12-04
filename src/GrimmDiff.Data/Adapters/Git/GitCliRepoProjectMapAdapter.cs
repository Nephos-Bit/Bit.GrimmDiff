using GrimmDiff.Data.Services;
using GrimmDiff.Logic.Abstracts.Models;
using GrimmDiff.Logic.Abstracts.Ports;

namespace GrimmDiff.Data.Adapters.Git;

public sealed class GitCliRepoProjectMapAdapter : IRepoProjectMapPort
{
    public async Task<RepoProjectPathsModel> ReadAsync(string repositoryPath, string? commitId,
        CancellationToken cancellationToken = default)
    {
        async Task<string[]> RunAsync(params string[] args)
        {
            var result = await GitCliProcessRunner.RunAsync(repositoryPath, args, cancellationToken);
            if (!result.IsSuccess) throw new InvalidOperationException(result.ErrorMessage);
            return result.StandardOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Select(path => path.Replace('\\', '/')).ToArray();
        }

        var paths = await RunAsync("-c", "core.quotePath=false", "ls-files", "--cached", "--others",
            "--exclude-standard", "-z");
        string[] changed;
        if (string.IsNullOrWhiteSpace(commitId))
        {
            var staged = await RunAsync("-c", "core.quotePath=false", "diff", "--cached", "--name-only",
                "-z", "--no-ext-diff", "--no-textconv");
            var working = await RunAsync("-c", "core.quotePath=false", "diff", "--name-only", "-z",
                "--no-ext-diff", "--no-textconv");
            var untracked = await RunAsync("-c", "core.quotePath=false", "ls-files", "--others",
                "--exclude-standard", "-z");
            changed = [.. staged, .. working, .. untracked];
        }
        else
        {
            changed = await RunAsync("-c", "core.quotePath=false", "show", "--format=", "--name-only",
                "-z", "--no-ext-diff", "--no-textconv", commitId);
        }

        var root = Path.GetFullPath(repositoryPath);
        return new RepoProjectPathsModel(paths.Where(path => File.Exists(Path.Combine(root, path)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray(),
            changed.Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray());
    }
}
