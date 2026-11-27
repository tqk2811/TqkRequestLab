using System.Windows;
using TqkRequestLab.Wpf.ViewModels;

namespace TqkRequestLab.Wpf;

/// <summary>Cửa sổ chạy collection; đóng cửa sổ thì dừng lượt chạy và dispose ViewModel.</summary>
public partial class RunnerWindow : Window
{
    public RunnerWindow(RunnerViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Closed += (_, _) => viewModel.Dispose();
    }
}
