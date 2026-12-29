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
    // Published arrays are never mutated, so background searches can share them.
    private (string Dex, string Type)[] _allClasses = [];
    private int _treeGen;
    private bool _loadingTree;
    private int _filterGen;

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
    [ObservableProperty] private string _busyText = "";
    [ObservableProperty] private MethodRow? _selectedMethod;
    [ObservableProperty] private string _searchScope = "类名";
    [ObservableProperty] private string _searchStatus = "";
    [ObservableProperty] private bool _showSearchResults;

    public bool HasClass => !string.IsNullOrWhiteSpace(SelectedClass);
    public bool IsNameFilter => SearchScope is "类名";

    public void Reset(ApkInfo? apk)
    {
        _treeGen++;
        Busy = false;
        BusyText = "";
        _allClasses = [];
        DexFiles.Clear();
        DexOptions.Clear();
        Tree.Clear();
        Methods.Clear();
        SearchHits.Clear();
        SelectedClass = null;
        SmaliText = "";
        ClassDirty = false;
        ShowSearchResults = false;
        SearchStatus = "";
        Interlocked.Increment(ref _filterGen);
        ClassFilter = "";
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
        Interlocked.Increment(ref _filterGen);
        SelectedDex = DexFiles.FirstOrDefault(d => d.Name == value);
        ResetSearchResults();
        if (!_loadingTree && _allClasses.Length > 0) RebuildTree();
        if (IsNameFilter && !string.IsNullOrWhiteSpace(ClassFilter) && _allClasses.Length > 0)
            _ = SearchClassesLocalAsync();
    }

    partial void OnClassFilterChanged(string value)
    {
        var gen = Interlocked.Increment(ref _filterGen);
        if (!IsNameFilter || string.IsNullOrWhiteSpace(value))
        {
            ResetSearchResults();
            return;
        }
        _ = DebouncedClassSearchAsync(gen);
    }

    partial void OnSearchScopeChanged(string value)
    {
        var gen = Interlocked.Increment(ref _filterGen);
        OnPropertyChanged(nameof(IsNameFilter));
        ResetSearchResults();
        if (IsNameFilter && !string.IsNullOrWhiteSpace(ClassFilter))
            _ = DebouncedClassSearchAsync(gen);
    }

    private void ResetSearchResults()
    {
        SearchHits.Clear();
        ShowSearchResults = false;
        SearchStatus = "";
    }

    [RelayCommand]
    private void ClearSearch()
    {
        Interlocked.Increment(ref _filterGen);
        ResetSearchResults();
        ClassFilter = "";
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
            Interlocked.Increment(ref _filterGen);
            ResetSearchResults();
            return;
        }

        if (IsNameFilter)
        {
            await SearchClassesLocalAsync();
            return;
        }

        if (!_engine.IsRunning) return;
        Busy = true;
        var gen = Interlocked.Increment(ref _filterGen);
        BusyText = "正在搜索…";
        SearchStatus = "正在搜索…";
        SearchHits.Clear();
        try
        {
            var dex = SelectedDexName == "全部 DEX" ? "" : SelectedDexName;
            var result = await _engine.SearchAsync(dex, q, SearchScope, _searchLimit());
            if (gen != _filterGen) return;
            foreach (var hit in result.Hits) SearchHits.Add(hit);
            ShowSearchResults = true;
            SearchStatus = result.Count >= _searchLimit()
                ? $"找到 {result.Count} 条（已截断）"
                : $"找到 {result.Count} 条";
            Log($"搜索「{q}」({SearchScope})  {result.Count} 条");
        }
        catch (Exception ex)
        {
            if (gen != _filterGen) return;
            SearchStatus = "搜索失败：" + ex.Message;
            Log(SearchStatus);
        }
        finally
        {
            Busy = false;
            BusyText = "";
        }
    }

    private async Task DebouncedClassSearchAsync(int gen)
    {
        await Task.Delay(280);
        if (gen != _filterGen) return;
        await SearchClassesLocalAsync();
    }

    private async Task SearchClassesLocalAsync()
    {
        var q = ClassFilter?.Trim() ?? "";
        if (q.Length == 0)
        {
            ResetSearchResults();
            return;
        }

        var cap = Math.Clamp(_searchLimit(), 1, 800);
        var dexFilter = SelectedDexName == "全部 DEX" ? "" : SelectedDexName;
        var gen = Interlocked.Increment(ref _filterGen);
        var snapshot = _allClasses;
        List<SearchHit> hits;
        try
        {
            hits = await Task.Run(() => MatchClasses(snapshot, q, dexFilter, cap));
        }
        catch (Exception ex)
        {
            if (gen != _filterGen) return;
            SearchStatus = "搜索失败：" + ex.Message;
            return;
        }

        if (gen != _filterGen) return;
        SearchHits.Clear();
        foreach (var hit in hits) SearchHits.Add(hit);
        ShowSearchResults = true;
        SearchStatus = hits.Count >= cap ? $"找到 {hits.Count} 条（已截断）" : $"找到 {hits.Count} 条";
    }

    private static List<SearchHit> MatchClasses(
        (string Dex, string Type)[] classes, string q, string dexFilter, int cap)
    {
        var list = new List<SearchHit>(Math.Min(cap, 64));
        // DEX uses slash separators. Convert the query once and format only candidates.
        var descriptorQuery = q.Replace('.', '/');
        foreach (var (dex, type) in classes)
        {
            if (list.Count >= cap) break;
            if (dexFilter.Length > 0 && !string.Equals(dex, dexFilter, StringComparison.Ordinal)) continue;
            var direct = type.Contains(q, StringComparison.OrdinalIgnoreCase);
            if (!direct)
            {
                if (descriptorQuery == q) continue;
                if (!type.Contains(descriptorQuery, StringComparison.OrdinalIgnoreCase) && !type.Contains('.'))
                    continue;
            }

            var pretty = DexPretty(type);
            if (!direct && !pretty.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;

            var name = pretty;
            var dot = pretty.LastIndexOf('.');
            if (dot >= 0 && dot < pretty.Length - 1) name = pretty[(dot + 1)..];
            list.Add(new SearchHit
            {
                Kind = "class",
                Dex = dex,
                Type = type,
                Name = name,
                Preview = pretty
            });
        }

        return list;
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
        var generation = _treeGen;
        BusyText = "正在加载包树…";
        try
        {
            var classes = new List<(string Dex, string Type)>();
            foreach (var dex in DexFiles.ToList())
            {
                var list = await _engine.ClassesAsync(dex.Name);
                if (generation != _treeGen) return;
                foreach (var type in list.Classes) classes.Add((dex.Name, type));
            }
            _allClasses = classes.ToArray();
            RebuildTree();
            ClassMeta = $"包树  ·  {_allClasses.Length:N0} 个类";
            Log($"已加载类树，共 {_allClasses.Length:N0} 个类");
            if (IsNameFilter && !string.IsNullOrWhiteSpace(ClassFilter))
                await SearchClassesLocalAsync();
        }
        catch (Exception ex)
        {
            if (generation != _treeGen) return;
            Log("加载类树失败：" + ex.Message);
        }
        finally
        {
            if (generation == _treeGen)
            {
                Busy = false;
                BusyText = "";
            }
        }
    }

    private void RebuildTree()
    {
        Tree.Clear();
        IEnumerable<(string Dex, string Type)> src = _allClasses;
        if (!string.IsNullOrWhiteSpace(SelectedDexName) && SelectedDexName != "全部 DEX")
            src = _allClasses.Where(c => c.Dex == SelectedDexName);
        foreach (var root in ClassTreeBuilder.Build(src)) Tree.Add(root);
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
        BusyText = "正在读取 smali…";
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
            BusyText = "";
        }
    }

    [RelayCommand]
    public async Task SaveClassAsync()
    {
        var dex = SelectedDex?.Name
                  ?? _allClasses.FirstOrDefault(c => c.Type == SelectedClass).Dex;
        if (string.IsNullOrWhiteSpace(dex) || string.IsNullOrWhiteSpace(SelectedClass)) return;
        Busy = true;
        BusyText = "正在写回 DEX…";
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
            BusyText = "";
        }
    }

    public static string DexPretty(string type)
    {
        var s = type.Trim();
        if (s.StartsWith('L') && s.EndsWith(';')) s = s[1..^1];
        return s.Replace('/', '.');
    }
}
