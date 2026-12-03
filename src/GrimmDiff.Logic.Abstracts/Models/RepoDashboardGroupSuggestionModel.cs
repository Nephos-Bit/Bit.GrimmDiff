namespace GrimmDiff.Logic.Abstracts.Models;

public sealed record RepoDashboardGroupSuggestionModel(string ModuleId, string Name,
    IReadOnlyList<string> NodeIds);
