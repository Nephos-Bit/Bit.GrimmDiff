using GrimmDiff.Gui;
using System.Threading;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;
using System.Windows.Data;
using GrimmDiff.Gui.Composition;
using GrimmDiff.Gui.Controls;
using GrimmDiff.Gui.Models;
using GrimmDiff.Gui.Services;
using GrimmDiff.Gui.Tests;
using GrimmDiff.Gui.ViewModels;
using GrimmDiff.Gui.Views;
using GrimmDiff.Gui.Views.Settings;
using GrimmDiff.Logic;
using GrimmDiff.Logic.Abstracts;
using GrimmDiff.Logic.Abstracts.Models;
using GrimmDiff.Logic.UseCases;

var language = "English";
var text = new LocalizedTextService(() => language);

if (text["Appearance"] != "Appearance" || text["RepositoryApprovalDescription"] != "Approval applies only to the currently open repository.")
    throw new Exception("Expected English settings text.");

language = "Deutsch";
if (text["Appearance"] != "Darstellung" || text["RepositoryApprovalDescription"] != "Die Freigabe gilt nur für das aktuell geöffnete Repository." ||
    text["ChooseMascot"] != "MASKOTTCHEN W\u00C4HLEN")
    throw new Exception("Expected German settings text.");

Console.WriteLine("PASS Gui project structure");
Console.WriteLine("PASS settings text switches language");

var mascots = MascotCatalog.Options;
if (mascots.Count != 8 || mascots.Select(mascot => mascot.Id).Distinct().Count() != 8 ||
    mascots.Select(mascot => mascot.Name).Distinct().Count() != 8 ||
    mascots.Any(mascot => mascot.Outline is null || mascot.Body is null || mascot.Accent is null || mascot.Highlight is null) ||
    MascotCatalog.Find("sgt-schnabel").Name != "Sgt. Schnabel" ||
    MascotCatalog.Find("berta").Name != "Berta" ||
    MascotCatalog.Find("missing").Id != MascotCatalog.DefaultId)
    throw new Exception("Expected eight named, selectable mascots and a safe fallback.");

Console.WriteLine("PASS mascot options");

Exception? renderingError = null;
var renderThread = new Thread(() =>
{
    try
    {
        var metadata = (FrameworkPropertyMetadata)ReviewMascotControl.VariantProperty.GetMetadata(typeof(ReviewMascotControl));
        if (!metadata.AffectsRender)
            throw new Exception("Changing a mascot variant must invalidate its visual.");

        var control = new ReviewMascotControl();
        control.Measure(new Size(36, 36));
        control.Arrange(new Rect(0, 0, 36, 36));

        byte[] Snapshot()
        {
            var image = new RenderTargetBitmap(36, 36, 96, 96, PixelFormats.Pbgra32);
            image.Render(control);
            var pixels = new byte[36 * 36 * 4];
            image.CopyPixels(pixels, 36 * 4, 0);
            return pixels;
        }

        bool ContainsColor(byte[] pixels, string hex)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            for (var index = 0; index < pixels.Length; index += 4)
            {
                if (pixels[index] == color.B && pixels[index + 1] == color.G &&
                    pixels[index + 2] == color.R && pixels[index + 3] == color.A)
                    return true;
            }
            return false;
        }

        void FlushRender()
        {
            var frame = new DispatcherFrame();
            control.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }

        var snapshots = new List<byte[]> { Snapshot() };
        foreach (var option in MascotCatalog.Options.Skip(1))
        {
            control.Variant = option.Id;
            FlushRender();
            var changed = Snapshot();
            if (snapshots.Any(previous => previous.SequenceEqual(changed)))
                throw new Exception($"Mascot {option.Name} did not produce a distinct rendered preview.");
            if (option.Id == "sgt-schnabel" &&
                (!ContainsColor(changed, "#F4CA3D") || !ContainsColor(changed, "#E98226")))
                throw new Exception("Sgt. Schnabel must render a yellow body and orange bill.");
            if (option.Id == "berta" &&
                (!ContainsColor(changed, "#FFFDF3") || !ContainsColor(changed, "#D93B2A")))
                throw new Exception("Berta must render a white body and red comb.");
            snapshots.Add(changed);
        }

        control.SetValue(ReviewMascotControl.OutlineBrushProperty, null);
        FlushRender();
        if (Snapshot().All(value => value == 0))
            throw new Exception("Variant palettes should not depend on the default mascot brushes.");

        control.Variant = MascotCatalog.DefaultId;
        FlushRender();
        if (Snapshot().Any(value => value != 0))
            throw new Exception("A mascot with a missing selected brush should not be rendered.");

        control.ClearValue(ReviewMascotControl.OutlineBrushProperty);
        control.Variant = "wisp";
        FlushRender();
        control.Variant = null;
        FlushRender();
        if (!snapshots[0].SequenceEqual(Snapshot()))
            throw new Exception("A null mascot variant should render the default mascot.");
    }
    catch (Exception exception)
    {
        renderingError = exception;
    }
});
renderThread.SetApartmentState(ApartmentState.STA);
renderThread.IsBackground = true;
renderThread.Start();
if (!renderThread.Join(TimeSpan.FromMinutes(1)))
    throw new TimeoutException("Mascot rendering test exceeded one minute.");
if (renderingError is not null) throw renderingError;

Console.WriteLine("PASS mascot preview redraws after variant changes");

Exception? compositionError = null;
var compositionThread = new Thread(() =>
{
    try
    {
        var app = new App();
        app.InitializeComponent();
        var services = new ServiceCollection();
        var configure = typeof(App).GetMethod("ConfigureServices", BindingFlags.Static | BindingFlags.NonPublic)
                        ?? throw new Exception("Application service composition was not found.");
        configure.Invoke(null, [services]);
        using var provider = services.BuildServiceProvider();
        var view = provider.GetRequiredService<MainView>();
        var main = provider.GetRequiredService<MainViewModel>();
        app.MainWindow = view;
        view.Show();

        T? Find<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent is T match) return match;
            foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
            {
                var found = Find<T>(child);
                if (found is not null) return found;
            }
            return null;
        }

        IEnumerable<T> FindAll<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent is T match) yield return match;
            foreach (var descendant in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
            foreach (var child in FindAll<T>(descendant))
                yield return child;
        }

        string? ContextPath(FrameworkElement? element) => element is null ? null :
            BindingOperations.GetBindingExpression(element, FrameworkElement.DataContextProperty)?.ParentBinding.Path?.Path;
        var content = (DependencyObject)view.Content;
        if (view.DataContext != main ||
            ContextPath(Find<WorkspaceView>(content)) != nameof(MainViewModel.Workspace) ||
            ContextPath(Find<RepoDashboardView>(content)) != nameof(MainViewModel.Dashboard) ||
            ContextPath(Find<RepositoryView>(content)) != nameof(WorkspaceViewModel.Repository) ||
            ContextPath(Find<AnalysisView>(content)) != nameof(WorkspaceViewModel.Analysis) ||
            ContextPath(Find<DiffDocumentView>(content)) != nameof(WorkspaceViewModel.Diff) ||
            ContextPath(Find<CodexAccountView>(content)) != nameof(MainViewModel.Account) ||
            ContextPath(Find<SettingsView>(content)) != nameof(MainViewModel.Settings))
            throw new Exception("Each view must bind to its own view model.");
        if (!main.IsDiffOpen || main.IsDashboardOpen || main.Workspace.IsDashboardActive)
            throw new Exception("The diff workspace must be the default view.");
        view.Measure(new Size(1440, 900));
        view.Arrange(new Rect(0, 0, 1440, 900));
        view.UpdateLayout();
        var repositoryToolbar = Find<RepositoryView>(content) ?? throw new Exception("Repository toolbar missing.");
        var toolbarButtons = FindAll<System.Windows.Controls.Button>(repositoryToolbar).ToArray();
        string? ToolbarCommand(System.Windows.Controls.Button button) =>
            BindingOperations.GetBinding(button, System.Windows.Controls.Button.CommandProperty)?.Path?.Path;
        if (!toolbarButtons.Any(button => ToolbarCommand(button) == "DataContext.OpenDiffCommand" &&
                                          ReferenceEquals(button.Command, main.OpenDiffCommand)) ||
            !toolbarButtons.Any(button => ToolbarCommand(button) == "DataContext.OpenDashboardCommand" &&
                                          ReferenceEquals(button.Command, main.OpenDashboardCommand)) ||
            FindAll<System.Windows.Controls.Button>(content).Any(button =>
                ToolbarCommand(button) is nameof(MainViewModel.OpenDiffCommand) or
                    nameof(MainViewModel.OpenDashboardCommand)))
            throw new Exception("Both view buttons must belong to the left repository toolbar.");
        var workspaceView = Find<WorkspaceView>(content) ?? throw new Exception("Workspace view missing.");
        var dashboardView = Find<RepoDashboardView>(content) ?? throw new Exception("Dashboard view missing.");
        if (dashboardView.Visibility != Visibility.Collapsed ||
            Find<DiffDocumentView>(content)?.Visibility != Visibility.Visible)
            throw new Exception("The diff view must be visible by default.");
        main.OpenDashboardCommand.Execute(null);
        view.UpdateLayout();
        if (!main.IsDashboardOpen || !main.IsWorkspaceOpen || main.IsSettingsOpen ||
            !main.Workspace.IsDashboardActive || workspaceView.Visibility != Visibility.Visible ||
            dashboardView.Visibility != Visibility.Visible ||
            Find<DiffDocumentView>(content)?.Visibility != Visibility.Collapsed ||
            Find<RepositoryView>(content)?.Visibility != Visibility.Visible)
            throw new Exception($"Dashboard navigation must keep the workspace and repository history visible: " +
                $"workspace={workspaceView.Visibility}, dashboard={dashboardView.Visibility}, " +
                $"diff={Find<DiffDocumentView>(content)?.Visibility}, " +
                $"repository={Find<RepositoryView>(content)?.Visibility}.");
        if (!main.Dashboard.IsMapOpen || Find<RepoProjectMapView>(dashboardView)?.Visibility != Visibility.Visible)
            throw new Exception("The local project map must be the default dashboard view.");
        var mapButton = FindAll<System.Windows.Controls.Button>(dashboardView)
            .Single(button => ReferenceEquals(button.Command, main.Dashboard.ShowMapCommand));
        var mapIcon = mapButton.Content as System.Windows.Shapes.Path;
        ThemeService.Apply("Light");
        view.UpdateLayout();
        var lightIcon = (mapIcon?.Stroke as SolidColorBrush)?.Color;
        ThemeService.Apply("Dark");
        view.UpdateLayout();
        var darkIcon = (mapIcon?.Stroke as SolidColorBrush)?.Color;
        ThemeService.Apply("System");
        if (lightIcon is null || darkIcon is null || lightIcon == darkIcon ||
            lightIcon == Colors.Transparent || darkIcon == Colors.Transparent)
            throw new Exception("Project map icons must remain visible in light and dark themes.");
        main.Dashboard.ShowGraphCommand.Execute(null);
        view.UpdateLayout();
        var evidence = new RepoDashboardEvidenceModel("src/App/Client.cs", 1);
        var graphViewport = dashboardView.FindName("GraphViewport") as System.Windows.Controls.Grid;
        var informationSplitter = dashboardView.FindName("InformationSplitter") as System.Windows.Controls.GridSplitter;
        if (Find<ReviewMascotControl>(dashboardView) is null ||
            graphViewport?.Background is not SolidColorBrush { Color: var graphColor } ||
            graphColor != Colors.Transparent || informationSplitter is null ||
            GridSplitterWidthBindingBehaviorControl.GetTargetColumnIndex(informationSplitter) != 2)
            throw new Exception("Dashboard must show the mascot, a transparent graph and a resizable information pane.");
        var breadcrumbTrail = dashboardView.FindName("BreadcrumbTrail") as System.Windows.Controls.ItemsControl;
        var rootBreadcrumbLabel = main.Dashboard.Breadcrumbs.Single().Label;
        if (breadcrumbTrail?.ItemsSource != main.Dashboard.Breadcrumbs ||
            breadcrumbTrail.Visibility != Visibility.Visible ||
            rootBreadcrumbLabel is not ("MODULE" or "MODULES") ||
            !main.Dashboard.Breadcrumbs[0].IsCurrent)
            throw new Exception("The module overview label must remain visible at the root level.");
        var fileSearchBox = dashboardView.FindName("FileSearchBox") as System.Windows.Controls.TextBox;
        fileSearchBox?.ApplyTemplate();
        var placeholder = fileSearchBox?.Template.FindName("SearchPlaceholder", fileSearchBox) as
            System.Windows.Controls.TextBlock;
        if (fileSearchBox is null || fileSearchBox.MinWidth < 240 || fileSearchBox.Width != 260 ||
            BindingOperations.GetBinding(fileSearchBox,
                System.Windows.Controls.TextBox.TextProperty)?.Path?.Path !=
            nameof(RepoDashboardViewModel.FileSearchQuery) ||
            fileSearchBox.Background is not SolidColorBrush { Color: var searchColor } ||
            searchColor != Colors.Transparent ||
            fileSearchBox.BorderThickness != new Thickness(0, 0, 0, 1) ||
            fileSearchBox.Parent is not System.Windows.Controls.DockPanel searchToolbar ||
            System.Windows.Controls.Grid.GetRow(searchToolbar) != 1 ||
            placeholder?.Text != main.Dashboard.FileSearchPlaceholder ||
            placeholder.Visibility != Visibility.Visible)
            throw new Exception("File search must use a wide, transparent underline field.");
        var fileSearchPopup = dashboardView.FindName("FileSearchPopup") as
            System.Windows.Controls.Primitives.Popup;
        var graphScrollViewer = dashboardView.FindName("GraphScrollViewer") as
            System.Windows.Controls.ScrollViewer;
        if (fileSearchPopup?.PlacementTarget != fileSearchBox ||
            BindingOperations.GetBinding(fileSearchPopup,
                System.Windows.Controls.Primitives.Popup.IsOpenProperty)?.Path?.Path !=
            nameof(RepoDashboardViewModel.IsFileSearchPopupOpen) ||
            fileSearchPopup.DataContext != main.Dashboard ||
            graphViewport.RowDefinitions.Count != 3 || graphScrollViewer is null ||
            System.Windows.Controls.Grid.GetRow(graphScrollViewer) != 2)
            throw new Exception("Search suggestions must float over the graph without moving its row.");
        var dashboardFiles = new[]
        {
            new RepoDashboardFileModel("src/App/App.csproj", "<Project />"),
            new RepoDashboardFileModel("src/App/Client.cs", "class Client {}"),
            new RepoDashboardFileModel("src/Data/Data.csproj", "<Project />"),
            new RepoDashboardFileModel("src/Data/Store.cs", "class Store {}")
        };
        var dashboardInventory = new RepoDashboardInventoryModel("C:/repo", "snapshot", 4, dashboardFiles, []);
        var dashboardResult = RepoDashboardHierarchyBuilder.Attach(dashboardInventory,
            new RepoDashboardResultModel("snapshot", DateTimeOffset.UtcNow, "Current", "Recommended",
                [new("client", "Client", "service", new("src/App/Client.cs", 1)),
                    new("helper", "Helper", "component", new("src/App/Client.cs", 1)),
                    new("store", "Store", "adapter", new("src/Data/Store.cs", 1))],
                [new("client", "helper", "calls", new("src/App/Client.cs", 1)),
                    new("helper", "store", "writes", new("src/App/Client.cs", 1))],
                [new RepoDashboardInsightModel("leak", "Sensitive output", "Error details reach the UI",
                    "Review output", evidence) { SourceNodeId = "client", TargetNodeId = "store" },
                    new("performance", "Repeated work", "The same input is parsed twice", "May slow scans",
                        new RepoDashboardEvidenceModel("src/App/App.csproj", 1)),
                    new("recommendation", "Separate persistence", "Move storage behind an interface",
                        "Requires an adapter", evidence)],
                4, 4, [], null)
            {
                ModuleNames = [new RepoDashboardModuleNameModel("src/App", "Application Workflow")],
                FilePaths = ["src/App/App.csproj", "src/App/Client.cs", "src/Data/Data.csproj",
                    "src/Data/Store.cs", "tests/Excluded.cs"],
                EligibleFilePaths = ["src/App/App.csproj", "src/App/Client.cs",
                    "src/Data/Data.csproj", "src/Data/Store.cs"],
                AnalyzedFilePaths = ["src/App/App.csproj", "src/App/Client.cs",
                    "src/Data/Data.csproj", "src/Data/Store.cs"]
            });
        typeof(RepoDashboardViewModel).GetField("_result", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(main.Dashboard, dashboardResult);
        typeof(RepoDashboardViewModel).GetMethod("Show", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(main.Dashboard, [dashboardResult]);
        var projectMap = main.Dashboard.Map;
        typeof(RepoProjectMapViewModel).GetField("_snapshot", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(projectMap, new RepoProjectPathsModel(
                ["src/App/App.csproj", "src/App/Client.cs", "src/Data/Data.csproj",
                    "src/Data/Store.cs", "tests/Excluded.cs"], ["src/App/Client.cs"]));
        typeof(RepoProjectMapViewModel).GetMethod("RebuildTree", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(projectMap, null);
        var appFolder = projectMap.TreeRoots.Single(item => item.Path == "src").Children
            .Single(item => item.Path == "src/App");
        var clientFile = appFolder.Children.Single(item => item.Path == "src/App/Client.cs");
        if (!appFolder.IsModule || !appFolder.IsChanged ||
            !projectMap.TreeRoots.Any(item => item.Path == "tests") ||
            !clientFile.IsChanged)
            throw new Exception("The project map must show module boundaries, tests and selected changes.");
        projectMap.SelectTreeItem(clientFile);
        if (projectMap.Components.Count != 2 || !projectMap.HasSourceTarget)
            throw new Exception("Selecting a file must reveal its analyzed components and source action.");
        projectMap.SelectComponentCommand.Execute(projectMap.Components.Single(node => node.Label == "Client"));
        if (projectMap.Outgoing.Count != 1 || projectMap.TraceRoots.Count != 1 ||
            !projectMap.Findings.Any(item => item.Title == "Sensitive output") ||
            projectMap.RelationStatus.Length != 0)
            throw new Exception("Selecting a component must reveal relations, a static path and related findings.");
        if (main.Dashboard.GraphNodes.Count != 2 || main.Dashboard.GraphEdges.Count != 1 ||
            main.Dashboard.VisibleFlows.Count != 0 ||
            !main.Dashboard.GraphNodes.Any(node => node.Label == "Application Workflow" &&
                                                  node.Kind.Contains("src/App", StringComparison.Ordinal)) ||
            main.Dashboard.Leaks.Count != 1 || main.Dashboard.Performance.Count != 1)
            throw new Exception("Module overview must show connected modules and arrows immediately.");
        var applicationModule = main.Dashboard.GraphNodes.Single(node => node.Node.ModuleId == "src/App");
        var dataModule = main.Dashboard.GraphNodes.Single(node => node.Node.ModuleId == "src/Data");
        if (applicationModule.X >= dataModule.X ||
            main.Dashboard.GraphEdges.Single().Edge.SourceId != "module:src/App")
            throw new Exception("Module layout must follow the evidenced source-to-target direction.");
        main.Dashboard.UpdateGraphViewport(500, 250);
        if (main.Dashboard.Zoom >= 1 || main.Dashboard.GraphWidth * main.Dashboard.Zoom > 500 ||
            main.Dashboard.GraphHeight * main.Dashboard.Zoom > 250)
            throw new Exception("The default module zoom must fit all module cards in the viewport.");
        var flowsExpander = dashboardView.FindName("FlowsExpander") as System.Windows.Controls.Expander;
        if (flowsExpander is null || flowsExpander.IsExpanded ||
            flowsExpander.Header is not System.Windows.Controls.StackPanel)
            throw new Exception("The flow list must be collapsed by default with its status visible in the header.");
        flowsExpander.IsExpanded = true;
        view.UpdateLayout();
        var dashboardLists = FindAll<System.Windows.Controls.ItemsControl>(dashboardView).ToList();
        string? ItemsPath(System.Windows.Controls.ItemsControl list) =>
            BindingOperations.GetBindingExpression(list, System.Windows.Controls.ItemsControl.ItemsSourceProperty)?
                .ParentBinding.Path?.Path;
        var expectedLists = new[] { nameof(RepoDashboardViewModel.VisibleFlows),
            nameof(RepoDashboardViewModel.Leaks), nameof(RepoDashboardViewModel.Performance),
            nameof(RepoDashboardViewModel.Recommendations), nameof(RepoDashboardViewModel.Exclusions) };
        if (expectedLists.Any(name => !dashboardLists.Any(list => list.GetType() ==
                typeof(System.Windows.Controls.ItemsControl) && ItemsPath(list) == name &&
                list.ItemTemplate is not null)) ||
            dashboardLists.Any(list => list is System.Windows.Controls.ListBox))
            throw new Exception("The information pane must use separate ItemsControls without ListBoxes.");
        var informationScroll = FindAll<System.Windows.Controls.ScrollViewer>(dashboardView)
            .Single(scroll => System.Windows.Controls.Grid.GetColumn(scroll) == 2);
        if (informationScroll.HorizontalScrollBarVisibility !=
            System.Windows.Controls.ScrollBarVisibility.Disabled)
            throw new Exception("The information pane must not show a horizontal scrollbar.");
        string?[] TemplateFields(string listName)
        {
            var list = dashboardLists.Single(item => ItemsPath(item) == listName);
            var button = (System.Windows.Controls.Button)list.ItemTemplate.LoadContent();
            var panel = (System.Windows.Controls.StackPanel)button.Content;
            return panel.Children.OfType<System.Windows.Controls.TextBlock>()
                .Select(block => BindingOperations.GetBinding(block,
                    System.Windows.Controls.TextBlock.TextProperty)?.Path?.Path).ToArray();
        }
        if (!TemplateFields(nameof(RepoDashboardViewModel.VisibleFlows))
                .SequenceEqual(["Endpoints", "Edge.Label", "Evidence"]))
            throw new Exception("Flow list must show its heading, relation and evidence in order.");
        var insightLists = new[] { nameof(RepoDashboardViewModel.Leaks),
            nameof(RepoDashboardViewModel.Performance), nameof(RepoDashboardViewModel.Recommendations) }
            .Select(name => dashboardLists.Single(item => ItemsPath(item) == name)).ToArray();
        if (insightLists.Select(list => list.ItemTemplate).Distinct().Count() != 1)
            throw new Exception("Leaks, performance suspicions and recommendations must share one item template.");
        foreach (var list in insightLists)
        {
            if (list.ItemTemplate.LoadContent() is not System.Windows.Controls.Expander expander ||
                expander.Content is not System.Windows.Controls.StackPanel detail ||
                 detail.Children.OfType<System.Windows.Controls.TextBlock>().Count() != 4 ||
                detail.Children.OfType<System.Windows.Controls.ItemsControl>().SingleOrDefault() is not
                    System.Windows.Controls.ItemsControl moduleLinks ||
                BindingOperations.GetBinding(moduleLinks,
                    System.Windows.Controls.ItemsControl.ItemsSourceProperty)?.Path?.Path != "ModuleLinks" ||
                moduleLinks.ItemTemplate.LoadContent() is not System.Windows.Controls.Button moduleButton ||
                BindingOperations.GetBinding(moduleButton,
                    System.Windows.Controls.Button.CommandProperty)?.Path?.Path !=
                    "DataContext.NavigateToInsightModuleCommand" ||
                BindingOperations.GetBinding((System.Windows.Controls.TextBlock)detail.Children[0],
                    System.Windows.Controls.TextBlock.TextProperty)?.Path?.Path != "Detail")
                throw new Exception("Each finding must expand its detail, impact and evidence in place.");
            expander.IsExpanded = true;
            if (!expander.IsExpanded) throw new Exception("Finding details must be expandable.");
        }
        main.Dashboard.SelectNodeCommand.Execute(main.Dashboard.GraphNodes.Single(node => node.Node.ModuleId == "src/App"));
        if (main.Dashboard.GraphEdges.Count != 1 || main.Dashboard.VisibleFlows.Count != 2 ||
            !main.Dashboard.GraphNodes.Any(node => node.IsSelected && node.IsModule))
            throw new Exception("Selecting a module must show only its related flows.");
        var flow = main.Dashboard.VisibleFlows.Single(item => item.Edge.Label == "writes");
        if (flow.Endpoints != "Helper → Store" || flow.Evidence != "src/App/Client.cs:1")
            throw new Exception("Flow list must expose source, target, relation and evidence separately.");
        main.Dashboard.SelectFlowCommand.Execute(flow);
        if (!main.Dashboard.FlowDetail.Contains("Store", StringComparison.Ordinal) ||
            !main.Dashboard.FlowDetail.Contains("src/App/Client.cs:1", StringComparison.Ordinal))
            throw new Exception("Individual data flows must show a readable, cited detail.");
        main.Dashboard.OpenGraphNode(main.Dashboard.GraphNodes.Single(node => node.Node.ModuleId == "src/App"));
        if (!main.Dashboard.IsModuleOpen || main.Dashboard.GraphNodes.Count != 2 ||
            main.Dashboard.GraphEdges.Count != 1 || main.Dashboard.VisibleFlows.Count != 0 ||
            main.Dashboard.Zoom is <= 0 or > 1 ||
            main.Dashboard.GraphNodes.Single(node => node.Node.Id == "client").X >=
            main.Dashboard.GraphNodes.Single(node => node.Node.Id == "helper").X)
            throw new Exception("Opening a module must show internal arrows before a component is selected.");
        main.Dashboard.SelectNodeCommand.Execute(main.Dashboard.GraphNodes.Single(node => node.Node.Id == "client"));
        if (main.Dashboard.GraphEdges.Count != 1 || main.Dashboard.VisibleFlows.Count != 1)
            throw new Exception("Selecting a component must show only its internal flows.");
        main.Dashboard.NavigateBreadcrumbCommand.Execute(main.Dashboard.Breadcrumbs[0]);
        if (main.Dashboard.IsModuleOpen || main.Dashboard.GraphNodes.Count != 2 || main.Dashboard.GraphEdges.Count != 1)
            throw new Exception("Back navigation must restore the selected module overview.");
        if (main.Dashboard.GraphWidth * main.Dashboard.Zoom > 500)
            throw new Exception("Returning to modules must restore a zoom that fits the overview.");
        var leakLinks = main.Dashboard.Leaks.Single().ModuleLinks;
        if (leakLinks.Count != 2 || leakLinks[0].ModuleId != "src/App" ||
            leakLinks[1].ModuleId != "src/Data" ||
            main.Dashboard.Performance.Single().ModuleLinks.Single().ModuleId != "src/App" ||
            main.Dashboard.Recommendations.Single().ModuleLinks.Count != 0)
            throw new Exception("Findings must link only their evidenced source and target modules.");
        RepoDashboardGraphNodeModel? focusedNode = null;
        main.Dashboard.GraphNodeFocusRequested += node => focusedNode = node;
        main.Dashboard.NavigateToInsightModuleCommand.Execute(leakLinks[1]);
        if (!main.Dashboard.IsModuleOpen || focusedNode?.Node.Id != "store" ||
            !main.Dashboard.GraphNodes.Single(node => node.Node.Id == "store").IsSelected ||
            !main.Dashboard.SelectedDetail.Contains("Sensitive output", StringComparison.Ordinal) ||
            main.Dashboard.Leaks.Single().ModuleLinks.Count != 2 ||
            !main.Dashboard.Leaks.Single().OriginSummary.Contains("Client → Store", StringComparison.Ordinal))
            throw new Exception("Finding links must show and focus the evidenced component and suspected path.");
        main.Dashboard.FileSearchQuery = "store.cs";
        if (main.Dashboard.FileSearchResults.Count != 1 ||
            main.Dashboard.FileSearchResults.Single().Path != "src/Data/Store.cs" ||
            !main.Dashboard.IsFileSearchPopupOpen)
            throw new Exception("File search must find a file by name regardless of case.");
        var resultList = (System.Windows.Controls.ItemsControl)
            ((System.Windows.Controls.ScrollViewer)
                ((System.Windows.Controls.Border)fileSearchPopup.Child).Child).Content;
        var resultButton = (System.Windows.Controls.Button)resultList.ItemTemplate.LoadContent();
        resultButton.DataContext = main.Dashboard.FileSearchResults.Single();
        resultButton.RaiseEvent(new RoutedEventArgs(
            System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        if (focusedNode?.Node.Id != "store" ||
            !main.Dashboard.SelectedDetail.Contains("src/Data/Store.cs", StringComparison.Ordinal) ||
            main.Dashboard.IsFileSearchPopupOpen)
            throw new Exception("Selecting a file must focus its component and show its path.");
        main.Dashboard.FileSearchQuery = "excluded.cs";
        var excludedFile = main.Dashboard.FileSearchResults.Single();
        main.Dashboard.FindFileCommand.Execute(excludedFile);
        if (!main.Dashboard.SelectedDetail.Contains("tests/Excluded.cs", StringComparison.Ordinal) ||
            !main.Dashboard.SelectedDetail.Contains(excludedFile.Status, StringComparison.Ordinal) ||
            main.Dashboard.GraphNodes.Count != 2)
            throw new Exception("Excluded files must remain searchable with an explicit status.");
        main.Dashboard.FileSearchQuery = string.Empty;
        var layoutEvidence = new RepoDashboardEvidenceModel("src/flow.cs", 1);
        var layoutNodes = new[]
        {
            new RepoDashboardNodeModel("module:a", "Input", "module", layoutEvidence) { ModuleId = "a" },
            new RepoDashboardNodeModel("module:b", "Processing", "module", layoutEvidence) { ModuleId = "b" },
            new RepoDashboardNodeModel("module:c", "Review", "module", layoutEvidence) { ModuleId = "c" },
            new RepoDashboardNodeModel("module:d", "Isolated", "module", layoutEvidence) { ModuleId = "d" }
        };
        var layoutEdges = new[]
        {
            new RepoDashboardEdgeModel("module:a", "module:b", "flows", layoutEvidence),
            new RepoDashboardEdgeModel("module:b", "module:c", "flows", layoutEvidence),
            new RepoDashboardEdgeModel("module:c", "module:b", "flows", layoutEvidence)
        };
        var semanticLayout = RepoDashboardGraphLayout.Arrange(layoutNodes, layoutEdges, null, true)
            .ToDictionary(node => node.Node.Id);
        if (semanticLayout["module:a"].X >= semanticLayout["module:b"].X ||
            semanticLayout["module:b"].X != semanticLayout["module:c"].X ||
            semanticLayout["module:d"].Y <= semanticLayout["module:c"].Y)
            throw new Exception("Connected modules, cycles and isolated modules need distinct layout positions.");
        var complexModule = new RepoDashboardModuleModel("src/Complex", "Workflow", "src/Complex", 30);
        var complexEvidence = new RepoDashboardEvidenceModel("src/Complex/Main.cs", 1);
        var complexNodes = Enumerable.Range(0, 30).Select(index =>
            new RepoDashboardNodeModel($"complex:{index}", $"Component {index}", "service", complexEvidence)
            { ModuleId = complexModule.Id }).ToArray();
        var complexEdges = Enumerable.Range(0, 29).Select(index =>
            new RepoDashboardEdgeModel($"complex:{index}", $"complex:{index + 1}", "calls", complexEvidence))
            .ToArray();
        var complexResult = new RepoDashboardResultModel("complex", DateTimeOffset.UtcNow, "", "",
            complexNodes, complexEdges, [], 30, 30, [], null) { Modules = [complexModule] };
        typeof(RepoDashboardViewModel).GetField("_result", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(main.Dashboard, complexResult);
        typeof(RepoDashboardViewModel).GetMethod("Show", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(main.Dashboard, [complexResult]);
        main.Dashboard.SelectNodeCommand.Execute(main.Dashboard.GraphNodes.Single());
        main.Dashboard.OpenGraphNode(main.Dashboard.GraphNodes.Single(node => node.IsModule));
        if (main.Dashboard.GraphNodes.Count is < 2 or > 8 ||
            main.Dashboard.GraphNodes.Any(node => !node.IsGroup) || main.Dashboard.GraphWidth > 1500)
            throw new Exception("Complex module detail must open as a bounded group overview.");
        main.Dashboard.SelectNodeCommand.Execute(main.Dashboard.GraphNodes[0]);
        if (!main.Dashboard.GraphNodes.Any(node => node.IsSelected && node.IsGroup) ||
            main.Dashboard.VisibleFlows.Count == 0)
            throw new Exception("A selected group must expose its related flows and be openable.");
        main.Dashboard.OpenGraphNode(main.Dashboard.GraphNodes.Single(node => node.IsSelected));
        if (main.Dashboard.GraphNodes.Count > 12 || main.Dashboard.GraphNodes.Any(node => node.IsGroup) ||
            main.Dashboard.Breadcrumbs.Count != 3 ||
            main.Dashboard.Breadcrumbs[0].IsCurrent ||
            main.Dashboard.Breadcrumbs[0].Label != rootBreadcrumbLabel ||
            main.Dashboard.Breadcrumbs[1].Label != "Workflow" ||
            !main.Dashboard.Breadcrumbs[2].IsCurrent)
            throw new Exception("Opening a group must reveal a compact detail level with breadcrumbs.");
        if (breadcrumbTrail?.ItemsSource != main.Dashboard.Breadcrumbs ||
            breadcrumbTrail.Visibility != Visibility.Visible ||
            breadcrumbTrail.ItemTemplate is null ||
            System.Windows.Controls.Grid.GetRow(breadcrumbTrail) != 0 ||
            breadcrumbTrail.HorizontalAlignment != HorizontalAlignment.Stretch)
            throw new Exception("The module location must render as an interactive breadcrumb trail.");
        var breadcrumbTemplate = breadcrumbTrail.ItemTemplate.LoadContent() as System.Windows.Controls.StackPanel;
        var breadcrumbButton = breadcrumbTemplate?.Children.OfType<System.Windows.Controls.Button>().SingleOrDefault();
        if (breadcrumbButton is null ||
            BindingOperations.GetBinding(breadcrumbButton, System.Windows.Controls.Button.CommandProperty)?
                .Path?.Path != "DataContext.NavigateBreadcrumbCommand" ||
            BindingOperations.GetBinding(breadcrumbButton,
                System.Windows.Controls.Button.CommandParameterProperty) is null)
            throw new Exception("Ancestor breadcrumbs must invoke the level navigation command.");
        main.Dashboard.NavigateBreadcrumbCommand.Execute(main.Dashboard.Breadcrumbs[1]);
        if (main.Dashboard.GraphNodes.Count is < 2 or > 8 ||
            !main.Dashboard.IsModuleOpen || main.Dashboard.Breadcrumbs.Count != 2)
            throw new Exception("Back navigation must restore the group overview one level at a time.");
        main.Dashboard.OpenGraphNode(main.Dashboard.GraphNodes.Single(node => node.IsSelected));
        main.Dashboard.NavigateBreadcrumbCommand.Execute(main.Dashboard.Breadcrumbs[0]);
        if (main.Dashboard.IsModuleOpen || main.Dashboard.Breadcrumbs.Count != 1 ||
            main.Dashboard.Breadcrumbs[0].Label != rootBreadcrumbLabel ||
            !main.Dashboard.Breadcrumbs[0].IsCurrent || main.Dashboard.GraphNodes.Count != 1)
            throw new Exception("The root breadcrumb must jump directly to the module overview.");
        main.OpenDiffCommand.Execute(null);
        view.UpdateLayout();
        if (main.IsDashboardOpen || !main.IsWorkspaceOpen || main.Workspace.IsDashboardActive ||
            !main.IsDiffOpen || dashboardView.Visibility != Visibility.Collapsed ||
            Find<DiffDocumentView>(content)?.Visibility != Visibility.Visible ||
            Find<RepositoryView>(content)?.Visibility != Visibility.Visible)
            throw new Exception("The diff toolbar button must restore the default workspace view.");
        main.OpenSettingsCommand.Execute(null);
        if (!main.IsSettingsOpen || main.IsWorkspaceOpen)
            throw new Exception("Settings navigation must show the settings view.");
        var promptPage = main.Settings.Groups.SelectMany(group => group.Pages)
            .OfType<AiPromptSettingsViewModel>().Single();
        main.Settings.SelectedPage = promptPage;
        var settingsView = Find<SettingsView>(content) ?? throw new Exception("Settings view was not found.");
        var promptTemplate = settingsView.Resources[new DataTemplateKey(typeof(AiPromptSettingsViewModel))] as DataTemplate;
        if (promptTemplate?.LoadContent() is not AiPromptSettingsView promptView)
            throw new Exception("AI prompt page must use its settings view template.");
        promptView.DataContext = promptPage;
        promptView.Measure(new Size(900, 900));
        promptView.Arrange(new Rect(0, 0, 900, 900));
        promptView.UpdateLayout();
        if (Find<System.Windows.Controls.Expander>(promptView) is not null)
            throw new Exception("AI explanations must be visible without expandable controls.");
        var responseBox = Find<System.Windows.Controls.TextBox>(promptView);
        var responseBinding = responseBox is null ? null :
            BindingOperations.GetBindingExpression(responseBox, System.Windows.Controls.TextBox.TextProperty);
        if (responseBinding?.ParentBinding.Mode != BindingMode.OneWay ||
            responseBox?.Text != promptPage.ResponseExample || responseBinding?.HasError != false)
            throw new Exception("AI response example must render with a valid one-way binding.");
        var wikiText = FindAll<System.Windows.Controls.TextBlock>(promptView).ToList();
        var stepNumber = wikiText.Single(block => block.Text == "01");
        var stepLabel = wikiText.Single(block => block.Text == promptPage.Text["AiWikiInputTitle"]);
        var formatTitle = wikiText.Single(block => block.Text == promptPage.Text["AiWikiFormatTitle"]);
        var formatLead = wikiText.Single(block => block.Text == promptPage.Text["AiWikiFormatSummary"]);
        var formatBody = wikiText.Single(block => block.Text == promptPage.Text["AiWikiFormat"]);
        if (Math.Abs(stepNumber.TranslatePoint(new Point(), promptView).Y -
                     stepLabel.TranslatePoint(new Point(), promptView).Y) > 1 ||
            formatTitle.FontSize <= formatLead.FontSize || formatLead.FontSize <= formatBody.FontSize)
            throw new Exception("AI wiki step labels and section text must have a clear visual hierarchy.");
        main.Settings.BackToWorkspaceCommand.Execute(null);
        if (main.IsSettingsOpen || !main.IsWorkspaceOpen)
            throw new Exception("Back navigation must restore the workspace view.");
        var pendingAnalysis = new TaskCompletionSource();
        main.Workspace.Repository.ContextChanged += () => pendingAnalysis.Task;
        var currentChanges = main.Workspace.Repository.ShowCurrentCommand;
        currentChanges.Execute(null);
        if (currentChanges.CanExecute(null))
            throw new Exception("Current changes must be disabled while its analysis is loading.");
        pendingAnalysis.SetResult();
        if (!currentChanges.CanExecute(null))
            throw new Exception("Current changes must be enabled after its analysis finishes.");
        app.Shutdown();
    }
    catch (Exception exception)
    {
        compositionError = exception;
    }
});
compositionThread.SetApartmentState(ApartmentState.STA);
compositionThread.IsBackground = true;
compositionThread.Start();
if (!compositionThread.Join(TimeSpan.FromMinutes(1)))
    throw new TimeoutException("Workspace composition test exceeded one minute.");
if (compositionError is not null) throw compositionError;
Console.WriteLine("PASS workspace views declare their view model bindings");

var preferenceStore = new InMemoryPreferencesStore(new AppPreferencesModel([], Font: "Unknown"));
var preferences = new PreferencesStateService(new PreferencesService(preferenceStore));
await preferences.LoadAsync();
if (preferences.Font != "Cascadia Code") throw new Exception("Legacy font values must use the supported default.");
preferences.SetLanguage("Deutsch");
preferences.SetTheme("Dark");
preferences.AddRecent("repository-a");
await preferences.FlushAsync();
if (preferenceStore.Writes.Count != 3 || preferenceStore.Current.Language != "Deutsch" ||
    preferenceStore.Current.Theme != "Dark" || preferenceStore.Current.RecentRepositories.Single() != "repository-a" ||
    preferences.Text["Appearance"] != "Darstellung")
    throw new Exception("Preference changes must be saved in order and reflected in localized settings.");
Console.WriteLine("PASS preferences load legacy values and serialize updates");

var dialogs = new RecordingDialogService();
dialogs.Answers.Enqueue("ALLOW");
dialogs.Answers.Enqueue("ALLOW");
var consent = new AiConsentService(preferences, dialogs, new WorkspaceStatusViewModel());
var repositoryRoot = Path.Combine(Path.GetTempPath(), "GrimmDiff-consent-" + Guid.NewGuid().ToString("N"));
var firstRepository = Path.Combine(repositoryRoot, "repo");
var siblingRepository = Path.Combine(repositoryRoot, "repo-other");
var preview = new AiAnalysisPreviewModel(2, 1, 1, 40);
if (!consent.Approve(firstRepository, preview) || !consent.Approve(firstRepository, preview) ||
    !consent.Approve(siblingRepository, preview) || dialogs.Questions != 2)
    throw new Exception("Repository approval must be reused only for the same repository and policy.");
consent.Revoke(firstRepository);
await preferences.FlushAsync();
if (preferences.Approvals.Count != 1 || !preferences.Approvals[0].RepositoryId.StartsWith(siblingRepository,
        StringComparison.OrdinalIgnoreCase))
    throw new Exception("Revoking a repository must preserve approvals for sibling paths.");
Console.WriteLine("PASS AI approval reuse and repository-scoped revocation");
dialogs.Answers.Enqueue("ALLOW");
var dashboardInventory = new RepoDashboardInventoryModel(firstRepository, "snapshot", 1,
    [new RepoDashboardFileModel("src/Service.cs", "class Service {}")], []);
if (!consent.ApproveDashboard(dashboardInventory) || !consent.ApproveDashboard(dashboardInventory) ||
    dialogs.Questions != 3 || preferences.Approvals.Count != 2)
    throw new Exception("Dashboard approval must be separate from diff approval and reused per repository.");
consent.Revoke(firstRepository);
if (preferences.Approvals.Count != 1)
    throw new Exception("Revocation must remove the dashboard approval.");
Console.WriteLine("PASS dashboard approval is separate and revocable");

var cacheTestRoot = Path.Combine(Path.GetTempPath(), "GrimmDiff-dashboard-cache-" + Guid.NewGuid().ToString("N"));
var cacheRepository = Path.Combine(cacheTestRoot, "repository");
var cacheDirectory = Path.Combine(cacheTestRoot, "saved-results");
Directory.CreateDirectory(cacheRepository);
try
{
    var cache = new RepoDashboardCacheService(cacheDirectory);
    var savedResult = new RepoDashboardResultModel("snapshot-one", DateTimeOffset.UtcNow,
        "Observed architecture", "Suggested architecture",
        [new RepoDashboardNodeModel("source", "Source", "service",
            new RepoDashboardEvidenceModel("src/Service.cs", 1)) { ModuleId = "src" }], [],
        [new RepoDashboardInsightModel("performance", "Repeated work", "Static suspicion", "May be slow",
            new RepoDashboardEvidenceModel("src/Service.cs", 1)) { SourceNodeId = "source" }],
        2, 2, [], null)
    {
        Modules = [new RepoDashboardModuleModel("src", "Source Processing", "src", 2)],
        FilePaths = ["src/Service.cs", "tests/Excluded.cs"],
        EligibleFilePaths = ["src/Service.cs"],
        AnalyzedFilePaths = ["src/Service.cs"]
    };
    await cache.SaveAsync(cacheRepository, savedResult);
    var restored = await new RepoDashboardCacheService(cacheDirectory).LoadAsync(cacheRepository);
    if (restored?.SnapshotId != "snapshot-one" ||
        restored.Modules.Single().Label != "Source Processing" ||
        restored.Insights.Single().SourceNodeId != "source" ||
        !restored.FilePaths.Contains("tests/Excluded.cs") ||
        !restored.AnalyzedFilePaths.Contains("src/Service.cs") ||
        await cache.LoadAsync(Path.Combine(cacheTestRoot, "another-repository")) is not null ||
        Directory.EnumerateFiles(cacheRepository, "*", SearchOption.AllDirectories).Any())
        throw new Exception("Dashboard results must survive a new cache instance without writing into the repository.");
    var cacheFile = Directory.GetFiles(cacheDirectory, "*.json").Single();
    var legacyCache = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(cacheFile))!.AsObject();
    var legacyInsight = legacyCache["Result"]!["Insights"]!.AsArray()[0]!.AsObject();
    legacyInsight.Remove("SourceNodeId");
    legacyInsight.Remove("TargetNodeId");
    await File.WriteAllTextAsync(cacheFile, legacyCache.ToJsonString());
    if ((await cache.LoadAsync(cacheRepository))?.Insights.Single().SourceNodeId is not null)
        throw new Exception("Older dashboard results must load without insight node references.");
    legacyCache["Version"] = 1;
    await File.WriteAllTextAsync(cacheFile, legacyCache.ToJsonString());
    if (await cache.LoadAsync(cacheRepository) is not null)
        throw new Exception("Dashboard results created before test filtering must require a new scan.");
    await File.WriteAllTextAsync(cacheFile, "broken JSON");
    if (await cache.LoadAsync(cacheRepository) is not null)
        throw new Exception("A damaged dashboard cache must be ignored.");
    var rejectedInsideRepository = false;
    try { await cache.SaveAsync(cacheTestRoot, savedResult); }
    catch (InvalidOperationException) { rejectedInsideRepository = true; }
    if (!rejectedInsideRepository)
        throw new Exception("Dashboard cache must never be written beneath the repository root.");
}
finally
{
    if (cacheTestRoot.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase))
        Directory.Delete(cacheTestRoot, true);
}
Console.WriteLine("PASS dashboard results persist outside each repository and reload safely");
