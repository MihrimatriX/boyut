using Boyut.Core.Localization;
using Microsoft.UI.Xaml.Markup;

namespace Boyut.App.Services;

/// <summary>Localized text in XAML: <c>Text="{services:T Key='Ayarlar'}"</c>. See <see cref="L"/>.</summary>
/// <remarks>The XAML compiler rejects <c>\'</c> in a value, so apostrophes are written as ’ there.</remarks>
[MarkupExtensionReturnType(ReturnType = typeof(string))]
public sealed partial class T : MarkupExtension
{
    public string Key { get; set; } = "";

    protected override object ProvideValue() => L.T(Key.Replace('’', '\''));
}
