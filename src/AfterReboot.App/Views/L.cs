using AfterReboot.Core.Localization;
using Microsoft.UI.Xaml.Markup;

namespace AfterReboot.App.Views;

/// <summary>XAML markup extension for localized text: <c>Text="{v:L Key=Nav_Last}"</c>.</summary>
[MarkupExtensionReturnType(ReturnType = typeof(string))]
public sealed partial class L : MarkupExtension
{
    public string Key { get; set; } = "";

    protected override object ProvideValue() => T.Get(Key);
}
