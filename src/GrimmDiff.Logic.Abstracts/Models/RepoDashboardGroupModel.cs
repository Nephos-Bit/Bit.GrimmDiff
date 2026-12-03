namespace GrimmDiff.Logic.Abstracts.Models;

public sealed record RepoDashboardGroupModel(string Id, string ModuleId, string? ParentId,
    string Label, string Area, IReadOnlyList<string> NodeIds);
