using System.Diagnostics;
using System.IO;
using ApkEditor.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace ApkEditor.App.ViewModels;

public sealed class SettingsSection
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Glyph { get; init; } = "";
    public string Hint { get; init; } = "";
}

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly Action<string> _log;
    private Func<Dictionary<string, object?>, Task<string?>>? _signingChecker;
    private bool _loading = true;

    public SettingsViewModel(Action<string> log)
    {
        _log = log;
        Sections =
        [
            new() { Id = "general", Title = "常规", Glyph = "\uE713", Hint = "启动、日志、退出确认" },
            new() { Id = "export", Title = "导出", Glyph = "\uEDE1", Hint = "输出目录、文件名、确认" },
            new() { Id = "sign", Title = "签名", Glyph = "\uE8D7", Hint = "证书、V1/V2/V3、对齐" },
            new() { Id = "editor", Title = "编辑器", Glyph = "\uE8A5", Hint = "字体、换行、搜索条数" },
            new() { Id = "engine", Title = "引擎", Glyph = "\uE950", Hint = "Java 路径与内存" }
        ];
        _selectedSection = Sections[0];
        Load();
    }

    public IReadOnlyList<SettingsSection> Sections { get; }
    public IReadOnlyList<int> FontSizes { get; } = [11, 12, 13, 14, 16, 18];
    public IReadOnlyList<string> HeapSizes { get; } = ["2g", "4g", "8g", "16g"];
    public IReadOnlyList<int> SearchLimits { get; } = [100, 300, 500, 800];
    public IReadOnlyList<int> RecentLimits { get; } = [5, 8, 12, 16];

    public event Func<Task>? RestartEngineRequested;
    public event Action? Changed;

    public void SetSigningChecker(Func<Dictionary<string, object?>, Task<string?>> checker) =>
        _signingChecker = checker;

    [ObservableProperty] private SettingsSection _selectedSection;
    [ObservableProperty] private string _status = "配置会自动保存";

    [ObservableProperty] private bool _openLastApk;
    [ObservableProperty] private bool _logOpenByDefault = true;
    [ObservableProperty] private bool _confirmOnCloseDirty = true;
    [ObservableProperty] private int _recentLimit = 8;

    [ObservableProperty] private string _exportDirectory = "";
    [ObservableProperty] private string _exportSuffix = "-edited";
    [ObservableProperty] private bool _confirmBeforeExport = true;
    [ObservableProperty] private bool _zipalign = true;

    [ObservableProperty] private bool _signOnExport = true;
    [ObservableProperty] private string _signModeLabel = "个人 Keystore";
    [ObservableProperty] private string _keystorePath = "";
    [ObservableProperty] private string _keyAlias = "";
    [ObservableProperty] private string _storePassword = "";
    [ObservableProperty] private string _keyPassword = "";
    [ObservableProperty] private bool _signV1 = true;
    [ObservableProperty] private bool _signV2 = true;
    [ObservableProperty] private bool _signV3 = true;
    [ObservableProperty] private bool _checkingKeystore;
    [ObservableProperty] private string _keystoreCheckStatus = "";

    [ObservableProperty] private int _editorFontSize = 13;
    [ObservableProperty] private bool _editorWordWrap;
    [ObservableProperty] private bool _autoSaveSmali = true;
    [ObservableProperty] private int _searchLimit = 300;

    [ObservableProperty] private string _javaPath = "";
    [ObservableProperty] private string _javaHeap = "4g";

    // Signing is deliberately tied to the user's imported keystore. The old
    // generated debug certificate path remains unread for backwards safety.
    public bool UseCustomKeystore => true;
    public bool HasPersonalKeystore =>
        File.Exists(KeystorePath) &&
        !string.IsNullOrWhiteSpace(KeyAlias) &&
        !string.IsNullOrWhiteSpace(StorePassword);
    public bool NeedsPersonalKeystore => !HasPersonalKeystore;
    public string PersonalKeystoreStatus => HasPersonalKeystore
        ? "个人 Keystore 已导入：" + Path.GetFileName(KeystorePath)
        : "尚未导入个人 Keystore。首次使用必须完成导入。";
    public string DetectedJava => EngineClient.DetectJava();
    public string SettingsFolder => SettingsStore.Root;

    public string SignMode => UseCustomKeystore ? "custom" : "debug";

    public bool IsGeneral => SelectedSection.Id == "general";
    public bool IsExport => SelectedSection.Id == "export";
    public bool IsSign => SelectedSection.Id == "sign";
    public bool IsEditor => SelectedSection.Id == "editor";
    public bool IsEngine => SelectedSection.Id == "engine";

    public void Select(string id)
    {
        var hit = Sections.FirstOrDefault(s => s.Id == id);
        if (hit is not null) SelectedSection = hit;
    }

    public AppSettings Snapshot() => new()
    {
        OpenLastApk = OpenLastApk,
        LogOpenByDefault = LogOpenByDefault,
        ConfirmOnCloseDirty = ConfirmOnCloseDirty,
        RecentLimit = RecentLimit,
        ExportDirectory = ExportDirectory.Trim(),
        ExportSuffix = string.IsNullOrWhiteSpace(ExportSuffix) ? "-edited" : ExportSuffix.Trim(),
        ConfirmBeforeExport = ConfirmBeforeExport,
        Zipalign = Zipalign,
        SignOnExport = SignOnExport,
        SignMode = "custom",
        KeystorePath = KeystorePath.Trim(),
        KeyAlias = KeyAlias.Trim(),
        StorePassword = StorePassword,
        KeyPassword = KeyPassword,
        SignV1 = SignV1,
        SignV2 = SignV2,
        SignV3 = SignV3,
        EditorFontSize = EditorFontSize <= 0 ? 13 : EditorFontSize,
        EditorWordWrap = EditorWordWrap,
        AutoSaveSmali = AutoSaveSmali,
        SearchLimit = SearchLimit <= 0 ? 300 : SearchLimit,
        JavaPath = JavaPath.Trim(),
        JavaHeap = string.IsNullOrWhiteSpace(JavaHeap) ? "4g" : JavaHeap.Trim()
    };

    public string ActiveKeystorePath()
    {
        return KeystorePath.Trim();
    }

    public Dictionary<string, object?> SignPayload()
    {
        var alias = string.IsNullOrWhiteSpace(KeyAlias) ? "apkeditor" : KeyAlias.Trim();
        var store = StorePassword ?? "";
        var key = KeyPassword ?? "";
        if (string.IsNullOrEmpty(key))
        {
            key = store;
        }

        return new Dictionary<string, object?>
        {
            ["keystore"] = ActiveKeystorePath(),
            ["alias"] = alias,
            ["storePassword"] = store,
            ["keyPassword"] = key,
            ["v1"] = SignV1,
            ["v2"] = SignV2,
            ["v3"] = SignV3
        };
    }

    public async Task EnsureSigningKeystoreAsync()
    {
        var error = await ValidatePersonalKeystoreAsync();
        if (error is not null) throw new InvalidOperationException(error);
    }

    public async Task<string?> ValidatePersonalKeystoreAsync()
    {
        if (string.IsNullOrWhiteSpace(KeystorePath) || !File.Exists(KeystorePath))
            return "请先导入个人 Keystore。";
        if (string.IsNullOrWhiteSpace(KeyAlias))
            return "请输入 Keystore 别名。";
        if (string.IsNullOrWhiteSpace(StorePassword))
            return "请输入 Keystore 密码。";
        if (!SignV1 && !SignV2 && !SignV3)
            return "请至少启用一种签名方案（V1、V2 或 V3）。";

        var keytool = EngineClient.FindKeytool(JavaPath);
        if (keytool is null) return "找不到 keytool，无法验证个人 Keystore。";
        var psi = new ProcessStartInfo
        {
            FileName = keytool,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = false
        };
        psi.ArgumentList.Add("-list");
        psi.ArgumentList.Add("-keystore");
        psi.ArgumentList.Add(Path.GetFullPath(KeystorePath));
        psi.ArgumentList.Add("-alias");
        psi.ArgumentList.Add(KeyAlias.Trim());
        psi.ArgumentList.Add("-storepass");
        psi.ArgumentList.Add(StorePassword);
        try
        {
            using var process = Process.Start(psi);
            if (process is null) return "无法启动 keytool。";
            await process.WaitForExitAsync();
            if (process.ExitCode == 0)
            {
                if (_signingChecker is null) return null;
                try
                {
                    var signingError = await _signingChecker(SignPayload());
                    return signingError is null ? null : "密钥不可用于签名：" + signingError;
                }
                catch (Exception ex)
                {
                    return "密钥可用性检测失败：" + ex.Message;
                }
            }
            var error = (await process.StandardError.ReadToEndAsync()).Trim();
            return "Keystore 验证失败：" + (string.IsNullOrWhiteSpace(error) ? $"exit {process.ExitCode}" : error);
        }
        catch (Exception ex)
        {
            return "Keystore 验证失败：" + ex.Message;
        }
    }

    public async Task<string?> CheckPersonalKeystoreAsync()
    {
        if (CheckingKeystore) return "正在检测 Keystore，请稍候。";
        CheckingKeystore = true;
        KeystoreCheckStatus = "正在检测密钥可用性…";
        try
        {
            var error = await ValidatePersonalKeystoreAsync();
            KeystoreCheckStatus = error is null
                ? "密钥可用，已成功读取私钥和证书链。"
                : error;
            return error;
        }
        finally
        {
            CheckingKeystore = false;
        }
    }

    public string ExportFileName(string originalApk)
    {
        var name = Path.GetFileNameWithoutExtension(originalApk);
        var suffix = string.IsNullOrWhiteSpace(ExportSuffix) ? "-edited" : ExportSuffix.Trim();
        if (!suffix.StartsWith('-') && !suffix.StartsWith('_')) suffix = "-" + suffix;
        return name + suffix + ".apk";
    }

    public string? ExportFolder(string originalApk)
    {
        if (!string.IsNullOrWhiteSpace(ExportDirectory) && Directory.Exists(ExportDirectory))
            return ExportDirectory;
        return Path.GetDirectoryName(originalApk);
    }

    private void Load()
    {
        _loading = true;
        var s = SettingsStore.Load();
        OpenLastApk = s.OpenLastApk;
        LogOpenByDefault = s.LogOpenByDefault;
        ConfirmOnCloseDirty = s.ConfirmOnCloseDirty;
        RecentLimit = s.RecentLimit <= 0 ? 8 : s.RecentLimit;
        ExportDirectory = s.ExportDirectory ?? "";
        ExportSuffix = string.IsNullOrWhiteSpace(s.ExportSuffix) ? "-edited" : s.ExportSuffix;
        ConfirmBeforeExport = s.ConfirmBeforeExport;
        Zipalign = s.Zipalign;
        SignOnExport = s.SignOnExport;
        SignModeLabel = "个人 Keystore";
        KeystorePath = s.KeystorePath ?? "";
        KeyAlias = s.KeyAlias ?? "";
        StorePassword = s.StorePassword ?? "";
        KeyPassword = s.KeyPassword ?? "";
        SignV1 = s.SignV1;
        SignV2 = s.SignV2;
        SignV3 = s.SignV3;
        EditorFontSize = s.EditorFontSize <= 0 ? 13 : s.EditorFontSize;
        EditorWordWrap = s.EditorWordWrap;
        AutoSaveSmali = s.AutoSaveSmali;
        SearchLimit = s.SearchLimit <= 0 ? 300 : s.SearchLimit;
        JavaPath = s.JavaPath ?? "";
        JavaHeap = string.IsNullOrWhiteSpace(s.JavaHeap) ? "4g" : s.JavaHeap;
        _loading = false;
        OnPropertyChanged(nameof(UseCustomKeystore));
        OnPropertyChanged(nameof(HasPersonalKeystore));
        OnPropertyChanged(nameof(NeedsPersonalKeystore));
        OnPropertyChanged(nameof(PersonalKeystoreStatus));
        OnPropertyChanged(nameof(DetectedJava));
    }

    private void Persist()
    {
        if (_loading) return;
        SettingsStore.Save(Snapshot());
        Status = "已保存  " + DateTime.Now.ToString("HH:mm:ss");
        Changed?.Invoke();
        OnPropertyChanged(nameof(UseCustomKeystore));
        OnPropertyChanged(nameof(HasPersonalKeystore));
        OnPropertyChanged(nameof(NeedsPersonalKeystore));
        OnPropertyChanged(nameof(PersonalKeystoreStatus));
    }

    partial void OnSelectedSectionChanged(SettingsSection value)
    {
        OnPropertyChanged(nameof(IsGeneral));
        OnPropertyChanged(nameof(IsExport));
        OnPropertyChanged(nameof(IsSign));
        OnPropertyChanged(nameof(IsEditor));
        OnPropertyChanged(nameof(IsEngine));
    }

    partial void OnOpenLastApkChanged(bool value) => Persist();
    partial void OnLogOpenByDefaultChanged(bool value) => Persist();
    partial void OnConfirmOnCloseDirtyChanged(bool value) => Persist();
    partial void OnRecentLimitChanged(int value) => Persist();
    partial void OnExportDirectoryChanged(string value) => Persist();
    partial void OnExportSuffixChanged(string value) => Persist();
    partial void OnConfirmBeforeExportChanged(bool value) => Persist();
    partial void OnZipalignChanged(bool value) => Persist();
    partial void OnSignOnExportChanged(bool value) => Persist();
    partial void OnSignModeLabelChanged(string value) => Persist();
    partial void OnKeystorePathChanged(string value) { KeystoreCheckStatus = ""; OnPropertyChanged(nameof(HasPersonalKeystore)); OnPropertyChanged(nameof(NeedsPersonalKeystore)); OnPropertyChanged(nameof(PersonalKeystoreStatus)); Persist(); }
    partial void OnKeyAliasChanged(string value) { KeystoreCheckStatus = ""; OnPropertyChanged(nameof(HasPersonalKeystore)); OnPropertyChanged(nameof(NeedsPersonalKeystore)); OnPropertyChanged(nameof(PersonalKeystoreStatus)); Persist(); }
    partial void OnStorePasswordChanged(string value) { KeystoreCheckStatus = ""; OnPropertyChanged(nameof(HasPersonalKeystore)); OnPropertyChanged(nameof(NeedsPersonalKeystore)); OnPropertyChanged(nameof(PersonalKeystoreStatus)); Persist(); }
    partial void OnKeyPasswordChanged(string value) { KeystoreCheckStatus = ""; Persist(); }
    partial void OnSignV1Changed(bool value) => Persist();
    partial void OnSignV2Changed(bool value) => Persist();
    partial void OnSignV3Changed(bool value) => Persist();
    partial void OnEditorFontSizeChanged(int value) => Persist();
    partial void OnEditorWordWrapChanged(bool value) => Persist();
    partial void OnAutoSaveSmaliChanged(bool value) => Persist();
    partial void OnSearchLimitChanged(int value) => Persist();
    partial void OnJavaPathChanged(string value) => Persist();
    partial void OnJavaHeapChanged(string value) => Persist();

    [RelayCommand]
    private async Task CheckKeystoreAsync() => await CheckPersonalKeystoreAsync();

    [RelayCommand]
    private void BrowseExportDirectory()
    {
        var dlg = new OpenFolderDialog { Title = "导出目录", Multiselect = false };
        if (!string.IsNullOrWhiteSpace(ExportDirectory) && Directory.Exists(ExportDirectory))
            dlg.InitialDirectory = ExportDirectory;
        if (dlg.ShowDialog() == true) ExportDirectory = dlg.FolderName;
    }

    [RelayCommand]
    private void BrowseKeystore()
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择 Keystore",
            Filter = "Keystore (*.jks;*.keystore;*.p12;*.pkcs12)|*.jks;*.keystore;*.p12;*.pkcs12|所有文件 (*.*)|*.*",
            CheckFileExists = true
        };
        if (dlg.ShowDialog() == true)
        {
            KeystorePath = dlg.FileName;
            SignModeLabel = "个人 Keystore";
            KeystoreCheckStatus = "";
        }
    }

    [RelayCommand]
    private void BrowseJava()
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择 java.exe",
            Filter = "java.exe|java.exe|可执行文件 (*.exe)|*.exe",
            CheckFileExists = true
        };
        if (dlg.ShowDialog() == true) JavaPath = dlg.FileName;
    }

    [RelayCommand]
    private void OpenSettingsFolder()
    {
        Directory.CreateDirectory(SettingsStore.Root);
        Process.Start(new ProcessStartInfo
        {
            FileName = SettingsStore.Root,
            UseShellExecute = true
        });
    }

    [RelayCommand]
    private async Task RestartEngineAsync()
    {
        if (RestartEngineRequested is null) return;
        Status = "正在重启引擎…";
        await RestartEngineRequested.Invoke();
        Status = "引擎已按当前 Java / 内存设置重启";
        OnPropertyChanged(nameof(DetectedJava));
    }

    [RelayCommand]
    private void RestoreDefaults()
    {
        _loading = true;
        OpenLastApk = false;
        LogOpenByDefault = true;
        ConfirmOnCloseDirty = true;
        RecentLimit = 8;
        ExportDirectory = "";
        ExportSuffix = "-edited";
        ConfirmBeforeExport = true;
        Zipalign = true;
        SignOnExport = true;
        SignModeLabel = "个人 Keystore";
        KeystorePath = "";
        KeyAlias = "";
        StorePassword = "";
        KeyPassword = "";
        SignV1 = true;
        SignV2 = true;
        SignV3 = true;
        EditorFontSize = 13;
        EditorWordWrap = false;
        AutoSaveSmali = true;
        SearchLimit = 300;
        JavaPath = "";
        JavaHeap = "4g";
        _loading = false;
        Persist();
        Status = "已恢复默认设置";
    }
}
