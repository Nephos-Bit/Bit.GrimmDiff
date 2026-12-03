using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Logic.Abstracts.Ports;

public interface IRepoDashboardProviderPort
{
    Task<RepoDashboardResultModel> AnalyzeAsync(RepoDashboardInventoryModel inventory, string language,
        CancellationToken cancellationToken = default);
}
