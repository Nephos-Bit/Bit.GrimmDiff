using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Logic.Abstracts.Ports;

public interface IRepoDashboardGroupNamingPort
{
    Task<IReadOnlyList<RepoDashboardGroupSuggestionModel>> SuggestAsync(
        RepoDashboardResultModel result, IReadOnlyList<RepoDashboardGroupModel> localGroups,
        string language, CancellationToken cancellationToken = default);
}
