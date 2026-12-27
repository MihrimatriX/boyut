using System.Collections.ObjectModel;
using Boyut.App.Services;
using Boyut.Core.Analysis;
using Boyut.Core.Localization;
using Boyut.Core.Model;
using Boyut.Platform.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;

namespace Boyut.App.ViewModels;

public sealed partial class CleanupViewModel : ObservableObject
{
    private readonly List<FindingRow> allFindings = [];
    private IReadOnlyList<DuplicateGroup> lastDuplicateGroups = [];
    private CancellationTokenSource? analysis;
    private CancellationTokenSource? duplicateScan;

    public static CleanupViewModel Current { get; } = new();

    private CleanupViewModel()
    {
        Session.IndexChanged += (_, _) => _ = AnalyzeAsync();
        _ = AnalyzeAsync();
    }

    public ScanSession Session => ScanSession.Current;

    public ObservableCollection<FindingRow> Findings { get; } = [];
    public ObservableCollection<CategoryRow> Categories { get; } = [];
    public ObservableCollection<AgeRow> Ages { get; } = [];
    public ObservableCollection<ResultRow> LargestFiles { get; } = [];
    public ObservableCollection<DuplicateRow> Duplicates { get; } = [];

    public IReadOnlyList<string> SafetyFilters { get; } = [L.T("Tümü"), L.T("Güvenli"), L.T("Gözden geçir"), L.T("Dokunma")];
    public IReadOnlyList<string> DuplicateSizes { get; } = [L.T("100 KB'tan büyük"), L.T("1 MB'tan büyük"), L.T("10 MB'tan büyük"), L.T("100 MB'tan büyük"), L.T("1 GB'tan büyük")];
    public IReadOnlyList<string> KeepStrategies { get; } = [L.T("En eski kopyayı koru"), L.T("En yeni kopyayı koru"), L.T("En kısa yoldakini koru"), L.T("En uzun yoldakini koru")];

    [ObservableProperty] public partial int ActiveTab { get; set; }
    [ObservableProperty] public partial int SafetyFilterIndex { get; set; }
    [ObservableProperty] public partial bool IsAnalyzing { get; private set; }
    [ObservableProperty] public partial string SafeText { get; private set; } = "";
    [ObservableProperty] public partial string CautionText { get; private set; } = "";
    [ObservableProperty] public partial string SelectedText { get; private set; } = "";
    [ObservableProperty] public partial double SelectedPercent { get; private set; }
    [ObservableProperty] public partial bool HasSelection { get; private set; }
    [ObservableProperty] public partial string TotalText { get; private set; } = "";
    [ObservableProperty] public partial int ExclusionsCount { get; private set; }
    [ObservableProperty] public partial string ExclusionsCaption { get; private set; } = "";

    [ObservableProperty] public partial int DuplicateSizeIndex { get; set; } = 1;
    [ObservableProperty] public partial int KeepStrategyIndex { get; set; }
    [ObservableProperty] public partial bool IsFindingDuplicates { get; private set; }
    [ObservableProperty] public partial string DuplicateStatus { get; private set; } = L.T("İçeriği birebir aynı dosyaları bulur (boyut → baş/son → tam içerik özeti). Bulut dosyaları indirilmez.");
    [ObservableProperty] public partial double DuplicateProgress { get; private set; }
    [ObservableProperty] public partial string SelectedDuplicatesText { get; private set; } = "";
    [ObservableProperty] public partial bool HasDuplicateSelection { get; private set; }

    public bool HasIndex => Session.HasIndex;
    public bool HasDuplicates => Duplicates.Count > 0;
    public bool HasExclusions => ExclusionsCount > 0;
    private DuplicateKeepStrategy KeepStrategy => (DuplicateKeepStrategy)Math.Clamp(KeepStrategyIndex, 0, 3);

    public void Reload() => _ = AnalyzeAsync();

    partial void OnSafetyFilterIndexChanged(int value) => ApplySafetyFilter();

    partial void OnKeepStrategyIndexChanged(int value)
    {
        if (Session.Index is { } index && lastDuplicateGroups.Count > 0) RebuildDuplicateRows(index);
    }

    // ---- analysis ---------------------------------------------------------------------------

    private async Task AnalyzeAsync()
    {
        analysis?.Cancel();
        duplicateScan?.Cancel();
        analysis = new CancellationTokenSource();
        var ct = analysis.Token;

        allFindings.Clear();
        Findings.Clear();
        Categories.Clear();
        Ages.Clear();
        LargestFiles.Clear();
        Duplicates.Clear();
        lastDuplicateGroups = [];
        RefreshExclusionsInfo();
        OnPropertyChanged(nameof(HasIndex));
        OnPropertyChanged(nameof(HasDuplicates));
        UpdateSelection();
        UpdateDuplicateSelection();
        if (Session.Index is not { } index) return;

        IsAnalyzing = true;
        try
        {
            var now = DateTime.UtcNow;
            var exclusions = SettingsStore.Current.CleanupExclusions.ToList();
            var (findings, types, ages, largest) = await Task.Run(() => (
                CleanupAnalyzer.Analyze(index, nowUtc: now, cancellationToken: ct, excludedPaths: exclusions),
                TypeStatistics.Compute(index),
                TypeStatistics.AgeDistribution(index, now),
                TypeStatistics.LargestFiles(index, count: 15)), ct);
            if (ct.IsCancellationRequested || !ReferenceEquals(index, Session.Index)) return;

            foreach (var f in findings) allFindings.Add(new FindingRow(f, index, this));
            ApplySafetyFilter();

            long total = Math.Max(1, types.TotalBytes);
            TotalText = Ui.Size(types.TotalBytes);
            foreach (var c in types.Categories)
                Categories.Add(new CategoryRow(c.Name, Ui.Size(c.Bytes), c.Bytes * 100.0 / total, Ui.Percent((double)c.Bytes / total),
                    L.F($"{Ui.Count(c.Files)} dosya"), Ui.CategoryColor(c.Category), "type:" + Ui.CategoryQueryKey(c.Category)));

            string[] ageQueries = ["age:<7d", "age:<30d", "age:<182d", "age:<1y", "age:>1y", "age:>3y"];
            long ageMax = Math.Max(1, ages.Max(a => a.Bytes));
            for (int i = 0; i < ages.Count; i++)
            {
                var a = ages[i];
                Ages.Add(new AgeRow(a.Label, Ui.Size(a.Bytes), a.Bytes * 100.0 / ageMax, L.F($"{Ui.Count(a.Files)} dosya"),
                    i < ageQueries.Length ? ageQueries[i] : ""));
            }

            foreach (int n in largest) LargestFiles.Add(ResultRow.Create(index, n));

            long safe = findings.Where(f => f.Rule.Safety == CleanupSafety.Safe).Sum(f => f.Bytes);
            long caution = findings.Where(f => f.Rule.Safety == CleanupSafety.Caution).Sum(f => f.Bytes);
            SafeText = Ui.Size(safe);
            CautionText = Ui.Size(caution);
            UpdateSelection();
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (!ct.IsCancellationRequested) IsAnalyzing = false;
        }
    }

    private void ApplySafetyFilter()
    {
        Findings.Clear();
        foreach (var f in allFindings)
        {
            bool match = SafetyFilterIndex switch
            {
                1 => f.Safety == CleanupSafety.Safe,
                2 => f.Safety == CleanupSafety.Caution,
                3 => f.Safety == CleanupSafety.Keep,
                _ => true,
            };
            if (match) Findings.Add(f);
        }
    }

    private void RefreshExclusionsInfo()
    {
        ExclusionsCount = SettingsStore.Current.CleanupExclusions.Count;
        ExclusionsCaption = ExclusionsCount > 0 ? L.F($"Yoksayılanları sıfırla ({ExclusionsCount})") : "";
        OnPropertyChanged(nameof(HasExclusions));
    }

    internal void ExcludePath(string path)
    {
        var list = SettingsStore.Current.CleanupExclusions;
        if (!list.Any(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)))
        {
            list.Add(path);
            SettingsStore.Save();
        }
        Session.Notice = L.F($"Temizlik önerilerinden yoksayıldı: {path}");
        Session.NoticeIsError = false;
        _ = AnalyzeAsync();
    }

    [RelayCommand]
    private void ClearExclusions()
    {
        if (SettingsStore.Current.CleanupExclusions.Count == 0) return;
        SettingsStore.Current.CleanupExclusions.Clear();
        SettingsStore.Save();
        _ = AnalyzeAsync();
    }

    [RelayCommand]
    private void SelectSafeOnly()
    {
        foreach (var f in allFindings)
            if (f.CanSelect) f.SetAllChecked(f.Safety == CleanupSafety.Safe && !f.RequiresAdmin);
        UpdateSelection();
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (var f in allFindings)
            if (f.CanSelect) f.SetAllChecked(false);
        UpdateSelection();
    }

    internal void UpdateSelection()
    {
        if (Session.Index is not { } index) { SelectedText = ""; SelectedPercent = 0; HasSelection = false; return; }
        var nodes = allFindings.Where(f => f.CanSelect).SelectMany(f => f.SelectedNodes()).ToList();
        long bytes = Core.Search.SearchEngine.NonOverlappingTotal(index, nodes);
        long recoverable = allFindings.Where(f => f.CanSelect).Sum(f => f.Bytes);
        SelectedText = Ui.Size(bytes);
        SelectedPercent = recoverable > 0 ? Math.Clamp(bytes * 100.0 / recoverable, 0, 100) : 0;
        HasSelection = nodes.Count > 0;
    }

    public async Task CleanSelectedAsync(XamlRoot root)
    {
        if (Session.Index is not { } before) return;
        var chosen = allFindings.Where(f => f.CanSelect).Select(f => (Finding: f, Nodes: f.SelectedNodes())).Where(x => x.Nodes.Count > 0).ToList();
        if (chosen.Count == 0) return;

        // The Recycle Bin itself is emptied, not "moved to the Recycle Bin".
        var bin = chosen.FirstOrDefault(x => x.Finding.RuleId == "recycle");
        if (bin.Finding is not null)
        {
            chosen.Remove(bin);
            var dialog = new ContentDialog
            {
                XamlRoot = root,
                Title = L.T("Geri Dönüşüm Kutusu boşaltılsın mı?"),
                Content = L.F($"{bin.Finding.SizeText} kalıcı olarak silinecek. Bu işlem geri alınamaz."),
                PrimaryButtonText = L.T("Boşalt"),
                CloseButtonText = L.T("Vazgeç"),
                DefaultButton = ContentDialogButton.Close,
            };
            if (await FileActions.Themed(dialog).ShowAsync() == ContentDialogResult.Primary && Session.Index is { } index)
            {
                string drive = Path.GetPathRoot(index.Metadata.RootPath) ?? index.Metadata.RootPath;
                if (WindowsShell.EmptyRecycleBin(drive, App.MainWindow?.Hwnd ?? 0))
                    await Session.RemoveAsync(bin.Nodes);
            }
        }

        // Paths, not node numbers: emptying the bin above rebuilt the index.
        if (chosen.Count > 0)
            await FileActions.RecyclePathsAsync(chosen.SelectMany(x => x.Nodes).Select(before.GetFullPath).ToList(), root);
    }

    public void SearchByQuery(string queryToken)
    {
        if (string.IsNullOrWhiteSpace(queryToken)) return;
        Session.PendingSearch = (null, queryToken);
        App.MainWindow?.Navigate("search");
    }

    // ---- duplicates -------------------------------------------------------------------------

    [RelayCommand(AllowConcurrentExecutions = true)] // the same button stops a running search
    private async Task FindDuplicates()
    {
        if (Session.Index is not { } index) return;
        if (IsFindingDuplicates) { duplicateScan?.Cancel(); return; }

        duplicateScan = new CancellationTokenSource();
        var ct = duplicateScan.Token;
        IsFindingDuplicates = true;
        Duplicates.Clear();
        lastDuplicateGroups = [];
        OnPropertyChanged(nameof(HasDuplicates));
        UpdateDuplicateSelection();
        DuplicateProgress = 0;

        long min = DuplicateSizeIndex switch
        {
            0 => 100L << 10,
            1 => 1L << 20,
            2 => 10L << 20,
            3 => 100L << 20,
            _ => 1L << 30,
        };
        var progress = new Progress<DuplicateProgress>(p =>
        {
            DuplicateStatus = p.Total > 0 ? $"{p.Phase}: {Ui.Count(p.Done)} / {Ui.Count(p.Total)}" : p.Phase;
            DuplicateProgress = p.Total > 0 ? p.Done * 100.0 / p.Total : 0;
        });

        try
        {
            var groups = await DuplicateFinder.FindAsync(index, options: new DuplicateOptions
            {
                MinimumSize = min,
                IdentityProvider = WindowsShell.GetFileIdentity,
            }, progress: progress, cancellationToken: ct);
            if (!ReferenceEquals(index, Session.Index)) return;

            lastDuplicateGroups = groups;
            RebuildDuplicateRows(index);
            long wasted = groups.Sum(g => g.Wasted);
            DuplicateStatus = groups.Count == 0
                ? L.T("Kopya bulunamadı.")
                : L.F($"{Ui.Count(groups.Count)} grup · {Ui.Size(wasted)} boşa harcanıyor") + (groups.Count > 200 ? L.T(" · en büyük 200 grup gösteriliyor") : "");
        }
        catch (OperationCanceledException)
        {
            DuplicateStatus = L.T("Kopya araması durduruldu.");
        }
        finally
        {
            IsFindingDuplicates = false;
            OnPropertyChanged(nameof(HasDuplicates));
        }
    }

    private void RebuildDuplicateRows(FileIndex index)
    {
        Duplicates.Clear();
        var strategy = KeepStrategy;
        int idx = 0;
        foreach (var g in lastDuplicateGroups.Take(200))
        {
            Duplicates.Add(new DuplicateRow(g, index, strategy, this, initiallyExpanded: idx < 3));
            idx++;
        }
        OnPropertyChanged(nameof(HasDuplicates));
        UpdateDuplicateSelection();
    }

    internal void UpdateDuplicateSelection()
    {
        int count = 0;
        long bytes = 0;
        foreach (var g in Duplicates)
        {
            foreach (var f in g.Files)
            {
                if (f.IsSelectedForDelete) { count++; bytes += g.FileSize; }
            }
        }
        HasDuplicateSelection = count > 0;
        SelectedDuplicatesText = count > 0 ? L.F($"{Ui.Count(count)} dosya · {Ui.Size(bytes)}") : "";
    }

    public async Task CleanSelectedDuplicatesAsync(XamlRoot root)
    {
        var allSelected = Duplicates.SelectMany(g => g.Files).Where(f => f.IsSelectedForDelete).Select(f => f.Path).ToList();
        if (allSelected.Count == 0) return;

        bool anyGroupAllDeleted = Duplicates.Any(g => g.AllSelectedWarning);
        if (anyGroupAllDeleted)
        {
            var warn = new ContentDialog
            {
                XamlRoot = root,
                Title = L.T("Bazı gruplarda tüm kopyalar seçili"),
                Content = L.T("En az bir kopya grubunda bütün dosyalar silinmek üzere işaretli. Devam ederseniz o dosyanın hiç kopyası kalmaz (Geri Dönüşüm Kutusu'na taşınır)."),
                PrimaryButtonText = L.T("Yine de devam et"),
                CloseButtonText = L.T("Vazgeç"),
                DefaultButton = ContentDialogButton.Close,
            };
            if (await FileActions.Themed(warn).ShowAsync() != ContentDialogResult.Primary) return;
        }

        await FileActions.RecyclePathsAsync(allSelected, root);
    }

    public void Inspect(int node)
    {
        if (Session.Index is not { } index) return;
        Session.PendingReveal = index.GetFullPath(node);
        App.MainWindow?.Navigate("tree");
    }

    public void InspectPath(string path)
    {
        Session.PendingReveal = path;
        App.MainWindow?.Navigate("tree");
    }
}

public sealed partial class FindingRow : ObservableObject
{
    private const int InitialVisible = 8;
    private readonly CleanupViewModel owner;
    private readonly List<PathRow> allPaths;
    private bool syncing;

    public FindingRow(CleanupFinding finding, FileIndex index, CleanupViewModel owner)
    {
        this.owner = owner;
        var rule = finding.Rule;
        RuleId = rule.Id;
        Title = rule.Title;
        Description = rule.Description;
        Advice = rule.Advice ?? "";
        Command = rule.Command ?? "";
        Group = rule.Group;
        Safety = rule.Safety;
        RequiresAdmin = rule.RequiresAdmin;
        SafetyLabel = Ui.SafetyLabel(rule.Safety);
        SafetyColor = Ui.SafetyColor(rule.Safety);
        CanSelect = rule.Safety != CleanupSafety.Keep;
        Bytes = finding.Bytes;
        SizeText = Ui.Size(finding.Bytes);
        Nodes = finding.Nodes;
        Locations = finding.Nodes.Length == 1
            ? L.F($"{1} konum")
            : L.F($"{Ui.Count(finding.Nodes.Length)} konum");
        FilesText = L.F($"{Ui.Count(finding.Files)} dosya");
        AdminText = rule.RequiresAdmin ? L.T("Yönetici izni gerekebilir") : "";

        bool defaultChecked = rule.Safety == CleanupSafety.Safe && !rule.RequiresAdmin;
        allPaths = finding.Nodes.Select(n => new PathRow(
            n,
            index.GetFullPath(n),
            Ui.Size(index.Size(n)),
            index.ModifiedUtc(n) is { } m ? Ui.Relative(m) : "—",
            Ui.Date(index.ModifiedUtc(n)),
            CanSelect,
            defaultChecked,
            this,
            owner)).ToList();

        foreach (var p in allPaths.Take(InitialVisible)) VisiblePaths.Add(p);
        HasMorePaths = allPaths.Count > InitialVisible;
        ShowAllText = HasMorePaths ? L.F($"Tüm konumları göster ({Ui.Count(allPaths.Count)})") : "";
        syncing = true;
        IsChecked = defaultChecked;
        syncing = false;
    }

    public string RuleId { get; }
    public string Title { get; }
    public string Description { get; }
    public string Advice { get; }
    public string Command { get; }
    public string Group { get; }
    public CleanupSafety Safety { get; }
    public bool RequiresAdmin { get; }
    public string SafetyLabel { get; }
    public Color SafetyColor { get; }
    public bool CanSelect { get; }
    public long Bytes { get; }
    public string SizeText { get; }
    public int[] Nodes { get; }
    public string Locations { get; }
    public string FilesText { get; }
    public string AdminText { get; }
    public bool HasAdvice => Advice.Length > 0;
    public bool HasCommand => Command.Length > 0;

    public ObservableCollection<PathRow> VisiblePaths { get; } = [];
    [ObservableProperty] public partial bool HasMorePaths { get; private set; }
    [ObservableProperty] public partial string ShowAllText { get; private set; } = "";
    [ObservableProperty] public partial bool IsChecked { get; set; }

    public List<int> SelectedNodes() => allPaths.Where(p => p.IsChecked).Select(p => p.Node).ToList();

    public void SetAllChecked(bool value)
    {
        syncing = true;
        IsChecked = value;
        foreach (var p in allPaths) p.SetCheckedSilent(value);
        syncing = false;
    }

    internal void OnPathToggled()
    {
        if (syncing) return;
        syncing = true;
        IsChecked = allPaths.Any(p => p.IsChecked);
        syncing = false;
        owner.UpdateSelection();
    }

    partial void OnIsCheckedChanged(bool value)
    {
        if (syncing) return;
        syncing = true;
        foreach (var p in allPaths) p.SetCheckedSilent(value);
        syncing = false;
        owner.UpdateSelection();
    }

    [RelayCommand]
    private void ShowAllPaths()
    {
        if (!HasMorePaths) return;
        for (int i = VisiblePaths.Count; i < allPaths.Count; i++) VisiblePaths.Add(allPaths[i]);
        HasMorePaths = false;
        ShowAllText = "";
    }

    [RelayCommand]
    private void CopyCommand()
    {
        if (Command.Length == 0) return;
        FileActions.CopyText(Command);
        owner.Session.Notice = L.T("Komut panoya kopyalandı: ") + Command;
        owner.Session.NoticeIsError = false;
    }
}

public sealed partial class PathRow : ObservableObject
{
    private readonly FindingRow parent;
    private readonly CleanupViewModel owner;
    private bool silent;

    public PathRow(int node, string path, string size, string ageText, string modifiedFull, bool canSelect, bool isChecked,
        FindingRow parent, CleanupViewModel owner)
    {
        Node = node;
        Path = path;
        SizeText = size;
        AgeText = ageText;
        ModifiedTooltip = L.F($"Son değişiklik: {modifiedFull}");
        CanSelect = canSelect;
        this.parent = parent;
        this.owner = owner;
        silent = true;
        IsChecked = isChecked;
        silent = false;
    }

    public int Node { get; }
    public string Path { get; }
    public string SizeText { get; }
    public string AgeText { get; }
    public string ModifiedTooltip { get; }
    public bool CanSelect { get; }

    [ObservableProperty] public partial bool IsChecked { get; set; }

    internal void SetCheckedSilent(bool value)
    {
        silent = true;
        IsChecked = value;
        silent = false;
    }

    partial void OnIsCheckedChanged(bool value)
    {
        if (!silent) parent.OnPathToggled();
    }

    [RelayCommand]
    private void Inspect() => owner.Inspect(Node);

    [RelayCommand]
    private void Reveal() => FileActions.Reveal(Path);

    [RelayCommand]
    private void Exclude() => owner.ExcludePath(Path);
}

public sealed record CategoryRow(string Name, string SizeText, double Percent, string PercentText, string FilesText, Color Color, string QueryToken = "");

public sealed record AgeRow(string Label, string SizeText, double Percent, string FilesText, string QueryToken = "");

public sealed partial class DuplicateRow : ObservableObject
{
    private readonly CleanupViewModel owner;

    public DuplicateRow(DuplicateGroup group, FileIndex index, DuplicateKeepStrategy strategy, CleanupViewModel owner, bool initiallyExpanded = false)
    {
        this.owner = owner;
        InitiallyExpanded = initiallyExpanded;
        FileSize = group.Size;
        var ordered = DuplicateFinder.OrderForKeep(index, group.Nodes, strategy);
        Keep = ordered[0];
        Extra = ordered[1..];
        Title = index.GetName(Keep);
        Summary = L.F($"{Ui.Size(group.Size)} × {group.Nodes.Length} · {Ui.Size(group.Wasted)} boşa");
        Files = ordered.Select((n, i) => new DuplicateFileRow(
            n,
            index.GetFullPath(n),
            Ui.Date(index.ModifiedUtc(n)),
            selectedForDelete: i > 0,
            this,
            owner)).ToList();
        RefreshCounts();
    }

    public bool InitiallyExpanded { get; }
    public long FileSize { get; }
    public int Keep { get; }
    public int[] Extra { get; }
    public string Title { get; }
    public string Summary { get; }
    public IReadOnlyList<DuplicateFileRow> Files { get; }

    [ObservableProperty] public partial bool AllSelectedWarning { get; private set; }
    [ObservableProperty] public partial bool HasSelected { get; private set; }
    [ObservableProperty] public partial string GroupActionText { get; private set; } = "";

    public List<string> SelectedPaths() => Files.Where(f => f.IsSelectedForDelete).Select(f => f.Path).ToList();

    internal void OnFileSelectionChanged()
    {
        RefreshCounts();
        owner.UpdateDuplicateSelection();
    }

    private void RefreshCounts()
    {
        int selected = Files.Count(f => f.IsSelectedForDelete);
        HasSelected = selected > 0;
        AllSelectedWarning = selected == Files.Count;
        GroupActionText = selected > 0
            ? L.F($"Seçili {selected} kopyayı Geri Dönüşüm'e taşı ({Ui.Size(selected * FileSize)})")
            : L.T("Silinecek kopya seçilmedi");
    }
}

public sealed partial class DuplicateFileRow : ObservableObject
{
    private readonly DuplicateRow parent;
    private readonly CleanupViewModel owner;
    private bool init;

    public DuplicateFileRow(int node, string path, string modifiedText, bool selectedForDelete, DuplicateRow parent, CleanupViewModel owner)
    {
        Node = node;
        Path = path;
        ModifiedText = modifiedText;
        this.parent = parent;
        this.owner = owner;
        init = true;
        IsSelectedForDelete = selectedForDelete;
        init = false;
    }

    public int Node { get; }
    public string Path { get; }
    public string ModifiedText { get; }

    [ObservableProperty] public partial bool IsSelectedForDelete { get; set; }

    public string BadgeText => IsSelectedForDelete ? L.T("Silinecek") : L.T("Korunacak");
    public Color BadgeColor => IsSelectedForDelete ? Ui.Hex("#D0613B") : Ui.Hex("#2E9E5B");

    partial void OnIsSelectedForDeleteChanged(bool value)
    {
        OnPropertyChanged(nameof(BadgeText));
        OnPropertyChanged(nameof(BadgeColor));
        if (!init) parent.OnFileSelectionChanged();
    }

    [RelayCommand]
    private void Inspect() => owner.InspectPath(Path);

    [RelayCommand]
    private void Reveal() => FileActions.Reveal(Path);
}
