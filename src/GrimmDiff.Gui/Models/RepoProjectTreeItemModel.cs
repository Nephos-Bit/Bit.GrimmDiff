namespace GrimmDiff.Gui.Models;

public sealed class RepoProjectTreeItemModel(string name, string path, bool isFile)
{
    public string Name { get; } = name;
    public string Path { get; } = path;
    public bool IsFile { get; } = isFile;
    public bool IsChanged { get; set; }
    public bool IsModule { get; set; }
    public bool IsExpanded { get; set; }
    public bool IsSelected { get; set; }
    public string ModuleSuffix { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string DisplayName => (IsChanged ? "● " : string.Empty) + Name;
    public List<RepoProjectTreeItemModel> Children { get; } = [];
}
