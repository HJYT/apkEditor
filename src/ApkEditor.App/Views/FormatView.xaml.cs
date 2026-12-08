using System.IO;
using System.Windows;
using System.Windows.Controls;
using ApkEditor.App.ViewModels;

namespace ApkEditor.App.Views;

public partial class FormatView : UserControl
{
    public FormatView()
    {
        InitializeComponent();
    }

    private FormatViewModel? Vm => DataContext as FormatViewModel;

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = HasAny(e) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        var files = FilesOf(e);
        if (files.Length == 0 || Vm is null) return;
        var first = files.FirstOrDefault(IsBundle) ?? files.FirstOrDefault(IsApk) ?? files.FirstOrDefault(IsObb);
        if (first is not null) await Vm.LoadAsync(first);
        foreach (var obb in files.Where(IsObb))
            await Vm.LoadAsync(obb);
        e.Handled = true;
    }

    private void OnJobDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DragDropEffects.None;
        if (sender is FrameworkElement { DataContext: FormatJob job } && Vm is not null
            && FormatViewModel.CanAccept(job, FilesOf(e)))
            e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private async void OnJobDrop(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: FormatJob job } && Vm is not null)
            await Vm.DropOntoJobAsync(job, FilesOf(e));
        e.Handled = true;
    }

    private static string[] FilesOf(DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return [];
        return e.Data.GetData(DataFormats.FileDrop) is string[] files
            ? files.Where(File.Exists).ToArray()
            : [];
    }

    private static bool HasAny(DragEventArgs e) => FilesOf(e).Any(f => IsBundle(f) || IsApk(f) || IsObb(f));

    private static bool IsBundle(string path) =>
        path.EndsWith(".apks", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".xapk", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".apkm", StringComparison.OrdinalIgnoreCase);

    private static bool IsApk(string path) => path.EndsWith(".apk", StringComparison.OrdinalIgnoreCase);

    private static bool IsObb(string path) => path.EndsWith(".obb", StringComparison.OrdinalIgnoreCase);
}
