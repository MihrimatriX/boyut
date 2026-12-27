using System.Collections.ObjectModel;
using Boyut.App.Services;
using Boyut.Core.Localization;
using Boyut.Core.Persistence;
using Boyut.Platform.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Boyut.App.ViewModels;

public sealed partial class HomeViewModel : ObservableObject
{
    public static HomeViewModel Current { get; } = new();

    private HomeViewModel()
    {
        var s = SettingsStore.Current;
        UseMft = s.UseMft;
        IncludeHidden = s.IncludeHidden;
        FollowLinks = s.FollowLinks;
        IncludeStreams = s.IncludeStreams;
        ShowAdminTip = s.ShowAdminTip && !Elevation.IsElevated;
        Session.RecentChanged += (_, _) => Refresh();
        Refresh();
    }

    public ScanSession Session => ScanSession.Current;
    public ObservableCollection<DriveItem> Drives { get; } = [];
    public ObservableCollection<RecentItem> Recent { get; } = [];
    public ObservableCollection<QuickFolderItem> QuickFolders { get; } = [];

    [ObservableProperty] public partial string PathText { get; set; } = "";
    [ObservableProperty] public partial bool UseMft { get; set; }
    [ObservableProperty] public partial bool IncludeHidden { get; set; }
    [ObservableProperty] public partial bool FollowLinks { get; set; }
    [ObservableProperty] public partial bool IncludeStreams { get; set; }
    [ObservableProperty] public partial bool ShowAdminTip { get; set; }
    [ObservableProperty] public partial string HistorySummary { get; private set; } = "";

    public bool HasRecent => Recent.Count > 0;
    public bool HasQuickFolders => QuickFolders.Count > 0;

    partial void OnUseMftChanged(bool value) { SettingsStore.Current.UseMft = value; SettingsStore.Save(); }
    partial void OnIncludeHiddenChanged(bool value) { SettingsStore.Current.IncludeHidden = value; SettingsStore.Save(); }
    partial void OnFollowLinksChanged(bool value) { SettingsStore.Current.FollowLinks = value; SettingsStore.Save(); }
    partial void OnIncludeStreamsChanged(bool value) { SettingsStore.Current.IncludeStreams = value; SettingsStore.Save(); }
    partial void OnShowAdminTipChanged(bool value)
    {
        if (value) return;
        SettingsStore.Current.ShowAdminTip = false;
        SettingsStore.Save();
    }

    private const int MaxRecent = 12;
    private bool loading, reloadPending;

    public void Refresh() => _ = LoadAsync();

    /// <summary>IsReady / TotalSize can block for seconds on a sleeping network or optical drive; history reads files.</summary>
    private async Task LoadAsync()
    {
        if (loading) { reloadPending = true; return; }
        loading = true;
        try
        {
            var (drives, roots, usage, quick) = await Task.Run(() =>
            {
                SettingsStore.MigrateLegacySnapshots();
                var roots = SettingsStore.History.ListRoots();
                var usage = SettingsStore.History.DiskUsage();
                var list = new List<DriveItem>();
                foreach (var drive in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (!drive.IsReady) continue;
                        var last = roots.FirstOrDefault(r => string.Equals(r.Latest.RootPath.TrimEnd('\\'), drive.Name.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
                        list.Add(DriveItem.From(drive, last.Latest, last.Count));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
                return (list, roots, usage, BuildQuickFolders());
            });
            Drives.Clear();
            foreach (var d in drives) Drives.Add(d);
            Recent.Clear();
            foreach (var (latest, count) in roots.Take(MaxRecent)) Recent.Add(new RecentItem(latest, count, this));
            if (QuickFolders.Count == 0)
            {
                foreach (var q in quick) QuickFolders.Add(q);
                OnPropertyChanged(nameof(HasQuickFolders));
            }
            HistorySummary = usage.Count > 0 ? L.F($"{Ui.Count(usage.Count)} kayıt · {Ui.Size(usage.Bytes)}") : "";
            OnPropertyChanged(nameof(HasRecent));
        }
        finally
        {
            loading = false;
        }
        if (reloadPending) { reloadPending = false; Refresh(); }
    }

    private static List<QuickFolderItem> BuildQuickFolders()
    {
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        (string Name, string Path, string Glyph)[] candidates =
        [
            (L.T("İndirilenler"), Path.Combine(userProfile, "Downloads"), "\uE896"),
            (L.T("Kullanıcı"), userProfile, "\uE77B"),
            (L.T("Belgeler"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "\uE8A5"),
            (L.T("Masaüstü"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "\uE7F4"),
            ("AppData", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "\uE713"),
        ];
        var result = new List<QuickFolderItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, path, glyph) in candidates)
        {
            if (string.IsNullOrWhiteSpace(path) || !seen.Add(path) || !Directory.Exists(path)) continue;
            result.Add(new QuickFolderItem(name, path, glyph));
        }
        return result;
    }

    internal void ForgetRoot(string rootPath)
    {
        SettingsStore.History.Forget(rootPath);
        Refresh();
    }

    [RelayCommand]
    private async Task ScanPath()
    {
        string path = PathText.Trim().Trim('"');
        if (path.Length == 2 && path[1] == ':') path += "\\";
        // An unreachable server takes seconds to answer: not on the UI thread.
        if (!await Task.Run(() => Directory.Exists(path)))
        {
            Session.Notice = L.F($"Klasör bulunamadı: {path}");
            Session.NoticeIsError = true;
            return;
        }
        App.MainWindow?.StartScan(path);
    }

    [RelayCommand]
    private async Task PickFolder()
    {
        if (App.MainWindow is not { } window) return;
        if (await window.PickFolderAsync() is { } path) window.StartScan(path);
    }

    [RelayCommand]
    private void RestartElevated()
    {
        if (Elevation.RestartElevated(SingleInstance.RestartedArgument)) Microsoft.UI.Xaml.Application.Current.Exit();
    }
}

public sealed partial class QuickFolderItem(string name, string path, string glyph) : ObservableObject
{
    public string Name { get; } = name;
    public string Path { get; } = path;
    public string Glyph { get; } = glyph;

    [RelayCommand]
    private void Scan() => App.MainWindow?.StartScan(Path);
}

public sealed partial class DriveItem : ObservableObject
{
    public required string Name { get; init; }
    public required string Root { get; init; }
    public required string Detail { get; init; }
    public required string Glyph { get; init; }
    public double UsedPercent { get; init; }
    public string UsedText { get; init; } = "";
    public string FreeText { get; init; } = "";
    public bool IsNtfs { get; init; }
    public string? LatestFile { get; init; }
    public bool HasSnapshot => LatestFile is not null;
    public bool HasChanges { get; init; }

    public string LastScanText { get; init; } = L.T("Henüz taranmadı");

    public string EngineHint => IsNtfs ? L.T("MFT ile hızlı tarama") : L.T("Klasör taraması");

    [RelayCommand]
    private void Scan() => App.MainWindow?.StartScan(Root);

    [RelayCommand]
    private void OpenLatest()
    {
        if (LatestFile is { } file && File.Exists(file)) App.MainWindow?.OpenSnapshot(file, refresh: true);
        else App.MainWindow?.StartScan(Root);
    }

    [RelayCommand]
    private void ShowChanges()
    {
        ScanSession.Current.PendingChangesRoot = Root;
        App.MainWindow?.Navigate("changes");
    }

    public static DriveItem From(DriveInfo drive, HistoryEntry? latest, int scanCount)
    {
        string letter = drive.Name.TrimEnd('\\');
        string label = drive.VolumeLabel;
        if (string.IsNullOrWhiteSpace(label))
        {
            label = drive.DriveType switch
            {
                DriveType.Removable => L.T("USB Sürücü"),
                DriveType.Network => L.T("Ağ sürücüsü"),
                DriveType.CDRom => L.T("DVD sürücüsü"),
                DriveType.Ram => "RAM disk",
                _ => L.T("Yerel Disk"),
            };
        }
        string type = drive.DriveType switch
        {
            DriveType.Fixed => L.T("Sabit disk"),
            DriveType.Removable => L.T("Çıkarılabilir"),
            DriveType.Network => L.T("Ağ"),
            DriveType.CDRom => L.T("Optik"),
            _ => drive.DriveType.ToString(),
        };
        long total = drive.TotalSize, free = drive.AvailableFreeSpace, used = total - drive.TotalFreeSpace;
        return new DriveItem
        {
            Name = $"{label} ({letter})",
            Root = drive.Name,
            Detail = $"{type} · {drive.DriveFormat}",
            Glyph = drive.DriveType switch
            {
                DriveType.Removable => "",
                DriveType.Network => "",
                DriveType.CDRom => "",
                _ => "",
            },
            UsedPercent = total > 0 ? used * 100.0 / total : 0,
            UsedText = L.F($"{Ui.Size(used)} kullanılıyor"),
            FreeText = L.F($"{Ui.Size(free)} boş / {Ui.Size(total)}"),
            IsNtfs = string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase),
            LatestFile = latest?.File,
            HasChanges = scanCount >= 2,
            LastScanText = latest is { } entry ? L.F($"Son tarama: {Ui.Relative(entry.ScannedAtUtc)}") : L.T("Henüz taranmadı"),
        };
    }
}

public sealed partial class RecentItem(HistoryEntry latest, int scanCount, HomeViewModel owner) : ObservableObject
{
    public string Path => latest.RootPath;
    public string When => Ui.Relative(latest.ScannedAtUtc) + $" · {latest.Header.Metadata.Duration.TotalSeconds:0.#} sn";
    public string SizeText => Ui.Size(latest.Header.TotalSize);
    public string FilesText => L.F($"{Ui.Count(latest.Header.TotalFiles)} dosya");
    public string EngineText => latest.Header.Metadata.Engine == "mft" ? "MFT" : L.T("Klasör");
    public bool HasChanges => scanCount >= 2;

    [RelayCommand]
    private void Open()
    {
        if (File.Exists(latest.File)) App.MainWindow?.OpenSnapshot(latest.File, refresh: true);
        else App.MainWindow?.StartScan(latest.RootPath);
    }

    [RelayCommand]
    private void Rescan() => App.MainWindow?.StartScan(latest.RootPath);

    [RelayCommand]
    private void ShowChanges()
    {
        ScanSession.Current.PendingChangesRoot = latest.RootPath;
        App.MainWindow?.Navigate("changes");
    }

    [RelayCommand]
    private void Forget() => owner.ForgetRoot(latest.RootPath);
}
