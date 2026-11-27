using CommunityToolkit.Mvvm.ComponentModel;
using TqkRequestLab.Git.Models;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Một file thay đổi trong cửa sổ git; tick chọn để commit.</summary>
public partial class GitChangeViewModel : ObservableObject
{
    public GitChangeViewModel(GitFileChange change)
    {
        Change = change;
    }

    public GitFileChange Change { get; }

    public string Path => Change.Path;

    /// <summary>Chữ cái kiểu <c>git status --short</c>: A, M, D, R, U.</summary>
    public string KindLetter => Change.Kind.ToString()[..1] switch { "C" => "U", var x => x };

    [ObservableProperty] private bool _isSelected = true;
}
