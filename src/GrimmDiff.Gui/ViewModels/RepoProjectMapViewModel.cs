using System.IO;
using System.Text;
using System.Windows;
using GrimmDiff.Gui.Commands;
using GrimmDiff.Gui.Models;
using GrimmDiff.Gui.Services;
using GrimmDiff.Logic.Abstracts.Models;
using GrimmDiff.Logic.Abstracts.Policies;
using GrimmDiff.Logic.Abstracts.Ports;
using GrimmDiff.Logic.UseCases;

namespace GrimmDiff.Gui.ViewModels;

public sealed class RepoProjectMapViewModel : ObservableViewModel, IDisposable
{
    private readonly RepositoryWorkspaceViewModel _repository;
    private readonly IRepoProjectMapPort _paths;
    private readonly IRepoSourceReaderPort _source;
    private readonly PreferencesStateService _preferences;
    private CancellationTokenSource? _refresh;
    private RepoProjectPathsModel _snapshot = new([], []);
    private RepoDashboardResultModel? _analysis;
    private RepoProjectTreeItemModel? _selectedItem;
    private RepoDashboardNodeModel? _selectedNode;
    private string _searchQuery = string.Empty;
    private string _sourceText = string.Empty;
    private string _sourcePath = string.Empty;
    private string _sourceStatus = string.Empty;
    private string _message = string.Empty;
    private int _sourceFirstLine = 1, _sourceTargetLine = 1;
    private bool _isSourceOpen, _showAllFindings, _analysisStale, _sourceIsExcerpt;
    private long _sourceVersion;
    private readonly HashSet<string> _expandedPaths = new(StringComparer.OrdinalIgnoreCase);

    public RepoProjectMapViewModel(RepositoryWorkspaceViewModel repository, IRepoProjectMapPort paths,
        IRepoSourceReaderPort source, PreferencesStateService preferences)
    {
        _repository = repository;
        _paths = paths;
        _source = source;
        _preferences = preferences;
        SelectComponentCommand = new DelegateCommand<RepoDashboardNodeModel>(SelectComponent);
        OpenEvidenceCommand = new AsyncCommandOfT<RepoDashboardEvidenceModel>(OpenEvidenceAsync);
        OpenSelectedSourceCommand = new AsyncCommand(OpenSelectedSourceAsync);
        CloseSourceCommand = new DelegateCommand<object>(_ => IsSourceOpen = false);
        ShowChangeCommand = new AsyncCommand(async () =>
        {
            var path = SelectedPath;
            if (!string.IsNullOrWhiteSpace(path) && OpenDiffRequested is { } open)
                await open(path);
        });
        _repository.PropertyChanged += OnRepositoryChanged;
        _repository.RefreshScheduled += OnRefreshScheduled;
        _preferences.PropertyChanged += OnPreferencesChanged;
        if (_repository.HasRepository) _ = RefreshAsync();
    }

    public event Func<string, Task>? OpenDiffRequested;
    public BulkObservableCollectionModel<RepoProjectTreeItemModel> TreeRoots { get; } = [];
    public BulkObservableCollectionModel<RepoDashboardNodeModel> Components { get; } = [];
    public BulkObservableCollectionModel<RepoProjectRelationItemModel> Incoming { get; } = [];
    public BulkObservableCollectionModel<RepoProjectRelationItemModel> Outgoing { get; } = [];
    public BulkObservableCollectionModel<RepoProjectTraceItemModel> TraceRoots { get; } = [];
    public BulkObservableCollectionModel<RepoDashboardInsightModel> Findings { get; } = [];
    public string SearchQuery
    {
        get => _searchQuery;
        set { if (Set(ref _searchQuery, value)) RebuildTree(); }
    }
    public string SelectedTitle => _selectedNode?.Label ?? _selectedItem?.Name ??
        L("PROJEKTÜBERBLICK", "PROJECT OVERVIEW");
    public string SelectedPath => _selectedNode?.Evidence.Path ?? _selectedItem?.Path ?? string.Empty;
    public string SelectedPurpose => _selectedNode?.Purpose is { Length: > 0 } purpose ? purpose :
        _selectedItem is null ? !string.IsNullOrWhiteSpace(_analysis?.CurrentArchitecture)
            ? _analysis.CurrentArchitecture : L("Modul oder Datei wählen, um die Struktur zu erkunden.",
                "Select a module or file to explore the structure.") :
        _selectedItem is { IsFile: false } folder && _analysis?.Modules.FirstOrDefault(module =>
            module.RootPath.Equals(folder.Path, StringComparison.OrdinalIgnoreCase))?.Purpose is { Length: > 0 } role
            ? role : L("Keine Aufgabenbeschreibung vorhanden.", "No purpose summary available.");
    public string SelectedStatus => _selectedItem?.Status ?? (_selectedNode is null
        ? $"{_snapshot.Paths.Count} {L("Dateien", "files")} · {_snapshot.ChangedPaths.Count} " +
          L("im gewählten Änderungskontext", "in selected change context") :
        L("KI-erkannte Komponente · statische Analyse", "AI-identified component · static analysis"));
    public string OverviewRecommendation => _selectedItem is null && _selectedNode is null
        ? _analysis?.RecommendedArchitecture ?? string.Empty : string.Empty;
    public bool HasOverviewRecommendation => !string.IsNullOrWhiteSpace(OverviewRecommendation);
    public string SearchLabel => L("Datei oder Pfad suchen", "Search file or path");
    public string MapLabel => L("Projektkarte", "Project map");
    public string GraphLabel => L("Graph", "Graph");
    public string SourceOpenLabel => L("Quelltext öffnen", "Open source");
    public string DiffOpenLabel => L("Im Diff anzeigen", "Show in diff");
    public string BackLabel => L("Zurück", "Back");
    public string ComponentsLabel => L("KOMPONENTEN", "COMPONENTS");
    public string NoInfoLabel => L("Keine Informationen vorhanden.", "No information available.");
    public string IncomingLabel => L("EINGEHENDE BEZIEHUNGEN", "INCOMING RELATIONS");
    public string OutgoingLabel => L("AUSGEHENDE BEZIEHUNGEN · STATISCH ERKANNT",
        "OUTGOING RELATIONS · STATICALLY IDENTIFIED");
    public string TraceLabel => L("VERARBEITUNGSPFAD · ERKANNTE BEZIEHUNGEN",
        "PROCESSING PATH · IDENTIFIED RELATIONS");
    public string TraceHint => L("Weitere Schritte aufklappen. Fehlende Beziehungen sind nicht ausgeschlossen.",
        "Expand further steps. Missing relations are not ruled out.");
    public string FindingsLabel => L("BEFUNDE · BITTE PRÜFEN", "FINDINGS · VERIFY BEFORE ACTING");
    public string AllFindingsLabel => L("Alle Befunde", "All findings");
    public string RecommendationLabel => L("EMPFOHLENE ARCHITEKTUR", "RECOMMENDED ARCHITECTURE");
    public string RelationStatus => _selectedNode is null || Incoming.Count + Outgoing.Count > 0
        ? string.Empty : L("Keine Beziehung erkannt; das schließt Verbindungen nicht aus.",
            "No relation identified; connections may still exist.");
    public string ContextLabel => _repository.SelectedCommit is null
        ? L("Aktuelle Änderungen · Struktur des aktuellen Dateistands", "Current changes · current file structure")
        : $"{L("Commit", "Commit")} {_repository.SelectedCommit.Commit.Id[..8]} · " +
          L("Struktur des aktuellen Dateistands", "current file structure");
    public string CoverageLabel => _analysis is null
        ? L("Lokale Struktur · noch keine KI-Analyse", "Local structure · no AI analysis yet")
        : $"{_analysis.AnalyzedFiles}/{_analysis.CandidateFiles} {L("Dateien analysiert", "files analyzed")} · " +
          $"{_analysis.Exclusions.Count} {L("ausgeschlossen", "excluded")} · " +
          $"{_analysis.ScannedAt.ToLocalTime():g}" +
          (_analysisStale ? $" · {L("VERALTET", "STALE")}" : string.Empty);
    public string Message { get => _message; private set => Set(ref _message, value); }
    public bool ShowAllFindings
    {
        get => _showAllFindings;
        set { if (Set(ref _showAllFindings, value)) RebuildDetails(); }
    }
    public bool HasSelection => _selectedItem is not null || _selectedNode is not null;
    public bool HasSelectedComponent => _selectedNode is not null;
    public RepoDashboardNodeModel? SelectedComponent => _selectedNode;
    public bool HasSourceTarget => _selectedNode is not null || _selectedItem?.IsFile == true;
    public bool IsSourceOpen { get => _isSourceOpen; private set => Set(ref _isSourceOpen, value); }
    public string SourceText { get => _sourceText; private set => Set(ref _sourceText, value); }
    public string SourcePath { get => _sourcePath; private set => Set(ref _sourcePath, value); }
    public string SourceStatus { get => _sourceStatus; private set => Set(ref _sourceStatus, value); }
    public int SourceFirstLine { get => _sourceFirstLine; private set => Set(ref _sourceFirstLine, value); }
    public int SourceTargetLine { get => _sourceTargetLine; private set => Set(ref _sourceTargetLine, value); }
    public bool SourceIsExcerpt { get => _sourceIsExcerpt; private set => Set(ref _sourceIsExcerpt, value); }
    public DelegateCommand<RepoDashboardNodeModel> SelectComponentCommand { get; }
    public AsyncCommandOfT<RepoDashboardEvidenceModel> OpenEvidenceCommand { get; }
    public AsyncCommand OpenSelectedSourceCommand { get; }
    public DelegateCommand<object> CloseSourceCommand { get; }
    public AsyncCommand ShowChangeCommand { get; }

    public void ApplyAnalysis(RepoDashboardResultModel? result, bool stale)
    {
        _analysis = result;
        _analysisStale = stale;
        OnPropertyChanged(nameof(CoverageLabel));
        RebuildTree();
        RebuildDetails();
    }

    public void SelectTreeItem(RepoProjectTreeItemModel? item)
    {
        _selectedItem = item;
        _selectedNode = null;
        IsSourceOpen = false;
        RebuildDetails();
    }

    private void SelectComponent(RepoDashboardNodeModel? node)
    {
        if (node is null || _analysis?.Nodes.Contains(node) != true) return;
        _selectedNode = node;
        IsSourceOpen = false;
        RebuildDetails();
    }

    private async Task OpenSelectedSourceAsync()
    {
        if (string.IsNullOrWhiteSpace(SelectedPath)) return;
        await OpenEvidenceAsync(_selectedNode?.Evidence ?? new RepoDashboardEvidenceModel(SelectedPath, 1));
    }

    private async Task OpenEvidenceAsync(RepoDashboardEvidenceModel evidence)
    {
        if (!_repository.HasRepository || evidence is null) return;
        var version = Interlocked.Increment(ref _sourceVersion);
        var repositoryPath = _repository.RepositoryPath;
        IsSourceOpen = true;
        SourcePath = evidence.Path;
        SourceText = string.Empty;
        SourceStatus = L("Quelltext wird geöffnet ...", "Opening source ...");
        try
        {
            var preview = await _source.ReadAsync(repositoryPath, evidence.Path, evidence.Line);
            if (version != Interlocked.Read(ref _sourceVersion) || repositoryPath != _repository.RepositoryPath) return;
            SourceFirstLine = preview.FirstLine;
            SourceTargetLine = preview.TargetLine;
            SourceIsExcerpt = preview.IsExcerpt;
            SourceText = preview.Text;
            SourceStatus = (preview.IsExcerpt ? L("Ausschnitt einer großen Datei", "Excerpt from a large file") :
                L("Schreibgeschützt · aktueller Dateistand", "Read-only · current file state")) +
                (_analysisStale ? " · " + L("Beleg kann verschoben sein", "Evidence line may have moved") : string.Empty);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or
                                   ArgumentException or DecoderFallbackException)
        {
            if (version == Interlocked.Read(ref _sourceVersion)) SourceStatus = ex switch
            {
                FileNotFoundException => L("Datei im aktuellen Dateistand nicht vorhanden.",
                    "File is not present in the current file state."),
                DecoderFallbackException => L("Datei ist kein lesbarer UTF-8-Text.",
                    "File is not readable UTF-8 text."),
                InvalidOperationException => L("Diese Datei kann nicht sicher als Quelltext angezeigt werden.",
                    "This file cannot be safely previewed as source."),
                _ => ex.Message
            };
        }
    }

    private async Task RefreshAsync()
    {
        _refresh?.Cancel();
        _refresh?.Dispose();
        _refresh = new CancellationTokenSource();
        var token = _refresh.Token;
        var path = _repository.RepositoryPath;
        var commit = _repository.SelectedCommit?.Commit.Id;
        if (string.IsNullOrWhiteSpace(path))
        {
            _snapshot = new RepoProjectPathsModel([], []);
            RebuildTree();
            return;
        }
        try
        {
            var snapshot = await _paths.ReadAsync(path, commit, token);
            if (token.IsCancellationRequested || path != _repository.RepositoryPath ||
                commit != _repository.SelectedCommit?.Commit.Id) return;
            _snapshot = snapshot;
            Message = string.Empty;
            RebuildTree();
            OnPropertyChanged(nameof(ContextLabel));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) Message = ex.Message;
        }
    }

    private void RebuildTree()
    {
        var oldPath = _selectedItem?.Path;
        foreach (var item in TreeRoots.SelectMany(Flatten))
        {
            if (item.IsExpanded) _expandedPaths.Add(item.Path);
            else _expandedPaths.Remove(item.Path);
        }
        var changed = _snapshot.ChangedPaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var analyzed = _analysis?.AnalyzedFilePaths.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        var eligible = _analysis?.EligibleFilePaths.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        var paths = _snapshot.Paths.Concat(_snapshot.ChangedPaths)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(path => string.IsNullOrWhiteSpace(SearchQuery) ||
                path.Contains(SearchQuery.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
        var modulePaths = _snapshot.Paths.Where(RepoDashboardHierarchyBuilder.IsManifest)
            .Select(path => path.Contains('/') ? path[..path.LastIndexOf('/')] : ".")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var all = new Dictionary<string, RepoProjectTreeItemModel>(StringComparer.OrdinalIgnoreCase);
        var roots = new List<RepoProjectTreeItemModel>();
        foreach (var path in paths)
        {
            var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            for (var index = 0; index < parts.Length; index++)
            {
                var key = string.Join('/', parts.Take(index + 1));
                if (all.ContainsKey(key)) continue;
                var isFile = index == parts.Length - 1;
                var item = new RepoProjectTreeItemModel(parts[index], key, isFile);
                item.IsExpanded = _expandedPaths.Contains(key);
                item.IsSelected = key.Equals(oldPath, StringComparison.OrdinalIgnoreCase);
                if (isFile)
                {
                    item.IsChanged = changed.Contains(key);
                    item.Status = !_snapshot.Paths.Contains(key, StringComparer.OrdinalIgnoreCase)
                        ? L("Nicht im aktuellen Dateistand", "Not in current file state")
                        : RepoDashboardStructurePolicy.IsTestPath(key)
                            ? L("Von KI-Analyse ausgeschlossen · Testdatei", "Excluded from AI analysis · test file")
                            : RepoDashboardSafetyPolicy.IsProtected(key)
                            ? L("Von KI-Analyse ausgeschlossen · geschützter Pfad",
                                "Excluded from AI analysis · protected path")
                            : analyzed.Contains(key) ? L("Analysiert", "Analyzed")
                            : eligible.Contains(key) ? L("Nicht analysiert", "Not analyzed")
                            : _analysis is null ? L("Noch nicht analysiert", "Not analyzed yet")
                            : ExclusionStatus(key);
                }
                else
                {
                    item.IsModule = modulePaths.Contains(key) || _analysis?.Modules.Any(module =>
                        module.RootPath.Equals(key, StringComparison.OrdinalIgnoreCase)) == true;
                    item.ModuleSuffix = item.IsModule ? L(" · Modul", " · module") : string.Empty;
                }
                all.Add(key, item);
                if (index == 0) roots.Add(item);
                else all[string.Join('/', parts.Take(index))].Children.Add(item);
            }
        }
        foreach (var root in roots) CountFiles(root);
        TreeRoots.ReplaceAll(roots);
        _selectedItem = oldPath is not null && all.TryGetValue(oldPath, out var selected) ? selected : null;
        if (_selectedNode is not null)
            _selectedNode = _analysis?.Nodes.FirstOrDefault(node => node.Id == _selectedNode.Id);
        RebuildDetails();

        (int Files, int Changed) CountFiles(RepoProjectTreeItemModel item)
        {
            if (item.IsFile) return (1, item.IsChanged ? 1 : 0);
            var totals = item.Children.Select(CountFiles).ToArray();
            var files = totals.Sum(total => total.Files);
            var changedCount = totals.Sum(total => total.Changed);
            item.IsChanged = changedCount > 0;
            item.Status = $"{files} {L("Dateien", "files")} · {changedCount} " +
                L("geändert", "changed");
            return (files, changedCount);
        }

        static IEnumerable<RepoProjectTreeItemModel> Flatten(RepoProjectTreeItemModel item)
        {
            yield return item;
            foreach (var child in item.Children.SelectMany(Flatten)) yield return child;
        }
    }

    private void RebuildDetails()
    {
        OnPropertyChanged(nameof(SelectedTitle));
        OnPropertyChanged(nameof(SelectedPath));
        OnPropertyChanged(nameof(SelectedPurpose));
        OnPropertyChanged(nameof(SelectedStatus));
        OnPropertyChanged(nameof(OverviewRecommendation));
        OnPropertyChanged(nameof(HasOverviewRecommendation));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(HasSelectedComponent));
        OnPropertyChanged(nameof(SelectedComponent));
        OnPropertyChanged(nameof(HasSourceTarget));
        var path = _selectedNode?.Evidence.Path ?? _selectedItem?.Path;
        var nodes = _analysis?.Nodes.Where(node => path is not null &&
            (_selectedItem?.IsFile == true || _selectedNode is not null
                ? node.Evidence.Path.Equals(path, StringComparison.OrdinalIgnoreCase)
                : node.Evidence.Path.StartsWith(path.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase)))
            .OrderBy(node => node.Label, StringComparer.OrdinalIgnoreCase).ToArray() ?? [];
        Components.ReplaceAll(nodes);
        var selectedId = _selectedNode?.Id;
        var byId = _analysis?.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal) ?? [];
        var edges = _analysis?.Edges ?? [];
        Incoming.ReplaceAll(selectedId is null ? [] : edges.Where(edge => edge.TargetId == selectedId &&
            byId.ContainsKey(edge.SourceId)).Select(edge => new RepoProjectRelationItemModel(
                $"{byId[edge.SourceId].Label} → {_selectedNode!.Label} · {RelationLabel(edge)}", edge.Evidence)));
        Outgoing.ReplaceAll(selectedId is null ? [] : edges.Where(edge => edge.SourceId == selectedId &&
            byId.ContainsKey(edge.TargetId)).Select(edge => new RepoProjectRelationItemModel(
                $"{_selectedNode!.Label} → {byId[edge.TargetId].Label} · {RelationLabel(edge)}", edge.Evidence)));
        TraceRoots.ReplaceAll(selectedId is null ? [] : BuildTrace(selectedId, byId, edges,
            new HashSet<string>(StringComparer.Ordinal) { selectedId }, 0));
        OnPropertyChanged(nameof(RelationStatus));
        Findings.ReplaceAll(_analysis?.Insights.Where(insight => ShowAllFindings || path is null ||
            selectedId is not null && (insight.SourceNodeId == selectedId || insight.TargetNodeId == selectedId) ||
            path is not null && (_selectedItem?.IsFile == true
                ? insight.Evidence.Path.Equals(path, StringComparison.OrdinalIgnoreCase)
                : insight.Evidence.Path.StartsWith(path.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase))) ?? []);
    }

    private IReadOnlyList<RepoProjectTraceItemModel> BuildTrace(string id,
        IReadOnlyDictionary<string, RepoDashboardNodeModel> nodes, IReadOnlyList<RepoDashboardEdgeModel> edges,
        HashSet<string> visited, int depth)
    {
        if (depth >= 3) return [];
        return edges.Where(edge => edge.SourceId == id && nodes.ContainsKey(edge.TargetId))
            .Select(edge =>
            {
                var cycle = visited.Contains(edge.TargetId);
                var next = new HashSet<string>(visited, StringComparer.Ordinal) { edge.TargetId };
                return new RepoProjectTraceItemModel($"{nodes[id].Label} → {nodes[edge.TargetId].Label} · " +
                    RelationLabel(edge) + (cycle ? " · " + L("Zyklus", "cycle") : string.Empty), edge.Evidence,
                    cycle ? [] : BuildTrace(edge.TargetId, nodes, edges, next, depth + 1));
            }).ToArray();
    }

    private string RelationLabel(RepoDashboardEdgeModel edge) =>
        edge.RelationKind switch
        {
            "call" => L("Aufruf", "call"),
            "read" => L("Lesen", "read"),
            "write" => L("Schreiben", "write"),
            "publish" => L("Veröffentlichen", "publish"),
            _ => L("Beziehung", "relation")
        } + ": " + edge.Label;

    private string ExclusionStatus(string path)
    {
        var reason = _analysis?.Exclusions.FirstOrDefault(value =>
            value.StartsWith(path + ": ", StringComparison.OrdinalIgnoreCase));
        var suffix = reason is null ? string.Empty : reason[(path.Length + 2)..];
        return suffix switch
        {
            "binary file" => L("Ausgeschlossen · Binärdatei", "Excluded · binary file"),
            "file size limit" or "line count limit" or "transfer limit" =>
                L("Ausgeschlossen · Größenlimit", "Excluded · size limit"),
            "possible credential content" => L("Ausgeschlossen · mögliche Zugangsdaten",
                "Excluded · possible credentials"),
            "unavailable or unsafe path" => L("Ausgeschlossen · nicht verfügbar oder unsicher",
                "Excluded · unavailable or unsafe"),
            _ => L("Ausgeschlossen", "Excluded")
        };
    }

    private void OnRepositoryChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RepositoryWorkspaceViewModel.RepositoryPath))
        {
            Interlocked.Increment(ref _sourceVersion);
            _analysis = null;
            _selectedNode = null;
            _selectedItem = null;
            _snapshot = new RepoProjectPathsModel([], []);
            _expandedPaths.Clear();
            IsSourceOpen = false;
            SourceText = string.Empty;
            RebuildTree();
            OnPropertyChanged(nameof(CoverageLabel));
            _ = RefreshAsync();
        }
        else if (e.PropertyName == nameof(RepositoryWorkspaceViewModel.SelectedCommit)) _ = RefreshAsync();
    }
    private void OnRefreshScheduled()
    {
        if (Application.Current?.Dispatcher.CheckAccess() == false)
            _ = Application.Current.Dispatcher.InvokeAsync(() => _ = RefreshAsync());
        else _ = RefreshAsync();
    }
    private void OnPreferencesChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PreferencesStateService.Language) or "")
        {
            foreach (var name in new[] { nameof(SearchLabel), nameof(MapLabel), nameof(GraphLabel),
                         nameof(SourceOpenLabel), nameof(DiffOpenLabel),
                         nameof(BackLabel), nameof(ComponentsLabel), nameof(NoInfoLabel),
                         nameof(IncomingLabel), nameof(OutgoingLabel),
                         nameof(TraceLabel), nameof(TraceHint), nameof(FindingsLabel), nameof(AllFindingsLabel),
                         nameof(RecommendationLabel), nameof(RelationStatus), nameof(SelectedPurpose) })
                OnPropertyChanged(name);
            OnPropertyChanged(nameof(ContextLabel));
            OnPropertyChanged(nameof(CoverageLabel));
            RebuildTree();
        }
    }
    private string L(string german, string english) => _preferences.Language == "Deutsch" ? german : english;
    public void Dispose()
    {
        _refresh?.Cancel();
        _refresh?.Dispose();
        _repository.PropertyChanged -= OnRepositoryChanged;
        _repository.RefreshScheduled -= OnRefreshScheduled;
        _preferences.PropertyChanged -= OnPreferencesChanged;
    }
}
