using Boyut.App.Controls;
using Boyut.App.Services;
using Boyut.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;

namespace Boyut.App.Views;

public sealed partial class ChangesPage : Page, IRefreshable
{
    private const double MinDetailsWidth = 320;
    private const double MinTreeWidth = 420;
    private double dragStartWidth;

    public ChangesPage()
    {
        InitializeComponent();
        ViewModel.RowRevealed += (_, row) => DiffList.ScrollIntoView(row);
        DetailsPane.Width = Math.Clamp(SettingsStore.Current.ChangesDetailsWidth, MinDetailsWidth, 1600);
    }

    public ChangesViewModel ViewModel => ChangesViewModel.Current;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.Refresh();
    }

    public void Refresh() => ViewModel.Refresh();

    private void OnTrendPointClicked(object? sender, TrendPoint point) => ViewModel.SelectTrendPoint(point);

    private void OnDiffTileHovered(object? sender, TreemapTile? tile) => ViewModel.UpdateMapHover(tile);

    private void OnDiffTileInvoked(object? sender, TreemapTile tile) => ViewModel.OpenDiffTile(tile);

    // ---- splitter ---------------------------------------------------------------------------

    private double ClampDetails(double width)
    {
        double max = Math.Max(MinDetailsWidth, Body.ActualWidth - MinTreeWidth - Splitter.ActualWidth);
        return Math.Clamp(width, MinDetailsWidth, max);
    }

    private void OnBodySizeChanged(object sender, SizeChangedEventArgs e) =>
        DetailsPane.Width = ClampDetails(SettingsStore.Current.ChangesDetailsWidth);

    private void OnSplitterDragStarted(object? sender, EventArgs e) => dragStartWidth = DetailsPane.ActualWidth;

    private void OnSplitterDragging(object? sender, double offset) => DetailsPane.Width = ClampDetails(dragStartWidth - offset);

    private void OnSplitterDragCompleted(object? sender, EventArgs e) => SaveDetailsWidth(DetailsPane.Width);

    private void OnSplitterReset(object? sender, EventArgs e)
    {
        DetailsPane.Width = ClampDetails(AppSettings.DefaultTreeDetailsWidth);
        SaveDetailsWidth(AppSettings.DefaultTreeDetailsWidth);
    }

    private static void SaveDetailsWidth(double width)
    {
        if (double.IsNaN(width) || width <= 0) return;
        SettingsStore.Current.ChangesDetailsWidth = width;
        SettingsStore.Save();
    }

    // ---- list & context menu ----------------------------------------------------------------

    private void OnRowDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (ViewModel.SelectedRow is { } row) ViewModel.Toggle(row);
    }

    private void OnListKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (ViewModel.SelectedRow is not { } row) return;
        switch (e.Key)
        {
            case VirtualKey.Right: ViewModel.Expand(row); e.Handled = true; break;
            case VirtualKey.Left: ViewModel.Collapse(row); e.Handled = true; break;
            case VirtualKey.Enter: ViewModel.Toggle(row); e.Handled = true; break;
        }
    }

    private void OnRowMenuOpening(object? sender, object e)
    {
        if ((sender as MenuFlyout)?.Target?.DataContext is DiffRow { IsMore: false } row)
            ViewModel.SelectedRow = row;
    }

    private void OnRevealInTreeClick(object sender, RoutedEventArgs e) => ViewModel.RevealInTreeCommand.Execute(null);
    private void OnRevealInExplorerClick(object sender, RoutedEventArgs e) => ViewModel.RevealInExplorerCommand.Execute(null);
    private void OnCopyPathClick(object sender, RoutedEventArgs e) => ViewModel.CopyPathCommand.Execute(null);
    private void OnOpenTerminalClick(object sender, RoutedEventArgs e) => ViewModel.OpenTerminalCommand.Execute(null);
    private async void OnRecycleClick(object sender, RoutedEventArgs e) => await ViewModel.RecycleSelectedAsync(XamlRoot);
}
