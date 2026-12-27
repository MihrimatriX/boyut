using System.Globalization;
using System.Text;
using Boyut.Core.Analysis;
using Boyut.Core.Localization;
using Boyut.Core.Model;

namespace Boyut.Core.Persistence;

/// <summary>
/// Excel-friendly CSV: UTF-8 with BOM, culture list separator (";" in Turkish Excel),
/// sizes as plain byte counts so they stay sortable and summable.
/// </summary>
public static class CsvExporter
{
    public static void ExportTree(FileIndex index, TextWriter writer, int startNode = FileIndex.RootNode,
        int maxDepth = int.MaxValue, bool includeFiles = true, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        string sep = Separator(culture);
        WriteHeader(writer, sep);

        var stack = new Stack<(int Node, int Depth)>();
        stack.Push((startNode, 0));
        while (stack.Count > 0)
        {
            var (node, depth) = stack.Pop();
            if (!includeFiles && !index.IsDirectory(node)) continue;
            WriteRow(index, writer, node, depth, sep);
            if (depth >= maxDepth) continue;
            var children = index.Children(node);
            for (int i = children.Length - 1; i >= 0; i--) stack.Push((children[i], depth + 1));
        }
    }

    public static void ExportNodes(FileIndex index, TextWriter writer, IEnumerable<int> nodes, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        string sep = Separator(culture);
        WriteHeader(writer, sep);
        foreach (int node in nodes) WriteRow(index, writer, node, index.Depth(node), sep);
    }

    public static void ExportDiff(SnapshotDiff diff, TextWriter writer, int maxDepth = 6,
        DiffFilter filter = DiffFilter.All, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        string sep = Separator(culture);
        writer.WriteLine(string.Join(sep, L.T("Yol"), L.T("Ad"), L.T("Tür"), L.T("Durum"), L.T("Önce (bayt)"), L.T("Sonra (bayt)"), L.T("Fark (bayt)"), L.T("Derinlik")));

        var stack = new Stack<(DiffEntry Entry, int Depth)>();
        stack.Push((SnapshotDiff.Root, 0));
        while (stack.Count > 0)
        {
            var (entry, depth) = stack.Pop();
            var sb = new StringBuilder(256);
            Append(sb, diff.FullPath(entry), sep).Append(sep);
            Append(sb, SafeCell(diff.Name(entry)), sep).Append(sep);
            sb.Append(diff.IsDirectory(entry) ? L.T("Klasör") : L.T("Dosya")).Append(sep);
            sb.Append(diff.Kind(entry) switch { ChangeKind.Added => L.T("Yeni"), ChangeKind.Removed => L.T("Silindi"), _ => L.T("Değişti") }).Append(sep);
            sb.Append(diff.OldSize(entry).ToString(CultureInfo.InvariantCulture)).Append(sep);
            sb.Append(diff.NewSize(entry).ToString(CultureInfo.InvariantCulture)).Append(sep);
            sb.Append(diff.Delta(entry).ToString(CultureInfo.InvariantCulture)).Append(sep);
            sb.Append(depth.ToString(CultureInfo.InvariantCulture));
            writer.WriteLine(sb.ToString());

            if (depth >= maxDepth || !diff.IsDirectory(entry)) continue;
            var children = diff.Children(entry, filter);
            for (int i = children.Count - 1; i >= 0; i--) stack.Push((children[i], depth + 1));
        }
    }

    public static void ExportToFile(string path, Action<TextWriter> write)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        write(writer);
    }

    private static string Separator(CultureInfo culture)
    {
        string s = culture.TextInfo.ListSeparator;
        return string.IsNullOrEmpty(s) ? "," : s;
    }

    private static void WriteHeader(TextWriter writer, string sep) =>
        writer.WriteLine(string.Join(sep, L.T("Yol"), L.T("Ad"), L.T("Tür"), L.T("Boyut (bayt)"), L.T("Diskte (bayt)"), L.T("Dosya sayısı"),
            L.T("Değiştirilme (UTC)"), L.T("Öznitelikler"), L.T("Derinlik")));

    private static void WriteRow(FileIndex index, TextWriter writer, int node, int depth, string sep)
    {
        var sb = new StringBuilder(256);
        Append(sb, index.GetFullPath(node), sep).Append(sep);
        Append(sb, SafeCell(index.GetName(node)), sep).Append(sep);
        sb.Append(index.IsDirectory(node) ? L.T("Klasör") : L.T("Dosya")).Append(sep);
        sb.Append(index.Size(node).ToString(CultureInfo.InvariantCulture)).Append(sep);
        sb.Append(index.Allocated(node).ToString(CultureInfo.InvariantCulture)).Append(sep);
        sb.Append(index.FileCount(node).ToString(CultureInfo.InvariantCulture)).Append(sep);
        var modified = index.ModifiedUtc(node);
        sb.Append(modified?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? "").Append(sep);
        Append(sb, DescribeAttributes(index, node), sep).Append(sep);
        sb.Append(depth.ToString(CultureInfo.InvariantCulture));
        writer.WriteLine(sb.ToString());
    }

    public static string DescribeAttributes(FileIndex index, int node)
    {
        var a = index.Attributes(node);
        var f = index.Flags(node);
        var parts = new List<string>(4);
        if ((a & FileAttributes.Hidden) != 0) parts.Add(L.T("gizli"));
        if ((a & FileAttributes.System) != 0) parts.Add(L.T("sistem"));
        if ((a & FileAttributes.ReadOnly) != 0) parts.Add(L.T("salt okunur"));
        if ((a & FileAttributes.Compressed) != 0) parts.Add(L.T("sıkıştırılmış"));
        if ((a & FileAttributes.SparseFile) != 0) parts.Add(L.T("seyrek"));
        if ((a & FileAttributes.Encrypted) != 0) parts.Add(L.T("şifreli"));
        if ((f & NodeFlags.ReparsePoint) != 0) parts.Add(L.T("bağlantı"));
        if ((f & NodeFlags.CloudPlaceholder) != 0) parts.Add(L.T("bulutta"));
        if ((f & NodeFlags.HardLinkSecondary) != 0) parts.Add(L.T("sabit bağlantı"));
        if ((f & NodeFlags.AccessDenied) != 0) parts.Add(L.T("erişim yok"));
        return string.Join(", ", parts);
    }

    /// <summary>
    /// A file may be called <c>=cmd|'/c …'!A1</c>, which Excel would run as a formula when the CSV is opened.
    /// The usual guard is a leading apostrophe; the path column keeps the exact name.
    /// </summary>
    private static string SafeCell(string value) =>
        value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;

    private static StringBuilder Append(StringBuilder sb, string value, string sep)
    {
        bool quote = value.Contains('"') || value.Contains(sep) || value.Contains('\n') || value.Contains('\r');
        if (!quote) return sb.Append(value);
        return sb.Append('"').Append(value.Replace("\"", "\"\"")).Append('"');
    }
}
