using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Logic.Abstracts.Ports;

public interface IRepoSourceReaderPort
{
    Task<RepoSourcePreviewModel> ReadAsync(string repositoryPath, string relativePath, int line,
        CancellationToken cancellationToken = default);
}
