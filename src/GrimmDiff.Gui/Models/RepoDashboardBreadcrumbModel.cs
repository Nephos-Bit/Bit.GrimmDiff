namespace GrimmDiff.Gui.Models;

public sealed record RepoDashboardBreadcrumbModel(string Label, int Level, bool IsCurrent)
{
    public bool IsFirst => Level == 0;
    public string Tooltip { get; init; } = Label;
}
