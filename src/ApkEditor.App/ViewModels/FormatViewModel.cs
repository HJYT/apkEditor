using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using ApkEditor.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace ApkEditor.App.ViewModels;

public sealed class FormatObbItem
{
    public required FormatJob Job { get; init; }
    public required string Path { get; init; }
    public string Name => System.IO.Path.GetFileName(Path);
    public string SizeLabel
    {
        get
        {
            try { return File.Exists(Path) ? SizeText.From(new FileInfo(Path).Length) : ""; }
            catch { return ""; }
        }
    }
}

public sealed partial class FormatJob : ObservableObject
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Hint { get; init; }
    public required string SourceKind { get; init; }
    public required string Target { get; init; }
    public bool NeedsObb { get; init; }
    public bool Pending { get; init; }
    public bool ShowCompress => !Pending && Target is "xapk" or "apks";
    public bool WarnObbLost => Target == "apk";
    public string SourceFilter { get; init; } = "";
    public string SourceTitle { get; init; } = "选择文件";
    public string DropHint { get; init; } = "";

    public ObservableCollection<FormatObbItem> Obbs { get; } = [];

    [ObservableProperty] private BundleInfo? _source;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _compress;
    [ObservableProperty] private string _lastOutput = "";

    public bool HasSource => Source is not null;
    public bool HasOutput => !string.IsNullOrWhiteSpace(LastOutput) && File.Exists(LastOutput);
    public bool CanConvert => !Pending && Source is not null && !Busy &&
                              string.Equals(Source.Kind, SourceKind, StringComparison.OrdinalIgnoreCase);
    public string KindChip => Source?.KindLabel ?? "未选择";
    public string PackageLine => Source is null
        ? DropHint
        : string.IsNullOrWhiteSpace(Source.Label) ? Source.PackageName : $"{Source.Label}  ·  {Source.PackageName}";
    public string MetaLine => Source is null
        ? ""
        : $"v{Empty(Source.VersionName)}  ({Empty(Source.VersionCode)})  ·  {SizeText.From(Source.Size)}  ·  {Source.SplitCount} 个 APK"
          + (Source.HasObb ? $"  ·  {Source.ObbCount} 个 OBB" : "");
    public bool HasPackedObb => Source is { HasObb: true };
    public bool ShowObbWarning => WarnObbLost && HasPackedObb;

    public IEnumerable<string> ObbPaths => Obbs.Select(o => o.Path);

    public void AddObb(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        if (Obbs.Any(o => string.Equals(o.Path, path, StringComparison.OrdinalIgnoreCase))) return;
        Obbs.Add(new FormatObbItem { Job = this, Path = path });
        Status = $"已加入 OBB  ·  {Obbs.Count} 个";
    }

    public void RemoveObb(FormatObbItem item)
    {
        Obbs.Remove(item);
        Status = Obbs.Count == 0 ? "还没有附加 OBB" : $"已加入 OBB  ·  {Obbs.Count} 个";
    }

    public void Clear()
    {
        Source = null;
        Obbs.Clear();
        LastOutput = "";
        Status = DropHint;
        OnPropertyChanged(nameof(HasOutput));
    }

    partial void OnSourceChanged(BundleInfo? value)
    {
        OnPropertyChanged(nameof(HasSource));
        OnPropertyChanged(nameof(CanConvert));
        OnPropertyChanged(nameof(KindChip));
        OnPropertyChanged(nameof(PackageLine));
        OnPropertyChanged(nameof(MetaLine));
        OnPropertyChanged(nameof(HasPackedObb));
        OnPropertyChanged(nameof(ShowObbWarning));
    }

    partial void OnBusyChanged(bool value) => OnPropertyChanged(nameof(CanConvert));

    partial void OnLastOutputChanged(string value) => OnPropertyChanged(nameof(HasOutput));

    private static string Empty(string? s) => string.IsNullOrWhiteSpace(s) ? "—" : s;
}

public sealed partial class FormatViewModel : ObservableObject
{
    private readonly EngineClient _engine;
    private readonly SettingsViewModel _prefs;

    public FormatViewModel(EngineClient engine, Action<string> log, SettingsViewModel prefs)
    {
        _engine = engine;
        _prefs = prefs;
        Log = log;
        Jobs =
        [
            new FormatJob
            {
                Id = "apks-xapk",
                Title = "APKS → XAPK",
                Hint = "打成常见 XAPK 布局：根目录 APK、manifest.json、可选 icon。分包里的 OBB 会一并打进 Android/obb/<包名>/。转换后的 APK 会按设置签名。",
                SourceKind = "apks",
                Target = "xapk",
                SourceFilter = "APKS (*.apks;*.apkm)|*.apks;*.apkm|所有文件 (*.*)|*.*",
                SourceTitle = "选择 APKS",
                DropHint = "把 .apks 拖到这块，或点右侧选择。",
                Status = "把 .apks 拖到这块，或点右侧选择。"
            },
            new FormatJob
            {
                Id = "apks-apk",
                Title = "APKS → APK",
                Hint = "用 ARSCLib 把 base 和 config split 合并成一个可安装 APK，并自动 zipalign、签名。",
                SourceKind = "apks",
                Target = "apk",
                SourceFilter = "APKS (*.apks;*.apkm)|*.apks;*.apkm|所有文件 (*.*)|*.*",
                SourceTitle = "选择 APKS",
                DropHint = "把 .apks 拖到这块，或点右侧选择。",
                Status = "把 .apks 拖到这块，或点右侧选择。"
            },
            new FormatJob
            {
                Id = "xapk-apk",
                Title = "XAPK → APK",
                Hint = "解开 XAPK 里的 split，再合并成单个 APK，并自动签名。OBB 不会打进 APK。",
                SourceKind = "xapk",
                Target = "apk",
                SourceFilter = "XAPK (*.xapk)|*.xapk|所有文件 (*.*)|*.*",
                SourceTitle = "选择 XAPK",
                DropHint = "把 .xapk 拖到这块，或点右侧选择。",
                Status = "把 .xapk 拖到这块，或点右侧选择。"
            },
            new FormatJob
            {
                Id = "apk-apks",
                Title = "APK → APKS",
                Hint = "把已有 APK 和 OBB 打成 APKS：APK 在根目录，OBB 放在 Android/obb/<包名>/。",
                SourceKind = "apk",
                Target = "apks",
                NeedsObb = true,
                SourceFilter = "Android 包 (*.apk)|*.apk|所有文件 (*.*)|*.*",
                SourceTitle = "选择 APK",
                DropHint = "把 .apk 和 .obb 拖到这块。",
                Status = "把 .apk 和 .obb 拖到这块。"
            },
            new FormatJob
            {
                Id = "apk-xapk",
                Title = "APK → XAPK",
                Hint = "待完成。这一项会把 APK 和 OBB 打成 XAPK，目前先关掉转换，避免写出不完整的包。",
                SourceKind = "apk",
                Target = "xapk",
                NeedsObb = true,
                Pending = true,
                SourceFilter = "Android 包 (*.apk)|*.apk|所有文件 (*.*)|*.*",
                SourceTitle = "选择 APK",
                DropHint = "APK → XAPK 待完成。",
                Status = "APK → XAPK 待完成。"
            }
        ];
        BundleJobs = Jobs.Where(j => !j.NeedsObb).ToList();
        LooseJobs = Jobs.Where(j => j.NeedsObb).ToList();
        _prefs.Changed += () => OnPropertyChanged(nameof(SignSummary));
    }

    public Action<string> Log { get; }
    public event Action<bool, string>? BusyChanged;

    public IReadOnlyList<FormatJob> Jobs { get; }
    public IReadOnlyList<FormatJob> BundleJobs { get; }
    public IReadOnlyList<FormatJob> LooseJobs { get; }

    [ObservableProperty] private bool _busy;

    public string SignSummary
    {
        get
        {
            var file = Path.GetFileName(_prefs.ActiveKeystorePath());
            if (string.IsNullOrWhiteSpace(file)) file = "未指定证书";
            return $"转换后自动签名：{_prefs.SignModeLabel}  ·  {file}  ·  V1 {OnOff(_prefs.SignV1)} / V2 {OnOff(_prefs.SignV2)} / V3 {OnOff(_prefs.SignV3)}";
        }
    }

    partial void OnBusyChanged(bool value) => BusyChanged?.Invoke(value, Jobs.FirstOrDefault(j => j.Busy)?.Status ?? "正在转换…");

    public async Task LoadAsync(string path) => await LoadRoutedAsync(path);

    public async Task DropOntoJobAsync(FormatJob job, IEnumerable<string> files)
    {
        var list = files.Where(File.Exists).ToList();
        if (list.Count == 0) return;
        foreach (var obb in list.Where(f => f.EndsWith(".obb", StringComparison.OrdinalIgnoreCase)))
        {
            if (job.NeedsObb) job.AddObb(obb);
        }

        var source = list.FirstOrDefault(f => MatchesSource(job, f));
        if (source is not null) await InspectIntoAsync(job, source);
        else if (job.NeedsObb && list.Any(f => f.EndsWith(".obb", StringComparison.OrdinalIgnoreCase)))
            job.Status = job.HasSource ? $"已加入 OBB  ·  {job.Obbs.Count} 个" : "已加入 OBB，还需要选择 APK。";
    }

    public static bool CanAccept(FormatJob job, IEnumerable<string> files) =>
        files.Any(f => MatchesSource(job, f) || (job.NeedsObb && f.EndsWith(".obb", StringComparison.OrdinalIgnoreCase)));

    [RelayCommand]
    private async Task PickSourceAsync(FormatJob? job)
    {
        if (job is null) return;
        var dlg = new OpenFileDialog
        {
            Title = job.SourceTitle,
            Filter = job.SourceFilter,
            CheckFileExists = true
        };
        if (dlg.ShowDialog() == true) await InspectIntoAsync(job, dlg.FileName);
    }

    [RelayCommand]
    private void PickObb(FormatJob? job)
    {
        if (job is null || !job.NeedsObb) return;
        var dlg = new OpenFileDialog
        {
            Title = "选择 OBB",
            Filter = "OBB (*.obb)|*.obb|所有文件 (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = true
        };
        if (dlg.ShowDialog() != true) return;
        foreach (var f in dlg.FileNames) job.AddObb(f);
    }

    [RelayCommand]
    private void RemoveObb(FormatObbItem? item)
    {
        item?.Job.RemoveObb(item);
    }

    [RelayCommand]
    private void ClearJob(FormatJob? job) => job?.Clear();

    [RelayCommand]
    private async Task ConvertAsync(FormatJob? job)
    {
        if (job is null || job.Pending)
        {
            if (job is not null) job.Status = "APK → XAPK 待完成。";
            return;
        }
        if (job.Source is null || !job.CanConvert || Busy) return;
        var ext = "." + job.Target;
        var folder = _prefs.ExportFolder(job.Source.Path) ?? Path.GetDirectoryName(job.Source.Path);
        var dlg = new SaveFileDialog
        {
            Title = "保存转换结果",
            Filter = FilterFor(job.Target),
            FileName = SuggestName(job) + ext,
            InitialDirectory = folder
        };
        if (dlg.ShowDialog() != true) return;
        var dest = dlg.FileName;
        if (string.Equals(Path.GetFullPath(dest), Path.GetFullPath(job.Source.Path), StringComparison.OrdinalIgnoreCase))
        {
            job.Status = "不要覆盖原文件，请换一个输出文件名。";
            return;
        }

        Busy = true;
        job.Busy = true;
        job.Status = StatusFor(job);
        BusyChanged?.Invoke(true, job.Status);
        try
        {
            await _prefs.EnsureSigningKeystoreAsync();
            var result = await _engine.ConvertAsync(
                job.Source.Path,
                job.Target,
                dest,
                job.Compress,
                job.ObbPaths,
                _prefs.SignPayload());
            job.LastOutput = result.Out;
            job.Status = $"已写出 {Path.GetFileName(result.Out)}  ·  {SizeText.From(result.Size)}"
                         + (result.Signed ? "  ·  已签名" : "");
            Log($"{job.Title} 完成  →  {result.Out}");
        }
        catch (Exception ex)
        {
            job.Status = ex.Message;
            Log("转换失败：" + ex.Message);
        }
        finally
        {
            job.Busy = false;
            Busy = false;
        }
    }

    [RelayCommand]
    private void OpenOutput(FormatJob? job)
    {
        if (job is null || string.IsNullOrWhiteSpace(job.LastOutput) || !File.Exists(job.LastOutput)) return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{job.LastOutput}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            job.Status = ex.Message;
        }
    }

    private async Task LoadRoutedAsync(string path)
    {
        if (path.EndsWith(".obb", StringComparison.OrdinalIgnoreCase))
        {
            var job = LooseJobs.FirstOrDefault(j => j.HasSource) ?? LooseJobs[0];
            job.AddObb(path);
            return;
        }

        var jobMatch = Jobs.FirstOrDefault(j => MatchesSource(j, path) && !j.HasSource)
                       ?? Jobs.FirstOrDefault(j => MatchesSource(j, path));
        if (jobMatch is null)
        {
            Log("格式模块不处理这个文件：" + path);
            return;
        }

        await InspectIntoAsync(jobMatch, path);
    }

    private async Task InspectIntoAsync(FormatJob job, string path)
    {
        if (!_engine.IsRunning)
        {
            job.Status = _engine.LastError ?? "引擎未启动。";
            return;
        }

        job.Busy = true;
        job.Status = "正在识别…";
        Busy = true;
        try
        {
            var info = await _engine.InspectBundleAsync(path);
            if (!string.Equals(info.Kind, job.SourceKind, StringComparison.OrdinalIgnoreCase))
            {
                job.Status = $"这块需要 {job.SourceKind.ToUpperInvariant()}，当前是 {info.KindLabel}。";
                return;
            }

            job.Source = info;
            job.Status = $"{info.KindLabel}  ·  {info.PackageName}";
            Log($"已识别 {info.FileName}  →  {job.Title}");
        }
        catch (Exception ex)
        {
            job.Source = null;
            job.Status = ex.Message;
            Log("识别失败：" + ex.Message);
        }
        finally
        {
            job.Busy = false;
            Busy = false;
        }
    }

    private static bool MatchesSource(FormatJob job, string path)
    {
        var ext = Path.GetExtension(path);
        if (job.SourceKind == "apk")
            return ext.Equals(".apk", StringComparison.OrdinalIgnoreCase);
        if (job.SourceKind == "xapk")
            return ext.Equals(".xapk", StringComparison.OrdinalIgnoreCase);
        return ext.Equals(".apks", StringComparison.OrdinalIgnoreCase)
               || ext.Equals(".apkm", StringComparison.OrdinalIgnoreCase);
    }

    private static string FilterFor(string target) => target switch
    {
        "xapk" => "XAPK (*.xapk)|*.xapk",
        "apks" => "APKS (*.apks)|*.apks",
        _ => "Android 包 (*.apk)|*.apk"
    };

    private static string SuggestName(FormatJob job)
    {
        var stem = Path.GetFileNameWithoutExtension(job.Source?.FileName ?? "out");
        return job.Target == "apk" ? stem + "-merged" : stem;
    }

    private static string StatusFor(FormatJob job) => job.Target switch
    {
        "xapk" => "正在打包 XAPK 并签名…",
        "apks" => "正在打包 APKS 并签名…",
        _ => "正在合并 APK 并签名…"
    };

    private static string OnOff(bool v) => v ? "开" : "关";
}
