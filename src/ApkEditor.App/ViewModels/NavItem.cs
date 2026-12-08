using ApkEditor.Core;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ApkEditor.App.ViewModels;

public enum ModuleKind
{
    Workspace,
    Dex,
    Rules,
    Manifest,
    Format,
    Plugins,
    Settings
}

public sealed class NavItem
{
    public ModuleKind Id { get; init; }
    public string Title { get; init; } = "";
    public string Glyph { get; init; } = "";
    public bool ComingSoon { get; init; }
}

public sealed class FileNode
{
    public string Name { get; init; } = "";
    public string FullPath { get; init; } = "";
    public bool IsDex { get; init; }
    public long Size { get; init; }
    public bool IsFolder { get; init; }
    public bool IsParent { get; init; }
    public int ItemCount { get; set; }
    public string Glyph => IsParent ? "\uE74A" : IsFolder ? "\uE8B7" : IsDex ? "\uE943" : "\uE8A5";
    public string SizeLabel => IsParent ? "" : IsFolder ? $"{ItemCount} 项" : SizeText.From(Size);
}

public sealed class PathSegment
{
    public string Title { get; init; } = "";
    public string Path { get; init; } = "";
}

public sealed class LogLine
{
    public DateTime Time { get; init; } = DateTime.Now;
    public string Text { get; init; } = "";
    public string Stamp => Time.ToString("HH:mm:ss");
}

public sealed class ComingSoonModel
{
    public string Title { get; init; } = "";
    public string Kicker { get; init; } = "规划中";
    public string Summary { get; init; } = "";
    public IReadOnlyList<string> Points { get; init; } = [];
}

public static class ComingSoonCatalog
{
    public static ComingSoonModel Get(ModuleKind kind) => kind switch
    {
        ModuleKind.Plugins => new ComingSoonModel
        {
            Title = "插件与规则包",
            Summary = "把一类 APK 的改法收成规则包，后续也可以挂脚本。现在一键规则已经可用，这里留给扩展点。",
            Points = ["规则包", "脚本钩子", "导入导出"]
        },
        _ => new ComingSoonModel
        {
            Title = "即将到来",
            Summary = "这一栏会留给还没做的能力，避免工具箱做成只有一个编辑器。",
            Points = ["独立模块", "不和现有流程抢界面"]
        }
    };
}

public sealed partial class MethodRow : ObservableObject
{
    public string Name { get; init; } = "";
    public string Proto { get; init; } = "";
    public string Kind { get; init; } = "";
    public bool HasCode { get; init; }
    public string Signature => Name + Proto;
}
