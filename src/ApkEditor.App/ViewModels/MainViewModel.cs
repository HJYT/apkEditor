using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using ApkEditor.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace ApkEditor.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IAsyncDisposable, IDisposable
{
    private static readonly string RecentPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "apkEditor", "recent.json");

    private bool _rulesModified;

    public MainViewModel()
    {
        Engine = new EngineClient();
        Engine.Log += AppendLog;
        Prefs = new SettingsViewModel(AppendLog);
        Prefs.SetSigningChecker(async sign =>
        {
            try
            {
                await Engine.CheckSigningAsync(sign);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        });
        Prefs.RestartEngineRequested += RestartEngineAsync;
        Dex = new DexEditorViewModel(Engine, AppendLog, () => Prefs.SearchLimit, () => Prefs.AutoSaveSmali);
        Rules = new RulesViewModel(Engine, AppendLog);
        Rules.RulesApplied += () =>
        {
            _rulesModified = true;
            if (Apk is not null) Apk.Dirty = true;
            RefreshDirty();
            AppendLog("规则已修改 DEX，导出时将使用设置中的证书签名并验签。");
        };
        Manifest = new ManifestViewModel(Engine, AppendLog, RefreshDirty);
        Format = new FormatViewModel(Engine, AppendLog, Prefs);
        Format.BusyChanged += (on, text) =>
        {
            Busy = on;
            if (on) BusyText = text;
        };
        LogOpen = Prefs.LogOpenByDefault;
        LoadRecent();
    }

    public EngineClient Engine { get; }
    public DexEditorViewModel Dex { get; }
    public RulesViewModel Rules { get; }
    public ManifestViewModel Manifest { get; }
    public FormatViewModel Format { get; }
    public SettingsViewModel Prefs { get; }

    public ObservableCollection<NavItem> Nav { get; } =
    [
        new() { Id = ModuleKind.Workspace, Title = "工作区", Glyph = "\uE8B7" },
        new() { Id = ModuleKind.Dex, Title = "DEX", Glyph = "\uE943" },
        new() { Id = ModuleKind.Rules, Title = "规则", Glyph = "\uEA86" },
        new() { Id = ModuleKind.Manifest, Title = "清单", Glyph = "\uE8A5" },
        new() { Id = ModuleKind.Format, Title = "格式", Glyph = "\uE8F1" },
        new() { Id = ModuleKind.Plugins, Title = "插件", Glyph = "\uEA86", ComingSoon = true },
        new() { Id = ModuleKind.Settings, Title = "设置", Glyph = "\uE713" }
    ];

    public ObservableCollection<FileNode> FolderItems { get; } = [];
    public ObservableCollection<PathSegment> PathCrumbs { get; } = [];
    public ObservableCollection<LogLine> Logs { get; } = [];
    public ObservableCollection<string> Recent { get; } = [];
    private readonly Dictionary<string, List<FileNode>> _folderIndex = new(StringComparer.OrdinalIgnoreCase);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ComingSoon))]
    [NotifyPropertyChangedFor(nameof(Subtitle))]
    [NotifyPropertyChangedFor(nameof(HasApk))]
    [NotifyPropertyChangedFor(nameof(ShowComingSoon))]
    private ModuleKind _module = ModuleKind.Workspace;

    [ObservableProperty] private NavItem? _selectedNav;
    [ObservableProperty] private ApkInfo? _apk;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string _busyText = "正在处理…";
    [ObservableProperty] private string? _banner;
    [ObservableProperty] private bool _engineReady;
    [ObservableProperty] private string _engineLabel = "引擎未连接";
    [ObservableProperty] private bool _logOpen = true;
    [ObservableProperty] private FileNode? _selectedFile;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoUp))]
    [NotifyPropertyChangedFor(nameof(CurrentPathLabel))]
    private string _currentPath = "";

    public bool CanGoUp => !string.IsNullOrEmpty(CurrentPath);
    public string CurrentPathLabel => string.IsNullOrEmpty(CurrentPath) ? "/" : "/" + CurrentPath;

    public ComingSoonModel ComingSoon => ComingSoonCatalog.Get(Module);
    public bool ShowComingSoon => Module is ModuleKind.Plugins;
    public bool HasApk => Apk is not null;
    public string Subtitle => Module switch
    {
        ModuleKind.Workspace => "打开 APK，浏览包内文件",
        ModuleKind.Dex => "用 smali/baksmali 读写 DEX",
        ModuleKind.Rules => "按类名和方法名一键改一批包",
        ModuleKind.Manifest => "解码二进制 AXML，改权限、组件和应用属性，再写回 APK",
        ModuleKind.Format => "分包互转和 APK+OBB 打包各自独立，完成后按设置里的证书签名。APK → XAPK 待完成",
        ModuleKind.Settings => "签名、导出路径、编辑器和 Java 引擎",
        _ => ComingSoon.Summary
    };

    public string WindowTitle => Apk is null ? "apkEditor" : $"apkEditor  ·  {Apk.FileName}";
    public string ApkChip => Apk is null ? "未打开 APK" : Apk.FileName;
    public string PackageLine => Apk is null ? "把 APK 拖到窗口，或点左上角打开" : string.IsNullOrWhiteSpace(Apk.Label) ? Apk.PackageName : $"{Apk.Label}  ·  {Apk.PackageName}";
    public string VersionLine => Apk is null ? "" : $"v{EmptyDash(Apk.VersionName)}  ({EmptyDash(Apk.VersionCode)})";
    public string SdkLine => Apk is null ? "" : $"min {EmptyDash(Apk.MinSdk)}  ·  target {EmptyDash(Apk.TargetSdk)}";
    public string SizeLine => Apk is null ? "" : SizeText.From(Apk.Size);
    public string DexLine => Apk is null ? "" : $"{Apk.DexFiles.Count} 个 DEX  ·  {Apk.DexFiles.Sum(d => d.ClassCount):N0} 个类";
    public string FileLine => Apk is null ? "" : $"{Apk.EntryCount:N0} 个文件";
    public string DirtyLabel => Apk is { Dirty: true } || Dex.ClassDirty || Manifest.Dirty ? "有未导出的修改" : "未修改";
    public bool IsDirty => Apk is { Dirty: true } || Dex.ClassDirty || Manifest.Dirty;

    public async Task<bool> EnsurePersonalKeystoreAsync(Window owner)
    {
        var existingError = await Prefs.ValidatePersonalKeystoreAsync();
        if (existingError is null) return true;

        SelectedNav = Nav.First(n => n.Id == ModuleKind.Settings);
        Prefs.Select("sign");
        Banner = "首次使用必须导入个人 Keystore，之后签名都会使用这份证书。";
        while (true)
        {
            var setup = new KeystoreSetupWindow(Prefs) { Owner = owner };
            if (setup.ShowDialog() != true) return false;

            var error = await Prefs.ValidatePersonalKeystoreAsync();
            if (error is null)
            {
                Banner = null;
                AppendLog("已导入个人 Keystore，后续签名将使用该证书。");
                return true;
            }

            MessageBox.Show(owner, error, "无法导入 Keystore", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public async Task InitializeAsync(bool openLast = true)
    {
        SelectedNav = Nav[0];
        AppendLog("apkEditor 启动");
        Busy = true;
        BusyText = "正在连接 DEX 引擎…";
        try
        {
            EngineReady = await Engine.StartAsync(Prefs.JavaPath, Prefs.JavaHeap);
            EngineLabel = EngineReady ? "引擎已就绪" : (Engine.LastError ?? "引擎未连接");
            if (!EngineReady) Banner = Engine.LastError;
            else if (openLast && Prefs.OpenLastApk && Recent.Count > 0)
                await OpenPathAsync(Recent[0]);
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task RestartEngineAsync()
    {
        Busy = true;
        BusyText = "正在重启 DEX 引擎…";
        try
        {
            EngineReady = await Engine.RestartAsync(Prefs.JavaPath, Prefs.JavaHeap);
            EngineLabel = EngineReady ? "引擎已就绪" : (Engine.LastError ?? "引擎未连接");
            AppendLog(EngineReady ? "引擎已重启" : (Engine.LastError ?? "引擎重启失败"));
        }
        finally
        {
            Busy = false;
        }
    }

    partial void OnSelectedNavChanged(NavItem? value)
    {
        if (value is not null) Module = value.Id;
        OnPropertyChanged(nameof(ComingSoon));
        OnPropertyChanged(nameof(Subtitle));
        if (value?.Id == ModuleKind.Manifest) _ = Manifest.EnsureLoadedAsync();
    }

    partial void OnApkChanged(ApkInfo? value)
    {
        OnPropertyChanged(nameof(HasApk));
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(ApkChip));
        OnPropertyChanged(nameof(PackageLine));
        OnPropertyChanged(nameof(VersionLine));
        OnPropertyChanged(nameof(SdkLine));
        OnPropertyChanged(nameof(SizeLine));
        OnPropertyChanged(nameof(DexLine));
        OnPropertyChanged(nameof(FileLine));
        OnPropertyChanged(nameof(DirtyLabel));
        OnPropertyChanged(nameof(IsDirty));
        Dex.Reset(value);
        Manifest.Reset(value);
        RebuildTree();
    }

    [RelayCommand]
    private async Task OpenAsync()
    {
        var dlg = new OpenFileDialog
        {
            Title = "打开 APK",
            Filter = "Android 包 (*.apk)|*.apk|所有文件 (*.*)|*.*",
            CheckFileExists = true
        };
        if (dlg.ShowDialog() == true) await OpenPathAsync(dlg.FileName);
    }

    public async Task OpenPathAsync(string path)
    {
        if (!EngineReady)
        {
            Banner = Engine.LastError ?? "引擎未启动，无法打开 APK。";
            return;
        }

        Busy = true;
        BusyText = "正在打开 APK…";
        Banner = null;
        try
        {
            Apk = await Engine.OpenAsync(path);
            _rulesModified = false;
            Remember(path);
            AppendLog($"已打开 {Apk.FileName}  ·  {Apk.PackageName}  ·  {DexLine}");
            Module = ModuleKind.Workspace;
            SelectedNav = Nav[0];
        }
        catch (Exception ex)
        {
            Banner = ex.Message;
            AppendLog("打开失败：" + ex.Message);
        }
        finally
        {
            Busy = false;
            RefreshDirty();
        }
    }

    [RelayCommand]
    private async Task OpenRecentAsync(string? path)
    {
        if (!string.IsNullOrWhiteSpace(path)) await OpenPathAsync(path);
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (Apk is null) return;
        if (Dex.ClassDirty) await Dex.SaveClassAsync();
        if (Manifest.Dirty) await Manifest.SaveAsync();

        var folder = Prefs.ExportFolder(Apk.Path) ?? Path.GetDirectoryName(Apk.Path);
        var suggested = Prefs.ExportFileName(Apk.Path);
        string dest;
        if (Prefs.ConfirmBeforeExport || string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            var dlg = new SaveFileDialog
            {
                Title = "导出 APK",
                Filter = "Android 包 (*.apk)|*.apk",
                FileName = suggested,
                InitialDirectory = folder
            };
            if (dlg.ShowDialog() != true) return;
            dest = dlg.FileName;
        }
        else
        {
            dest = Path.Combine(folder, suggested);
        }

        if (string.Equals(Path.GetFullPath(dest), Path.GetFullPath(Apk.Path), StringComparison.OrdinalIgnoreCase))
        {
            Banner = "不要覆盖原 APK，请换一个输出文件名。";
            return;
        }

        Busy = true;
        var shouldSign = Prefs.SignOnExport || _rulesModified;
        BusyText = shouldSign ? "正在写出并签名…" : "正在写出 APK…";
        try
        {
            object? sign = null;
            if (shouldSign)
            {
                await Prefs.EnsureSigningKeystoreAsync();
                sign = Prefs.SignPayload();
            }
            var result = await Engine.ExportAsync(dest, Prefs.Zipalign, sign);
            if (shouldSign && !result.Signed)
                throw new InvalidOperationException("引擎返回了未签名的 APK，请检查签名配置和引擎版本。");
            var alignNote = result.Zipalign
                ? $"  ·  zipalign 跟随原包（STORED {result.Stored} / DEFLATE {result.Deflated}"
                  + (result.SoAlign > 0 ? $" / so {result.SoAlign}" : "")
                  + ")"
                : "  ·  未 zipalign";
            var signNote = result.Signed
                ? $"  ·  已签名 {Prefs.SignModeLabel}"
                  + (string.IsNullOrWhiteSpace(result.Signer) ? "" : $"  {result.Signer}")
                : "  ·  未签名";
            AppendLog($"已导出 {result.Out}  ·  替换 {result.Replaced} 项{alignNote}{signNote}");
            Banner = null;
            Apk = await Engine.InspectAsync();
        }
        catch (Exception ex)
        {
            Banner = ex.Message;
            AppendLog("导出失败：" + ex.Message);
        }
        finally
        {
            Busy = false;
            RefreshDirty();
        }
    }

    [RelayCommand]
    private void GoDex()
    {
        SelectedNav = Nav.First(n => n.Id == ModuleKind.Dex);
    }

    [RelayCommand]
    private void GoRules()
    {
        SelectedNav = Nav.First(n => n.Id == ModuleKind.Rules);
    }

    [RelayCommand]
    private void DismissBanner() => Banner = null;

    [RelayCommand]
    private void ToggleLog() => LogOpen = !LogOpen;

    [RelayCommand]
    private void ClearLog() => Logs.Clear();

    [RelayCommand]
    private void GoUp()
    {
        if (!CanGoUp) return;
        var slash = CurrentPath.LastIndexOf('/');
        Navigate(slash < 0 ? "" : CurrentPath[..slash]);
    }

    [RelayCommand]
    private void NavigateTo(string? path) => Navigate(path ?? "");

    [RelayCommand]
    private async Task OpenItemAsync(FileNode? node)
    {
        node ??= SelectedFile;
        if (node is null) return;
        if (node.IsParent || node.IsFolder)
        {
            Navigate(node.FullPath);
            return;
        }

        if (node.IsDex)
        {
            SelectedNav = Nav.First(n => n.Id == ModuleKind.Dex);
            await Dex.SelectDexFileAsync(node.Name);
        }
        else if (node.Name.Equals("AndroidManifest.xml", StringComparison.OrdinalIgnoreCase)
                 || node.FullPath.Equals("AndroidManifest.xml", StringComparison.OrdinalIgnoreCase))
        {
            SelectedNav = Nav.First(n => n.Id == ModuleKind.Manifest);
            await Manifest.EnsureLoadedAsync();
        }
    }

    public void AppendLog(string text)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null) return;
        void add()
        {
            Logs.Add(new LogLine { Text = text });
            while (Logs.Count > 300) Logs.RemoveAt(0);
        }
        if (dispatcher.CheckAccess()) add();
        else dispatcher.BeginInvoke(add, DispatcherPriority.Background);
    }

    public void RefreshDirty()
    {
        OnPropertyChanged(nameof(DirtyLabel));
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(Apk));
        OnPropertyChanged(nameof(DexLine));
    }

    private void RebuildTree()
    {
        _folderIndex.Clear();
        FolderItems.Clear();
        PathCrumbs.Clear();
        CurrentPath = "";
        if (Apk is null) return;

        var folders = new Dictionary<string, FileNode>(StringComparer.OrdinalIgnoreCase);

        List<FileNode> bucket(string parent)
        {
            if (!_folderIndex.TryGetValue(parent, out var list))
            {
                list = [];
                _folderIndex[parent] = list;
            }
            return list;
        }

        foreach (var entry in Apk.Entries)
        {
            var name = entry.Name.Replace('\\', '/');
            var parts = name.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;

            var acc = "";
            for (var i = 0; i < parts.Length - 1; i++)
            {
                var parent = acc;
                acc = acc.Length == 0 ? parts[i] : acc + "/" + parts[i];
                if (folders.ContainsKey(acc)) continue;
                var folder = new FileNode { Name = parts[i], FullPath = acc, IsFolder = true };
                folders[acc] = folder;
                bucket(parent).Add(folder);
            }

            var fileParent = parts.Length == 1 ? "" : string.Join('/', parts.Take(parts.Length - 1));
            bucket(fileParent).Add(new FileNode
            {
                Name = parts[^1],
                FullPath = name,
                IsDex = entry.Dex,
                Size = entry.Size
            });
        }

        foreach (var folder in folders.Values)
        {
            folder.ItemCount = _folderIndex.TryGetValue(folder.FullPath, out var kids) ? kids.Count : 0;
        }

        Navigate("");
    }

    private void Navigate(string path)
    {
        path = (path ?? "").Replace('\\', '/').Trim('/');
        CurrentPath = path;
        FolderItems.Clear();
        PathCrumbs.Clear();
        PathCrumbs.Add(new PathSegment { Title = "包", Path = "" });
        if (!string.IsNullOrEmpty(path))
        {
            var acc = "";
            foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                acc = acc.Length == 0 ? part : acc + "/" + part;
                PathCrumbs.Add(new PathSegment { Title = part, Path = acc });
            }
        }

        if (!string.IsNullOrEmpty(path))
        {
            var slash = path.LastIndexOf('/');
            FolderItems.Add(new FileNode
            {
                Name = "..",
                FullPath = slash < 0 ? "" : path[..slash],
                IsFolder = true,
                IsParent = true
            });
        }

        if (_folderIndex.TryGetValue(path, out var kids))
        {
            foreach (var item in kids
                         .OrderByDescending(i => i.IsFolder)
                         .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                FolderItems.Add(item);
            }
        }

        SelectedFile = FolderItems.FirstOrDefault(i => !i.IsParent) ?? FolderItems.FirstOrDefault();
    }

    private void LoadRecent()
    {
        try
        {
            if (!File.Exists(RecentPath)) return;
            var items = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(RecentPath)) ?? [];
            foreach (var p in items.Where(File.Exists).Take(Math.Max(1, Prefs.RecentLimit))) Recent.Add(p);
        }
        catch
        {
            // ignore
        }
    }

    private void Remember(string path)
    {
        var full = Path.GetFullPath(path);
        for (var i = Recent.Count - 1; i >= 0; i--)
        {
            if (string.Equals(Recent[i], full, StringComparison.OrdinalIgnoreCase)) Recent.RemoveAt(i);
        }
        Recent.Insert(0, full);
        while (Recent.Count > Math.Max(1, Prefs.RecentLimit)) Recent.RemoveAt(Recent.Count - 1);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RecentPath)!);
            File.WriteAllText(RecentPath, JsonSerializer.Serialize(Recent.ToList()));
        }
        catch
        {
            // ignore
        }
    }

    private static string EmptyDash(string? s) => string.IsNullOrWhiteSpace(s) ? "—" : s;


    public void Dispose() => Engine.Dispose();

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}
