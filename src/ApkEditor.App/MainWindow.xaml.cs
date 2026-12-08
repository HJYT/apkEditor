using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using ApkEditor.App.ViewModels;

namespace ApkEditor.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => TryEnableDarkTitleBar();
    }

    private MainViewModel Vm => (MainViewModel)DataContext;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (Vm.Prefs.ConfirmOnCloseDirty && Vm.IsDirty)
        {
            var ask = MessageBox.Show(this, "有未导出的修改，确定退出？", "apkEditor",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (ask != MessageBoxResult.Yes) e.Cancel = true;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        try { Vm.Dispose(); } catch { /* ignore */ }
        base.OnClosed(e);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = FirstPackage(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        var path = FirstPackage(e);
        if (path is null) return;
        if (IsBundle(path) || IsObb(path) || (Vm.Module == ModuleKind.Format && IsApk(path)))
        {
            Vm.SelectedNav = Vm.Nav.First(n => n.Id == ModuleKind.Format);
            await Vm.Format.LoadAsync(path);
            return;
        }
        await Vm.OpenPathAsync(path);
    }

    private async void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        switch (e.Key)
        {
            case Key.O:
                if (Vm.OpenCommand.CanExecute(null)) Vm.OpenCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.S:
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                {
                    if (Vm.ExportCommand.CanExecute(null)) await Vm.ExportCommand.ExecuteAsync(null);
                }
                else if (Vm.Module == ModuleKind.Manifest)
                {
                    if (Vm.Manifest.SaveCommand.CanExecute(null))
                        await Vm.Manifest.SaveCommand.ExecuteAsync(null);
                }
                else if (Vm.Dex.SaveClassCommand.CanExecute(null))
                {
                    await Vm.Dex.SaveClassCommand.ExecuteAsync(null);
                }
                e.Handled = true;
                break;
        }
    }

    private static string? FirstPackage(DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return null;
        return files.FirstOrDefault(f => File.Exists(f) && (
            f.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)
            || f.EndsWith(".apks", StringComparison.OrdinalIgnoreCase)
            || f.EndsWith(".xapk", StringComparison.OrdinalIgnoreCase)
            || f.EndsWith(".apkm", StringComparison.OrdinalIgnoreCase)
            || f.EndsWith(".obb", StringComparison.OrdinalIgnoreCase)));
    }

    private static bool IsBundle(string path) =>
        path.EndsWith(".apks", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".xapk", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".apkm", StringComparison.OrdinalIgnoreCase);

    private static bool IsApk(string path) =>
        path.EndsWith(".apk", StringComparison.OrdinalIgnoreCase);

    private static bool IsObb(string path) =>
        path.EndsWith(".obb", StringComparison.OrdinalIgnoreCase);

    private void TryEnableDarkTitleBar()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var useDark = 1;
            DwmSetWindowAttribute(hwnd, 20, ref useDark, sizeof(int));
            DwmSetWindowAttribute(hwnd, 19, ref useDark, sizeof(int));
        }
        catch
        {
            // keep the default caption
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
