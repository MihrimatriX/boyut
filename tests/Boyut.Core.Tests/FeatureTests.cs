using System.Globalization;
using Boyut.Core.Analysis;
using Boyut.Core.Model;
using Boyut.Core.Persistence;
using Boyut.Core.Search;

namespace Boyut.Core.Tests;

public class FeatureTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Gfs_retention_keeps_hourly_daily_weekly_and_monthly_buckets()
    {
        var stamps = new List<DateTime>();
        // 30 hourly scans in the last 30 hours (24 within 24h, 6 older)
        for (int h = 0; h < 30; h++) stamps.Add(Now.AddHours(-h));
        // 2 scans per day for days 2..10
        for (int d = 2; d <= 10; d++)
        {
            stamps.Add(Now.AddDays(-d).AddHours(-1));
            stamps.Add(Now.AddDays(-d).AddHours(-6));
        }
        // 2 scans per week for weeks 3..10
        for (int w = 3; w <= 10; w++)
        {
            stamps.Add(Now.AddDays(-w * 7));
            stamps.Add(Now.AddDays(-w * 7 - 1));
        }
        // 2 scans in month -5 and month -8
        stamps.Add(Now.AddDays(-150));
        stamps.Add(Now.AddDays(-152));
        stamps.Add(Now.AddDays(-240));
        stamps.Add(Now.AddDays(-245));
        // Very old scan (> 1 year)
        stamps.Add(Now.AddDays(-400));

        stamps.Sort((a, b) => b.CompareTo(a));
        var deleteIndices = SnapshotRetention.SelectToDelete(stamps, Now).ToHashSet();

        Assert.DoesNotContain(0, deleteIndices); // newest always kept
        Assert.Contains(stamps.Count - 1, deleteIndices); // > 1 year pruned

        var kept = stamps.Where((_, i) => !deleteIndices.Contains(i)).ToList();
        // Should cover recent hours, last week, last month, and months ago without unbounded growth
        Assert.True(kept.Count is >= 30 and <= 50, $"Unexpected kept count: {kept.Count}");
        Assert.Contains(kept, t => (Now - t).TotalDays >= 200);
        Assert.Contains(kept, t => (Now - t).TotalDays is >= 20 and <= 70);
    }

    [Fact]
    public void History_reports_disk_usage_and_prunes_all()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"boyut-hist-usage-{Guid.NewGuid():N}");
        var history = new SnapshotHistory(folder);
        try
        {
            for (int i = 0; i < 12; i++) history.Save(HistoryTests.Build(Now.AddDays(-i * 3), (@"a.txt", 100 + i)));
            var before = history.DiskUsage();
            Assert.Equal(12, before.Count);
            Assert.True(before.Bytes > 0);

            int removed = history.PruneAll(Now);
            Assert.True(removed > 0);
            var after = history.DiskUsage(@"C:\");
            Assert.Equal(12 - removed, after.Count);
            Assert.True(after.Bytes < before.Bytes);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void Snapshot_diff_filters_searches_and_exports_csv()
    {
        var older = HistoryTests.Build(Now.AddDays(-1),
            (@"Proj\keep.txt", 500),
            (@"Proj\grow.bin", 100),
            (@"Proj\old.zip", 400));
        var newer = HistoryTests.Build(Now,
            (@"Proj\keep.txt", 500),
            (@"Proj\grow.bin", 900),
            (@"Proj\brandnew.iso", 2000));

        var diff = new SnapshotDiff(older, newer);
        var proj = diff.Children(SnapshotDiff.Root).Single();

        var grown = diff.Children(proj, DiffFilter.Grown).Select(diff.Name).ToArray();
        Assert.Equal(["brandnew.iso", "grow.bin"], grown);

        var shrunk = diff.Children(proj, DiffFilter.ShrunkOrRemoved).Select(diff.Name).ToArray();
        Assert.Equal(["old.zip"], shrunk);

        var added = diff.Children(proj, DiffFilter.Added).Select(diff.Name).ToArray();
        Assert.Equal(["brandnew.iso"], added);

        var found = diff.FindEntries("brandnew");
        Assert.Single(found);
        Assert.Equal("brandnew.iso", diff.Name(found[0]));

        using var writer = new StringWriter();
        CsvExporter.ExportDiff(diff, writer, culture: CultureInfo.GetCultureInfo("tr-TR"));
        string csv = writer.ToString();
        Assert.Contains("Yol;Ad;Tür;Durum;Önce (bayt);Sonra (bayt);Fark (bayt);Derinlik", csv);
        Assert.Contains("brandnew.iso", csv);
        Assert.Contains("old.zip", csv);
    }

    [Fact]
    public void Cleanup_supports_exclusions_and_new_rules()
    {
        var b = new FileIndexBuilder();
        int root = b.AddRoot(@"C:\");
        int users = b.Add(root, "Users", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        int ali = b.Add(users, "Ali", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);

        // Hugging Face AI model cache
        int cache = b.Add(ali, ".cache", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        int hf = b.Add(cache, "huggingface", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        b.Add(hf, "model.safetensors", 5_000_000, 5_000_000, 0, 0, NodeFlags.None);

        // Visual Studio .vs folder next to .sln
        int repo = b.Add(ali, "MyApp", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        b.Add(repo, "MyApp.sln", 100, 100, 0, 0, NodeFlags.None);
        int vs = b.Add(repo, ".vs", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        b.Add(vs, "index.db", 2_000_000, 2_000_000, 0, 0, NodeFlags.None);

        // JetBrains AppData cache (must NOT require .sln sibling)
        int appData = b.Add(ali, "AppData", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        int local = b.Add(appData, "Local", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        int jb = b.Add(local, "JetBrains", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        int rider = b.Add(jb, "Rider2026", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        int jbCaches = b.Add(rider, "caches", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        b.Add(jbCaches, "big.dat", 3_000_000, 3_000_000, 0, 0, NodeFlags.None);

        var index = b.Build(new ScanMetadata { RootPath = @"C:\", Separator = '\\', Engine = "test" });

        var ct = TestContext.Current.CancellationToken;
        var all = CleanupAnalyzer.Analyze(index, nowUtc: Now, cancellationToken: ct);
        Assert.Contains(all, f => f.Rule.Id == "ai-models");
        Assert.Contains(all, f => f.Rule.Id == "vs-folder");
        Assert.Contains(all, f => f.Rule.Id == "ide-caches");

        // Excluding the Hugging Face folder removes it from findings
        var filtered = CleanupAnalyzer.Analyze(index, nowUtc: Now, excludedPaths: [@"C:\Users\Ali\.cache\huggingface"], cancellationToken: ct);
        Assert.DoesNotContain(filtered, f => f.Rule.Id == "ai-models");
        Assert.Contains(filtered, f => f.Rule.Id == "vs-folder");
    }

    [Fact]
    public void Duplicate_keep_strategies_pick_expected_copy()
    {
        var b = new FileIndexBuilder();
        int root = b.AddRoot(@"C:\");
        int a = b.Add(root, "A", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        int deep = b.Add(a, "SubFolder", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        int oldest = b.Add(deep, "copy.bin", 1000, 1000, FileIndexTests.Ticks(2023, 1, 1), 0, NodeFlags.None);
        int newest = b.Add(root, "copy.bin", 1000, 1000, FileIndexTests.Ticks(2026, 6, 1), 0, NodeFlags.None);
        var index = b.Build(new ScanMetadata { RootPath = @"C:\", Separator = '\\', Engine = "test" });

        int oldNode = index.FindByPath(@"C:\A\SubFolder\copy.bin");
        int newNode = index.FindByPath(@"C:\copy.bin");
        int[] pair = [oldNode, newNode];

        Assert.Equal(oldNode, DuplicateFinder.OrderForKeep(index, pair, DuplicateKeepStrategy.Oldest)[0]);
        Assert.Equal(newNode, DuplicateFinder.OrderForKeep(index, pair, DuplicateKeepStrategy.Newest)[0]);
        Assert.Equal(newNode, DuplicateFinder.OrderForKeep(index, pair, DuplicateKeepStrategy.ShortestPath)[0]);
        Assert.Equal(oldNode, DuplicateFinder.OrderForKeep(index, pair, DuplicateKeepStrategy.LongestPath)[0]);
    }

    [Fact]
    public void Tree_filter_matches_text_wildcards_and_flags()
    {
        var b = new FileIndexBuilder();
        int root = b.AddRoot(@"C:\");
        int media = b.Add(root, "Media", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        b.Add(media, "clip.mp4", 500, 500, 0, 0, NodeFlags.None);
        b.Add(media, "notes.txt", 10, 10, 0, 0, NodeFlags.None);
        int empty = b.Add(root, "EmptyDir", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        var index = b.Build(new ScanMetadata { RootPath = @"C:\", Separator = '\\', Engine = "test" });

        int mediaNode = index.FindByPath(@"C:\Media");
        int clipNode = index.FindByPath(@"C:\Media\clip.mp4");
        int notesNode = index.FindByPath(@"C:\Media\notes.txt");
        int emptyNode = index.FindByPath(@"C:\EmptyDir");

        var ct = TestContext.Current.CancellationToken;
        var byGlob = TreeFilter.Apply(index, new TreeFilterOptions(Text: "*.mp4"), ct);
        Assert.True(byGlob.IsVisible(FileIndex.RootNode));
        Assert.True(byGlob.IsVisible(mediaNode));
        Assert.True(byGlob.IsVisible(clipNode));
        Assert.True(byGlob.IsDirectMatch(clipNode));
        Assert.False(byGlob.IsVisible(notesNode));
        Assert.False(byGlob.IsVisible(emptyNode));
        Assert.Equal(1, byGlob.MatchCount);

        var foldersNonEmpty = TreeFilter.Apply(index, new TreeFilterOptions(FoldersOnly: true, HideEmpty: true), ct);
        Assert.True(foldersNonEmpty.IsVisible(mediaNode));
        Assert.False(foldersNonEmpty.IsVisible(clipNode));
        Assert.False(foldersNonEmpty.IsVisible(emptyNode));
    }
}
