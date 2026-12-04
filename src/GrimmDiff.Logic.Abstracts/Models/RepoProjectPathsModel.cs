namespace GrimmDiff.Logic.Abstracts.Models;

public sealed record RepoProjectPathsModel(IReadOnlyList<string> Paths, IReadOnlyList<string> ChangedPaths);
