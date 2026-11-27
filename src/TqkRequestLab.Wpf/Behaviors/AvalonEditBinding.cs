using System.Windows;
using ICSharpCode.AvalonEdit;

namespace TqkRequestLab.Wpf.Behaviors;

/// <summary>
/// Attached property cho phép bind hai chiều nội dung <see cref="TextEditor"/> (property <c>Text</c> của AvalonEdit không phải DependencyProperty).
/// </summary>
public static class AvalonEditBinding
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text",
        typeof(string),
        typeof(AvalonEditBinding),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnTextChanged));

    private static readonly DependencyProperty IsHookedProperty =
        DependencyProperty.RegisterAttached("IsHooked", typeof(bool), typeof(AvalonEditBinding));

    public static string GetText(DependencyObject d) => (string)d.GetValue(TextProperty);

    public static void SetText(DependencyObject d, string value) => d.SetValue(TextProperty, value);

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextEditor editor) return;
        if (!(bool)editor.GetValue(IsHookedProperty))
        {
            editor.SetValue(IsHookedProperty, true);
            editor.TextChanged += (_, _) =>
            {
                if (editor.Text != GetText(editor)) SetText(editor, editor.Text);
            };
        }
        string text = e.NewValue as string ?? string.Empty;
        if (editor.Text != text) editor.Text = text;
    }
}
