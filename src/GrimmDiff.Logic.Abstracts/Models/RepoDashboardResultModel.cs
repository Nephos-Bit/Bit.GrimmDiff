namespace GrimmDiff.Logic.Abstracts.Models;

public sealed record RepoDashboardResultModel(string SnapshotId, DateTimeOffset ScannedAt,
    string CurrentArchitecture, string RecommendedArchitecture,
    IReadOnlyList<RepoDashboardNodeModel> Nodes, IReadOnlyList<RepoDashboardEdgeModel> Edges,
    IReadOnlyList<RepoDashboardInsightModel> Insights, int CandidateFiles, int AnalyzedFiles,
    IReadOnlyList<string> Exclusions, string? Diagnostic)
{
    public IReadOnlyList<RepoDashboardModuleModel> Modules { get; init; } = [];
    public IReadOnlyList<RepoDashboardModuleNameModel> ModuleNames { get; init; } = [];
    public IReadOnlyList<RepoDashboardGroupModel> Groups { get; init; } = [];
    public IReadOnlyList<string> FilePaths { get; init; } = [];
    public IReadOnlyList<string> EligibleFilePaths { get; init; } = [];
    public IReadOnlyList<string> AnalyzedFilePaths { get; init; } = [];
}
