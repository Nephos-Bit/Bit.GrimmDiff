namespace GrimmDiff.Logic.Abstracts.Models;

public sealed record RepoDashboardModuleModel(string Id, string Label, string RootPath, int FileCount,
    bool IsExternal = false)
{
    public bool IsManifestBased { get; init; }
    public string Purpose { get; init; } = string.Empty;
}
