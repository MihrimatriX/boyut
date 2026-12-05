using System.Text.RegularExpressions;
using Boyut.Core.Model;

namespace Boyut.Core.Search;

public sealed record TreeFilterOptions(string? Text = null, bool FoldersOnly = false, bool HideEmpty = false)
{
    public bool IsActive => !string.IsNullOrWhiteSpace(Text) || FoldersOnly || HideEmpty;
}

/// <summary>
/// Precomputed visibility bitmask for the folder tree: a node is visible when it matches the filter
/// or has at least one visible descendant. Built in two tight linear passes over <see cref="FileIndex"/>.
/// </summary>
public sealed class TreeFilterResult
{
    public static TreeFilterResult Empty { get; } = new([], [], 0, false);

    internal TreeFilterResult(bool[] visible, bool[] directMatch, int matchCount, bool isActive)
    {
        Visible = visible;
        DirectMatch = directMatch;
        MatchCount = matchCount;
        IsActive = isActive;
    }

    public bool[] Visible { get; }
    public bool[] DirectMatch { get; }
    public int MatchCount { get; }
    public bool IsActive { get; }

    public bool IsVisible(int node) => !IsActive || (node >= 0 && node < Visible.Length && Visible[node]);
    public bool IsDirectMatch(int node) => IsActive && node >= 0 && node < DirectMatch.Length && DirectMatch[node];
}

public static class TreeFilter
{
    public static TreeFilterResult Apply(FileIndex index, TreeFilterOptions options, CancellationToken ct = default)
    {
        if (!options.IsActive || index.Count == 0) return TreeFilterResult.Empty;

        string? text = string.IsNullOrWhiteSpace(options.Text) ? null : options.Text.Trim();
        var matchers = text is null ? null : CompileMatchers(text);

        int count = index.Count;
        var visible = new bool[count];
        var direct = new bool[count];
        int matches = 0;

        for (int i = 1; i < count; i++)
        {
            if ((i & 0xFFFF) == 0) ct.ThrowIfCancellationRequested();

            bool isDir = index.IsDirectory(i);
            if (options.FoldersOnly && !isDir) continue;
            if (options.HideEmpty && index.Size(i) <= 0 && (!isDir || index.FileCount(i) == 0)) continue;

            if (matchers is not null)
            {
                if (!Matches(index.NameSpan(i), matchers)) continue;
                direct[i] = true;
            }
            visible[i] = true;
            matches++;
        }

        // Propagate upward so every ancestor of a matching node remains expandable.
        // Parent(i) < i is a FileIndex invariant, so one backward pass covers the entire tree.
        for (int i = count - 1; i > 0; i--)
        {
            if (visible[i]) visible[index.Parent(i)] = true;
        }
        visible[FileIndex.RootNode] = true;

        return new TreeFilterResult(visible, direct, matches, true);
    }

    private sealed record Matchers(string[] Substrings, Regex[] Wildcards);

    private static Matchers CompileMatchers(string text)
    {
        var subs = new List<string>();
        var wilds = new List<Regex>();
        foreach (string part in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Glob.HasWildcards(part)) wilds.Add(Glob.Compile(part, pathMode: false, caseSensitive: false));
            else subs.Add(part);
        }
        return new Matchers([.. subs], [.. wilds]);
    }

    private static bool Matches(ReadOnlySpan<char> name, Matchers matchers)
    {
        foreach (string sub in matchers.Substrings)
            if (name.Contains(sub, StringComparison.OrdinalIgnoreCase)) return true;
        foreach (var re in matchers.Wildcards)
            if (re.IsMatch(name)) return true;
        return false;
    }
}
