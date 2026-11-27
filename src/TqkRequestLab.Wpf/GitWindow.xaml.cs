using System.Windows;
using TqkRequestLab.Wpf.ViewModels;

namespace TqkRequestLab.Wpf;

/// <summary>Cửa sổ git; đóng thì dispose ViewModel (đóng repo).</summary>
public partial class GitWindow : Window
{
    public GitWindow(GitViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Closed += (_, _) => viewModel.Dispose();
    }
}
