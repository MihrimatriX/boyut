using System.Runtime.InteropServices;
using Boyut.App.Services;
using Boyut.App.Views;
using Boyut.Core.Localization;
using Boyut.Core.Persistence;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.Storage;
using Windows.System;

namespace Boyut.App;

public sealed partial class MainWindow : Window
{
    private bool shortcutsOpen;

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Boyut.ico"));
        RestoreOrCenter(1360, 880);
        Closed += OnWindowClosed;
        ApplyTheme(SettingsStore.Current.Theme);
        RootGrid.ActualThemeChanged += (_, _) =>
        {
            if (SettingsStore.Current.Theme == AppTheme.System) ApplyTheme(AppTheme.System);
        };

        // The settings item is created by the control and named in the language of Windows, not of Boyut.
        // It also resets the tooltip whenever the pane closes.
        Nav.Loaded += (_, _) => NameSettingsItem();
        Nav.PaneClosed += (_, _) => NameSettingsItem();
        Nav.SelectedItem = Nav.MenuItems[0];
    }

    private void NameSettingsItem()
    {
        if (Nav.SettingsItem is not NavigationViewItem item) return;
        item.Content = L.T("Ayarlar");
        ToolTipService.SetToolTip(item, item.Content);
    }

    public ScanSession Session => ScanSession.Current;

    public nint Hwnd => WinRT.Interop.WindowNative.GetWindowHandle(this);

    public XamlRoot? Root => Content?.XamlRoot;

    // ---- navigation -----------------------------------------------------------------------

    public void Navigate(string tag)
    {
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>())
        {
            if ((string)item.Tag == tag)
            {
                if (ReferenceEquals(Nav.SelectedItem, item)) NavigateTo(tag); // already selected: refresh the page
                else Nav.SelectedItem = item;
                return;
            }
        }
    }

    private void OnNavigationSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        Nav.IsPaneOpen = false; // the open pane overlays the page
        if (args.IsSettingsSelected) { ContentFrame.Navigate(typeof(SettingsPage)); return; }
        if (args.SelectedItem is NavigationViewItem { Tag: string tag }) NavigateTo(tag);
    }

    private void NavigateTo(string tag)
    {
        var page = tag switch
        {
            "tree" => typeof(TreePage),
            "changes" => typeof(ChangesPage),
            "search" => typeof(SearchPage),
            "cleanup" => typeof(CleanupPage),
            _ => typeof(HomePage),
        };
        if (ContentFrame.CurrentSourcePageType != page) ContentFrame.Navigate(page);
        else if (ContentFrame.Content is IRefreshable refreshable) refreshable.Refresh();
    }

    // ---- actions used by pages ---------------------------------------------------------------

    public void StartScan(string path) => _ = ScanAndShowAsync(path);

    private async Task ScanAndShowAsync(string path)
    {
        if (await Session.ScanAsync(path)) Navigate("tree");
    }

    /// <param name="refresh">Recent scans: catch up with the change journal right after opening.</param>
    public async void OpenSnapshot(string file, bool refresh = false)
    {
        if (!await Session.OpenSnapshotAsync(file)) return;
        Navigate("tree");
        if (refresh) await Session.RefreshAsync(fallbackToScan: false);
    }

    public void Refresh() => _ = Session.RefreshAsync();

    public async Task<string?> PickFolderAsync()
    {
        var picker = new FolderPicker(AppWindow.Id)
        {
            CommitButtonText = L.T("Bu klasörü analiz et"),
            SuggestedStartLocation = PickerLocationId.ComputerFolder,
        };
        var result = await picker.PickSingleFolderAsync();
        return result?.Path;
    }

    public void ApplyTheme(AppTheme theme)
    {
        RootGrid.RequestedTheme = theme switch
        {
            AppTheme.Light => ElementTheme.Light,
            AppTheme.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };

        bool dark = theme == AppTheme.Dark ||
                    (theme == AppTheme.System && RootGrid.ActualTheme == ElementTheme.Dark);
        var bar = AppWindow.TitleBar;
        bar.ButtonBackgroundColor = Colors.Transparent;
        bar.ButtonInactiveBackgroundColor = Colors.Transparent;
        bar.ButtonForegroundColor = dark ? Colors.White : Colors.Black;
        bar.ButtonInactiveForegroundColor = dark ? Windows.UI.Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0x80, 0, 0, 0);
        bar.ButtonHoverBackgroundColor = dark ? Windows.UI.Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0x10, 0, 0, 0);
        bar.ButtonHoverForegroundColor = bar.ButtonForegroundColor;
        bar.ButtonPressedBackgroundColor = dark ? Windows.UI.Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0x08, 0, 0, 0);
        bar.ButtonPressedForegroundColor = bar.ButtonForegroundColor;
    }

    public async Task ShowShortcutsDialogAsync()
    {
        if (shortcutsOpen || Root is null) return;
        shortcutsOpen = true;
        try
        {
            var grid = new Grid { ColumnSpacing = 24, RowSpacing = 8 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            (string Key, string Desc)[] rows =
            [
                ("Ctrl+O", L.T("Klasör seç ve tara")),
                ("Ctrl+F", L.T("Tarama içinde ara")),
                ("F5", L.T("Değişiklik günlüğüyle güncelle")),
                ("Ctrl+1 … Ctrl+5", L.T("Sayfalar arasında geçiş")),
                ("Alt+← / Alt+→", L.T("Klasör ağacında geri / ileri")),
                (L.T("Alt+↑ / Geri"), L.T("Üst klasöre çık")),
                ("Ctrl+L", L.T("Adres çubuğunu veya ağaç filtresini odakla")),
                ("→ / ← / Enter", L.T("Klasörü aç / kapat")),
                ("Ctrl+C", L.T("Seçili öğelerin yolunu kopyala")),
                ("Del", L.T("Seçili öğeleri Geri Dönüşüm'e taşı")),
                ("F1", L.T("Klavye kısayollarını göster")),
            ];

            for (int i = 0; i < rows.Length; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var keyText = new TextBlock
                {
                    Text = rows[i].Key,
                    FontFamily = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["MonoFont"],
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                var descText = new TextBlock { Text = rows[i].Desc, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetRow(keyText, i);
                Grid.SetRow(descText, i);
                Grid.SetColumn(descText, 1);
                grid.Children.Add(keyText);
                grid.Children.Add(descText);
            }

            var dialog = new ContentDialog
            {
                XamlRoot = Root,
                Title = L.T("Klavye kısayolları"),
                Content = new ScrollViewer { MaxHeight = 420, Content = grid },
                CloseButtonText = L.T("Kapat"),
                DefaultButton = ContentDialogButton.Close,
            };
            await FileActions.Themed(dialog).ShowAsync();
        }
        finally
        {
            shortcutsOpen = false;
        }
    }

    // ---- event handlers ----------------------------------------------------------------------

    public InfoBarSeverity NoticeSeverity(bool isError) => isError ? InfoBarSeverity.Error : InfoBarSeverity.Informational;

    private void OnNoticeClosed(InfoBar sender, InfoBarClosedEventArgs args) => Session.Notice = null;

    private void OnPaneToggleRequested(TitleBar sender, object args) => Nav.IsPaneOpen = !Nav.IsPaneOpen;

    private void OnCancelScan(object sender, RoutedEventArgs e) => Session.Cancel();

    private void OnFocusSearch(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!Session.HasIndex) return;
        GlobalSearch.Focus(FocusState.Keyboard);
        args.Handled = true;
    }

    private void OnRescan(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (Session.HasIndex && !Session.IsScanning) Refresh();
        args.Handled = true;
    }

    private async void OnOpenFolder(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (Session.IsScanning) return;
        if (await PickFolderAsync() is { } path) StartScan(path);
    }

    private void OnNavShortcut(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        string? tag = sender.Key switch
        {
            VirtualKey.Number1 => "home",
            VirtualKey.Number2 => "tree",
            VirtualKey.Number3 => "changes",
            VirtualKey.Number4 => "search",
            VirtualKey.Number5 => "cleanup",
            _ => null,
        };
        if (tag is null) return;
        Navigate(tag);
        args.Handled = true;
    }

    private async void OnShowShortcuts(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await ShowShortcutsDialogAsync();
    }

    private void UpdateSearchSuggestions(string text)
    {
        string q = text.Trim();
        var pool = SettingsStore.Current.RecentQueries
            .Concat(SettingsStore.Current.SavedSearches.Select(s => s.Query))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        var filtered = q.Length == 0
            ? pool.Take(8).ToList()
            : pool.Where(s => s.Contains(q, StringComparison.OrdinalIgnoreCase)).Take(8).ToList();
        GlobalSearch.ItemsSource = filtered;
    }

    private void OnGlobalSearchGotFocus(object sender, RoutedEventArgs e) => UpdateSearchSuggestions(GlobalSearch.Text);

    private void OnGlobalSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            UpdateSearchSuggestions(sender.Text);
    }

    private void OnGlobalSearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        string query = (args.ChosenSuggestion as string ?? args.QueryText).Trim();
        if (string.IsNullOrWhiteSpace(query)) return;
        SettingsStore.RememberQuery(query);
        Session.PendingSearch = (null, query);
        Navigate("search");
    }

    // ---- global drag & drop ------------------------------------------------------------------

    private void OnRootDragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        e.AcceptedOperation = DataPackageOperation.Link;
        e.DragUIOverride.Caption = L.T("Boyut ile analiz et");
        DropOverlay.Visibility = Visibility.Visible;
    }

    private void OnRootDragLeave(object sender, DragEventArgs e) => DropOverlay.Visibility = Visibility.Collapsed;

    private async void OnRootDrop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var items = await e.DataView.GetStorageItemsAsync();
        if (items.OfType<StorageFolder>().FirstOrDefault() is { } folder)
        {
            StartScan(folder.Path);
            return;
        }
        if (items.OfType<StorageFile>().FirstOrDefault(f => f.Path.EndsWith(SnapshotSerializer.FileExtension, StringComparison.OrdinalIgnoreCase)) is { } snapshot)
            OpenSnapshot(snapshot.Path);
    }

    // ---- window placement --------------------------------------------------------------------

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    private void RestoreOrCenter(int defaultWidth, int defaultHeight)
    {
        var s = SettingsStore.Current;
        if (s.WindowX is { } x && s.WindowY is { } y && s.WindowWidth is >= 720 and { } w && s.WindowHeight is >= 500 and { } h)
        {
            var rect = new RectInt32(x, y, w, h);
            var area = DisplayArea.GetFromRect(rect, DisplayAreaFallback.Primary).WorkArea;
            // Ensure at least part of the title bar is reachable on screen if monitor layout changed.
            int clampedW = Math.Min(w, area.Width);
            int clampedH = Math.Min(h, area.Height);
            int clampedX = Math.Clamp(x, area.X, area.X + Math.Max(0, area.Width - clampedW));
            int clampedY = Math.Clamp(y, area.Y, area.Y + Math.Max(0, area.Height - clampedH));
            AppWindow.MoveAndResize(new RectInt32(clampedX, clampedY, clampedW, clampedH));
            if (s.WindowMaximized && AppWindow.Presenter is OverlappedPresenter presenter) presenter.Maximize();
            return;
        }

        double scale = GetDpiForWindow(Hwnd) / 96.0;
        if (scale <= 0) scale = 1;
        var primary = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int sw = Math.Min((int)(defaultWidth * scale), primary.Width);
        int sh = Math.Min((int)(defaultHeight * scale), primary.Height);
        AppWindow.MoveAndResize(new RectInt32(primary.X + (primary.Width - sw) / 2, primary.Y + (primary.Height - sh) / 2, sw, sh));
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        var presenter = AppWindow.Presenter as OverlappedPresenter;
        if (presenter?.State == OverlappedPresenterState.Minimized) return;

        var s = SettingsStore.Current;
        s.WindowMaximized = presenter?.State == OverlappedPresenterState.Maximized;
        if (!s.WindowMaximized)
        {
            var pos = AppWindow.Position;
            var size = AppWindow.Size;
            if (size.Width >= 720 && size.Height >= 500)
            {
                s.WindowX = pos.X;
                s.WindowY = pos.Y;
                s.WindowWidth = size.Width;
                s.WindowHeight = size.Height;
            }
        }
        SettingsStore.Save();
    }
}

/// <summary>Pages that can redraw when re-selected in the navigation pane.</summary>
public interface IRefreshable
{
    void Refresh();
}
