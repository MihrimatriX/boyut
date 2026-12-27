using Boyut.App.Services;
using Boyut.App.ViewModels;
using Boyut.Core.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Boyut.App.Views;

public sealed partial class CleanupPage : Page
{
    public CleanupPage()
    {
        InitializeComponent();
    }

    public CleanupViewModel ViewModel => CleanupViewModel.Current;

    private void OnTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        int tab = sender.Items.IndexOf(sender.SelectedItem);
        if (tab >= 0) ViewModel.ActiveTab = tab;
    }

    private async void OnCleanClick(object sender, RoutedEventArgs e) => await ViewModel.CleanSelectedAsync(XamlRoot);

    private void OnLargestClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ResultRow row) ViewModel.Inspect(row.Node);
    }

    private void OnQueryRowClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string token } && token.Length > 0) ViewModel.SearchByQuery(token);
    }

    private async void OnCleanAllDuplicatesClick(object sender, RoutedEventArgs e) =>
        await ViewModel.CleanSelectedDuplicatesAsync(XamlRoot);

    private async void OnRemoveDuplicatesClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: DuplicateRow row }) return;
        var paths = row.SelectedPaths();
        if (paths.Count == 0) return;

        if (row.AllSelectedWarning)
        {
            var warn = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = L.T("Bu gruptaki tüm kopyalar seçili"),
                Content = L.T("Bütün kopyaları silmek üzeresiniz. Devam ederseniz dosyanın hiç kopyası kalmaz (Geri Dönüşüm Kutusu'na taşınır)."),
                PrimaryButtonText = L.T("Yine de taşı"),
                CloseButtonText = L.T("Vazgeç"),
                DefaultButton = ContentDialogButton.Close,
            };
            if (await FileActions.Themed(warn).ShowAsync() != ContentDialogResult.Primary) return;
        }
        await FileActions.RecyclePathsAsync(paths, XamlRoot);
    }
}
