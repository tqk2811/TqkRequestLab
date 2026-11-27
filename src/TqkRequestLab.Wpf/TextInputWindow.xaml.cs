using System.Windows;
using System.Windows.Input;

namespace TqkRequestLab.Wpf;

/// <summary>Hộp thoại dán một đoạn văn bản nhiều dòng (vd lệnh cURL). Ctrl+Enter để xác nhận.</summary>
public partial class TextInputWindow : Window
{
    public TextInputWindow(string title, string message, string initialText = "")
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
        ValueBox.Text = initialText;
        Loaded += (_, _) => ValueBox.Focus();
    }

    public string Value => ValueBox.Text;

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnValuePreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            DialogResult = true;
            e.Handled = true;
        }
    }
}
