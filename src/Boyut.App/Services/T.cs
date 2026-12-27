using Boyut.Core.Localization;
using Microsoft.UI.Xaml.Markup;

namespace Boyut.App.Services;

/// <summary>Localized text in XAML: <c>Text="{services:T Key='Ayarlar'}"</c>. See <see cref="L"/>.</summary>
[MarkupExtensionReturnType(ReturnType = typeof(string))]
public sealed partial class T : MarkupExtension
{
    public string Key { get; set; } = "";

    protected override object ProvideValue() => L.T(Key);
}
