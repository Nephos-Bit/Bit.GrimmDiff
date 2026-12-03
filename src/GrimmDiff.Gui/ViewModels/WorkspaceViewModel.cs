namespace GrimmDiff.Gui.ViewModels;

public sealed class WorkspaceViewModel : ObservableViewModel
{
    public WorkspaceViewModel(RepositoryWorkspaceViewModel repository, AnalysisWorkspaceViewModel analysis,
        DiffDocumentViewModel diff, RepoDashboardViewModel dashboard, WorkspaceStatusViewModel status)
    {
        Repository = repository;
        Analysis = analysis;
        Diff = diff;
        Dashboard = dashboard;
        Status = status;
        repository.ContextChanged += () => analysis.LoadAsync();
        repository.RefreshScheduled += analysis.Cancel;
    }

    public RepositoryWorkspaceViewModel Repository { get; }
    public AnalysisWorkspaceViewModel Analysis { get; }
    public DiffDocumentViewModel Diff { get; }
    public RepoDashboardViewModel Dashboard { get; }
    public WorkspaceStatusViewModel Status { get; }
    private bool _isDashboardActive;
    public bool IsDashboardActive { get => _isDashboardActive; set => Set(ref _isDashboardActive, value); }
}
