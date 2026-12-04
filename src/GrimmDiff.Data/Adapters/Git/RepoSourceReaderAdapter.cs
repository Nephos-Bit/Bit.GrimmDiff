using System.Text;
using GrimmDiff.Logic.Abstracts.Models;
using GrimmDiff.Logic.Abstracts.Policies;
using GrimmDiff.Logic.Abstracts.Ports;

namespace GrimmDiff.Data.Adapters.Git;

public sealed class RepoSourceReaderAdapter : IRepoSourceReaderPort
{
    private const long MaximumFullBytes = 2 * 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public async Task<RepoSourcePreviewModel> ReadAsync(string repositoryPath, string relativePath, int line,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath) ||
            RepoDashboardSafetyPolicy.IsProtected(relativePath))
            throw new InvalidOperationException("This file cannot be previewed.");
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repositoryPath));
        var path = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The file is outside the repository.");
        var current = path;
        while (!current.Equals(root, StringComparison.OrdinalIgnoreCase))
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Linked paths cannot be previewed.");
            current = Path.GetDirectoryName(current) ?? root;
        }
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("The file no longer exists.", relativePath);
        await using var stream = File.OpenRead(path);
        if (stream.Length <= MaximumFullBytes)
        {
            using var reader = new StreamReader(stream, StrictUtf8, false);
            var text = await reader.ReadToEndAsync(cancellationToken);
            if (text.Contains('\0')) throw new InvalidOperationException("Binary files cannot be previewed.");
            return new RepoSourcePreviewModel(relativePath, text, 1, Math.Max(1, line), false);
        }
        using (var reader = new StreamReader(stream, StrictUtf8, false))
        {
            var first = Math.Max(1, line - 50);
            var last = Math.Max(first + 99, line + 50);
            var lines = new List<string>();
            var number = 0;
            while (number < last)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var text = await reader.ReadLineAsync(cancellationToken);
                if (text is null) break;
                number++;
                if (number >= first)
                {
                    if (text?.Contains('\0') == true)
                        throw new InvalidOperationException("Binary files cannot be previewed.");
                    lines.Add($"{number,6}  {text}");
                }
            }
            return new RepoSourcePreviewModel(relativePath, string.Join(Environment.NewLine, lines), first,
                Math.Max(first, line), true);
        }
    }
}
