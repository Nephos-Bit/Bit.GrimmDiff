using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Gui.Models;

public sealed record RepoDashboardGraphEdgeModel(RepoDashboardEdgeModel Edge, string SourceLabel, string TargetLabel,
    double X1, double Y1, double X2, double Y2)
{
    public bool IsHighlighted { get; init; }
    public string Endpoints => $"{SourceLabel} → {TargetLabel}";
    public string Evidence => $"{Edge.Evidence.Path}:{Edge.Evidence.Line}";
    public string Description => $"{SourceLabel} → {TargetLabel} · {Edge.Label} · {Edge.Evidence.Path}:{Edge.Evidence.Line}";
    public string Geometry => X2 <= X1
        ? FormattableString.Invariant($"M {X1},{Y1} L {X1 + 40},{Y1} L {X1 + 40},{Y2} L {X2},{Y2}")
        : FormattableString.Invariant($"M {X1},{Y1} L {X2},{Y2}");
    public string ArrowGeometry
    {
        get
        {
            var dx = X2 <= X1 ? -1 : X2 - X1;
            var dy = X2 <= X1 ? 0 : Y2 - Y1;
            var length = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
            var ux = dx / length;
            var uy = dy / length;
            var backX = X2 - ux * 14;
            var backY = Y2 - uy * 14;
            return FormattableString.Invariant(
                $"M {X2},{Y2} L {backX - uy * 6},{backY + ux * 6} L {backX + uy * 6},{backY - ux * 6} Z");
        }
    }
}
