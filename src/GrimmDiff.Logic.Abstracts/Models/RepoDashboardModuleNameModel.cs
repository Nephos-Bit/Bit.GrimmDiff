namespace GrimmDiff.Logic.Abstracts.Models;

public sealed record RepoDashboardModuleNameModel(string ModuleId, string Name)
{
    public string Purpose { get; init; } = string.Empty;
}
