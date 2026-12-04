using System.Windows;
using System.Windows.Media;
using GrimmDiff.Gui.Commands;
using GrimmDiff.Gui.Services;

namespace GrimmDiff.Gui.ViewModels;

public sealed class MainViewModel : ObservableViewModel
{
    private readonly PreferencesStateService _preferences;
    private readonly AiConsentService _consent;
    private readonly ApplicationUpdateCoordinator _updates;
    private int _initialized;
    private bool _settingsOpen;
    private bool _dashboardOpen;

    public MainViewModel(WorkspaceViewModel workspace, RepoDashboardViewModel dashboard, CodexAccountViewModel account,
        SettingsViewModel settings, PreferencesStateService preferences, AiConsentService consent,
        ApplicationUpdateCoordinator updates)
    {
        Workspace = workspace;
        Dashboard = dashboard;
        Account = account;
        Settings = settings;
        _preferences = preferences;
        _consent = consent;
        _updates = updates;
        Dashboard.Map.OpenDiffRequested += async path =>
        {
            var repositoryPath = Workspace.Repository.RepositoryPath;
            var commitId = Workspace.Repository.SelectedCommit?.Commit.Id;
            await Workspace.Analysis.LoadAsync();
            if (repositoryPath != Workspace.Repository.RepositoryPath ||
                commitId != Workspace.Repository.SelectedCommit?.Commit.Id) return;
            var file = Workspace.Analysis.Groups.SelectMany(group => group.Files)
                .FirstOrDefault(candidate => candidate.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (file is null)
            {
                Workspace.Status.Message = _preferences.Language == "Deutsch"
                    ? "Für diese Datei ist im gewählten Änderungskontext kein Text-Diff verfügbar."
                    : "No text diff is available for this file in the selected change context.";
                return;
            }
            Workspace.Analysis.SelectedFile = file;
            IsSettingsOpen = false;
            IsDashboardOpen = false;
        };
        Settings.BackRequested += () => IsSettingsOpen = false;
        OpenDashboardCommand = new DelegateCommand<object>(_ =>
        {
            IsSettingsOpen = false;
            IsDashboardOpen = true;
        });
        OpenDiffCommand = new DelegateCommand<object>(_ =>
        {
            IsSettingsOpen = false;
            IsDashboardOpen = false;
        });
        OpenSettingsCommand = new DelegateCommand<object>(_ =>
        {
            if (IsSettingsOpen)
            {
                IsSettingsOpen = false;
                return;
            }
            Settings.OpenDefault();
            IsSettingsOpen = true;
        });
        preferences.PropertyChanged += OnPreferencesChanged;
    }

    public WorkspaceViewModel Workspace { get; }
    public RepoDashboardViewModel Dashboard { get; }
    public CodexAccountViewModel Account { get; }
    public SettingsViewModel Settings { get; }
    public string ApplicationVersion => _updates.ApplicationVersion;
    public DelegateCommand<object> OpenSettingsCommand { get; }
    public DelegateCommand<object> OpenDashboardCommand { get; }
    public DelegateCommand<object> OpenDiffCommand { get; }
    public string DiffLabel => _preferences.Language == "Deutsch" ? "Diff-Ansicht" : "Diff view";
    public string DashboardLabel => _preferences.Language == "Deutsch" ? "Projektkarte" : "Project map";
    public bool IsDashboardOpen
    {
        get => _dashboardOpen;
        private set
        {
            if (!Set(ref _dashboardOpen, value)) return;
            Workspace.IsDashboardActive = value;
            OnPropertyChanged(nameof(IsDiffOpen));
        }
    }
    public bool IsSettingsOpen
    {
        get => _settingsOpen;
        private set
        {
            if (Set(ref _settingsOpen, value)) OnPropertyChanged(nameof(IsWorkspaceOpen));
        }
    }
    public bool IsDiffOpen => !IsDashboardOpen;
    public bool IsWorkspaceOpen => !IsSettingsOpen;

    public async Task InitializeAsync()
    {
        if (Interlocked.Exchange(ref _initialized, 1) != 0) return;
        await _preferences.LoadAsync();
        ThemeService.Apply(_preferences.Theme);
        Application.Current.Resources["AppFontFamily"] = new FontFamily(_preferences.Font);
        if (!_preferences.AiRiskNoticeAccepted && !_consent.ShowRiskNotice())
        {
            Application.Current.Shutdown();
            return;
        }
        await _preferences.FlushAsync();
        await _updates.ShowReleaseNotesIfNeededAsync();
        await Task.Delay(750);
        await Account.CheckAsync();
    }

    public Task CheckForUpdatesOnStartupAsync() => _updates.CheckOnStartupAsync();

    private void OnPreferencesChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PreferencesStateService.Theme)) ThemeService.Apply(_preferences.Theme);
        if (e.PropertyName == nameof(PreferencesStateService.Font))
            Application.Current.Resources["AppFontFamily"] = new FontFamily(_preferences.Font);
        if (e.PropertyName == nameof(PreferencesStateService.Language))
        {
            OnPropertyChanged(nameof(DashboardLabel));
            OnPropertyChanged(nameof(DiffLabel));
        }
    }
}
