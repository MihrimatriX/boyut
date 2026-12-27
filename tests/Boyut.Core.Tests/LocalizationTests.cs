using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Boyut.Core.Analysis;
using Boyut.Core.Formatting;
using Boyut.Core.Localization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Boyut.Core.Tests;

/// <summary>Changes the process-wide language, so it must not run next to tests that read Turkish texts.</summary>
[CollectionDefinition(nameof(LanguageCollection), DisableParallelization = true)]
public sealed class LanguageCollection;

/// <summary>
/// Reads the sources (C# with Roslyn, XAML as text), so that a new text without an English translation fails here,
/// also for the WinUI project, which cannot be built on Linux.
/// </summary>
[Collection(nameof(LanguageCollection))]
public sealed partial class LocalizationTests
{
    private static readonly Lazy<SortedDictionary<string, string>> Keys = new(CollectKeys);

    [Fact]
    public void Every_text_has_an_English_translation()
    {
        Assert.True(Keys.Value.Count > 400, $"Only {Keys.Value.Count} texts were found; is the scan broken?");
        var missing = Keys.Value.Where(k => !English.Texts.ContainsKey(k.Key)).Select(k => $"{k.Value}: {k.Key}").ToList();
        Assert.True(missing.Count == 0, "Add to English.cs:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void There_are_no_stale_translations() =>
        Assert.Empty(English.Texts.Keys.Where(k => !Keys.Value.ContainsKey(k)));

    [Fact]
    public void Translations_keep_the_placeholders()
    {
        foreach (var (turkish, english) in English.Texts)
        {
            foreach (string variant in english.Split('|').Length == 2 && turkish.Contains("{0") ? english.Split('|') : [english])
                Assert.True(Placeholders(turkish).SetEquals(Placeholders(variant)), $"{turkish} -> {variant}");
        }
    }

    [Fact]
    public void Language_switches_texts_plurals_numbers_and_cleanup_rules()
    {
        try
        {
            L.Use(UiLanguage.English, CultureInfo.GetCultureInfo("de-DE"));
            Assert.Equal("en-US", L.Culture.Name);
            Assert.Equal("1 file", L.F($"{1} dosya"));
            Assert.Equal("1 file", L.F($"{"1"} dosya"));
            Assert.Equal("1,234 files", L.F($"{"1,234"} dosya"));
            Assert.Equal("On", L.T("Açık"));
            Assert.Equal("Light", L.T("Açık##tema"));
            Assert.Equal("1.5 GB", SizeFormatter.Format(3L << 29));
            Assert.Equal("Recycle Bin", CleanupRules.Default.Single(r => r.Id == "recycle").Title);

            L.Use(UiLanguage.English, CultureInfo.GetCultureInfo("en-GB"));
            Assert.Equal("en-GB", L.Culture.Name);
        }
        finally
        {
            L.Use(UiLanguage.Turkish);
        }

        Assert.Equal("Açık", L.T("Açık##tema"));
        Assert.Equal("1 dosya", L.F($"{1} dosya"));
        Assert.Equal("1,5 GB", SizeFormatter.Format(3L << 29));
        Assert.Equal("Geri Dönüşüm Kutusu", CleanupRules.Default.Single(r => r.Id == "recycle").Title);
    }

    [Theory]
    [InlineData("tr-TR", UiLanguage.Turkish)]
    [InlineData("en-US", UiLanguage.English)]
    [InlineData("de-DE", UiLanguage.English)]
    public void System_language_is_Turkish_only_for_Turkish(string culture, UiLanguage expected) =>
        Assert.Equal(expected, L.ForSystem(CultureInfo.GetCultureInfo(culture)));

    private static HashSet<string> Placeholders(string text) => [.. PlaceholderPattern().Matches(text).Select(m => m.Value)];

    private static SortedDictionary<string, string> CollectKeys()
    {
        var keys = new SortedDictionary<string, string>(StringComparer.Ordinal);
        string source = Path.Combine(RepositoryRoot(), "src");
        var files = Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(source, f).Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj"));
        foreach (string file in files)
        {
            string name = Path.GetRelativePath(source, file);
            if (file.EndsWith(".cs", StringComparison.Ordinal))
            {
                var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
                foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (call.Expression.ToString() is not ("L.T" or "L.F")) continue;
                    var argument = call.ArgumentList.Arguments[0].Expression;
                    if (Text(argument) is { } key) keys.TryAdd(key, name);
                    // The rule table is localized by its properties, the markup extension by its key.
                    else Assert.True(argument.ToString() is "field" or "Key.Replace('’', '\\'')", $"{name}: L.T/L.F needs a constant text: {call}");
                }
            }
            else if (file.EndsWith(".xaml", StringComparison.Ordinal))
            {
                foreach (Match m in XamlKeyPattern().Matches(File.ReadAllText(file)))
                {
                    Assert.False(m.Groups[1].Value.Contains('\\'), $"{name}: the XAML compiler rejects backslashes here (write ’ for '): {m.Value}");
                    keys.TryAdd(WebUtility.HtmlDecode(m.Groups[1].Value).Replace('’', '\''), name);
                }
            }
        }

        foreach (var rule in CleanupRules.Default)
        {
            foreach (string? text in new[] { rule.Title, rule.Description, rule.Advice, rule.Group })
                if (text is not null) keys.TryAdd(text, "CleanupRules");
        }

        return keys;
    }

    /// <summary>The composite format string the compiler would build for the argument, or null if it is not constant.</summary>
    private static string? Text(ExpressionSyntax expression)
    {
        switch (expression)
        {
            case LiteralExpressionSyntax { Token.Value: string text }:
                return text;
            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
                return Text(binary.Left) is { } left && Text(binary.Right) is { } right ? left + right : null;
            case InterpolatedStringExpressionSyntax interpolated:
                var sb = new StringBuilder();
                int n = 0;
                foreach (var part in interpolated.Contents)
                {
                    if (part is InterpolatedStringTextSyntax literal) sb.Append(literal.TextToken.ValueText);
                    else if (part is InterpolationSyntax hole) sb.Append('{').Append(n++).Append(hole.AlignmentClause).Append(hole.FormatClause).Append('}');
                }

                return sb.ToString();
            default:
                return null;
        }
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props"))) return directory.FullName;
        throw new DirectoryNotFoundException("The tests must run from inside the repository.");
    }

    [GeneratedRegex(@"\{\d+[^}]*\}")]
    private static partial Regex PlaceholderPattern();

    [GeneratedRegex(@"\{services:T Key='([^']*)'\}")]
    private static partial Regex XamlKeyPattern();
}
