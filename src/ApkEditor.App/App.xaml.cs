using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ApkEditor.App.ViewModels;

namespace ApkEditor.App;

public partial class App : Application
{
    private MainViewModel? _vm;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _vm = new MainViewModel();
        var window = new MainWindow { DataContext = _vm };
        MainWindow = window;
        window.Show();
        var isPreview = e.Args.Any(a => a.StartsWith("--preview", StringComparison.OrdinalIgnoreCase));
        var shouldOpenLast = !isPreview && _vm.Prefs.OpenLastApk && _vm.Recent.Count > 0;
        await _vm.InitializeAsync(openLast: false);

        if (!isPreview)
        {
            if (!await _vm.EnsurePersonalKeystoreAsync(window))
            {
                window.Close();
                return;
            }

            if (shouldOpenLast) await _vm.OpenPathAsync(_vm.Recent[0]);
        }

        var previewIdx = Array.FindIndex(e.Args, a => a.Equals("--preview", StringComparison.OrdinalIgnoreCase));
        var previewOut = previewIdx >= 0 && previewIdx + 1 < e.Args.Length ? e.Args[previewIdx + 1] : null;
        var apk = e.Args.FirstOrDefault(a => a.EndsWith(".apk", StringComparison.OrdinalIgnoreCase));
        if (apk is not null) await _vm.OpenPathAsync(apk);

        if (previewOut is null) return;

        if (e.Args.Any(a => a.Equals("--preview-settings", StringComparison.OrdinalIgnoreCase)))
        {
            _vm.LogOpen = false;
            _vm.SelectedNav = _vm.Nav.First(n => n.Id == ModuleKind.Settings);
            _vm.Prefs.Select("sign");
            window.UpdateLayout();
            await Task.Delay(400);
            Capture(window, previewOut);
            Shutdown();
            return;
        }

        if (e.Args.Any(a => a.Equals("--preview-format", StringComparison.OrdinalIgnoreCase)))
        {
            _vm.LogOpen = false;
            _vm.SelectedNav = _vm.Nav.First(n => n.Id == ModuleKind.Format);
            window.UpdateLayout();
            await Task.Delay(400);
            Capture(window, previewOut);
            Shutdown();
            return;
        }

        if (e.Args.Any(a => a.Equals("--preview-manifest", StringComparison.OrdinalIgnoreCase)))
        {
            _vm.LogOpen = false;
            _vm.SelectedNav = _vm.Nav.First(n => n.Id == ModuleKind.Manifest);
            var until = DateTime.UtcNow.AddSeconds(60);
            while (!_vm.Manifest.Loaded && DateTime.UtcNow < until)
                await Task.Delay(150);
            if (e.Args.Any(a => a.Equals("--preview-manifest-permissions", StringComparison.OrdinalIgnoreCase)))
                _vm.Manifest.SelectedTab = "permissions";
            if (e.Args.Any(a => a.Equals("--preview-manifest-xml", StringComparison.OrdinalIgnoreCase)))
            {
                _vm.Manifest.SelectedTab = "xml";
                _vm.Manifest.XmlSearchQuery = "permission";
            }
            window.UpdateLayout();
            await Task.Delay(400);
            Capture(window, previewOut);
            Shutdown();
            return;
        }

        _vm.LogOpen = false;
        _vm.SelectedNav = _vm.Nav.First(n => n.Id == ModuleKind.Dex);
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while (_vm.Dex.Tree.Count == 0 && DateTime.UtcNow < deadline)
            await Task.Delay(150);
        while (_vm.Dex.Busy && DateTime.UtcNow < deadline)
            await Task.Delay(150);
        ExpandSample(_vm.Dex);
        _vm.Dex.SearchScope = "方法";
        _vm.Dex.ClassFilter = "onCreate";
        await _vm.Dex.SearchDexCommand.ExecuteAsync(null);
        window.UpdateLayout();
        await Task.Delay(500);
        Capture(window, previewOut);
        Shutdown();
    }

    private static void ExpandSample(DexEditorViewModel dex)
    {
        foreach (var root in dex.Tree) root.IsExpanded = false;
        var com = dex.Tree.FirstOrDefault(t => t.Name == "com")
                  ?? dex.Tree.FirstOrDefault(t => t.IsPackage && t.Name != "ads_mobile_sdk");
        if (com is null) return;
        com.IsExpanded = true;
        foreach (var child in com.Children.Where(c => c.IsPackage).Take(8))
        {
            child.IsExpanded = true;
            foreach (var grand in child.Children.Where(g => g.IsPackage).Take(3))
                grand.IsExpanded = true;
        }
    }

    private static void Capture(Window window, string path)
    {
        window.UpdateLayout();
        var w = Math.Max(1, (int)window.ActualWidth);
        var h = Math.Max(1, (int)window.ActualHeight);
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(window);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _vm?.Dispose(); } catch { /* ignore */ }
        _vm = null;
        base.OnExit(e);
    }
}
