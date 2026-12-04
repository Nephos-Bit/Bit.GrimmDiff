namespace GrimmDiff.Gui.Models;

public sealed record RepoDashboardFileSearchItemModel(string Path, string? ModuleId, string Status,
    int ComponentCount)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public string Description => $"{Path} · {Status}";
}
