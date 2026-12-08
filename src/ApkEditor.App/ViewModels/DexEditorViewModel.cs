using System.Collections.ObjectModel;
using ApkEditor.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ApkEditor.App.ViewModels;

public sealed partial class DexEditorViewModel : ObservableObject
{
    private readonly EngineClient _engine;
    private readonly Func<int> _searchLimit;
    private readonly Func<bool> _autoSave;
    private readonly List<(string Dex, string Type)> _allClasses = [];
    private bool _loadingTree;

    public DexEditorViewModel(EngineClient engine, Action<string> log, Func<int>? searchLimit = null, Func<bool>? autoSave = null)
    {
        _engine = engine;
        _searchLimit = searchLimit ?? (() => 300);
        _autoSave = autoSave ?? (() => true);
        Log = log;
    }

    public Action<string> Log { get; }
    public ObservableCollection<DexFileInfo> DexFiles { get; } = [];
    public ObservableCollection<string> DexOptions { get; } = [];
    public ObservableCollection<ClassNode> Tree { get; } = [];
    public ObservableCollection<MethodRow> Methods { get; } = [];
    public ObservableCollection<SearchHit> SearchHits { get; } = [];
    public IReadOnlyList<string> SearchScopes { get; } = ["类名", "方法", "字段", "字符串", "全部"];

    [ObservableProperty] private string _selectedDexName = "全部 DEX";
    [ObservableProperty] private DexFileInfo? _selectedDex;
    [ObservableProperty] private string _classFilter = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasClass))]
    private string? _selectedClass;
    [ObservableProperty] private string _smaliText = "";
    [ObservableProperty] private string _classTitle = "选择一个类";
    [ObservableProperty] private string _classMeta = "打开 APK 后，从左侧包树进入。";
    [ObservableProperty] private bool _classDirty;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private MethodRow? _selectedMethod;
    [ObservableProperty] private string _searchScope = "类名";
    [ObservableProperty] private string _searchStatus = "";
    [ObservableProperty] private bool _showSearchResults;

    public bool HasClass => !string.IsNullOrWhiteSpace(SelectedClass);
    public bool IsNameFilter => SearchScope is "类名";

    public void Reset(ApkInfo? apk)
    {
        DexFiles.Clear();
        DexOptions.Clear();
        Tree.Clear();
        Methods.Clear();
        SearchHits.Clear();
        _allClasses.Clear();
        SelectedClass = null;
        SmaliText = "";
        ClassDirty = false;
        ShowSearchResults = false;
        ClassTitle = "选择一个类";
        ClassMeta = apk is null ? "还没有打开 APK。" : "正在加载类树…";
        if (apk is null) return;
        foreach (var dex in apk.DexFiles) DexFiles.Add(dex);
        DexOptions.Add("全部 DEX");
        foreach (var dex in apk.DexFiles) DexOptions.Add(dex.Name);
        _loadingTree = true;
        SelectedDexName = "全部 DEX";
        _loadingTree = false;
        _ = LoadTreeAsync();
    }

    public async Task SelectDexFileAsync(string dexName)
    {
        if (DexOptions.Contains(dexName)) SelectedDexName = dexName;
        await Task.CompletedTask;
    }

    partial void OnSelectedDexNameChanged(string value)
    {
        SelectedDex = DexFiles.FirstOrDefault(d => d.Name == value);
        if (!_loadingTree && _allClasses.Count > 0) RebuildTree();
    }

    partial void OnClassFilterChanged(string value)
    {
        if (IsNameFilter) ApplyNameFilter();
    }

    partial void OnSearchScopeChanged(string value)
    {
        OnPropertyChanged(nameof(IsNameFilter));
        SearchHits.Clear();
        ShowSearchResults = false;
        if (IsNameFilter) ApplyNameFilter();
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchHits.Clear();
        ShowSearchResults = false;
        SearchStatus = "";
        ClassFilter = "";
        ApplyNameFilter();
    }

    partial void OnSelectedClassChanged(string? value) => _ = LoadClassAsync(value);

    partial void OnSmaliTextChanged(string value)
    {
        if (!string.IsNullOrWhiteSpace(SelectedClass)) ClassDirty = true;
    }

    partial void OnSelectedMethodChanged(MethodRow? value)
    {
        if (value is null) return;
        RequestGoToMethod?.Invoke(value.Name, value.Proto);
    }

    public event Action<string, string>? RequestGoToMethod;

    public async void OnTreeNodeSelected(ClassNode? node)
    {
        if (node is null || node.IsPackage || string.IsNullOrWhiteSpace(node.Type)) return;
        if (ClassDirty && _autoSave() && !string.IsNullOrWhiteSpace(SelectedClass) && SelectedClass != node.Type)
            await SaveClassAsync();
        var dex = DexFiles.FirstOrDefault(d => d.Name == node.Dex);
        if (dex is not null) SelectedDex = dex;
        SelectedClass = node.Type;
    }

    [RelayCommand]
    private async Task SearchDexAsync()
    {
        var q = ClassFilter?.Trim() ?? "";
        if (q.Length == 0)
        {
            SearchHits.Clear();
            ShowSearchResults = false;
            SearchStatus = "";
            ApplyNameFilter();
            return;
        }

        if (IsNameFilter)
        {
            ApplyNameFilter();
            return;
        }

        if (!_engine.IsRunning) return;
        Busy = true;
        SearchHits.Clear();
        try
        {
            var dex = SelectedDexName == "全部 DEX" ? "" : SelectedDexName;
            var result = await _engine.SearchAsync(dex, q, SearchScope, _searchLimit());
            foreach (var hit in result.Hits) SearchHits.Add(hit);
            ShowSearchResults = true;
            SearchStatus = $"找到 {result.Count} 条";
            Log($"搜索「{q}」({SearchScope})  {result.Count} 条");
        }
        catch (Exception ex)
        {
            SearchStatus = "搜索失败：" + ex.Message;
            Log(SearchStatus);
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand]
    private async Task OpenHitAsync(SearchHit? hit)
    {
        if (hit is null) return;
        if (!string.IsNullOrWhiteSpace(hit.Dex) && DexOptions.Contains(hit.Dex))
            SelectedDexName = hit.Dex;
        if (!string.IsNullOrWhiteSpace(hit.Type))
        {
            ExpandTo(hit.Type);
            SelectedClass = hit.Type;
            if (hit.Kind == "method")
            {
                await LoadClassAsync(hit.Type);
                var name = hit.Name;
                var row = Methods.FirstOrDefault(m => name.StartsWith(m.Name, StringComparison.Ordinal));
                if (row is not null) SelectedMethod = row;
            }
        }
    }

    private async Task LoadTreeAsync()
    {
        if (!_engine.IsRunning) return;
        Busy = true;
        try
        {
            _allClasses.Clear();
            foreach (var dex in DexFiles.ToList())
            {
                var list = await _engine.ClassesAsync(dex.Name);
                foreach (var type in list.Classes) _allClasses.Add((dex.Name, type));
            }
            RebuildTree();
            ClassMeta = $"包树  ·  {_allClasses.Count:N0} 个类";
            Log($"已加载类树，共 {_allClasses.Count:N0} 个类");
        }
        catch (Exception ex)
        {
            Log("加载类树失败：" + ex.Message);
        }
        finally
        {
            Busy = false;
        }
    }

    private void RebuildTree()
    {
        Tree.Clear();
        IEnumerable<(string Dex, string Type)> src = _allClasses;
        if (!string.IsNullOrWhiteSpace(SelectedDexName) && SelectedDexName != "全部 DEX")
            src = _allClasses.Where(c => c.Dex == SelectedDexName);
        foreach (var root in ClassTreeBuilder.Build(src)) Tree.Add(root);
        ApplyNameFilter();
    }

    private void ApplyNameFilter()
    {
        ClassTreeBuilder.Filter(Tree, IsNameFilter ? ClassFilter : "");
        var n = Tree.Count(t => t.IsVisible);
        SearchStatus = IsNameFilter && !string.IsNullOrWhiteSpace(ClassFilter)
            ? $"包树已按「{ClassFilter}」过滤"
            : "";
        OnPropertyChanged(nameof(SearchStatus));
        _ = n;
    }

    private void ExpandTo(string type)
    {
        var node = Find(Tree, type);
        if (node is null) return;
        for (var p = node.Parent; p is not null; p = p.Parent)
        {
            p.IsVisible = true;
            p.IsExpanded = true;
        }
        node.IsVisible = true;
        node.IsSelected = true;
    }

    private static ClassNode? Find(IEnumerable<ClassNode> nodes, string type)
    {
        foreach (var n in nodes)
        {
            if (n.Type == type) return n;
            var inner = Find(n.Children, type);
            if (inner is not null) return inner;
        }
        return null;
    }

    private async Task LoadClassAsync(string? type)
    {
        OnPropertyChanged(nameof(HasClass));
        Methods.Clear();
        ClassDirty = false;
        if (string.IsNullOrWhiteSpace(type))
        {
            SmaliText = "";
            ClassTitle = "选择一个类";
            return;
        }

        var dex = SelectedDex?.Name
                  ?? _allClasses.FirstOrDefault(c => c.Type == type).Dex
                  ?? DexFiles.FirstOrDefault()?.Name;
        if (dex is null || !_engine.IsRunning) return;

        Busy = true;
        try
        {
            var payload = await _engine.SmaliAsync(dex, type);
            var methods = await _engine.MethodsAsync(dex, type);
            SelectedDex = DexFiles.FirstOrDefault(d => d.Name == dex) ?? SelectedDex;
            SmaliText = payload.Smali;
            ClassDirty = false;
            ClassTitle = payload.Pretty;
            ClassMeta = $"{payload.Dex}  ·  {methods.Methods.Count} 个方法";
            foreach (var m in methods.Methods)
            {
                Methods.Add(new MethodRow
                {
                    Name = m.Name,
                    Proto = m.Proto,
                    Kind = m.Kind,
                    HasCode = m.HasCode
                });
            }
        }
        catch (Exception ex)
        {
            Log("读取 smali 失败：" + ex.Message);
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand]
    public async Task SaveClassAsync()
    {
        var dex = SelectedDex?.Name
                  ?? _allClasses.FirstOrDefault(c => c.Type == SelectedClass).Dex;
        if (string.IsNullOrWhiteSpace(dex) || string.IsNullOrWhiteSpace(SelectedClass)) return;
        Busy = true;
        try
        {
            await _engine.SaveSmaliAsync(dex, SmaliText);
            ClassDirty = false;
            Log($"已写回 {DexPretty(SelectedClass)}  →  {dex}");
        }
        catch (Exception ex)
        {
            Log("保存失败：" + ex.Message);
        }
        finally
        {
            Busy = false;
        }
    }

    public static string DexPretty(string type)
    {
        var s = type.Trim();
        if (s.StartsWith('L') && s.EndsWith(';')) s = s[1..^1];
        return s.Replace('/', '.');
    }
}
