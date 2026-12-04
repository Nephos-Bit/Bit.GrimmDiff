using System.Security.Cryptography;
using System.Text;
using GrimmDiff.Data.Services;
using GrimmDiff.Logic.Abstracts.Models;
using GrimmDiff.Logic.Abstracts.Policies;
using GrimmDiff.Logic.Abstracts.Ports;

namespace GrimmDiff.Data.Adapters.Git;

public sealed class GitCliRepoDashboardInventoryAdapter : IRepoDashboardInventoryPort
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public async Task<RepoDashboardInventoryModel> ReadAsync(string repositoryPath,
        CancellationToken cancellationToken = default)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repositoryPath));
        var rootPrefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        var listing = await GitCliProcessRunner.RunAsync(root,
            ["-c", "core.quotePath=false", "ls-files", "--cached", "--others", "--exclude-standard", "-z"],
            cancellationToken);
        if (!listing.IsSuccess) throw new InvalidOperationException(listing.ErrorMessage);

        var paths = listing.StandardOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(path => Priority(path))
            .ThenBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
        var files = new List<RepoDashboardFileModel>();
        var exclusions = new List<string>();
        var total = 0;
        foreach (var relative in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (RepoDashboardStructurePolicy.IsTestPath(relative))
            {
                exclusions.Add($"{relative}: test-only path");
                continue;
            }
            if (RepoDashboardSafetyPolicy.IsProtected(relative))
            {
                exclusions.Add($"{relative}: protected or generated path");
                continue;
            }
            try
            {
                var full = Path.GetFullPath(Path.Combine(root, relative));
                if (!full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) ||
                    !File.Exists(full) || HasReparsePoint(root, full))
                {
                    exclusions.Add($"{relative}: unavailable or unsafe path");
                    continue;
                }
                var info = new FileInfo(full);
                if (info.Length > RepoDashboardSafetyPolicy.MaximumFileCharacters * 4L)
                {
                    exclusions.Add($"{relative}: file size limit");
                    continue;
                }
                if (total >= RepoDashboardSafetyPolicy.MaximumTotalCharacters)
                {
                    exclusions.Add($"{relative}: transfer limit");
                    continue;
                }
                var bytes = await File.ReadAllBytesAsync(full, cancellationToken);
                if (bytes.Contains((byte)0))
                {
                    exclusions.Add($"{relative}: binary file");
                    continue;
                }
                var content = StrictUtf8.GetString(bytes);
                if (RepoDashboardSafetyPolicy.ContainsCredential(content))
                {
                    exclusions.Add($"{relative}: possible credential content");
                    continue;
                }
                if (content.Count(character => character == '\n') + 1 > RepoDashboardSafetyPolicy.MaximumFileLines)
                {
                    exclusions.Add($"{relative}: line count limit");
                    continue;
                }
                if (content.Length > RepoDashboardSafetyPolicy.MaximumFileCharacters ||
                    total + content.Length > RepoDashboardSafetyPolicy.MaximumTotalCharacters)
                {
                    exclusions.Add($"{relative}: transfer limit");
                    continue;
                }
                files.Add(new RepoDashboardFileModel(relative.Replace('\\', '/'), content));
                total += content.Length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DecoderFallbackException or
                                       ArgumentException or NotSupportedException)
            {
                exclusions.Add($"{relative}: unreadable text file");
            }
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in files)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(file.Path + "\0"));
            hash.AppendData(Encoding.UTF8.GetBytes(file.Content));
        }
        return new RepoDashboardInventoryModel(root, Convert.ToHexString(hash.GetHashAndReset()),
            paths.Length, files, exclusions) { FilePaths = paths.Select(path => path.Replace('\\', '/')).ToArray() };
    }

    private static int Priority(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        return extension is ".csproj" or ".sln" or ".json" or ".yaml" or ".yml" or ".toml" ? 0 :
            extension is ".cs" or ".ts" or ".tsx" or ".js" or ".jsx" or ".py" or ".java" or ".go" or ".rs" ? 1 : 2;
    }

    private static bool HasReparsePoint(string root, string full)
    {
        var current = Path.GetDirectoryName(full);
        while (current is not null && current.Length >= root.Length)
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return true;
            if (current.Equals(root, StringComparison.OrdinalIgnoreCase)) break;
            current = Path.GetDirectoryName(current);
        }
        return (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0;
    }
}
