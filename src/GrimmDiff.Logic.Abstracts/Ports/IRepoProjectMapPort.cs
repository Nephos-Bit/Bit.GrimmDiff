using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Logic.Abstracts.Ports;

public interface IRepoProjectMapPort
{
    Task<RepoProjectPathsModel> ReadAsync(string repositoryPath, string? commitId,
        CancellationToken cancellationToken = default);
}
