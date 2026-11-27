using System.Windows;
using TqkRequestLab.Core.Helpers;
using TqkRequestLab.Storage;
using TqkRequestLab.Wpf.Services;
using TqkRequestLab.Wpf.ViewModels;

namespace TqkRequestLab.Wpf.Diagnostics;

/// <summary>Snapshot cửa sổ sửa environment/biến/secret và hộp thoại xung đột file.</summary>
public partial class SnapshotRenderer
{
    private void RenderEditors(Window owner, string workspace, string theme, string lang)
    {
        WorkspaceStore store = new(workspace);
        Core.Models.Workspace ws = store.Load();
        ws.Secrets.Environments["dev"] = new() { ["token"] = "eyJhbGciOiJIUzI1NiJ9.secret" };
        ws.Secrets.Variables["apiKey"] = "k-123456";
        using (EnvironmentEditorViewModel editor = new(store, ws, new DialogService(owner)))
        {
            editor.SelectedScope = editor.Scopes.FirstOrDefault(s => s.IsEnvironment) ?? editor.Scopes[0];
            EnvironmentWindow window = new(editor) { Left = -32000, Top = -32000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
            window.Show();
            Render(window, $"environments-{theme}-{lang}.png");
            editor.ShowSecrets = true;
            Render(window, $"environments-shown-{theme}-{lang}.png");
            editor.IsDirty = false;
            window.Close();
        }

        string disk = "kind: http\nname: Get user\nmethod: GET\nurl: \"{{baseUrl}}/users/{{userId}}\"\nheaders:\n  Accept: application/json\n";
        string mine = "kind: http\nname: Get user\nmethod: GET\nurl: \"{{baseUrl}}/v2/users/{{userId}}\"\nheaders:\n  Accept: application/json\n  X-Trace: \"1\"\n";
        Localization.LocalizationManager loc = Localization.LocalizationManager.Instance;
        ConflictViewModel conflict = new("get-user.req.yaml", LineDiff.Unified(disk, mine, loc["Conflict.DiskLabel"], loc["Conflict.MineLabel"]), false) { ShowDiff = true };
        ConflictWindow dialog = new(conflict) { Left = -32000, Top = -32000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        dialog.Show();
        Render(dialog, $"conflict-{theme}-{lang}.png");
        dialog.Close();
    }
}
