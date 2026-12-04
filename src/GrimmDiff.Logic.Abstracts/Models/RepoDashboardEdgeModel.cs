namespace GrimmDiff.Logic.Abstracts.Models;

public sealed record RepoDashboardEdgeModel(string SourceId, string TargetId, string Label,
    RepoDashboardEvidenceModel Evidence)
{
    public string RelationKind { get; init; } = string.Empty;
}
