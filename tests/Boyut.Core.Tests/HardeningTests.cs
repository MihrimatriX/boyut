using System.Globalization;
using System.IO.Compression;
using System.Text;
using Boyut.Core.Model;
using Boyut.Core.Ntfs;
using Boyut.Core.Persistence;
using Boyut.Core.Scanning;

namespace Boyut.Core.Tests;

/// <summary>Hostile or damaged input: snapshots from elsewhere, corrupt volumes, link loops, odd names and dates.</summary>
public class HardeningTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static FileIndex Sample()
    {
        var b = new FileIndexBuilder();
        int root = b.AddRoot(@"C:\x");
        int dir = b.Add(root, "dir", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        b.Add(dir, "a.txt", 10, 4096, 0, 0, NodeFlags.None);
        b.Add(root, "b.txt", 5, 4096, 0, 0, NodeFlags.None);
        return b.Build(new ScanMetadata { RootPath = @"C:\x", Separator = '\\', Engine = "managed" });
    }

    /// <summary>A snapshot with a valid header whose body is whatever the test writes.</summary>
    private static MemoryStream Snapshot(Action<BinaryWriter> body, long scannedAtTicks = 0)
    {
        var stream = new MemoryStream();
        stream.Write("BOYUTIDX"u8);
        stream.Write(BitConverter.GetBytes(2));
        using (var brotli = new BrotliStream(stream, CompressionLevel.Fastest, leaveOpen: true))
        using (var w = new BinaryWriter(brotli))
        {
            w.Write(@"C:\x"); w.Write('\\'); w.Write("managed");
            w.Write(scannedAtTicks); w.Write(0L);
            w.Write(false); w.Write(false);
            w.Write(-1L); w.Write(-1L); w.Write(4096); w.Write(0);
            w.Write(0L); w.Write(0L); w.Write(0);
            w.Write(false); w.Write(0UL); w.Write(0L);
            body(w);
        }
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void Snapshot_that_claims_two_billion_nodes_is_rejected_without_allocating_them()
    {
        using var stream = Snapshot(w => { w.Write(int.MaxValue); w.Write(int.MaxValue); w.Write(int.MaxValue); w.Write(new byte[64]); });
        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Throws<InvalidDataException>(() => SnapshotSerializer.Load(stream));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 64 << 20);
    }

    [Fact]
    public void Snapshot_with_an_impossible_date_is_invalid_data()
    {
        using var stream = Snapshot(_ => { }, scannedAtTicks: long.MaxValue);
        Assert.Throws<InvalidDataException>(() => SnapshotSerializer.Load(stream));
    }

    [Fact]
    public void Snapshot_whose_children_form_a_cycle_is_rejected()
    {
        var index = Sample();
        // "dir" lists itself as its only child: any tree walk would never end.
        int dir = index.FindByPath(@"C:\x\dir");
        index.childOrder[index.childStart[dir]] = dir;
        using var stream = new MemoryStream();
        SnapshotSerializer.Save(index, stream);
        stream.Position = 0;
        Assert.Throws<InvalidDataException>(() => SnapshotSerializer.Load(stream));
    }

    [Fact]
    public void Damaged_snapshots_only_ever_throw_invalid_data()
    {
        using var good = new MemoryStream();
        SnapshotSerializer.Save(Sample(), good);
        byte[] bytes = good.ToArray();
        var random = new Random(42);
        for (int round = 0; round < 3000; round++)
        {
            byte[] bad = (byte[])bytes.Clone();
            if (round % 3 == 0) bad = bad[..random.Next(bad.Length)];
            else for (int k = 0; k < 3; k++) bad[random.Next(bad.Length)] = (byte)random.Next(256);
            try { SnapshotSerializer.Load(new MemoryStream(bad)); }
            catch (InvalidDataException) { }
        }
    }

    [Fact]
    public void One_unreadable_history_file_does_not_hide_the_others()
    {
        string folder = Directory.CreateTempSubdirectory("boyut-test-").FullName;
        try
        {
            var history = new SnapshotHistory(folder);
            string file = history.Save(Sample());
            using (var bad = File.Create(Path.Combine(Path.GetDirectoryName(file)!, "bozuk.boyut")))
                Snapshot(_ => { }, scannedAtTicks: -5).CopyTo(bad);
            Assert.Single(history.List(@"C:\x"));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Corrupt_mft_never_escapes_as_an_unexpected_exception()
    {
        byte[] image = (byte[])NtfsMftReaderTests.Image.Value.Clone(); // other test classes read the original in parallel
        var boot = NtfsBootSector.Parse(image.AsSpan(0, 512));
        int mft = (int)(boot.MftLcn * boot.ClusterSize);
        var random = new Random(7);
        for (int round = 0; round < 150; round++)
        {
            Ct.ThrowIfCancellationRequested();
            var undo = new List<(int At, byte Old)>();
            for (int k = 0; k < 400; k++)
            {
                // Mostly attribute headers; the first record ($MFT itself) in a third of the rounds.
                int record = round % 3 == 0 && k < 6 ? 0 : random.Next(1, 90);
                int at = mft + record * boot.FileRecordSize + random.Next(0x10, 0x1F0);
                undo.Add((at, image[at]));
                image[at] = (byte)random.Next(256);
            }
            try
            {
                using var reader = new StreamVolumeReader(new MemoryStream(image));
                var index = NtfsMftReader.ReadVolume(reader, @"X:\", new ScanOptions { IncludeAlternateStreams = true }, cancellationToken: Ct);
                for (int n = 0; n < index.Count; n++) index.ModifiedUtc(n);
            }
            catch (IOException) { }
            catch (InvalidDataException) { }
            finally
            {
                undo.Reverse();
                foreach (var (at, old) in undo) image[at] = old;
            }
        }
    }

    [Fact]
    public void Dates_beyond_the_calendar_read_as_unknown()
    {
        var b = new FileIndexBuilder();
        int root = b.AddRoot("/x");
        b.Add(root, "a", 1, 1, long.MaxValue, 0, NodeFlags.None);
        Assert.Null(b.Build(new ScanMetadata { RootPath = "/x", Separator = '/', Engine = "t" }).ModifiedUtc(1));
    }

    [Theory]
    [InlineData("=cmd|'/c calc'!A1")]
    [InlineData("@SUM(1+1)")]
    [InlineData("+1+1")]
    [InlineData("-1+1")]
    public void Csv_names_cannot_become_formulas(string name)
    {
        var b = new FileIndexBuilder();
        int root = b.AddRoot("/x");
        b.Add(root, name, 1, 1, 0, 0, NodeFlags.None);
        var index = b.Build(new ScanMetadata { RootPath = "/x", Separator = '/', Engine = "t" });
        var writer = new StringWriter();
        CsvExporter.ExportTree(index, writer, culture: CultureInfo.GetCultureInfo("tr-TR"));
        string row = writer.ToString().Split('\n')[2];
        Assert.StartsWith("/x/" + name + ";'" + name, row);
    }

    [Fact]
    public async Task Following_links_that_loop_terminates_and_counts_once()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating symlinks needs a privilege on Windows.");
        string root = Directory.CreateTempSubdirectory("boyut-test-").FullName;
        string outside = Directory.CreateTempSubdirectory("boyut-test-").FullName;
        try
        {
            string a = Directory.CreateDirectory(Path.Combine(root, "a")).FullName;
            File.WriteAllText(Path.Combine(outside, "data"), "12345");
            // Two loops: without a guard the scan doubles at every level.
            Directory.CreateSymbolicLink(Path.Combine(a, "up1"), root);
            Directory.CreateSymbolicLink(Path.Combine(a, "up2"), "../a");
            Directory.CreateSymbolicLink(Path.Combine(root, "out1"), outside);
            Directory.CreateSymbolicLink(Path.Combine(root, "out2"), outside);

            using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            limit.CancelAfter(TimeSpan.FromSeconds(10));
            var index = await new ManagedScanner().ScanAsync(root, new ScanOptions { FollowReparsePoints = true }, null, limit.Token);
            Assert.Equal(5, index.TotalSize);
            Assert.Equal(1, index.TotalFiles);
        }
        finally { Directory.Delete(root, true); Directory.Delete(outside, true); }
    }

    // ---- hard links -------------------------------------------------------------------------

    private static FileIndex Volume() => NtfsMftReader.ReadVolume(
        new StreamVolumeReader(new MemoryStream(NtfsMftReaderTests.Image.Value)), @"X:\", new ScanOptions());

    private static (int Primary, int Secondary) Links(FileIndex index)
    {
        int a = index.FindByPath(@"X:\Users\Ali\Documents\report.pdf"), b = index.FindByPath(@"X:\Users\Ali\Documents\report-link.pdf");
        return (index.Flags(a) & NodeFlags.HardLinkSecondary) == 0 ? (a, b) : (b, a);
    }

    [Fact]
    public void Removing_one_name_of_a_hard_link_frees_nothing()
    {
        var index = Volume();
        var (primary, secondary) = Links(index);
        string other = index.GetFullPath(secondary);
        var updated = index.Without([primary]);
        Assert.Equal(index.TotalSize, updated.TotalSize);
        Assert.Equal(307_200, updated.EffectiveSize(updated.FindByPath(other)));
        // … and removing the last name does free it, also after a second round trip.
        Assert.Equal(index.TotalSize - 307_200, updated.Without([updated.FindByPath(other)]).TotalSize);
    }

    [Fact]
    public void Folder_scan_counts_a_hard_link_whose_first_name_is_outside()
    {
        // Like System32\x.dll and its WinSxS original: scanning only System32 must still show the file's size.
        var b = new FileIndexBuilder();
        int root = b.AddRoot(@"C:\");
        int store = b.Add(root, "store", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        int app = b.Add(root, "app", 0, 0, 0, (int)FileAttributes.Directory, NodeFlags.Directory);
        b.SetLinkGroup(b.Add(store, "x.dll", 100, 100, 0, 0, NodeFlags.None), 1);
        b.SetLinkGroup(b.Add(app, "x.dll", 100, 100, 0, 0, NodeFlags.HardLinkSecondary), 1);
        b.SetLinkGroup(b.Add(app, "y.dll", 100, 100, 0, 0, NodeFlags.HardLinkSecondary), 1);
        var index = b.Build(new ScanMetadata { RootPath = @"C:\", Separator = '\\', Engine = "mft" });

        Assert.Equal(100, index.TotalSize);
        Assert.Equal(0, index.Size(index.FindByPath(@"C:\app")));
        Assert.Equal(100, index.Subtree(index.FindByPath(@"C:\app")).TotalSize);
        Assert.Equal(100, index.Subtree(index.FindByPath(@"C:\store")).TotalSize);
    }
}
