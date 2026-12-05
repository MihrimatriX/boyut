using System.Globalization;
using System.IO.Hashing;
using System.Text;
using Boyut.Core.Model;

namespace Boyut.Core.Persistence;

public sealed record HistoryEntry(string File, SnapshotHeader Header)
{
    public string RootPath => Header.Metadata.RootPath;
    public DateTime ScannedAtUtc => Header.Metadata.ScannedAtUtc;
}

/// <summary>
/// Every scan of a root, kept as <c>&lt;folder&gt;\&lt;root key&gt;\yyyyMMdd-HHmmss.boyut</c> so two scans can be
/// compared later. Shared by the app, the background monitor and the CLI; the files are the only state.
/// </summary>
public sealed class SnapshotHistory(string folder)
{
    private const string StampFormat = "yyyyMMdd-HHmmss";

    /// <summary>%LOCALAPPDATA%\Boyut\Taramalar — where the app, the background monitor and the CLI keep scans.</summary>
    public static string DefaultFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Boyut", "Taramalar");

    public string Folder => folder;

    /// <summary>Folder name for a root: readable part + hash, e.g. <c>C-1a2b3c4d</c>.</summary>
    public static string KeyFor(string root)
    {
        root = root.TrimEnd('\\', '/');
        string name = string.Concat(root.Select(c => char.IsLetterOrDigit(c) ? c : '_')).Trim('_');
        if (name.Length == 0) name = "kok";
        if (name.Length > 80) name = name[..80];
        uint hash = XxHash32.HashToUInt32(Encoding.Unicode.GetBytes(root.ToUpperInvariant()));
        return $"{name}-{hash:x8}";
    }

    public string Save(FileIndex index)
    {
        string dir = Path.Combine(folder, KeyFor(index.Metadata.RootPath));
        Directory.CreateDirectory(dir);
        string file = UniquePath(dir, index.Metadata.ScannedAtUtc);
        SnapshotSerializer.Save(index, file);
        return file;
    }

    /// <summary>Moves a snapshot that lives elsewhere (e.g. the pre-history single file per root) into the history.</summary>
    public string Import(string file)
    {
        var header = SnapshotSerializer.ReadHeader(file);
        string dir = Path.Combine(folder, KeyFor(header.Metadata.RootPath));
        Directory.CreateDirectory(dir);
        string target = UniquePath(dir, header.Metadata.ScannedAtUtc);
        File.Move(file, target);
        return target;
    }

    /// <summary>Scans of one root, newest first. Unreadable files are skipped.</summary>
    public IReadOnlyList<HistoryEntry> List(string root) => ListFolder(Path.Combine(folder, KeyFor(root)));

    /// <summary>The newest scan of every root, newest first.</summary>
    public IReadOnlyList<(HistoryEntry Latest, int Count)> ListRoots()
    {
        if (!Directory.Exists(folder)) return [];
        var result = new List<(HistoryEntry, int)>();
        foreach (string dir in Directory.EnumerateDirectories(folder))
        {
            var entries = ListFolder(dir);
            if (entries.Count > 0) result.Add((entries[0], entries.Count));
        }
        return [.. result.OrderByDescending(r => r.Item1.ScannedAtUtc)];
    }

    /// <summary>Deletes the scans the retention policy no longer wants. Returns how many were removed.</summary>
    public int Prune(string root, DateTime nowUtc)
    {
        var entries = List(root);
        int removed = 0;
        foreach (int i in SnapshotRetention.SelectToDelete([.. entries.Select(e => e.ScannedAtUtc)], nowUtc).Distinct())
        {
            if (i <= 0 || i >= entries.Count) continue; // never the newest
            if (TryDelete(entries[i].File)) removed++;
        }
        return removed;
    }

    /// <summary>Total bytes and snapshot file count kept on disk (for one root or all roots).</summary>
    public (long Bytes, int Count) DiskUsage(string? root = null)
    {
        if (root is not null) return FolderUsage(Path.Combine(folder, KeyFor(root)));
        if (!Directory.Exists(folder)) return (0, 0);
        long bytes = 0;
        int count = 0;
        foreach (string dir in Directory.EnumerateDirectories(folder))
        {
            var (b, c) = FolderUsage(dir);
            bytes += b;
            count += c;
        }
        return (bytes, count);
    }

    public bool DeleteFile(string file) => TryDelete(file);

    /// <summary>Runs the retention policy across every tracked root. Returns total deleted snapshots.</summary>
    public int PruneAll(DateTime nowUtc)
    {
        int removed = 0;
        foreach (var (latest, _) in ListRoots()) removed += Prune(latest.RootPath, nowUtc);
        return removed;
    }

    public void Forget(string root)
    {
        string dir = Path.Combine(folder, KeyFor(root));
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void ForgetAll()
    {
        if (!Directory.Exists(folder)) return;
        foreach (string dir in Directory.EnumerateDirectories(folder))
        {
            try { Directory.Delete(dir, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static (long Bytes, int Count) FolderUsage(string dir)
    {
        if (!Directory.Exists(dir)) return (0, 0);
        long bytes = 0;
        int count = 0;
        foreach (string file in Directory.EnumerateFiles(dir, "*" + SnapshotSerializer.FileExtension))
        {
            try { bytes += new FileInfo(file).Length; count++; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return (bytes, count);
    }

    private static IReadOnlyList<HistoryEntry> ListFolder(string dir)
    {
        if (!Directory.Exists(dir)) return [];
        var list = new List<HistoryEntry>();
        foreach (string file in Directory.EnumerateFiles(dir, "*" + SnapshotSerializer.FileExtension))
        {
            try { list.Add(new HistoryEntry(file, SnapshotSerializer.ReadHeader(file))); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or EndOfStreamException) { }
        }
        list.Sort((a, b) => b.ScannedAtUtc.CompareTo(a.ScannedAtUtc));
        return list;
    }

    private static string UniquePath(string dir, DateTime scannedAtUtc)
    {
        string stamp = scannedAtUtc.ToString(StampFormat, CultureInfo.InvariantCulture);
        string file = Path.Combine(dir, stamp + SnapshotSerializer.FileExtension);
        for (int n = 2; File.Exists(file); n++)
            file = Path.Combine(dir, $"{stamp}-{n}{SnapshotSerializer.FileExtension}");
        return file;
    }

    private static bool TryDelete(string file)
    {
        try { File.Delete(file); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}

/// <summary>Which old scans to drop. Pure function so the policy can be tested without files.</summary>
public static class SnapshotRetention
{
    /// <summary>
    /// Grandfather-Father-Son retention: keeps the newest scan always, up to 24 scans from the last 24 hours,
    /// one scan per day for days 2–7, one per ISO week for weeks 2–12, and one per month up to a year.
    /// Keeps storage bounded (~35–45 scans max even under hourly monitoring) while still answering
    /// "what grew since yesterday / last week / last month?".
    /// </summary>
    /// <param name="scansNewestFirst">Scan times of one root, newest first.</param>
    /// <returns>Indices into <paramref name="scansNewestFirst"/> to delete. Index 0 (the newest) is never deleted.</returns>
    public static IEnumerable<int> SelectToDelete(IReadOnlyList<DateTime> scansNewestFirst, DateTime nowUtc)
    {
        if (scansNewestFirst.Count <= 1) yield break;

        var keptDays = new HashSet<DateOnly>();
        var keptWeeks = new HashSet<(int Year, int Week)>();
        var keptMonths = new HashSet<(int Year, int Month)>();
        int keptRecent = 0;

        for (int i = 0; i < scansNewestFirst.Count; i++)
        {
            var stamp = scansNewestFirst[i];
            var age = nowUtc - stamp;
            var day = DateOnly.FromDateTime(stamp);
            var week = (ISOWeek.GetYear(stamp), ISOWeek.GetWeekOfYear(stamp));
            var month = (stamp.Year, stamp.Month);

            // Always keep the newest scan (index 0) and mark its buckets so older scans in the same slot can be pruned.
            if (i == 0)
            {
                keptRecent++;
                keptDays.Add(day);
                keptWeeks.Add(week);
                keptMonths.Add(month);
                continue;
            }

            if (age <= TimeSpan.FromHours(24))
            {
                if (keptRecent < 24)
                {
                    keptRecent++;
                    keptDays.Add(day);
                    keptWeeks.Add(week);
                    keptMonths.Add(month);
                    continue;
                }
                yield return i;
            }
            else if (age <= TimeSpan.FromDays(7))
            {
                if (keptDays.Add(day))
                {
                    keptWeeks.Add(week);
                    keptMonths.Add(month);
                    continue;
                }
                yield return i;
            }
            else if (age <= TimeSpan.FromDays(84))
            {
                if (keptWeeks.Add(week))
                {
                    keptMonths.Add(month);
                    continue;
                }
                yield return i;
            }
            else if (age <= TimeSpan.FromDays(365))
            {
                if (keptMonths.Add(month)) continue;
                yield return i;
            }
            else
            {
                yield return i;
            }
        }
    }
}
