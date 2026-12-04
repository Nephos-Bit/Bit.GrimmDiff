namespace GrimmDiff.Logic.Abstracts.Models;

public sealed record RepoDashboardInventoryModel(string RepositoryPath, string SnapshotId,
    int CandidateFiles, IReadOnlyList<RepoDashboardFileModel> Files, IReadOnlyList<string> Exclusions)
{
    public int TransferCharacters => Files.Sum(file => file.Content.Length);
    public IReadOnlyList<RepoDashboardModuleModel> Modules { get; init; } = [];
    public IReadOnlyList<string> FilePaths { get; init; } = [];
}
