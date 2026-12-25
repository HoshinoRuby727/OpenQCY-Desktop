using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Markup;

namespace OpenQCY_Desktop.Services;

/// <summary>Translates a fixed string in XAML: <c>Text="{services:Tr Key='Sound'}"</c>.</summary>
[MarkupExtensionReturnType(ReturnType = typeof(string))]
public sealed partial class Tr : MarkupExtension
{
    public string Key { get; set; } = string.Empty;

    protected override object ProvideValue() => UiText.T(Key);
}

/// <summary>Translates list items for display while the selected value stays language-neutral.</summary>
public sealed partial class TranslateConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is string key ? UiText.T(key) : value;

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}
