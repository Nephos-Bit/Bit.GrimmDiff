using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Gui.Models;

public sealed record RepoProjectTraceItemModel(string Label, RepoDashboardEvidenceModel Evidence,
    IReadOnlyList<RepoProjectTraceItemModel> Children);
