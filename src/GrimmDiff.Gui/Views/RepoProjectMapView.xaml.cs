using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using GrimmDiff.Gui.Models;
using GrimmDiff.Gui.ViewModels;
using ICSharpCode.AvalonEdit;

namespace GrimmDiff.Gui.Views;

public partial class RepoProjectMapView : UserControl
{
    private readonly TextEditor _editor;

    public RepoProjectMapView()
    {
        InitializeComponent();
        _editor = new TextEditor
        {
            IsReadOnly = true,
            ShowLineNumbers = true,
            WordWrap = false,
            FontSize = 13,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        _editor.SetResourceReference(ForegroundProperty, "Primary");
        _editor.SetResourceReference(BackgroundProperty, "Background");
        _editor.SetResourceReference(FontFamilyProperty, "AppFontFamily");
        _editor.Options.EnableHyperlinks = false;
        _editor.Options.EnableEmailHyperlinks = false;
        _editor.Options.EnableTextDragDrop = false;
        SourceHost.Content = _editor;
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is RepoProjectMapViewModel oldMap) oldMap.PropertyChanged -= OnMapChanged;
        if (e.NewValue is RepoProjectMapViewModel map)
        {
            map.PropertyChanged += OnMapChanged;
            UpdateSource(map);
        }
    }

    private void OnMapChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RepoProjectMapViewModel.SourceText) &&
            sender is RepoProjectMapViewModel map) UpdateSource(map);
    }

    private void UpdateSource(RepoProjectMapViewModel map)
    {
        _editor.ShowLineNumbers = !map.SourceIsExcerpt;
        _editor.Text = map.SourceText;
        if (_editor.Document.LineCount == 0) return;
        var line = Math.Clamp(map.SourceTargetLine - map.SourceFirstLine + 1, 1, _editor.Document.LineCount);
        _editor.TextArea.Caret.Line = line;
        _editor.ScrollToLine(line);
    }

    private void OnTreeSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is RepoProjectMapViewModel map && e.NewValue is RepoProjectTreeItemModel item)
            map.SelectTreeItem(item);
    }

    private void OnMapSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var compact = MapRoot.ActualWidth < 700;
        MapRoot.ColumnDefinitions[0].Width = compact ? new GridLength(1, GridUnitType.Star) :
            new GridLength(300);
        MapRoot.ColumnDefinitions[1].Width = compact ? new GridLength(0) : new GridLength(4);
        MapRoot.ColumnDefinitions[2].MinWidth = compact ? 0 : 320;
        MapRoot.ColumnDefinitions[2].Width = compact ? new GridLength(0) :
            new GridLength(1, GridUnitType.Star);
        MapRoot.RowDefinitions[0].Height = compact ? new GridLength(240) :
            new GridLength(1, GridUnitType.Star);
        MapRoot.RowDefinitions[1].Height = compact ? new GridLength(1, GridUnitType.Star) :
            new GridLength(0);
        Grid.SetRow(DetailPane, compact ? 1 : 0);
        Grid.SetColumn(DetailPane, compact ? 0 : 2);
        DetailPane.Margin = compact ? new Thickness(0, 16, 0, 0) : new Thickness(16, 0, 0, 0);
        TreePane.Margin = compact ? new Thickness(0) : new Thickness(0, 0, 12, 0);
        MapSplitter.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
    }
}
