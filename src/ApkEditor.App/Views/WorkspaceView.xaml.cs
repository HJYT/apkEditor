using System.Windows.Controls;
using System.Windows.Input;
using ApkEditor.App.ViewModels;

namespace ApkEditor.App.Views;

public partial class WorkspaceView : UserControl
{
    public WorkspaceView()
    {
        InitializeComponent();
    }

    private async void OnFolderDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.OpenItemCommand.CanExecute(vm.SelectedFile))
            await vm.OpenItemCommand.ExecuteAsync(vm.SelectedFile);
    }

    private async void OnFolderKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Return)) return;
        if (DataContext is MainViewModel vm && vm.OpenItemCommand.CanExecute(vm.SelectedFile))
        {
            await vm.OpenItemCommand.ExecuteAsync(vm.SelectedFile);
            e.Handled = true;
        }
    }
}
