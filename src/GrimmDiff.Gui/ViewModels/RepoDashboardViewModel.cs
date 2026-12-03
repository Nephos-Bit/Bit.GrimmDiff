using System.IO;
using System.Windows;
using GrimmDiff.Gui.Commands;
using GrimmDiff.Gui.Models;
using GrimmDiff.Gui.Services;
using GrimmDiff.Logic.Abstracts.Models;
using GrimmDiff.Logic.Abstracts.Policies;
using GrimmDiff.Logic.UseCases;

namespace GrimmDiff.Gui.ViewModels;

public sealed class RepoDashboardViewModel : ObservableViewModel, IDisposable
{
    private readonly RepositoryWorkspaceViewModel _repository;
    private readonly RepoDashboardService _service;
    private readonly AiConsentService _consent;
    private readonly RepoDashboardCacheService _cache;
    private readonly PreferencesStateService _preferences;
    private CancellationTokenSource? _cancellation;
    private RepoDashboardResultModel? _result;
    private RepoDashboardGraphEdgeModel? _selectedEdge;
    private bool _isRunning, _isStale;
    private string _message = string.Empty;
    private string _selectedDetail = string.Empty;
    private string? _selectedModuleId;
    private string? _openedModuleId;
    private string? _selectedGroupId;
    private readonly List<string> _openedGroupIds = [];
    private IReadOnlyList<RepoDashboardGroupModel> _groups = [];
    private string? _selectedNodeId;
    private long _changeVersion;
    private long _repositoryVersion;
    private double _zoom = 1;
    private double _viewportWidth, _viewportHeight;
    private bool _manualZoom;
    private GridLength _sidePanelWidth = new(420);

    public RepoDashboardViewModel(RepositoryWorkspaceViewModel repository, RepoDashboardService service,
        AiConsentService consent, PreferencesStateService preferences, RepoDashboardCacheService cache)
    {
        _repository = repository;
        _service = service;
        _consent = consent;
        _preferences = preferences;
        _cache = cache;
        ScanCommand = new AsyncCommand(ScanAsync, () => repository.HasRepository && !IsRunning);
        CancelCommand = new AsyncCommand(() => { _cancellation?.Cancel(); return Task.CompletedTask; }, () => IsRunning);
        ZoomInCommand = new DelegateCommand<object>(_ => AdjustZoom(1.25));
        ZoomOutCommand = new DelegateCommand<object>(_ => AdjustZoom(0.8));
        SelectNodeCommand = new DelegateCommand<RepoDashboardGraphNodeModel>(SelectGraphNode);
        SelectFlowCommand = new DelegateCommand<RepoDashboardGraphEdgeModel>(flow => SelectedEdge = flow);
        OpenSelectedModuleCommand = new DelegateCommand<object>(_ => OpenSelectedModule());
        NavigateBreadcrumbCommand = new DelegateCommand<RepoDashboardBreadcrumbModel>(NavigateBreadcrumb);
        NavigateToInsightModuleCommand = new DelegateCommand<RepoDashboardInsightModuleLinkModel>(NavigateToInsightModule);
        repository.PropertyChanged += OnRepositoryChanged;
        repository.RefreshScheduled += MarkStale;
        preferences.PropertyChanged += OnPreferencesChanged;
        UpdateBreadcrumbs();
    }

    public AsyncCommand ScanCommand { get; }
    public AsyncCommand CancelCommand { get; }
    public DelegateCommand<object> ZoomInCommand { get; }
    public DelegateCommand<object> ZoomOutCommand { get; }
    public DelegateCommand<RepoDashboardGraphNodeModel> SelectNodeCommand { get; }
    public DelegateCommand<RepoDashboardGraphEdgeModel> SelectFlowCommand { get; }
    public DelegateCommand<object> OpenSelectedModuleCommand { get; }
    public DelegateCommand<RepoDashboardBreadcrumbModel> NavigateBreadcrumbCommand { get; }
    public DelegateCommand<RepoDashboardInsightModuleLinkModel> NavigateToInsightModuleCommand { get; }
    public event Action<RepoDashboardGraphNodeModel>? GraphNodeFocusRequested;
    public BulkObservableCollectionModel<RepoDashboardBreadcrumbModel> Breadcrumbs { get; } = [];
    public BulkObservableCollectionModel<RepoDashboardGraphNodeModel> GraphNodes { get; } = [];
    public BulkObservableCollectionModel<RepoDashboardGraphEdgeModel> GraphEdges { get; } = [];
    public BulkObservableCollectionModel<RepoDashboardGraphEdgeModel> VisibleFlows { get; } = [];
    public BulkObservableCollectionModel<RepoDashboardInsightPresentationModel> Leaks { get; } = [];
    public BulkObservableCollectionModel<RepoDashboardInsightPresentationModel> Performance { get; } = [];
    public BulkObservableCollectionModel<RepoDashboardInsightPresentationModel> Recommendations { get; } = [];
    public BulkObservableCollectionModel<string> Exclusions { get; } = [];
    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!Set(ref _isRunning, value)) return;
            ScanCommand.RaiseCanExecuteChanged();
            CancelCommand.RaiseCanExecuteChanged();
        }
    }
    public bool IsStale
    {
        get => _isStale;
        private set { if (Set(ref _isStale, value)) OnPropertyChanged(nameof(Coverage)); }
    }
    public string Message { get => _message; private set => Set(ref _message, value); }
    public string SelectedDetail { get => _selectedDetail; private set => Set(ref _selectedDetail, value); }
    public string Title => L("REPOSITORY-DASHBOARD", "REPOSITORY DASHBOARD");
    public string CurrentArchitecture => string.IsNullOrWhiteSpace(_result?.CurrentArchitecture)
        ? L("Keine belegte KI-Auswertung verfügbar.", "No source-backed AI assessment available.")
        : _result.CurrentArchitecture;
    public string RecommendedArchitecture => string.IsNullOrWhiteSpace(_result?.RecommendedArchitecture)
        ? L("Keine belegte Empfehlung verfügbar.", "No source-backed recommendation available.")
        : _result.RecommendedArchitecture;
    public string Coverage => _result is null ? L("Noch kein Scan.", "No scan yet.") :
        $"{_result.AnalyzedFiles}/{_result.CandidateFiles} {L("Dateien analysiert", "files analyzed")} · " +
        $"{_result.Exclusions.Count} {L("ausgeschlossen", "excluded")} · " +
        $"{_result.ScannedAt.ToLocalTime():g}" + (IsStale ? $" · {L("Veraltet", "Stale")}" : string.Empty);
    public string ScanLabel => L("Dashboard analysieren", "Analyze dashboard");
    public string CancelLabel => L("Abbrechen", "Cancel");
    public string CurrentLabel => L("ERKANNTE ARCHITEKTUR", "CURRENT ARCHITECTURE");
    public string RecommendedLabel => L("EMPFOHLENE ARCHITEKTUR", "RECOMMENDED ARCHITECTURE");
    public string LeaksLabel => L("MÖGLICHE DATENLECKS", "POSSIBLE DATA LEAKS");
    public string PerformanceLabel => L("PERFORMANCE-VERDACHT", "PERFORMANCE SUSPICIONS");
    public string RecommendationsLabel => L("EMPFEHLUNGEN", "RECOMMENDATIONS");
    public string FlowsLabel => L("DATENFLÜSSE", "DATA FLOWS");
    public string FlowDetailLabel => L("DATENFLUSS IM DETAIL", "DATA FLOW DETAIL");
    public string FlowDetail => SelectedEdge is null
        ? L("Einen Datenfluss auswählen.", "Select a data flow.")
        : $"{L("Quelle", "Source")}: {SelectedEdge.SourceLabel}\n" +
          $"{L("Ziel", "Target")}: {SelectedEdge.TargetLabel}\n" +
          $"{L("Beziehung", "Relation")}: {SelectedEdge.Edge.Label}\n" +
          $"{L("Beleg", "Evidence")}: {SelectedEdge.Edge.Evidence.Path}:{SelectedEdge.Edge.Evidence.Line}";
    public string ExclusionsLabel => L("AUSGESCHLOSSENE DATEIEN", "EXCLUDED FILES");
    public string ZoomInLabel => L("Graph vergrößern", "Zoom graph in");
    public string ZoomOutLabel => L("Graph verkleinern", "Zoom graph out");
    public string BreadcrumbsLabel => L("Modulpfad", "Module path");
    public string OpenModuleLabel => IsModuleOpen ? L("Bereich öffnen", "Open area") :
        L("Modul öffnen", "Open module");
    public string FlowStatus => _result is null ? string.Empty : VisibleFlows.Count > 0
        ? $"{VisibleFlows.Count} {L("Datenflüsse zur Auswahl", "data flows available")}" :
        IsModuleOpen && GraphNodes.Count == 0 ? L("Keine analysierten Komponenten in diesem Modul.",
            "No analyzed components in this module.") :
        IsModuleOpen && (_selectedNodeId is not null || _selectedGroupId is not null) ?
            L("Keine belegten Datenflüsse für diese Auswahl.", "No source-backed data flows for this selection.") :
        IsModuleOpen ? L("Bereich oder Komponente wählen, um Datenflüsse zu sehen.",
            "Select an area or component to see its data flows.") :
        _selectedModuleId is not null ? L("Keine belegten Datenflüsse für dieses Modul.",
            "No source-backed data flows for this module.") :
        L("Modul wählen, um seine Datenflüsse zu sehen.", "Select a module to see its data flows.");
    public bool IsModuleOpen => _openedModuleId is not null;
    public bool CanOpenSelectedModule => IsModuleOpen ? _selectedGroupId is not null :
        _selectedModuleId is not null;
    public Visibility MascotVisibility => _preferences.MascotsEnabled ? Visibility.Visible : Visibility.Collapsed;
    public string SelectedMascotId => _preferences.MascotId;
    public string ScanAvailability => _repository.HasRepository
        ? ScanLabel : L("Zuerst ein Repository öffnen.", "Open a repository first.");
    public double Zoom { get => _zoom; set => Set(ref _zoom, value); }
    public double GraphWidth { get; private set; } = 800;
    public double GraphHeight { get; private set; } = 400;
    public GridLength SidePanelWidth { get => _sidePanelWidth; set => Set(ref _sidePanelWidth, value); }
    public void UpdateGraphViewport(double width, double height)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0) return;
        _viewportWidth = width;
        _viewportHeight = height;
        FitGraphLevel();
    }
    public RepoDashboardGraphEdgeModel? SelectedEdge
    {
        get => _selectedEdge;
        set
        {
            if (Set(ref _selectedEdge, value)) OnPropertyChanged(nameof(FlowDetail));
        }
    }

    private async Task ScanAsync()
    {
        var path = _repository.RepositoryPath;
        var version = Interlocked.Read(ref _changeVersion);
        _cancellation = new CancellationTokenSource();
        var token = _cancellation.Token;
        IsRunning = true;
        Message = L("Dateien werden geprüft ...", "Preparing repository files ...");
        try
        {
            var prepared = await Task.Run(() => _service.PrepareAsync(path, token), token);
            if (path != _repository.RepositoryPath) return;
            if (prepared.Files.Count > 0 && !_consent.ApproveDashboard(prepared))
            {
                Message = L("Dashboard-KI nicht freigegeben.", "Dashboard AI was not approved.");
                return;
            }
            Message = L("Codex analysiert das Repository ...", "Codex is analyzing the repository ...");
            var language = _preferences.Language == "Deutsch" ? "de" : "en";
            var result = await Task.Run(() => _service.AnalyzeAsync(prepared, language, token), token);
            if (path != _repository.RepositoryPath) return;
            _result = result;
            IsStale = Interlocked.Read(ref _changeVersion) != version;
            Show(result);
            Message = result.Diagnostic ?? L("Dashboard-Analyse abgeschlossen.", "Dashboard analysis complete.");
            try
            {
                await _cache.SaveAsync(path, result);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                       InvalidOperationException or NotSupportedException)
            {
                Message += " " + L("Der Dashboard-Stand konnte nicht gespeichert werden.",
                    "The dashboard result could not be saved.");
            }
        }
        catch (OperationCanceledException)
        {
            if (path == _repository.RepositoryPath) Message = L("Analyse abgebrochen.", "Analysis cancelled.");
        }
        catch (Exception ex)
        {
            if (path == _repository.RepositoryPath) Message = ex.Message;
        }
        finally
        {
            IsRunning = false;
            _cancellation?.Dispose();
            _cancellation = null;
        }
    }

    private void Show(RepoDashboardResultModel result)
    {
        SelectedEdge = null;
        SelectedDetail = string.Empty;
        _selectedModuleId = null;
        _openedModuleId = null;
        _selectedNodeId = null;
        _selectedGroupId = null;
        _openedGroupIds.Clear();
        _groups = result.Groups.Count > 0 ? result.Groups : RepoDashboardGroupingPolicy.Build(
            result.Modules, result.Nodes, result.Edges, _preferences.Language == "Deutsch" ? "de" : "en");
        _manualZoom = false;
        RebuildGraph();
        RefreshInsights();
        Exclusions.ReplaceAll(result.Exclusions.Select(LocalizeExclusion));
        OnPropertyChanged(nameof(CurrentArchitecture));
        OnPropertyChanged(nameof(RecommendedArchitecture));
        OnPropertyChanged(nameof(Coverage));
        OnPropertyChanged(nameof(ScanAvailability));
    }

    private void SelectGraphNode(RepoDashboardGraphNodeModel selected)
    {
        if (_result is null) return;
        if (IsModuleOpen)
        {
            if (selected.IsGroup)
            {
                _selectedGroupId = selected.Node.Id["group:".Length..];
                _selectedNodeId = null;
                SelectedDetail = $"{selected.Label} · {selected.Kind}\n{selected.Evidence}";
            }
            else
            {
                _selectedGroupId = null;
                _selectedNodeId = selected.Node.Id;
                SelectedDetail = $"{selected.Label} · {selected.Kind}\n{selected.Evidence}";
            }
        }
        else
        {
            _selectedModuleId = selected.Node.ModuleId;
            var module = _result.Modules.FirstOrDefault(item => item.Id == _selectedModuleId);
            if (module is null) return;
            SelectedDetail = $"{ModuleLabel(module)}\n{module.FileCount} {L("Dateien", "files")}\n" +
                             (module.IsExternal ? L("Externe Systeme", "External systems") :
                                 module.IsManifestBased ? L("Projekt- oder Paketgrenze", "Project or package boundary") :
                                     L("Aus Ordnerstruktur abgeleitet", "Inferred from directory structure"));
        }
        RebuildGraph();
    }

    private void RefreshInsights()
    {
        if (_result is null) return;
        var insights = _result.Insights.Select(PresentInsight).ToList();
        Leaks.ReplaceAll(insights.Where(item => item.Insight.Kind == "leak"));
        Performance.ReplaceAll(insights.Where(item => item.Insight.Kind == "performance"));
        Recommendations.ReplaceAll(insights.Where(item => item.Insight.Kind == "recommendation"));
    }

    private RepoDashboardInsightPresentationModel PresentInsight(RepoDashboardInsightModel insight)
    {
        var links = new List<RepoDashboardInsightModuleLinkModel>();
        if (_result is null || insight.Kind is not ("leak" or "performance"))
            return new RepoDashboardInsightPresentationModel(insight, links);
        var nodes = _result.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        RepoDashboardNodeModel? source = insight.SourceNodeId is not null &&
            nodes.TryGetValue(insight.SourceNodeId, out var referenced) ? referenced :
            _result.Nodes.FirstOrDefault(node => string.Equals(node.Evidence.Path, insight.Evidence.Path,
                StringComparison.OrdinalIgnoreCase));
        AddLink(source, L("Quelle", "Source"));
        if (source is null)
        {
            var path = insight.Evidence.Path.Replace('\\', '/');
            var module = _result.Modules.Where(item => !item.IsExternal &&
                (item.RootPath == "." || path.StartsWith(item.RootPath.Replace('\\', '/').TrimEnd('/') + "/",
                    StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(item => item.RootPath.Length).FirstOrDefault();
            if (module is not null)
                links.Add(new RepoDashboardInsightModuleLinkModel(L("Quelle", "Source"), module.Id,
                    ModuleLabel(module), L("Zum Modul", "Go to module"), insight.Evidence));
        }
        if (insight.Kind == "leak" && insight.TargetNodeId is not null &&
            nodes.TryGetValue(insight.TargetNodeId, out var target))
            AddLink(target, L("Ziel", "Target"));
        return new RepoDashboardInsightPresentationModel(insight, links);

        void AddLink(RepoDashboardNodeModel? node, string role)
        {
            if (node is null) return;
            var module = _result.Modules.FirstOrDefault(item => item.Id == node.ModuleId);
            if (module is null) return;
            links.Add(new RepoDashboardInsightModuleLinkModel(role, module.Id, ModuleLabel(module),
                L("Zum Modul", "Go to module"), node.Evidence));
        }
    }

    private void NavigateToInsightModule(RepoDashboardInsightModuleLinkModel link)
    {
        if (_result is null || link is null) return;
        var module = _result.Modules.FirstOrDefault(item => item.Id == link.ModuleId);
        if (module is null) return;
        _openedModuleId = null;
        _openedGroupIds.Clear();
        _selectedGroupId = null;
        _selectedNodeId = null;
        _selectedModuleId = module.Id;
        SelectedDetail = $"{ModuleLabel(module)}\n{module.FileCount} {L("Dateien", "files")}\n" +
                         (module.IsExternal ? L("Externe Systeme", "External systems") :
                             module.IsManifestBased ? L("Projekt- oder Paketgrenze", "Project or package boundary") :
                                 L("Aus Ordnerstruktur abgeleitet", "Inferred from directory structure"));
        RebuildGraph();
        _manualZoom = true;
        Zoom = Math.Max(0.75, Zoom);
        var graphNode = GraphNodes.FirstOrDefault(node => node.Node.ModuleId == module.Id);
        if (graphNode is not null) GraphNodeFocusRequested?.Invoke(graphNode);
    }

    private void OpenSelectedModule()
    {
        if (_result is null) return;
        if (IsModuleOpen)
        {
            if (_selectedGroupId is null) return;
            _openedGroupIds.Add(_selectedGroupId);
            _selectedGroupId = null;
        }
        else
        {
            if (_selectedModuleId is null) return;
            _openedModuleId = _selectedModuleId;
            _openedGroupIds.Clear();
        }
        _selectedNodeId = null;
        _manualZoom = false;
        Zoom = 1;
        SelectedEdge = null;
        SelectedDetail = string.Empty;
        RebuildGraph();
    }

    private void NavigateBreadcrumb(RepoDashboardBreadcrumbModel breadcrumb)
    {
        if (breadcrumb is null || _result is null || breadcrumb.Level < 0 ||
            breadcrumb.Level >= Breadcrumbs.Count - 1 ||
            !ReferenceEquals(Breadcrumbs[breadcrumb.Level], breadcrumb)) return;
        if (breadcrumb.Level == 0)
        {
            _openedModuleId = null;
            _selectedGroupId = null;
            _openedGroupIds.Clear();
        }
        else
        {
            _selectedGroupId = _openedGroupIds[breadcrumb.Level - 1];
            _openedGroupIds.RemoveRange(breadcrumb.Level - 1,
                _openedGroupIds.Count - breadcrumb.Level + 1);
        }
        _selectedNodeId = null;
        _manualZoom = false;
        SelectedEdge = null;
        SelectedDetail = string.Empty;
        RebuildGraph();
    }

    private void UpdateBreadcrumbs()
    {
        var labels = new List<string> { L("MODULE", "MODULES") };
        if (_result is not null && _openedModuleId is not null)
        {
            var module = _result.Modules.FirstOrDefault(item => item.Id == _openedModuleId);
            labels.Add(module is null ? _openedModuleId : ModuleLabel(module));
            labels.AddRange(_openedGroupIds.Select(id =>
                _groups.FirstOrDefault(group => group.Id == id)?.Label ?? id));
        }
        Breadcrumbs.ReplaceAll(labels.Select((label, level) =>
            new RepoDashboardBreadcrumbModel(label, level, level == labels.Count - 1)));
    }

    private void RebuildGraph()
    {
        if (_result is null) return;
        var result = _result;
        var byNodeId = result.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        var moduleNodes = result.Modules.Select(module => new RepoDashboardNodeModel(
            "module:" + module.Id, ModuleLabel(module),
            module.IsExternal ? L("Externe Systeme", "External systems") :
                $"{L("Bereich", "Area")}: {module.RootPath}",
            new RepoDashboardEvidenceModel(module.RootPath, 1)) { ModuleId = module.Id }).ToList();
        var moduleEdges = result.Edges.Where(edge => byNodeId.ContainsKey(edge.SourceId) &&
                                                      byNodeId.ContainsKey(edge.TargetId))
            .GroupBy(edge => (byNodeId[edge.SourceId].ModuleId, byNodeId[edge.TargetId].ModuleId))
            .Where(group => group.Key.Item1 != group.Key.Item2)
            .Select(group => new RepoDashboardEdgeModel("module:" + group.Key.Item1,
                "module:" + group.Key.Item2, $"{group.Count()} {L("Datenflüsse", "data flows")}",
                group.First().Evidence)).ToList();
        var internalEdges = result.Edges.Where(edge => byNodeId.TryGetValue(edge.SourceId, out var source) &&
                                                        byNodeId.TryGetValue(edge.TargetId, out var target) &&
                                                        source.ModuleId == _openedModuleId &&
                                                        target.ModuleId == _openedModuleId).ToList();
        var currentGroupId = _openedGroupIds.Count == 0 ? null : _openedGroupIds[^1];
        var currentGroup = _groups.FirstOrDefault(group => group.Id == currentGroupId);
        var currentIds = currentGroup is null ? result.Nodes.Where(node => node.ModuleId == _openedModuleId)
                .Select(node => node.Id).ToHashSet(StringComparer.Ordinal)
            : currentGroup.NodeIds.ToHashSet(StringComparer.Ordinal);
        var childGroups = _groups.Where(group => group.ModuleId == _openedModuleId &&
                                                 group.ParentId == currentGroupId).ToList();
        var detailNodes = childGroups.Count > 0
            ? childGroups.Select(group => new RepoDashboardNodeModel("group:" + group.Id, group.Label,
                $"{group.NodeIds.Count} {L("Komponenten", "components")} · {group.Area}",
                new RepoDashboardEvidenceModel(group.Area, 1)) { ModuleId = group.ModuleId }).ToList()
            : result.Nodes.Where(node => currentIds.Contains(node.Id)).ToList();
        var ownerById = new Dictionary<string, string>(StringComparer.Ordinal);
        if (childGroups.Count > 0)
            foreach (var group in childGroups)
                foreach (var id in group.NodeIds) ownerById[id] = "group:" + group.Id;
        else
            foreach (var node in detailNodes) ownerById[node.Id] = node.Id;
        var detailEdges = internalEdges.Where(edge => ownerById.ContainsKey(edge.SourceId) &&
                                                      ownerById.ContainsKey(edge.TargetId))
            .GroupBy(edge => (Source: ownerById[edge.SourceId], Target: ownerById[edge.TargetId]))
            .Where(group => group.Key.Source != group.Key.Target)
            .Select(group => childGroups.Count == 0 ? group.First() :
                new RepoDashboardEdgeModel(group.Key.Source, group.Key.Target,
                    $"{group.Count()} {L("Datenflüsse", "data flows")}", group.First().Evidence)).ToList();
        var positioned = IsModuleOpen
            ? RepoDashboardGraphLayout.Arrange(detailNodes, detailEdges,
                _selectedGroupId is null ? _selectedNodeId : "group:" + _selectedGroupId,
                false, 4).ToList()
            : RepoDashboardGraphLayout.Arrange(moduleNodes, moduleEdges,
                _selectedModuleId is null ? null : "module:" + _selectedModuleId, true).ToList();
        var byGraphId = positioned.ToDictionary(node => node.Node.Id, StringComparer.Ordinal);
        GraphNodes.ReplaceAll(positioned);

        IReadOnlyList<RepoDashboardEdgeModel> flows;
        IReadOnlyList<RepoDashboardEdgeModel> drawnEdges;
        if (IsModuleOpen)
        {
            var groupIds = _selectedGroupId is null ? null : _groups.FirstOrDefault(group =>
                group.Id == _selectedGroupId)?.NodeIds.ToHashSet(StringComparer.Ordinal);
            flows = _selectedNodeId is null && groupIds is null ? [] : internalEdges.Where(edge =>
                edge.SourceId == _selectedNodeId || edge.TargetId == _selectedNodeId ||
                groupIds?.Contains(edge.SourceId) == true || groupIds?.Contains(edge.TargetId) == true).ToList();
            drawnEdges = detailEdges;
        }
        else
        {
            flows = _selectedModuleId is null ? [] : result.Edges.Where(edge =>
                byNodeId.TryGetValue(edge.SourceId, out var source) &&
                byNodeId.TryGetValue(edge.TargetId, out var target) &&
                (source.ModuleId == _selectedModuleId || target.ModuleId == _selectedModuleId)).ToList();
            drawnEdges = moduleEdges;
        }
        SelectedEdge = null;
        VisibleFlows.ReplaceAll(flows.Select(edge => new RepoDashboardGraphEdgeModel(edge,
            byNodeId[edge.SourceId].Label, byNodeId[edge.TargetId].Label, 0, 0, 0, 0)));
        GraphEdges.ReplaceAll(drawnEdges.Where(edge => byGraphId.ContainsKey(edge.SourceId) &&
                                               byGraphId.ContainsKey(edge.TargetId))
            .Select(edge =>
            {
                var source = byGraphId[edge.SourceId];
                var target = byGraphId[edge.TargetId];
                return new RepoDashboardGraphEdgeModel(edge, source.Label, target.Label,
                    source.X + 250, source.Y + 35,
                    source.X >= target.X ? target.X + 250 : target.X, target.Y + 35)
                {
                    IsHighlighted = IsModuleOpen
                        ? (_selectedNodeId is not null &&
                           (edge.SourceId == _selectedNodeId || edge.TargetId == _selectedNodeId)) ||
                          (_selectedGroupId is not null &&
                           (edge.SourceId == "group:" + _selectedGroupId ||
                            edge.TargetId == "group:" + _selectedGroupId))
                        : _selectedModuleId is not null &&
                          (source.Node.ModuleId == _selectedModuleId ||
                           target.Node.ModuleId == _selectedModuleId)
                };
            }));
        GraphWidth = Math.Max(320,
            positioned.Count == 0 ? 320 : positioned.Max(node => node.X) + 310);
        GraphHeight = Math.Max(100,
            positioned.Count == 0 ? 100 : positioned.Max(node => node.Y) + 100);
        OnPropertyChanged(nameof(GraphWidth));
        OnPropertyChanged(nameof(GraphHeight));
        FitGraphLevel();
        UpdateBreadcrumbs();
        OnPropertyChanged(nameof(IsModuleOpen));
        OnPropertyChanged(nameof(CanOpenSelectedModule));
        OnPropertyChanged(nameof(FlowStatus));
        OnPropertyChanged(nameof(OpenModuleLabel));
    }

    private string ModuleLabel(RepoDashboardModuleModel module) => module.IsExternal
        ? L("Externe Systeme", "External systems") : module.Label;

    private void AdjustZoom(double factor)
    {
        _manualZoom = true;
        Zoom = Math.Clamp(Zoom * factor, 0.02, 2.4);
    }

    private void FitGraphLevel()
    {
        if (_manualZoom || GraphNodes.Count == 0 ||
            _viewportWidth <= 0 || _viewportHeight <= 0) return;
        var fit = Math.Min(1, Math.Min(Math.Max(1, _viewportWidth - 16) / GraphWidth,
            Math.Max(1, _viewportHeight - 16) / GraphHeight));
        Zoom = IsModuleOpen ? Math.Max(0.7, fit) : fit;
    }

    private void MarkStale()
    {
        Interlocked.Increment(ref _changeVersion);
        if (Application.Current?.Dispatcher.CheckAccess() == false)
        {
            _ = Application.Current.Dispatcher.InvokeAsync(() => { if (_result is not null) IsStale = true; });
            return;
        }
        if (_result is not null) IsStale = true;
    }

    private void OnRepositoryChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RepositoryWorkspaceViewModel.CurrentBranch))
        {
            MarkStale();
            return;
        }
        if (e.PropertyName != nameof(RepositoryWorkspaceViewModel.RepositoryPath)) return;
        Interlocked.Increment(ref _changeVersion);
        var version = Interlocked.Increment(ref _repositoryVersion);
        _cancellation?.Cancel();
        _result = null;
        _selectedModuleId = null;
        _openedModuleId = null;
        _selectedNodeId = null;
        _selectedGroupId = null;
        _openedGroupIds.Clear();
        _groups = [];
        GraphNodes.Clear();
        GraphEdges.Clear();
        VisibleFlows.Clear();
        Leaks.Clear();
        Performance.Clear();
        Recommendations.Clear();
        Exclusions.Clear();
        SelectedEdge = null;
        SelectedDetail = string.Empty;
        Message = string.Empty;
        IsStale = false;
        OnPropertyChanged(nameof(CurrentArchitecture));
        OnPropertyChanged(nameof(RecommendedArchitecture));
        OnPropertyChanged(nameof(Coverage));
        UpdateBreadcrumbs();
        OnPropertyChanged(nameof(IsModuleOpen));
        OnPropertyChanged(nameof(CanOpenSelectedModule));
        OnPropertyChanged(nameof(FlowStatus));
        ScanCommand.RaiseCanExecuteChanged();
        if (_repository.HasRepository) _ = LoadSavedDashboardAsync(_repository.RepositoryPath, version);
    }

    private async Task LoadSavedDashboardAsync(string repositoryPath, long version)
    {
        RepoDashboardResultModel? saved;
        try
        {
            saved = await _cache.LoadAsync(repositoryPath);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return;
        }
        if (saved is null || repositoryPath != _repository.RepositoryPath ||
            version != Interlocked.Read(ref _repositoryVersion) || IsRunning) return;
        _result = saved;
        IsStale = true;
        Show(saved);
        Message = L("Gespeicherten Dashboard-Stand geladen; Repository wird geprüft ...",
            "Saved dashboard result loaded; checking the repository ...");
        var validationVersion = Interlocked.Read(ref _changeVersion);
        try
        {
            var current = await Task.Run(() => _service.PrepareAsync(repositoryPath));
            if (repositoryPath != _repository.RepositoryPath ||
                version != Interlocked.Read(ref _repositoryVersion) || !ReferenceEquals(_result, saved)) return;
            IsStale = current.SnapshotId != saved.SnapshotId ||
                      validationVersion != Interlocked.Read(ref _changeVersion);
            Message = IsStale
                ? L("Gespeicherter Dashboard-Stand ist veraltet.", "Saved dashboard result is stale.")
                : L("Gespeicherter Dashboard-Stand geladen.", "Saved dashboard result loaded.");
        }
        catch (Exception)
        {
            if (ReferenceEquals(_result, saved))
                Message = L("Gespeicherter Dashboard-Stand geladen; Aktualität nicht prüfbar.",
                    "Saved dashboard result loaded; freshness could not be checked.");
        }
    }

    private void OnPreferencesChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PreferencesStateService.MascotsEnabled) or "")
            OnPropertyChanged(nameof(MascotVisibility));
        if (e.PropertyName is nameof(PreferencesStateService.MascotId) or "")
            OnPropertyChanged(nameof(SelectedMascotId));
        if (e.PropertyName is not (nameof(PreferencesStateService.Language) or "")) return;
        OnPropertyChanged(nameof(ScanLabel));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(CancelLabel));
        OnPropertyChanged(nameof(CurrentLabel));
        OnPropertyChanged(nameof(RecommendedLabel));
        OnPropertyChanged(nameof(LeaksLabel));
        OnPropertyChanged(nameof(PerformanceLabel));
        OnPropertyChanged(nameof(RecommendationsLabel));
        OnPropertyChanged(nameof(FlowsLabel));
        OnPropertyChanged(nameof(FlowDetailLabel));
        OnPropertyChanged(nameof(FlowDetail));
        OnPropertyChanged(nameof(ExclusionsLabel));
        OnPropertyChanged(nameof(ZoomInLabel));
        OnPropertyChanged(nameof(ZoomOutLabel));
        OnPropertyChanged(nameof(BreadcrumbsLabel));
        OnPropertyChanged(nameof(OpenModuleLabel));
        OnPropertyChanged(nameof(ScanAvailability));
        OnPropertyChanged(nameof(CurrentArchitecture));
        OnPropertyChanged(nameof(RecommendedArchitecture));
        OnPropertyChanged(nameof(Coverage));
        if (_result is not null) Exclusions.ReplaceAll(_result.Exclusions.Select(LocalizeExclusion));
        if (_result is not null) RefreshInsights();
        if (_result is not null) RebuildGraph();
        else UpdateBreadcrumbs();
    }

    private string L(string german, string english) => _preferences.Language == "Deutsch" ? german : english;

    private string LocalizeExclusion(string value)
    {
        if (_preferences.Language != "Deutsch") return value;
        return value.Replace(": protected or generated path", ": geschützter oder generierter Pfad", StringComparison.Ordinal)
            .Replace(": unavailable or unsafe path", ": nicht verfügbarer oder unsicherer Pfad", StringComparison.Ordinal)
            .Replace(": file size limit", ": Dateigrößenlimit", StringComparison.Ordinal)
            .Replace(": binary file", ": Binärdatei", StringComparison.Ordinal)
            .Replace(": possible credential content", ": möglicher Zugangsdateninhalt", StringComparison.Ordinal)
            .Replace(": line count limit", ": Zeilenlimit", StringComparison.Ordinal)
            .Replace(": transfer limit", ": Übertragungslimit", StringComparison.Ordinal)
            .Replace(": unreadable text file", ": nicht lesbare Textdatei", StringComparison.Ordinal);
    }

    public void Dispose()
    {
        _repository.PropertyChanged -= OnRepositoryChanged;
        _repository.RefreshScheduled -= MarkStale;
        _preferences.PropertyChanged -= OnPreferencesChanged;
        _cancellation?.Cancel();
        _cancellation?.Dispose();
    }
}
