using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Boyut.Core.Localization;
using Boyut.Core.Persistence;

namespace Boyut.App.Services;

public enum AppTheme { System, Light, Dark }

public enum AppLanguage { System, Turkish, English }

public sealed class SavedSearch
{
    public string Name { get; set; } = "";
    public string Query { get; set; } = "";
    public string Mode { get; set; } = "Glob";
}

/// <summary>What the user changed on a list's columns; anything missing falls back to the defaults.</summary>
public sealed class GridLayout
{
    public Dictionary<string, double> Widths { get; set; } = [];
    public List<string> Hidden { get; set; } = [];
    public string? SortKey { get; set; }
    public bool SortDescending { get; set; }
}

public sealed class AppSettings
{
    public AppTheme Theme { get; set; } = AppTheme.System;
    public AppLanguage Language { get; set; } = AppLanguage.System;
    public bool UseMft { get; set; } = true;
    public bool IncludeHidden { get; set; } = true;
    public bool FollowLinks { get; set; }
    public bool IncludeStreams { get; set; }
    public bool ShowAdminTip { get; set; } = true;

    // Background monitor (scheduled task running "Boyut.exe --monitor"). Read by the task on every run.
    public bool MonitorEnabled { get; set; }
    public bool MonitorHourly { get; set; }
    /// <summary>Empty = the Windows drive.</summary>
    public List<string> MonitorRoots { get; set; } = [];
    public int MonitorFreeGb { get; set; } = 20;
    public int MonitorGrowthGb { get; set; } = 5;
    public List<SavedSearch> SavedSearches { get; set; } = [];
    /// <summary>Per list ("tree", "search", "changes").</summary>
    public Dictionary<string, GridLayout> Grids { get; set; } = [];

    // Folder tree page: the details pane on the right (treemap, contents, types, largest files, properties).
    public bool TreeDetailsVisible { get; set; } = true;
    public double TreeDetailsWidth { get; set; } = DefaultTreeDetailsWidth;
    public int TreeDetailsTab { get; set; }
    /// <summary>0 = folder palette, 1 = file category, 2 = modification age heatmap.</summary>
    public int TreemapColorMode { get; set; }

    // Changes page: diff treemap / details pane on the right.
    public bool ChangesDetailsVisible { get; set; } = true;
    public double ChangesDetailsWidth { get; set; } = DefaultTreeDetailsWidth;

    // Window placement restored across launches.
    public int? WindowX { get; set; }
    public int? WindowY { get; set; }
    public int? WindowWidth { get; set; }
    public int? WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }

    /// <summary>Paths ignored by cleanup analysis.</summary>
    public List<string> CleanupExclusions { get; set; } = [];

    /// <summary>Recent global search queries shown as suggestions in the TitleBar search box.</summary>
    public List<string> RecentQueries { get; set; } = [];

    public const double DefaultTreeDetailsWidth = 420;
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;

/// <summary>
/// Settings and recent scans live under %LOCALAPPDATA%\Boyut (unpackaged apps cannot use ApplicationData).
/// </summary>
public static class SettingsStore
{
    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Boyut");
    public static string ScansFolder => SnapshotHistory.DefaultFolder;
    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static AppSettings Current { get; private set; } = Load();

    /// <summary>Every saved scan, per root. "Recent scans" is simply the newest entry of each root.</summary>
    public static SnapshotHistory History { get; } = new(ScansFolder);

    /// <summary>Before history existed each root had one file directly in the scans folder; move those in. Background thread.</summary>
    public static void MigrateLegacySnapshots()
    {
        if (!Directory.Exists(ScansFolder)) return;
        foreach (string file in Directory.EnumerateFiles(ScansFolder, "*" + SnapshotSerializer.FileExtension))
        {
            try { History.Import(file); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or EndOfStreamException) { }
        }
    }

    /// <summary>Reads the settings and sets the interface language, which the default names below depend on.</summary>
    private static AppSettings Load()
    {
        AppSettings? settings = null;
        try
        {
            if (File.Exists(FilePath))
                settings = JsonSerializer.Deserialize(File.ReadAllText(FilePath), SettingsJsonContext.Default.AppSettings);
        }
        catch (JsonException)
        {
            // Start with defaults, but keep the file: the next Save would overwrite searches and exclusions for good.
            try { File.Copy(FilePath, FilePath + ".bozuk", overwrite: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        var language = Resolve(settings?.Language ?? AppLanguage.System);
        if (settings is not null) TranslateDefaultSearches(settings, language);
        L.Use(language, CultureInfo.CurrentCulture);
        return settings ?? Defaults();
    }

    public static UiLanguage Resolve(AppLanguage language) => language switch
    {
        AppLanguage.Turkish => UiLanguage.Turkish,
        AppLanguage.English => UiLanguage.English,
        _ => L.ForSystem(CultureInfo.CurrentUICulture),
    };

    /// <summary>The built-in searches are saved with their names; rename those the user left as they were.</summary>
    private static void TranslateDefaultSearches(AppSettings settings, UiLanguage language)
    {
        L.Use(language == UiLanguage.English ? UiLanguage.Turkish : UiLanguage.English);
        var before = Defaults().SavedSearches;
        L.Use(language);
        var after = Defaults().SavedSearches;
        foreach (var search in settings.SavedSearches)
        {
            int i = before.FindIndex(b => b.Name == search.Name && b.Query == search.Query);
            if (i >= 0) search.Name = after[i].Name;
        }
    }

    private static AppSettings Defaults() => new()
    {
        SavedSearches =
        [
            new() { Name = L.T("Büyük videolar"), Query = "type:video size:>500mb" },
            new() { Name = L.T("Disk imajları ve arşivler"), Query = "*.iso;*.img;*.vhdx;*.zip;*.7z;*.rar size:>100mb" },
            new() { Name = L.T("Proje artıkları"), Query = "kind:dir node_modules;Library;DerivedDataCache;Intermediate size:>50mb" },
            new() { Name = L.T("Telefon fotoğrafları"), Query = @"^IMG_\d{4}\.(jpg|jpeg|heic)$", Mode = "Regex" },
            new() { Name = L.T("Kopya olabilecekler"), Query = @"(\(\d+\)| - Kopya| - Copy)\.\w+$", Mode = "Regex" },
            new() { Name = L.T("Bir yıldır dokunulmamış büyükler"), Query = "kind:file size:>1gb age:>1y" },
            new() { Name = L.T("Gizli büyük dosyalar"), Query = "attr:hidden kind:file size:>100mb" },
            new() { Name = L.T("Log ve döküm dosyaları"), Query = "*.log;*.dmp;*.etl size:>10mb" },
            new() { Name = L.T("Boş klasörler"), Query = "kind:dir size:empty -in:Windows -in:\"Program Files\"" },
        ],
    };

    public static void RememberQuery(string query)
    {
        query = query.Trim();
        if (query.Length == 0) return;
        var list = Current.RecentQueries;
        list.RemoveAll(q => string.Equals(q, query, StringComparison.OrdinalIgnoreCase));
        list.Insert(0, query);
        if (list.Count > 12) list.RemoveRange(12, list.Count - 12);
        Save();
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            // Write beside it and swap, so that a crash or full disk cannot leave half a file.
            string temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(Current, SettingsJsonContext.Default.AppSettings));
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private const long MaxLogBytes = 1 << 20;

    /// <summary>Appends to a log file; at 1 MB it becomes "….eski" and a new one starts.</summary>
    public static void AppendLog(string file, string text)
    {
        Directory.CreateDirectory(Folder);
        if (File.Exists(file) && new FileInfo(file).Length > MaxLogBytes) File.Move(file, file + ".eski", overwrite: true);
        File.AppendAllText(file, text);
    }
}
