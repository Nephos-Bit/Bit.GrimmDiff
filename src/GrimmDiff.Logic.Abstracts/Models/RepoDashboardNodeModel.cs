namespace GrimmDiff.Logic.Abstracts.Models;

public sealed record RepoDashboardNodeModel(string Id, string Label, string Kind,
    RepoDashboardEvidenceModel Evidence)
{
    public string ModuleId { get; init; } = string.Empty;
    public string Purpose { get; init; } = string.Empty;
}
