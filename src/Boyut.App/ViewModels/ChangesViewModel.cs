using System.Collections.ObjectModel;
using Boyut.App.Controls;
using Boyut.App.Services;
using Boyut.Core.Analysis;
using Boyut.Core.Localization;
using Boyut.Core.Model;
using Boyut.Core.Persistence;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace Boyut.App.ViewModels;

/// <summary>"What changed between two scans of the same root?" — history picker & trend on top, lazy diff tree + diff treemap below.</summary>
public sealed partial class ChangesViewModel : ObservableObject
{
    private const int MaxChildren = 300;
    private const int MaxDiffTiles = 50;
    private const int MaxInnerDiffTiles = 20;
    private static string DefaultMapHint => L.T("Alan = değişim büyüklüğü (|fark|). Turuncu: büyüdü, yeşil: küçüldü. Tıklayınca ilgili öğeye gider.");

    private SnapshotDiff? diff;
    private IReadOnlyList<DiffEntry> growthChain = [];
    private DiffEntry mapFolder = SnapshotDiff.Root;
    private int version;
    private bool suppress;
    private readonly Dictionary<string, FileIndex> loaded = new(StringComparer.OrdinalIgnoreCase);

    public static ChangesViewModel Current { get; } = new();

    private ChangesViewModel()
    {
        ShowDetails = SettingsStore.Current.ChangesDetailsVisible;
        Session.RecentChanged += (_, _) => Refresh();
        Columns.SortChanged += (_, _) => RebuildRows();
    }

    public ScanSession Session => ScanSession.Current;

    public GridColumns Columns { get; } = new("changes", "delta", true,
        new GridColumn("name", L.T("Ad")) { MinWidth = 200 },
        new GridColumn("old", L.T("Önce"), 96) { AlignRight = true, DescendingFirst = true, Priority = 1 },
        new GridColumn("new", L.T("Sonra"), 96) { AlignRight = true, DescendingFirst = true, Priority = 2 },
        new GridColumn("delta", L.T("Fark"), 108) { AlignRight = true, DescendingFirst = true, Priority = 4 },
        new GridColumn("kind", L.T("Durum"), 68) { Priority = 3 });

    public IReadOnlyList<string> FilterModes { get; } = [L.T("Tümü"), L.T("Büyüyenler (+)"), L.T("Yeni eklenenler"), L.T("Küçülen / Silinenler (−)")];

    public ObservableCollection<string> Roots { get; } = [];
    public ObservableCollection<SnapshotChoice> Snapshots { get; } = [];
    public ObservableCollection<DiffRow> Rows { get; } = [];

    [ObservableProperty] public partial string? SelectedRoot { get; set; }
    [ObservableProperty] public partial SnapshotChoice? Before { get; set; }
    [ObservableProperty] public partial SnapshotChoice? After { get; set; }
    [ObservableProperty] public partial DiffRow? SelectedRow { get; set; }
    [ObservableProperty] public partial bool IsLoading { get; private set; }
    [ObservableProperty] public partial bool HasDiff { get; private set; }
    [ObservableProperty] public partial string StatusText { get; private set; } = "";

    [ObservableProperty] public partial int FilterIndex { get; set; }
    [ObservableProperty] public partial string SearchText { get; set; } = "";
    [ObservableProperty] public partial bool ShowDetails { get; set; }

    [ObservableProperty] public partial IReadOnlyList<TrendPoint>? TrendPoints { get; private set; }
    [ObservableProperty] public partial string? BeforeFileId { get; private set; }
    [ObservableProperty] public partial string? AfterFileId { get; private set; }

    [ObservableProperty] public partial IReadOnlyList<TreemapTile>? DiffTiles { get; private set; }
    [ObservableProperty] public partial string MapCaption { get; private set; } = "";
    [ObservableProperty] public partial string MapHoverText { get; set; } = DefaultMapHint;

    [ObservableProperty] public partial string SelectedName { get; private set; } = "";
    [ObservableProperty] public partial string SelectedDetail { get; private set; } = "";
    [ObservableProperty] public partial string SelectedDeltaText { get; private set; } = "";
    [ObservableProperty] public partial Color SelectedDeltaColor { get; private set; }

    [ObservableProperty] public partial string TotalDeltaText { get; private set; } = "";
    [ObservableProperty] public partial Color TotalDeltaColor { get; private set; }
    [ObservableProperty] public partial string FilesDeltaText { get; private set; } = "";
    [ObservableProperty] public partial string FreeDeltaText { get; private set; } = "";
    [ObservableProperty] public partial string SpanText { get; private set; } = "";
    [ObservableProperty] public partial string GrowthText { get; private set; } = "";

    public bool HasSelection => SelectedRow is { IsMore: false };
    public bool CanRevealInTree => SelectedRow is { IsMore: false } r && r.Entry.NewNode >= 0;
    public bool CanRecycleSelected => SelectedRow is { IsMore: false } r && r.Entry.NewNode > FileIndex.RootNode;
    public bool HasTrend => TrendPoints is { Count: >= 2 };
    public bool HasGrowthTarget => growthChain.Count > 1;
    private DiffFilter ActiveFilter => (DiffFilter)Math.Clamp(FilterIndex, 0, 3);

    public event EventHandler<DiffRow>? RowRevealed;

    partial void OnShowDetailsChanged(bool value)
    {
        SettingsStore.Current.ChangesDetailsVisible = value;
        SettingsStore.Save();
    }

    partial void OnFilterIndexChanged(int value) => RebuildRows();

    partial void OnSearchTextChanged(string value) => RebuildRows();

    partial void OnSelectedRowChanged(DiffRow? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(CanRevealInTree));
        OnPropertyChanged(nameof(CanRecycleSelected));
        UpdateSelectionDetails(value);
    }

    // ---- choosing what to compare -----------------------------------------------------------

    /// <summary>Root of the active scan when the page last looked; a new one replaces the root picked before it.</summary>
    private string? followedRoot;

    public async void Refresh()
    {
        var roots = await Task.Run(() => SettingsStore.History.ListRoots());
        string? active = Session.Index?.Metadata.RootPath;
        bool newScan = active is not null && !SameRoot(active, followedRoot);
        followedRoot = active;
        string? wanted = Session.PendingChangesRoot ?? (newScan ? active : SelectedRoot ?? active);
        Session.PendingChangesRoot = null;

        suppress = true;
        Roots.Clear();
        foreach (var (latest, _) in roots) Roots.Add(latest.RootPath);
        suppress = false;

        string? pick = Roots.FirstOrDefault(r => SameRoot(r, wanted)) ?? Roots.FirstOrDefault();
        if (pick is null)
        {
            TrendPoints = null;
            OnPropertyChanged(nameof(HasTrend));
            Show(L.T("Henüz kaydedilmiş tarama yok. Bir sürücüyü ya da klasörü tarayın; sonraki taramada değişimler burada görünür."));
            return;
        }
        if (SelectedRoot == pick) await LoadSnapshotsAsync(pick); // same root: still pick up new scans
        else SelectedRoot = pick;
    }

    partial void OnSelectedRootChanged(string? value)
    {
        if (!suppress && value is not null) _ = LoadSnapshotsAsync(value);
    }

    partial void OnBeforeChanged(SnapshotChoice? value) { if (!suppress) _ = CompareAsync(); }
    partial void OnAfterChanged(SnapshotChoice? value) { if (!suppress) _ = CompareAsync(); }

    private async Task LoadSnapshotsAsync(string root)
    {
        var entries = await Task.Run(() => SettingsStore.History.List(root));
        suppress = true;
        Snapshots.Clear();
        foreach (var e in entries) Snapshots.Add(new SnapshotChoice(e));
        After = Snapshots.ElementAtOrDefault(0);
        Before = Snapshots.ElementAtOrDefault(1);
        suppress = false;

        // Chronological trend points (oldest → newest) for the chart.
        var chronological = entries.Reverse().ToList();
        TrendPoints = chronological.Select(e => new TrendPoint(
            e.File,
            e.ScannedAtUtc,
            e.Header.TotalSize,
            Ui.ShortDate(e.ScannedAtUtc),
            $"{Ui.Date(e.ScannedAtUtc)} · {Ui.Size(e.Header.TotalSize)} · {Ui.Count(e.Header.TotalFiles)} dosya")).ToList();
        OnPropertyChanged(nameof(HasTrend));

        await CompareAsync();
    }

    public void SelectTrendPoint(TrendPoint point)
    {
        var choice = Snapshots.FirstOrDefault(s => string.Equals(s.Entry.File, point.Id, StringComparison.OrdinalIgnoreCase));
        if (choice is null) return;
        if (After is null || choice.Entry.File == After.Entry.File) return;
        if (Before is not null && choice.Entry.ScannedAtUtc > After.Entry.ScannedAtUtc) After = choice;
        else Before = choice;
    }

    private async Task CompareAsync()
    {
        int mine = ++version;
        BeforeFileId = Before?.Entry.File;
        AfterFileId = After?.Entry.File;

        if (Before is not { } before || After is not { } after)
        {
            Show(Snapshots.Count < 2
                ? L.T("Bu klasörün yalnızca bir taraması var. Bir süre sonra yeniden tarayın (ya da Ayarlar'dan arka plan taramasını açın); farklar burada listelenir.")
                : L.T("Karşılaştırmak için iki tarama seçin."));
            return;
        }
        if (before.Entry.File == after.Entry.File) { Show(L.T("Aynı tarama iki kez seçildi.")); return; }

        // Always older → newer, whichever way round the user picked them.
        if (before.Entry.ScannedAtUtc > after.Entry.ScannedAtUtc) (before, after) = (after, before);
        BeforeFileId = before.Entry.File;
        AfterFileId = after.Entry.File;

        IsLoading = true;
        try
        {
            var result = await Task.Run(() =>
            {
                var older = Load(before.Entry.File);
                var newer = Load(after.Entry.File);
                lock (loaded)
                {
                    foreach (var stale in loaded.Keys.Except([before.Entry.File, after.Entry.File]).ToList()) loaded.Remove(stale);
                }
                var d = new SnapshotDiff(older, newer);
                return (Diff: d, Growth: d.GrowthPath());
            });
            if (mine != version) return;

            diff = result.Diff;
            growthChain = result.Growth;
            OnPropertyChanged(nameof(HasGrowthTarget));
            var d = result.Diff;
            TotalDeltaText = Ui.SignedSize(d.TotalDelta);
            TotalDeltaColor = Ui.DeltaColor(d.TotalDelta);
            FilesDeltaText = Ui.SignedCount(d.FileCountDelta) + L.T(" dosya");
            FreeDeltaText = d.FreeSpaceDelta is { } free ? Ui.SignedSize(free) : "—";
            SpanText = Span(after.Entry.ScannedAtUtc - before.Entry.ScannedAtUtc);
            GrowthText = growthChain.Count > 1
                ? L.F($"Büyümenin çoğu burada: {d.FullPath(growthChain[^1])} ({Ui.SignedSize(d.Delta(growthChain[^1]))})")
                : "";

            HasDiff = true;
            RebuildRows();
            if (Rows.Count > 0) SelectedRow = Rows[0];
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or EndOfStreamException or ArgumentException)
        {
            if (mine == version) Show(L.T("Taramalar karşılaştırılamadı: ") + ex.Message);
        }
        finally
        {
            if (mine == version) IsLoading = false;
        }
    }

    private FileIndex Load(string file)
    {
        lock (loaded)
        {
            if (loaded.TryGetValue(file, out var index)) return index;
        }
        var fresh = SnapshotSerializer.Load(file);
        lock (loaded) loaded[file] = fresh;
        return fresh;
    }

    private void Show(string message)
    {
        diff = null;
        growthChain = [];
        OnPropertyChanged(nameof(HasGrowthTarget));
        Rows.Clear();
        DiffTiles = null;
        MapCaption = "";
        HasDiff = false;
        IsLoading = false;
        StatusText = message;
    }

    private static string Span(TimeSpan span) =>
        span.TotalHours < 1 ? L.F($"{(int)span.TotalMinutes} dakika") :
        span.TotalDays < 1 ? L.F($"{(int)span.TotalHours} saat") :
        L.F($"{(int)span.TotalDays} gün");

    private static bool SameRoot(string a, string? b) =>
        b is not null && string.Equals(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    // ---- rows & filtering -------------------------------------------------------------------

    private DiffRow CreateRow(DiffEntry e, int depth, bool flat = false)
    {
        var d = diff!;
        long delta = d.Delta(e);
        var kind = d.Kind(e);
        bool isDir = d.IsDirectory(e);
        return new DiffRow(this)
        {
            Entry = e,
            Depth = depth,
            Name = flat ? d.FullPath(e) : d.Name(e),
            OldText = kind == ChangeKind.Added ? "—" : Ui.Size(d.OldSize(e)),
            NewText = kind == ChangeKind.Removed ? "—" : Ui.Size(d.NewSize(e)),
            DeltaText = Ui.SignedSize(delta),
            DeltaColor = Ui.DeltaColor(delta),
            KindText = kind switch { ChangeKind.Added => L.T("Yeni"), ChangeKind.Removed => L.T("Silindi"), _ => "" },
            Glyph = e.NewNode == FileIndex.RootNode ? Ui.GlyphDrive : isDir ? Ui.GlyphFolder : Ui.GlyphFile,
            GlyphColor = isDir ? Ui.Hex("#E3A82E") : Ui.Hex("#8FA6BA"),
            HasChildren = !flat && isDir,
            IsDimmed = kind == ChangeKind.Removed,
        };
    }

    private void RebuildRows()
    {
        if (diff is null) return;
        var open = Rows.Where(r => r.IsExpanded && !r.IsMore).Select(r => r.Entry).ToHashSet();
        var selected = SelectedRow is { IsMore: false } s ? s.Entry : (DiffEntry?)null;
        Rows.Clear();

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var found = Sorted(diff.FindEntries(SearchText, ActiveFilter, maxResults: MaxChildren));
            foreach (var entry in found) Rows.Add(CreateRow(entry, 0, flat: true));
            StatusText = Rows.Count == 0
                ? L.F($"“{SearchText.Trim()}” için değişim bulunamadı.")
                : L.F($"{Ui.Count(Rows.Count)} eşleşen değişim");
            SelectedRow = Rows.FirstOrDefault();
            UpdateMap(SnapshotDiff.Root);
            return;
        }

        var root = CreateRow(SnapshotDiff.Root, 0);
        Rows.Add(root);
        if (open.Count == 0) Expand(root);
        else
        {
            for (int k = 0; k < Rows.Count; k++)
                if (!Rows[k].IsMore && (k == 0 || open.Contains(Rows[k].Entry))) Expand(Rows[k]);
        }

        StatusText = Rows.Count == 1
            ? (ActiveFilter == DiffFilter.All ? L.T("İki tarama arasında boyut farkı yok.") : L.T("Bu filtreye uyan değişim yok."))
            : "";

        SelectedRow = Rows.FirstOrDefault(r => !r.IsMore && r.Entry == selected) ?? Rows.FirstOrDefault();
        UpdateMap(mapFolder);
    }

    public void Toggle(DiffRow row)
    {
        if (!row.HasChildren) return;
        if (row.IsExpanded) Collapse(row); else Expand(row);
    }

    public void Expand(DiffRow row)
    {
        if (diff is null || row.IsExpanded || !row.HasChildren) return;
        int pos = Rows.IndexOf(row);
        if (pos < 0) return;
        row.IsExpanded = true;
        var kids = Sorted(diff.Children(row.Entry, ActiveFilter));
        int at = pos + 1;
        foreach (var k in kids.Take(MaxChildren)) Rows.Insert(at++, CreateRow(k, row.Depth + 1));
        if (kids.Count > MaxChildren)
        {
            long rest = kids.Skip(MaxChildren).Sum(diff.Delta);
            Rows.Insert(at, new DiffRow(this)
            {
                Depth = row.Depth + 1,
                Name = L.F($"… {Ui.Count(kids.Count - MaxChildren)} değişiklik daha"),
                DeltaText = Ui.SignedSize(rest),
                DeltaColor = Ui.DeltaColor(rest),
                Glyph = Ui.GlyphMore,
                GlyphColor = Ui.Hex("#8A8A8A"),
                IsMore = true,
            });
        }
        if (kids.Count == 0) row.MarkEmpty();
    }

    private List<DiffEntry> Sorted(List<DiffEntry> kids)
    {
        var d = diff!;
        Comparison<DiffEntry>? compare = Columns.SortKey switch
        {
            "name" => (a, b) => string.Compare(d.Name(a), d.Name(b), StringComparison.CurrentCultureIgnoreCase),
            "old" => (a, b) => d.OldSize(a).CompareTo(d.OldSize(b)),
            "new" => (a, b) => d.NewSize(a).CompareTo(d.NewSize(b)),
            "kind" => (a, b) => d.Kind(a).CompareTo(d.Kind(b)),
            _ => null, // "delta": Children() already lists the largest change (either direction) first
        };
        if (compare is null) { if (!Columns.SortDescending) kids.Reverse(); }
        else
        {
            Comparison<DiffEntry> order = Columns.SortDescending ? (a, b) => compare(b, a) : compare;
            kids.Sort(order);
        }
        return kids;
    }

    public void Collapse(DiffRow row)
    {
        if (!row.IsExpanded) return;
        int pos = Rows.IndexOf(row);
        row.IsExpanded = false;
        if (pos < 0) return;
        while (pos + 1 < Rows.Count && Rows[pos + 1].Depth > row.Depth) Rows.RemoveAt(pos + 1);
    }

    // ---- diff treemap & selection details ---------------------------------------------------

    private void UpdateSelectionDetails(DiffRow? row)
    {
        if (diff is null || row is null || row.IsMore)
        {
            SelectedName = SelectedDetail = SelectedDeltaText = "";
            return;
        }
        var d = diff;
        var entry = row.Entry;
        long delta = d.Delta(entry);
        SelectedName = d.Name(entry);
        SelectedDetail = $"{Ui.Size(d.OldSize(entry))} → {Ui.Size(d.NewSize(entry))}  ·  {d.FullPath(entry)}";
        SelectedDeltaText = Ui.SignedSize(delta);
        SelectedDeltaColor = Ui.DeltaColor(delta);

        var targetFolder = d.IsDirectory(entry) ? entry : ParentOf(entry);
        UpdateMap(targetFolder);
    }

    private DiffEntry ParentOf(DiffEntry e)
    {
        if (diff is null) return SnapshotDiff.Root;
        int oldP = e.OldNode > 0 ? diff.Old.Parent(e.OldNode) : -1;
        int newP = e.NewNode > 0 ? diff.New.Parent(e.NewNode) : -1;
        return new DiffEntry(oldP, newP);
    }

    private void UpdateMap(DiffEntry folder)
    {
        if (diff is null) { DiffTiles = null; MapCaption = ""; return; }
        mapFolder = folder;
        var kids = diff.Children(folder, ActiveFilter);
        MapCaption = L.F($"{diff.Name(folder)} · {Ui.Count(kids.Count)} değişen öğe · {Ui.SignedSize(diff.Delta(folder))}");
        MapHoverText = DefaultMapHint;
        DiffTiles = BuildDiffTiles(folder, MaxDiffTiles, nested: false);
    }

    private List<TreemapTile> BuildDiffTiles(DiffEntry folder, int max, bool nested)
    {
        var d = diff!;
        var kids = d.Children(folder, ActiveFilter);
        var tiles = new List<TreemapTile>(Math.Min(kids.Count, max) + 1);
        long restAbs = 0;
        long restNet = 0;
        int restCount = 0;

        foreach (var child in kids)
        {
            long delta = d.Delta(child);
            long abs = Math.Abs(delta);
            if (abs <= 0) continue;
            if (tiles.Count >= max) { restAbs += abs; restNet += delta; restCount++; continue; }

            var kind = d.Kind(child);
            bool isDir = d.IsDirectory(child);
            Color color = Ui.DiffTileColor(delta, kind != ChangeKind.Changed);
            if (nested) color = Ui.Tint(color, 0.16);
            string kindTag = kind switch { ChangeKind.Added => L.T("Yeni"), ChangeKind.Removed => L.T("Silindi"), _ => L.T("Değişti") };
            string detail = $"{kindTag} · {Ui.Size(d.OldSize(child))} → {Ui.Size(d.NewSize(child))}";

            tiles.Add(new TreemapTile(
                child.NewNode >= 0 ? child.NewNode : -2 - child.OldNode,
                d.Name(child),
                Ui.SignedSize(delta),
                abs,
                color,
                isDir)
            {
                Detail = detail,
                Tag = child,
                Children = !nested && isDir ? BuildDiffTiles(child, MaxInnerDiffTiles, nested: true) : null,
            });
        }

        if (restAbs > 0)
        {
            tiles.Add(new TreemapTile(-1, L.F($"{Ui.Count(restCount)} öğe daha"), Ui.SignedSize(restNet), restAbs, Ui.Hex("#C9CED3"), false)
            {
                Detail = L.T("Diğer değişimler"),
            });
        }
        return tiles;
    }

    public void UpdateMapHover(TreemapTile? tile)
    {
        MapHoverText = tile is null
            ? DefaultMapHint
            : tile.Detail.Length > 0 ? $"{tile.Name}  ·  {tile.SizeText}  ·  {tile.Detail}" : $"{tile.Name}  ·  {tile.SizeText}";
    }

    public void OpenDiffTile(TreemapTile tile)
    {
        if (diff is null || tile.Tag is not DiffEntry entry) return;
        RevealEntry(entry);
    }

    /// <summary>Expands ancestors in the diff tree to reveal and select <paramref name="target"/>.</summary>
    public void RevealEntry(DiffEntry target)
    {
        if (diff is null) return;
        if (!string.IsNullOrWhiteSpace(SearchText)) SearchText = "";
        if (ActiveFilter != DiffFilter.All && !diff.Matches(target, ActiveFilter)) FilterIndex = 0;

        // Build ancestry chain from root to target.
        var chain = new List<DiffEntry>();
        var cur = target;
        while (true)
        {
            chain.Add(cur);
            if (cur == SnapshotDiff.Root) break;
            var p = ParentOf(cur);
            if (p == cur || (p.OldNode < 0 && p.NewNode < 0)) break;
            cur = p;
        }
        chain.Reverse();

        DiffRow? row = null;
        for (int i = 0; i < chain.Count; i++)
        {
            row = Rows.FirstOrDefault(r => !r.IsMore && r.Entry == chain[i]);
            if (row is null) break;
            if (i < chain.Count - 1 && row.HasChildren) Expand(row);
        }
        if (row is null) return;
        if (row.HasChildren && !row.IsExpanded) Expand(row);
        SelectedRow = row;
        RowRevealed?.Invoke(this, row);
    }

    // ---- commands ---------------------------------------------------------------------------

    private string? SelectedPath => SelectedRow is { IsMore: false } row && diff is not null ? diff.FullPath(row.Entry) : null;

    [RelayCommand]
    private void RevealGrowthTarget()
    {
        if (growthChain.Count > 1) RevealEntry(growthChain[^1]);
    }

    [RelayCommand]
    private void RevealInTree()
    {
        if (SelectedPath is not { } path || After is null || SelectedRow is null || SelectedRow.Entry.NewNode < 0) return;
        Session.PendingReveal = path;
        if (Session.Index is { } index && SameRoot(index.Metadata.RootPath, SelectedRoot)) App.MainWindow?.Navigate("tree");
        else App.MainWindow?.OpenSnapshot(After.Entry.File);
    }

    [RelayCommand]
    private void RevealInExplorer()
    {
        if (SelectedPath is { } path && (File.Exists(path) || Directory.Exists(path))) FileActions.Reveal(path);
    }

    [RelayCommand]
    private void OpenTerminal()
    {
        if (SelectedPath is not { } path || SelectedRow is null || diff is null) return;
        string? folder = diff.IsDirectory(SelectedRow.Entry) ? path : Path.GetDirectoryName(path);
        if (folder is not null && Directory.Exists(folder)) FileActions.OpenTerminal(folder);
    }

    [RelayCommand]
    private void CopyPath() { if (SelectedPath is { } path) FileActions.CopyText(path); }

    [RelayCommand]
    private Task ExportCsv() => diff is null ? Task.CompletedTask : FileActions.ExportDiffCsvAsync(diff, ActiveFilter);

    public async Task RecycleSelectedAsync(XamlRoot? root)
    {
        if (SelectedPath is not { } path || SelectedRow is null || diff is null || SelectedRow.Entry.NewNode <= FileIndex.RootNode) return;
        await FileActions.RecycleExternalPathAsync(path, diff.NewSize(SelectedRow.Entry), root);
    }
}

public sealed record SnapshotChoice(HistoryEntry Entry)
{
    public override string ToString() =>
        $"{Ui.Date(Entry.ScannedAtUtc)} · {Ui.Size(Entry.Header.TotalSize)} · {(Entry.Header.Metadata.Engine == "mft" ? "MFT" : L.T("Klasör"))}";
}

public sealed partial class DiffRow(ChangesViewModel owner) : ObservableObject
{
    public DiffEntry Entry { get; init; }
    public int Depth { get; init; }
    public string Name { get; init; } = "";
    public string OldText { get; init; } = "";
    public string NewText { get; init; } = "";
    public string DeltaText { get; init; } = "";
    public Color DeltaColor { get; init; }
    public string KindText { get; init; } = "";
    public string Glyph { get; init; } = Ui.GlyphFile;
    public Color GlyphColor { get; init; }
    public bool HasChildren { get; set; }
    public bool IsMore { get; init; }
    public bool IsDimmed { get; init; }

    [ObservableProperty] public partial bool IsExpanded { get; set; }

    public string Chevron => !HasChildren ? "" : IsExpanded ? Ui.GlyphChevronDown : Ui.GlyphChevronRight;
    public double Opacity => IsDimmed ? 0.6 : 1;

    /// <summary>Expanded but no child changed size (moves inside the folder cancelled out).</summary>
    public void MarkEmpty()
    {
        HasChildren = false;
        OnPropertyChanged(nameof(Chevron));
    }

    partial void OnIsExpandedChanged(bool value) => OnPropertyChanged(nameof(Chevron));

    [RelayCommand]
    private void Toggle() => owner.Toggle(this);
}
