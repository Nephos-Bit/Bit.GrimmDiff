using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GrimmDiff.Gui.Models;
using GrimmDiff.Gui.ViewModels;

namespace GrimmDiff.Gui.Views;

public partial class RepoDashboardView : UserControl
{
    public RepoDashboardView()
    {
        InitializeComponent();
        DataContextChanged += OnDashboardContextChanged;
    }

    private void OnDashboardContextChanged(object sender, System.Windows.DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is RepoDashboardViewModel previous)
            previous.GraphNodeFocusRequested -= FocusGraphNode;
        if (e.NewValue is RepoDashboardViewModel dashboard)
            dashboard.GraphNodeFocusRequested += FocusGraphNode;
    }

    private void FocusGraphNode(RepoDashboardGraphNodeModel node)
    {
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (DataContext is not RepoDashboardViewModel dashboard ||
                !dashboard.GraphNodes.Contains(node)) return;
            GraphScrollViewer.UpdateLayout();
            var scale = dashboard.Zoom;
            GraphScrollViewer.ScrollToHorizontalOffset(
                Math.Max(0, (node.X + 125) * scale - GraphScrollViewer.ViewportWidth / 2));
            GraphScrollViewer.ScrollToVerticalOffset(
                Math.Max(0, (node.Y + 35) * scale - GraphScrollViewer.ViewportHeight / 2));
        }, DispatcherPriority.Loaded);
    }

    private void OnGraphNodeDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is Button { DataContext: RepoDashboardGraphNodeModel node } &&
            DataContext is RepoDashboardViewModel dashboard)
        {
            dashboard.OpenGraphNode(node);
            e.Handled = true;
        }
    }

    private void OnGraphNodeKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (sender is Button { DataContext: RepoDashboardGraphNodeModel node } &&
            DataContext is RepoDashboardViewModel dashboard)
        {
            dashboard.OpenGraphNode(node);
            e.Handled = true;
        }
    }

    private void OnFileSearchFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (DataContext is RepoDashboardViewModel dashboard)
            dashboard.OpenFileSearchPopup();
    }

    private void OnFileSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not RepoDashboardViewModel dashboard) return;
        if (e.Key == Key.Escape)
        {
            dashboard.IsFileSearchPopupOpen = false;
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && dashboard.FileSearchResults.Count > 0)
        {
            dashboard.FindFileCommand.Execute(dashboard.FileSearchResults[0]);
            e.Handled = true;
        }
    }

    private void OnFileSearchResultClick(object sender, System.Windows.RoutedEventArgs e)
    {
        if (sender is Button { DataContext: RepoDashboardFileSearchItemModel item } &&
            DataContext is RepoDashboardViewModel dashboard)
            dashboard.FindFileCommand.Execute(item);
    }

    private void OnGraphViewportSizeChanged(object sender, System.Windows.SizeChangedEventArgs e)
    {
        if (DataContext is RepoDashboardViewModel dashboard)
            dashboard.UpdateGraphViewport(GraphScrollViewer.ActualWidth, GraphScrollViewer.ActualHeight);
    }

    private void OnGraphViewportLoaded(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is RepoDashboardViewModel dashboard)
            dashboard.UpdateGraphViewport(GraphScrollViewer.ActualWidth, GraphScrollViewer.ActualHeight);
    }
}
