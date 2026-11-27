using System.Windows.Data;
using System.Windows.Markup;

namespace TqkRequestLab.Wpf.Localization;

/// <summary>Dùng trong XAML: <c>Text="{l:Loc App.Save}"</c>. Trả về binding một chiều tới <see cref="LocalizationManager"/>.</summary>
[MarkupExtensionReturnType(typeof(object))]
public class LocExtension : MarkupExtension
{
    public LocExtension()
    {
    }

    public LocExtension(string key)
    {
        Key = key;
    }

    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
        => new Binding($"[{Key}]") { Source = LocalizationManager.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
