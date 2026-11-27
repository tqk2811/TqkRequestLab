using System.Windows;

namespace TqkRequestLab.Wpf;

/// <summary>Hộp thoại nhập một dòng chữ.</summary>
public partial class PromptWindow : Window
{
    public PromptWindow(string title, string message, string defaultValue)
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
        ValueBox.Text = defaultValue;
        Loaded += (_, _) =>
        {
            ValueBox.Focus();
            ValueBox.SelectAll();
        };
    }

    public string Value => ValueBox.Text;

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
