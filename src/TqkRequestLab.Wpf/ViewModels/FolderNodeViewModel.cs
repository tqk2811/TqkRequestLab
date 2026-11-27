using System.Collections.ObjectModel;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Wpf.ViewModels;

public class FolderNodeViewModel : TreeNodeViewModel
{
    public FolderNodeViewModel(WorkspaceFolder folder)
    {
        Folder = folder;
        foreach (WorkspaceFolder f in folder.Folders) Children.Add(new FolderNodeViewModel(f));
        foreach (WorkspaceRequest r in folder.Requests) Children.Add(new RequestNodeViewModel(r));
    }

    public WorkspaceFolder Folder { get; }

    public ObservableCollection<TreeNodeViewModel> Children { get; } = new();

    public override string DisplayName => Folder.DisplayName;

    public override string Path => Folder.DirectoryPath;
}
