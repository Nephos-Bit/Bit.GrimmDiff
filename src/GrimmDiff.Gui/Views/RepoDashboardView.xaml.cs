using System.Windows.Controls;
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
