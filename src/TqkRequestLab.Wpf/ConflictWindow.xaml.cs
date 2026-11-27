using System.Windows;
using TqkRequestLab.Wpf.Enums;
using TqkRequestLab.Wpf.Localization;
using TqkRequestLab.Wpf.ViewModels;

namespace TqkRequestLab.Wpf;

/// <summary>Hỏi giữ bản đang sửa hay nạp bản trên đĩa. Đóng bằng nút X coi như giữ bản của tôi (không mất gì).</summary>
public partial class ConflictWindow : Window
{
    private readonly ConflictViewModel _viewModel;

    public ConflictWindow(ConflictViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        LocalizationManager.Instance.CultureChanged += viewModel.RefreshTexts;
        Closed += (_, _) => LocalizationManager.Instance.CultureChanged -= viewModel.RefreshTexts;
    }

    public ConflictChoice Choice { get; private set; } = ConflictChoice.KeepMine;

    private void OnKeepMine(object sender, RoutedEventArgs e)
    {
        Choice = ConflictChoice.KeepMine;
        DialogResult = true;
    }

    private void OnLoadDisk(object sender, RoutedEventArgs e)
    {
        Choice = ConflictChoice.LoadDisk;
        DialogResult = true;
    }
}
