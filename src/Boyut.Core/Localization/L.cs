using System.Globalization;

namespace Boyut.Core.Localization;

public enum UiLanguage { Turkish, English }

/// <summary>
/// Interface texts. Turkish is written directly in the code and in XAML and doubles as the key (as in gettext);
/// <see cref="English"/> holds the translations. Missing entries fall back to Turkish, and LocalizationTests fails
/// the build for them, so a new text cannot be forgotten.
/// </summary>
/// <remarks>
/// Not .resw: many texts live in Boyut.Core (cleanup rules, query errors, file types), which knows no Windows App SDK
/// and is tested on Linux. Set the language once at startup; view models keep the strings they have already read.
/// </remarks>
public static class L
{
    /// <summary>Separates a text from a note that tells homonyms apart: "Açık##tema" (light) vs. "Açık" (on).</summary>
    public const string NoteMark = "##";

    private static readonly CultureInfo TurkishCulture = CultureInfo.GetCultureInfo("tr-TR");

    public static UiLanguage Language { get; private set; } = UiLanguage.Turkish;

    /// <summary>Number and date formats that go with <see cref="Language"/>.</summary>
    public static CultureInfo Culture { get; private set; } = TurkishCulture;

    /// <param name="culture">Regional formats for English; anything that is not an English culture becomes en-US.</param>
    public static void Use(UiLanguage language, CultureInfo? culture = null)
    {
        Language = language;
        Culture = language == UiLanguage.Turkish ? TurkishCulture
            : culture is { TwoLetterISOLanguageName: "en", IsNeutralCulture: false } ? culture
            : CultureInfo.GetCultureInfo("en-US");
    }

    /// <summary>Turkish for Turkish Windows, English for every other display language.</summary>
    public static UiLanguage ForSystem(CultureInfo displayLanguage) =>
        displayLanguage.TwoLetterISOLanguageName == "tr" ? UiLanguage.Turkish : UiLanguage.English;

    public static string T(string turkish)
    {
        if (Language == UiLanguage.English && English.Texts.TryGetValue(turkish, out string? english)) return english;
        int note = turkish.IndexOf(NoteMark, StringComparison.Ordinal);
        return note < 0 ? turkish : turkish[..note];
    }

    /// <summary>
    /// Interpolated text: <c>L.F($"{count} dosya")</c> looks up "{0} dosya". A translation may offer a singular first,
    /// "{0} file|{0} files", which is used when the first value is 1.
    /// </summary>
    public static string F(FormattableString turkish)
    {
        string format = T(turkish.Format);
        int bar = Language == UiLanguage.English ? format.IndexOf('|') : -1;
        if (bar >= 0) format = turkish.GetArgument(0)?.ToString() == "1" ? format[..bar] : format[(bar + 1)..];
        return string.Format(Culture, format, turkish.GetArguments());
    }
}
