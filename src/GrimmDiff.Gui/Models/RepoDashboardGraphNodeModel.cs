using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Gui.Models;

public sealed record RepoDashboardGraphNodeModel(RepoDashboardNodeModel Node, double X, double Y,
    bool IsModule = false, bool IsSelected = false)
{
    public string Label => Node.Label;
    public string Kind => Node.Kind;
    public bool IsGroup => Node.Id.StartsWith("group:", StringComparison.Ordinal);
    public string Evidence => IsModule ? Node.ModuleId : IsGroup ? Node.Evidence.Path :
        $"{Node.Evidence.Path}:{Node.Evidence.Line}";
    public string Tooltip => $"{Label}\n{Evidence}";
}
