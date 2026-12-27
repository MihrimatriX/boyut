using Boyut.App.Controls;
using Boyut.App.Services;
using Boyut.App.ViewModels;
using Boyut.Core.Localization;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;
using Windows.UI.Core;

namespace Boyut.App.Views;

public sealed partial class TreePage : Page, IRefreshable
{
    private const double MinDetailsWidth = 340;
    private const double MinTreeWidth = 420;
    private TreeRow? menuRow;
    private ResultRow? menuFile;
    private double dragStartWidth;

    public TreePage()
    {
        InitializeComponent();
        ViewModel.RowRevealed += (_, row) => TreeList.ScrollIntoView(row);
        DetailsPane.Width = Math.Clamp(SettingsStore.Current.TreeDetailsWidth, MinDetailsWidth, 1600);
        DetailsTabs.SelectedItem = DetailsTabs.Items[ViewModel.DetailsTab];
        PointerPressed += OnPagePointerPressed;
    }

    public TreeViewModel ViewModel => TreeViewModel.Current;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.ApplyPendingReveal();
    }

    public void Refresh() => ViewModel.ApplyPendingReveal();

    private void OnGoHome(object sender, RoutedEventArgs e) => App.MainWindow?.Navigate("home");

    private void OnCrumbClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (args.Item is Crumb crumb) ViewModel.OpenCrumb(crumb);
    }

    private void OnPagePointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var props = e.GetCurrentPoint(this).Properties;
        if (props.IsXButton1Pressed && ViewModel.CanGoBack)
        {
            ViewModel.GoBackCommand.Execute(null);
            e.Handled = true;
        }
        else if (props.IsXButton2Pressed && ViewModel.CanGoForward)
        {
            ViewModel.GoForwardCommand.Execute(null);
            e.Handled = true;
        }
    }

    // ---- editable address bar ---------------------------------------------------------------

    private void OnEditPathClick(object sender, RoutedEventArgs e)
    {
        PathCrumbs.Visibility = Visibility.Collapsed;
        EditPathButton.Visibility = Visibility.Collapsed;
        PathEditBox.Text = ViewModel.SelectedPath;
        PathEditBox.Visibility = Visibility.Visible;
        PathEditBox.Focus(FocusState.Programmatic);
        PathEditBox.SelectAll();
    }

    private void ExitPathEdit()
    {
        PathEditBox.Visibility = Visibility.Collapsed;
        PathCrumbs.Visibility = Visibility.Visible;
        EditPathButton.Visibility = Visibility.Visible;
    }

    private void OnPathEditKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            string typed = PathEditBox.Text;
            ExitPathEdit();
            ViewModel.JumpToPath(typed);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Escape)
        {
            ExitPathEdit();
            e.Handled = true;
        }
    }

    private void OnPathEditLostFocus(object sender, RoutedEventArgs e) => ExitPathEdit();

    // ---- details pane -----------------------------------------------------------------------

    private void OnDetailsTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        int tab = sender.Items.IndexOf(sender.SelectedItem);
        if (tab >= 0) ViewModel.DetailsTab = tab;
    }

    private void OnTileInvoked(object? sender, TreemapTile tile) => ViewModel.OpenTile(tile.Node);

    private void OnTileHovered(object? sender, TreemapTile? tile) => ViewModel.UpdateHoverTile(tile);

    private void OnTileRightTapped(object? sender, TreemapTileContextEventArgs e)
    {
        if (e.Tile.Node < 0) return;
        int node = e.Tile.Node;
        string? path = ViewModel.PathOf(node);
        if (path is null) return;

        var menu = new MenuFlyout();
        AddMenuItem(menu, e.Tile.IsDirectory ? L.T("Klasöre gir") : L.T("Ağaçta seç"), "\uE8B7", () => ViewModel.OpenTile(node));
        AddMenuItem(menu, L.T("Gezgin'de göster"), "\uE838", () => FileActions.Reveal(path));
        AddMenuItem(menu, L.T("Aç"), "\uE8E5", () => FileActions.Open(path));
        AddMenuItem(menu, L.T("Yolu kopyala"), "\uE8C8", () => FileActions.CopyText(path));
        if (ViewModel.FolderPathOf(node) is { } folder)
            AddMenuItem(menu, L.T("Terminalde aç"), "\uE756", () => FileActions.OpenTerminal(folder));
        AddMenuItem(menu, L.T("Bu klasörde ara"), "\uE721", () => ViewModel.SearchInNode(node));
        if (node > 0)
        {
            menu.Items.Add(new MenuFlyoutSeparator());
            AddMenuItem(menu, L.T("Geri Dönüşüm'e taşı"), "\uE74D", () => _ = FileActions.RecycleAsync([node], XamlRoot));
        }
        menu.ShowAt(e.Anchor, new FlyoutShowOptions { Position = e.Position });
    }

    private static void AddMenuItem(MenuFlyout menu, string text, string glyph, Action click)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
        item.Click += (_, _) => click();
        menu.Items.Add(item);
    }

    private void OnContentClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: int node }) ViewModel.OpenTile(node);
    }

    private void OnTypeRowClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string token } && token.Length > 0) ViewModel.SearchByFilter(token);
    }

    /// <summary>The tree keeps at least <see cref="MinTreeWidth"/>; the pane takes what the user dragged it to, within that.</summary>
    private double ClampDetails(double width)
    {
        double max = Math.Max(MinDetailsWidth, Body.ActualWidth - MinTreeWidth - Splitter.ActualWidth);
        return Math.Clamp(width, MinDetailsWidth, max);
    }

    private void OnBodySizeChanged(object sender, SizeChangedEventArgs e) =>
        DetailsPane.Width = ClampDetails(SettingsStore.Current.TreeDetailsWidth);

    private void OnSplitterDragStarted(object? sender, EventArgs e) => dragStartWidth = DetailsPane.ActualWidth;

    // The pane is on the right: dragging the splitter left makes it wider.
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
        SettingsStore.Current.TreeDetailsWidth = width;
        SettingsStore.Save();
    }

    // ---- tree & multi-selection -------------------------------------------------------------

    private List<TreeRow> SelectedRows() => TreeList.SelectedItems.OfType<TreeRow>().Where(r => !r.IsMore).ToList();

    private void OnTreeSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.UpdateSelection(SelectedRows());

    private void OnCopySelectedPathsClick(object sender, RoutedEventArgs e)
    {
        var paths = SelectedRows().Select(r => ViewModel.PathOf(r.Node)).OfType<string>().ToList();
        if (paths.Count > 0) FileActions.CopyText(string.Join(Environment.NewLine, paths));
    }

    private async void OnRecycleMultiClick(object sender, RoutedEventArgs e)
    {
        var nodes = SelectedRows().Where(r => r.Node > 0).Select(r => r.Node).ToList();
        if (nodes.Count > 0) await FileActions.RecycleAsync(nodes, XamlRoot);
    }

    private void OnClearSelectionClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedRow is { } keep)
        {
            TreeList.SelectedItems.Clear();
            TreeList.SelectedItem = keep;
        }
    }

    private void OnRowDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (ViewModel.SelectedRow is { } row) ViewModel.Toggle(row);
    }

    private static bool IsCtrlDown() =>
        InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);

    private async void OnTreeKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (ViewModel.SelectedRow is not { } row) return;
        switch (e.Key)
        {
            case VirtualKey.Right:
                if (row.HasChildren && !row.IsExpanded) { ViewModel.Expand(row); e.Handled = true; }
                break;
            case VirtualKey.Left:
                if (row.IsExpanded) ViewModel.Collapse(row);
                else ViewModel.GoUpCommand.Execute(null);
                e.Handled = true;
                break;
            case VirtualKey.Back:
                ViewModel.GoUpCommand.Execute(null);
                e.Handled = true;
                break;
            case VirtualKey.Enter:
                ViewModel.Toggle(row);
                e.Handled = true;
                break;
            case VirtualKey.C when IsCtrlDown():
                var rows = SelectedRows();
                if (rows.Count > 1)
                {
                    var paths = rows.Select(r => ViewModel.PathOf(r.Node)).OfType<string>().ToList();
                    if (paths.Count > 0) FileActions.CopyText(string.Join(Environment.NewLine, paths));
                }
                else ViewModel.CopyPathCommand.Execute(null);
                e.Handled = true;
                break;
            case VirtualKey.Delete:
                e.Handled = true;
                var targets = SelectedRows().Where(r => r.Node > 0).Select(r => r.Node).ToList();
                if (targets.Count == 0 && !row.IsMore && row.Node > 0) targets.Add(row.Node);
                if (targets.Count > 0) await FileActions.RecycleAsync(targets, XamlRoot);
                break;
        }
    }

    // ---- row context menu: act on the row that was right-clicked -----------------------------

    private void OnRowMenuOpening(object? sender, object e)
    {
        menuRow = (sender as MenuFlyout)?.Target?.DataContext as TreeRow;
        if (menuRow is { IsMore: false } && !TreeList.SelectedItems.Contains(menuRow))
        {
            TreeList.SelectedItems.Clear();
            ViewModel.SelectedRow = menuRow;
        }
    }

    private void OnRevealClick(object sender, RoutedEventArgs e) => ViewModel.RevealInExplorerCommand.Execute(null);
    private void OnOpenClick(object sender, RoutedEventArgs e) => ViewModel.OpenItemCommand.Execute(null);

    private void OnCopyPathClick(object sender, RoutedEventArgs e)
    {
        var rows = SelectedRows();
        if (rows.Count > 1)
        {
            var paths = rows.Select(r => ViewModel.PathOf(r.Node)).OfType<string>().ToList();
            if (paths.Count > 0) FileActions.CopyText(string.Join(Environment.NewLine, paths));
        }
        else ViewModel.CopyPathCommand.Execute(null);
    }

    private void OnTerminalClick(object sender, RoutedEventArgs e) => ViewModel.OpenTerminalCommand.Execute(null);
    private void OnSearchHereClick(object sender, RoutedEventArgs e) => ViewModel.SearchHereCommand.Execute(null);
    private void OnRescanHereClick(object sender, RoutedEventArgs e) => ViewModel.RescanSelectedCommand.Execute(null);

    private async void OnRecycleClick(object sender, RoutedEventArgs e)
    {
        var nodes = SelectedRows().Where(r => r.Node > 0).Select(r => r.Node).ToList();
        if (nodes.Count == 0 && menuRow is { IsMore: false } row && row.Node > 0) nodes.Add(row.Node);
        if (nodes.Count > 0) await FileActions.RecycleAsync(nodes, XamlRoot);
    }

    private async void OnRecycleSelectedClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedNode > 0) await FileActions.RecycleAsync([ViewModel.SelectedNode], XamlRoot);
    }

    // ---- largest files tab ------------------------------------------------------------------

    private void OnLargestDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (LargestList.SelectedItem is ResultRow row) ViewModel.ShowInTree(row);
    }

    private void OnLargestMenuOpening(object? sender, object e)
    {
        menuFile = (sender as MenuFlyout)?.Target?.DataContext as ResultRow;
        if (menuFile is not null) LargestList.SelectedItem = menuFile;
    }

    private void OnLargestShowInTreeClick(object sender, RoutedEventArgs e)
    {
        if (menuFile is { } row) ViewModel.ShowInTree(row);
    }

    private void OnLargestRevealClick(object sender, RoutedEventArgs e)
    {
        if (menuFile is { } row) FileActions.Reveal(row.FullPath);
    }

    private void OnLargestCopyClick(object sender, RoutedEventArgs e)
    {
        if (menuFile is { } row) FileActions.CopyText(row.FullPath);
    }

    private async void OnLargestRecycleClick(object sender, RoutedEventArgs e)
    {
        if (menuFile is { } row) await FileActions.RecyclePathsAsync([row.FullPath], XamlRoot);
    }
}
