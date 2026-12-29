using System.Collections.ObjectModel;
using ApkEditor.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ApkEditor.App.ViewModels;

public sealed partial class RulesViewModel : ObservableObject
{
    private readonly EngineClient _engine;

    public RulesViewModel(EngineClient engine, Action<string> log)
    {
        _engine = engine;
        Log = log;
        Reload();
    }

    public event Action? RulesApplied;
    public Action<string> Log { get; }
    public ObservableCollection<PatchRule> Rules { get; } = [];
    public ObservableCollection<RuleHit> LastHits { get; } = [];
    public IReadOnlyList<string> ActionTypes { get; } =
    [
        "return-true",
        "return-false",
        "return-void",
        "nop-method",
        "replace-method-body",
        "insert-prologue"
    ];

    [ObservableProperty] private PatchRule? _selected;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string _status = "规则按「类 + 方法」匹配，适合一批 APK 里位置固定的函数。";

    public void Reload()
    {
        Rules.Clear();
        foreach (var rule in RuleStore.LoadAll()) Rules.Add(rule);
        Selected ??= Rules.FirstOrDefault();
        Status = $"已加载 {Rules.Count} 条规则";
    }

    [RelayCommand]
    private void NewRule()
    {
        var rule = new PatchRule
        {
            Name = "新规则",
            Enabled = true,
            Match = new RuleMatch { Class = "Lcom/example/Foo;", Method = "bar", Proto = "()Z" },
            Action = new RuleAction { Type = "return-true" }
        };
        Rules.Insert(0, rule);
        Selected = rule;
        Status = "已新建规则，填好类名和方法名后保存。";
    }

    [RelayCommand]
    private void DuplicateRule()
    {
        if (Selected is null) return;
        var copy = new PatchRule
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Name = Selected.Name + " 副本",
            Description = Selected.Description,
            Enabled = Selected.Enabled,
            Match = new RuleMatch
            {
                Class = Selected.Match.Class,
                Method = Selected.Match.Method,
                Proto = Selected.Match.Proto,
                Dex = Selected.Match.Dex
            },
            Action = new RuleAction
            {
                Type = Selected.Action.Type,
                Smali = Selected.Action.Smali,
                Registers = Selected.Action.Registers
            }
        };
        Rules.Insert(0, copy);
        Selected = copy;
    }

    [RelayCommand]
    private void SaveRule()
    {
        if (Selected is null) return;
        RuleStore.Save(Selected);
        Status = "已保存到 " + RuleStore.UserDirectory;
        Log("规则已保存：" + Selected.Name);
    }

    [RelayCommand]
    private void DeleteRule()
    {
        if (Selected is null) return;
        RuleStore.Delete(Selected);
        var gone = Selected;
        Rules.Remove(gone);
        Selected = Rules.FirstOrDefault();
        Status = "已删除 " + gone.Name;
    }

    [RelayCommand]
    public async Task ApplyEnabledAsync()
    {
        if (!_engine.IsRunning)
        {
            Status = "引擎未启动";
            return;
        }

        var batch = Rules.ToList();
        if (batch.Count == 0)
        {
            Status = "没有规则";
            return;
        }

        Busy = true;
        LastHits.Clear();
        try
        {
            var result = await _engine.ApplyRulesAsync(batch);
            if (result.Results.Any(hit => hit.Ok && hit.Dex is not null))
                RulesApplied?.Invoke();
            foreach (var hit in result.Results) LastHits.Add(hit);
            Status = $"完成  成功 {result.Ok}  ·  失败 {result.Fail}";
            Log(Status);
        }
        catch (Exception ex)
        {
            Status = "执行失败：" + ex.Message;
            Log(Status);
        }
        finally
        {
            Busy = false;
        }
    }
}
