namespace GrimmDiff.Logic.Abstracts.Models;

public sealed record RepoDashboardFileModel(string Path, string Content)
{
    public string ModuleId { get; init; } = string.Empty;
}
