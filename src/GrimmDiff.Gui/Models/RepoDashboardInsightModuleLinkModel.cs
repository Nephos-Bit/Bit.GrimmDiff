using GrimmDiff.Logic.Abstracts.Models;

namespace GrimmDiff.Gui.Models;

public sealed record RepoDashboardInsightModuleLinkModel(string Role, string ModuleId, string ModuleLabel,
    string ActionLabel, RepoDashboardEvidenceModel Evidence)
{
    public string Label => $"{Role}: {ModuleLabel}";
    public string Tooltip => $"{Evidence.Path}:{Evidence.Line}";
}
