namespace GrimmDiff.Logic.Abstracts.Models;

public sealed record RepoDashboardInsightModel(string Kind, string Title, string Detail, string Impact,
    RepoDashboardEvidenceModel Evidence)
{
    public string? SourceNodeId { get; init; }
    public string? TargetNodeId { get; init; }
}
