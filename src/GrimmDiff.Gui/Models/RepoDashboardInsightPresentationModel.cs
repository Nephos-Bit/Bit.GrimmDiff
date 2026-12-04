using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Gui.Models;

public sealed record RepoDashboardInsightPresentationModel(RepoDashboardInsightModel Insight,
    IReadOnlyList<RepoDashboardInsightModuleLinkModel> ModuleLinks)
{
    public string Title => Insight.Title;
    public string Detail => Insight.Detail;
    public string Impact => Insight.Impact;
    public RepoDashboardEvidenceModel Evidence => Insight.Evidence;
    public string OriginSummary { get; init; } = string.Empty;
}
