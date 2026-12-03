using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Logic.Abstracts.Ports;

public interface IRepoDashboardInventoryPort
{
    Task<RepoDashboardInventoryModel> ReadAsync(string repositoryPath, CancellationToken cancellationToken = default);
}
