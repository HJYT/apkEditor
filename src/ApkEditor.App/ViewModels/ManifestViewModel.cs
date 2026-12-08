using System.Collections.ObjectModel;
using System.Xml.Linq;
using ApkEditor.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ApkEditor.App.ViewModels;

public sealed partial class ManifestViewModel : ObservableObject
{
    private readonly EngineClient _engine;
    private readonly Action _dirtyChanged;
    private XDocument? _doc;
    private bool _syncing;
    private bool _xmlEdited;

    public ManifestViewModel(EngineClient engine, Action<string> log, Action dirtyChanged)
    {
        _engine = engine;
        Log = log;
        _dirtyChanged = dirtyChanged;
        SelectedTab = "xml";
        SelectedCommonPermission = CommonPermissions[0];
    }

    public Action<string> Log { get; }

    public IReadOnlyList<ManifestTab> Tabs { get; } =
    [
        new("xml", "XML"),
        new("overview", "概览"),
        new("permissions", "权限"),
        new("components", "组件")
    ];

    public IReadOnlyList<string> CommonPermissions { get; } =
    [
        "android.permission.INTERNET",
        "android.permission.ACCESS_NETWORK_STATE",
        "android.permission.ACCESS_WIFI_STATE",
        "android.permission.CHANGE_NETWORK_STATE",
        "android.permission.WAKE_LOCK",
        "android.permission.VIBRATE",
        "android.permission.CAMERA",
        "android.permission.RECORD_AUDIO",
        "android.permission.READ_EXTERNAL_STORAGE",
        "android.permission.WRITE_EXTERNAL_STORAGE",
        "android.permission.READ_MEDIA_IMAGES",
        "android.permission.READ_PHONE_STATE",
        "android.permission.POST_NOTIFICATIONS",
        "android.permission.FOREGROUND_SERVICE",
        "android.permission.REQUEST_INSTALL_PACKAGES",
        "android.permission.SYSTEM_ALERT_WINDOW",
        "android.permission.QUERY_ALL_PACKAGES",
        "android.permission.ACCESS_FINE_LOCATION",
        "android.permission.ACCESS_COARSE_LOCATION",
        "android.permission.BLUETOOTH",
        "android.permission.BLUETOOTH_CONNECT"
    ];

    public ObservableCollection<ManifestPermissionRow> Permissions { get; } = [];
    public ObservableCollection<ManifestFeatureRow> Features { get; } = [];
    public ObservableCollection<ManifestComponentRow> Components { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverview))]
    [NotifyPropertyChangedFor(nameof(IsPermissions))]
    [NotifyPropertyChangedFor(nameof(IsComponents))]
    [NotifyPropertyChangedFor(nameof(IsXml))]
    [NotifyPropertyChangedFor(nameof(ShowOverview))]
    [NotifyPropertyChangedFor(nameof(ShowPermissions))]
    [NotifyPropertyChangedFor(nameof(ShowComponents))]
    [NotifyPropertyChangedFor(nameof(ShowXml))]
    private string _selectedTab = "overview";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowOverview))]
    [NotifyPropertyChangedFor(nameof(ShowPermissions))]
    [NotifyPropertyChangedFor(nameof(ShowComponents))]
    [NotifyPropertyChangedFor(nameof(ShowXml))]
    private bool _hasApk;
    [ObservableProperty] private bool _loaded;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private bool _dirty;
    [ObservableProperty] private string _status = "打开 APK 后加载 AndroidManifest.xml。";
    [ObservableProperty] private string _xmlText = "";
    [ObservableProperty] private string? _xmlGoTo;
    [ObservableProperty] private string _xmlSearchQuery = "";
    [ObservableProperty] private bool _xmlSearchMatchCase;
    [ObservableProperty] private string _packageName = "";
    [ObservableProperty] private string _versionName = "";
    [ObservableProperty] private string _versionCode = "";
    [ObservableProperty] private string _sharedUserId = "";
    [ObservableProperty] private string _minSdk = "";
    [ObservableProperty] private string _targetSdk = "";
    [ObservableProperty] private string _maxSdk = "";
    [ObservableProperty] private string _compileSdk = "";
    [ObservableProperty] private string _appLabel = "";
    [ObservableProperty] private string _appName = "";
    [ObservableProperty] private string _appIcon = "";
    [ObservableProperty] private string _appTheme = "";
    [ObservableProperty] private bool _debuggable;
    [ObservableProperty] private bool _allowBackup = true;
    [ObservableProperty] private bool _largeHeap;
    [ObservableProperty] private bool _hardwareAccelerated;
    [ObservableProperty] private bool _usesCleartextTraffic;
    [ObservableProperty] private bool _extractNativeLibs;
    [ObservableProperty] private bool _supportsRtl;
    [ObservableProperty] private bool _requestLegacyExternalStorage;
    [ObservableProperty] private string _launcher = "";
    [ObservableProperty] private string _permissionToAdd = "";
    [ObservableProperty] private string? _selectedCommonPermission;
    [ObservableProperty] private bool _addAsSdk23;
    [ObservableProperty] private string _featureToAdd = "";
    [ObservableProperty] private string _componentFilter = "全部";

    public IReadOnlyList<string> ComponentFilters { get; } = ["全部", "Activity", "Service", "Receiver", "Provider"];

    public bool IsOverview => SelectedTab == "overview";
    public bool IsPermissions => SelectedTab == "permissions";
    public bool IsComponents => SelectedTab == "components";
    public bool IsXml => SelectedTab == "xml";
    public bool ShowOverview => HasApk && IsOverview;
    public bool ShowPermissions => HasApk && IsPermissions;
    public bool ShowComponents => HasApk && IsComponents;
    public bool ShowXml => HasApk && IsXml;
    public string PermissionCountLabel => $"{Permissions.Count} 项权限";
    public string FeatureCountLabel => $"{Features.Count} 项特性";
    public string ComponentCountLabel => $"{Components.Count} 个组件";

    public IEnumerable<ManifestComponentRow> VisibleComponents =>
        ComponentFilter switch
        {
            "Activity" => Components.Where(c => c.Kind is "activity" or "activity-alias"),
            "Service" => Components.Where(c => c.Kind == "service"),
            "Receiver" => Components.Where(c => c.Kind == "receiver"),
            "Provider" => Components.Where(c => c.Kind == "provider"),
            _ => Components
        };

    public void Reset(ApkInfo? apk)
    {
        HasApk = apk is not null;
        Loaded = false;
        Dirty = false;
        _doc = null;
        _xmlEdited = false;
        XmlText = "";
        XmlGoTo = null;
        XmlSearchQuery = "";
        PackageName = VersionName = VersionCode = SharedUserId = "";
        MinSdk = TargetSdk = MaxSdk = CompileSdk = "";
        AppLabel = AppName = AppIcon = AppTheme = Launcher = "";
        Debuggable = LargeHeap = HardwareAccelerated = UsesCleartextTraffic = ExtractNativeLibs =
            SupportsRtl = RequestLegacyExternalStorage = false;
        AllowBackup = true;
        Permissions.Clear();
        Features.Clear();
        Components.Clear();
        Status = apk is null ? "还没有打开 APK。" : "进入此页时解码 AndroidManifest.xml。";
        OnPropertyChanged(nameof(PermissionCountLabel));
        OnPropertyChanged(nameof(FeatureCountLabel));
        OnPropertyChanged(nameof(ComponentCountLabel));
        OnPropertyChanged(nameof(VisibleComponents));
        _dirtyChanged();
    }

    public async Task EnsureLoadedAsync()
    {
        if (!HasApk || Loaded || !_engine.IsRunning) return;
        await LoadAsync(false);
    }

    [RelayCommand]
    private async Task ReloadAsync() => await LoadAsync(true);

    private async Task LoadAsync(bool reload)
    {
        if (!_engine.IsRunning || !HasApk) return;
        Busy = true;
        Status = "正在解码清单…";
        try
        {
            var payload = await _engine.ManifestAsync(reload);
            ApplyXml(payload.Xml, payload.Dirty);
            Loaded = true;
            Status = reload ? "已从 APK 重新加载。" : $"已解码  ·  {payload.AttrCount} 个属性 ID";
            Log(reload ? "清单已重新加载" : "已解码 AndroidManifest.xml");
        }
        catch (Exception ex)
        {
            Status = ex.Message;
            Log("清单解码失败：" + ex.Message);
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand]
    public async Task SaveAsync()
    {
        if (_doc is null) return;
        if (IsXml && _xmlEdited && !TryParseXml(XmlText, out var err))
        {
            Status = err;
            return;
        }
        FlushXmlTab();
        Busy = true;
        try
        {
            var xml = ManifestXml.Serialize(_doc);
            var payload = await _engine.SaveManifestAsync(xml);
            ApplyXml(payload.Xml, true);
            Status = payload.Size > 0 ? $"已写入引擎  ·  {payload.Size} 字节" : "已写入引擎";
            Log("清单已保存，导出 APK 时会替换 AndroidManifest.xml");
        }
        catch (Exception ex)
        {
            Status = ex.Message;
            Log("保存清单失败：" + ex.Message);
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand]
    private void SelectTab(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        SelectedTab = id;
    }

    [RelayCommand]
    private void AddPermission()
    {
        var name = (PermissionToAdd ?? "").Trim();
        if (name.Length == 0) name = (SelectedCommonPermission ?? "").Trim();
        if (name.Length == 0 || _doc?.Root is null) return;
        if (Permissions.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            Status = "已经有这条权限。";
            return;
        }
        ManifestXml.AddPermission(_doc, name, AddAsSdk23);
        PermissionToAdd = "";
        MarkDirty();
        RefreshLists();
        Status = "已添加 " + name;
    }

    [RelayCommand]
    private void RemovePermission(ManifestPermissionRow? row)
    {
        if (row is null || _doc is null) return;
        ManifestXml.Permissions(_doc)
            .FirstOrDefault(e => ManifestXml.AndroidAttr(e, "name") == row.Name
                                 && KindOf(e) == row.Kind)
            ?.Remove();
        MarkDirty();
        RefreshLists();
    }

    [RelayCommand]
    private void AddFeature()
    {
        var name = (FeatureToAdd ?? "").Trim();
        if (name.Length == 0 || _doc?.Root is null) return;
        if (Features.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            Status = "已经有这条 uses-feature。";
            return;
        }
        ManifestXml.AddFeature(_doc, name);
        FeatureToAdd = "";
        MarkDirty();
        RefreshLists();
    }

    [RelayCommand]
    private void RemoveFeature(ManifestFeatureRow? row)
    {
        if (row is null || _doc is null) return;
        ManifestXml.Features(_doc)
            .FirstOrDefault(e => ManifestXml.AndroidAttr(e, "name") == row.Name)
            ?.Remove();
        MarkDirty();
        RefreshLists();
    }

    [RelayCommand]
    private void ApplyXml()
    {
        if (!TryParseXml(XmlText, out var err))
        {
            Status = err;
            return;
        }
        _xmlEdited = false;
        MarkDirty();
        Status = "XML 已应用到结构化页。";
    }

    [RelayCommand]
    private void RevealComponent(ManifestComponentRow? row)
    {
        if (row is null) return;
        SelectedTab = "xml";
        XmlGoTo = null;
        XmlGoTo = row.Name;
    }

    internal void SetComponentAndroid(ManifestComponentRow row, string attr, bool value)
    {
        if (_syncing || _doc is null) return;
        var el = ManifestXml.Components(_doc).FirstOrDefault(e =>
            e.Name.LocalName == row.Kind && ManifestXml.AndroidAttr(e, "name") == row.Name);
        if (el is null) return;
        ManifestXml.SetAndroid(el, attr, value ? "true" : "false");
        MarkDirty();
    }

    internal void SetFeatureRequired(ManifestFeatureRow row, bool value)
    {
        if (_syncing || _doc is null) return;
        var el = ManifestXml.Features(_doc)
            .FirstOrDefault(e => ManifestXml.AndroidAttr(e, "name") == row.Name);
        if (el is null) return;
        ManifestXml.SetAndroid(el, "required", value ? "true" : "false");
        MarkDirty();
    }

    partial void OnSelectedTabChanged(string value)
    {
        if (_syncing) return;
        FlushXmlTab();
        if (value == "xml" && _doc is not null && !_xmlEdited)
        {
            _syncing = true;
            XmlText = ManifestXml.Serialize(_doc);
            _syncing = false;
        }
    }

    partial void OnXmlTextChanged(string value)
    {
        if (_syncing) return;
        _xmlEdited = true;
        MarkDirty();
    }

    partial void OnComponentFilterChanged(string value) =>
        OnPropertyChanged(nameof(VisibleComponents));

    partial void OnPackageNameChanged(string value) => SetRootPlain("package", value);
    partial void OnSharedUserIdChanged(string value) => SetRootAndroid("sharedUserId", value);
    partial void OnVersionNameChanged(string value) => SetRootAndroid("versionName", value);
    partial void OnVersionCodeChanged(string value) => SetRootAndroid("versionCode", value);
    partial void OnCompileSdkChanged(string value) => SetRootAndroid("compileSdkVersion", value);
    partial void OnMinSdkChanged(string value) => SetSdk("minSdkVersion", value);
    partial void OnTargetSdkChanged(string value) => SetSdk("targetSdkVersion", value);
    partial void OnMaxSdkChanged(string value) => SetSdk("maxSdkVersion", value);
    partial void OnAppLabelChanged(string value) => SetApp("label", value);
    partial void OnAppNameChanged(string value) => SetApp("name", value);
    partial void OnAppIconChanged(string value) => SetApp("icon", value);
    partial void OnAppThemeChanged(string value) => SetApp("theme", value);
    partial void OnDebuggableChanged(bool value) => SetAppBool("debuggable", value);
    partial void OnAllowBackupChanged(bool value) => SetAppBool("allowBackup", value);
    partial void OnLargeHeapChanged(bool value) => SetAppBool("largeHeap", value);
    partial void OnHardwareAcceleratedChanged(bool value) => SetAppBool("hardwareAccelerated", value);
    partial void OnUsesCleartextTrafficChanged(bool value) => SetAppBool("usesCleartextTraffic", value);
    partial void OnExtractNativeLibsChanged(bool value) => SetAppBool("extractNativeLibs", value);
    partial void OnSupportsRtlChanged(bool value) => SetAppBool("supportsRtl", value);
    partial void OnRequestLegacyExternalStorageChanged(bool value) =>
        SetAppBool("requestLegacyExternalStorage", value);

    partial void OnDirtyChanged(bool value) => _dirtyChanged();

    private void ApplyXml(string xml, bool dirty)
    {
        if (!TryParseXml(xml, out var err))
        {
            Status = err;
            return;
        }
        _xmlEdited = false;
        Dirty = dirty;
        _dirtyChanged();
    }

    private bool TryParseXml(string xml, out string error)
    {
        error = "";
        try
        {
            var doc = ManifestXml.Parse(xml);
            if (doc.Root is null || doc.Root.Name.LocalName != "manifest")
            {
                error = "根元素必须是 manifest。";
                return false;
            }
            _doc = doc;
            ReadIntoFields();
            return true;
        }
        catch (Exception ex)
        {
            error = "XML 无法解析：" + ex.Message;
            return false;
        }
    }

    private void ReadIntoFields()
    {
        if (_doc?.Root is null) return;
        _syncing = true;
        var root = _doc.Root;
        var app = ManifestXml.Application(_doc);
        var sdk = root.Elements().FirstOrDefault(e => e.Name.LocalName == "uses-sdk");
        PackageName = ManifestXml.PlainAttr(root, "package");
        VersionName = ManifestXml.AndroidAttr(root, "versionName");
        VersionCode = ManifestXml.AndroidAttr(root, "versionCode");
        SharedUserId = ManifestXml.AndroidAttr(root, "sharedUserId");
        CompileSdk = ManifestXml.AndroidAttr(root, "compileSdkVersion");
        MinSdk = ManifestXml.AndroidAttr(sdk, "minSdkVersion");
        TargetSdk = ManifestXml.AndroidAttr(sdk, "targetSdkVersion");
        MaxSdk = ManifestXml.AndroidAttr(sdk, "maxSdkVersion");
        AppLabel = ManifestXml.AndroidAttr(app, "label");
        AppName = ManifestXml.AndroidAttr(app, "name");
        AppIcon = ManifestXml.AndroidAttr(app, "icon");
        AppTheme = ManifestXml.AndroidAttr(app, "theme");
        Debuggable = ManifestXml.IsTrue(ManifestXml.AndroidAttr(app, "debuggable"));
        AllowBackup = ManifestXml.AndroidAttr(app, "allowBackup") is not { Length: > 0 } backup
            || ManifestXml.IsTrue(backup);
        LargeHeap = ManifestXml.IsTrue(ManifestXml.AndroidAttr(app, "largeHeap"));
        HardwareAccelerated = ManifestXml.AndroidAttr(app, "hardwareAccelerated") is not { Length: > 0 } hw
            || ManifestXml.IsTrue(hw);
        UsesCleartextTraffic = ManifestXml.IsTrue(ManifestXml.AndroidAttr(app, "usesCleartextTraffic"));
        ExtractNativeLibs = ManifestXml.AndroidAttr(app, "extractNativeLibs") is not { Length: > 0 } so
            || ManifestXml.IsTrue(so);
        SupportsRtl = ManifestXml.IsTrue(ManifestXml.AndroidAttr(app, "supportsRtl"));
        RequestLegacyExternalStorage =
            ManifestXml.IsTrue(ManifestXml.AndroidAttr(app, "requestLegacyExternalStorage"));
        XmlText = ManifestXml.Serialize(_doc);
        _syncing = false;
        RefreshLists();
    }

    private void RefreshLists()
    {
        if (_doc is null) return;
        Permissions.Clear();
        foreach (var el in ManifestXml.Permissions(_doc))
        {
            Permissions.Add(new ManifestPermissionRow
            {
                Name = ManifestXml.AndroidAttr(el, "name"),
                Kind = KindOf(el),
                MaxSdk = ManifestXml.AndroidAttr(el, "maxSdkVersion")
            });
        }

        Features.Clear();
        foreach (var el in ManifestXml.Features(_doc))
        {
            var row = new ManifestFeatureRow { Owner = this, Name = ManifestXml.AndroidAttr(el, "name") };
            var gl = ManifestXml.AndroidAttr(el, "glEsVersion");
            if (string.IsNullOrWhiteSpace(row.Name) && gl.Length > 0) row.Name = "OpenGL ES " + gl;
            row.GlEsVersion = gl;
            row.Syncing = true;
            row.Required = ManifestXml.AndroidAttr(el, "required") is not { Length: > 0 } req
                           || ManifestXml.IsTrue(req);
            row.Syncing = false;
            Features.Add(row);
        }

        Components.Clear();
        string launcher = "";
        foreach (var el in ManifestXml.Components(_doc))
        {
            var row = new ManifestComponentRow
            {
                Owner = this,
                Kind = el.Name.LocalName,
                Name = ManifestXml.AndroidAttr(el, "name"),
                Launcher = ManifestXml.IsLauncher(el)
            };
            if (row.Launcher && launcher.Length == 0) launcher = row.Name;
            row.Syncing = true;
            var exported = ManifestXml.AndroidAttr(el, "exported");
            row.Exported = ManifestXml.IsTrue(exported);
            var enabled = ManifestXml.AndroidAttr(el, "enabled");
            row.Enabled = enabled.Length == 0 || ManifestXml.IsTrue(enabled);
            row.Syncing = false;
            Components.Add(row);
        }
        _syncing = true;
        Launcher = launcher;
        _syncing = false;
        OnPropertyChanged(nameof(PermissionCountLabel));
        OnPropertyChanged(nameof(FeatureCountLabel));
        OnPropertyChanged(nameof(ComponentCountLabel));
        OnPropertyChanged(nameof(VisibleComponents));
        if (IsXml && !_xmlEdited)
        {
            _syncing = true;
            XmlText = ManifestXml.Serialize(_doc);
            _syncing = false;
        }
    }

    private void FlushXmlTab()
    {
        if (!_xmlEdited) return;
        if (TryParseXml(XmlText, out var err))
        {
            _xmlEdited = false;
            MarkDirty();
        }
        else Status = err;
    }

    private void SetRootPlain(string name, string value)
    {
        if (_syncing || _doc?.Root is null) return;
        ManifestXml.SetPlain(_doc.Root, name, value);
        MarkDirty();
    }

    private void SetRootAndroid(string name, string value)
    {
        if (_syncing || _doc?.Root is null) return;
        ManifestXml.SetAndroid(_doc.Root, name, value);
        MarkDirty();
    }

    private void SetSdk(string name, string value)
    {
        if (_syncing || _doc?.Root is null) return;
        var sdk = ManifestXml.EnsureUsesSdk(_doc);
        ManifestXml.SetAndroid(sdk, name, value);
        MarkDirty();
    }

    private void SetApp(string name, string value)
    {
        if (_syncing || _doc is null) return;
        ManifestXml.SetAndroid(ManifestXml.EnsureApplication(_doc), name, value);
        MarkDirty();
    }

    private void SetAppBool(string name, bool value)
    {
        if (_syncing || _doc is null) return;
        ManifestXml.SetAndroid(ManifestXml.EnsureApplication(_doc), name, value ? "true" : "false");
        MarkDirty();
    }

    private void MarkDirty()
    {
        Dirty = true;
        if (!IsXml && _doc is not null)
        {
            _syncing = true;
            XmlText = ManifestXml.Serialize(_doc);
            _syncing = false;
            _xmlEdited = false;
        }
    }

    private static string KindOf(XElement el) =>
        el.Name.LocalName == "uses-permission-sdk-23" ? "sdk23" : "normal";
}

public sealed record ManifestTab(string Id, string Title);

public sealed class ManifestPermissionRow
{
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "normal";
    public string MaxSdk { get; init; } = "";
    public string KindLabel => Kind == "sdk23" ? "API 23+" : "普通";
    public string Meta => string.IsNullOrEmpty(MaxSdk) ? KindLabel : $"{KindLabel}  ·  maxSdk {MaxSdk}";
}

public sealed partial class ManifestFeatureRow : ObservableObject
{
    public required ManifestViewModel Owner { get; init; }
    public string Name { get; set; } = "";
    public string GlEsVersion { get; set; } = "";
    public bool Syncing { get; set; }
    [ObservableProperty] private bool _required = true;

    public string Meta => string.IsNullOrEmpty(GlEsVersion) ? (Required ? "必需" : "可选") : "OpenGL " + GlEsVersion;

    partial void OnRequiredChanged(bool value)
    {
        if (!Syncing) Owner.SetFeatureRequired(this, value);
        OnPropertyChanged(nameof(Meta));
    }
}

public sealed partial class ManifestComponentRow : ObservableObject
{
    public required ManifestViewModel Owner { get; init; }
    public string Kind { get; init; } = "";
    public string Name { get; init; } = "";
    public bool Launcher { get; init; }
    public bool Syncing { get; set; }
    [ObservableProperty] private bool _exported;
    [ObservableProperty] private bool _enabled = true;

    public string KindLabel => ManifestXml.KindLabel(Kind);

    partial void OnExportedChanged(bool value)
    {
        if (!Syncing) Owner.SetComponentAndroid(this, "exported", value);
    }

    partial void OnEnabledChanged(bool value)
    {
        if (!Syncing) Owner.SetComponentAndroid(this, "enabled", value);
    }
}
