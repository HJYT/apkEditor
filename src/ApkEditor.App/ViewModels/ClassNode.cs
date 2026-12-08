using CommunityToolkit.Mvvm.ComponentModel;

namespace ApkEditor.App.ViewModels;

public sealed partial class ClassNode : ObservableObject
{
    public string Name { get; set; } = "";
    public string FullPath { get; set; } = "";
    public string? Type { get; init; }
    public string Dex { get; init; } = "";
    public bool IsPackage { get; init; }
    public ClassNode? Parent { get; set; }
    public List<ClassNode> Children { get; } = [];

    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isVisible = true;

    public bool IsClass => !IsPackage;
}

public static class ClassTreeBuilder
{
    public static List<ClassNode> Build(IEnumerable<(string Dex, string Type)> classes)
    {
        var rootMap = new Dictionary<string, ClassNode>(StringComparer.Ordinal);
        var packages = new Dictionary<string, ClassNode>(StringComparer.Ordinal);

        foreach (var (dex, type) in classes)
        {
            var pretty = DexEditorViewModel.DexPretty(type);
            var parts = pretty.Split('.', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;

            ClassNode? parent = null;
            var acc = "";
            for (var i = 0; i < parts.Length - 1; i++)
            {
                acc = acc.Length == 0 ? parts[i] : acc + "." + parts[i];
                if (!packages.TryGetValue(acc, out var pkg))
                {
                    pkg = new ClassNode
                    {
                        Name = parts[i],
                        FullPath = acc,
                        IsPackage = true,
                        Parent = parent
                    };
                    packages[acc] = pkg;
                    if (parent is null) rootMap.TryAdd(acc, pkg);
                    else parent.Children.Add(pkg);
                }
                parent = pkg;
            }

            var cls = new ClassNode
            {
                Name = parts[^1],
                FullPath = pretty,
                Type = type,
                Dex = dex,
                IsPackage = false,
                Parent = parent
            };
            if (parent is null) rootMap.TryAdd(pretty, cls);
            else parent.Children.Add(cls);
        }

        var roots = rootMap.Values.ToList();
        foreach (var r in roots) Compact(r);
        Sort(roots);
        return roots;
    }

    public static bool Filter(IEnumerable<ClassNode> roots, string query)
    {
        var q = query.Trim();
        var any = false;
        foreach (var root in roots)
        {
            if (Apply(root, q)) any = true;
        }
        return any;
    }

    private static bool Apply(ClassNode node, string q)
    {
        var self = q.Length == 0
            || node.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
            || node.FullPath.Contains(q, StringComparison.OrdinalIgnoreCase)
            || (node.Type?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);

        var childHit = false;
        foreach (var child in node.Children)
        {
            if (Apply(child, q)) childHit = true;
        }

        var visible = q.Length == 0 || self || childHit;
        node.IsVisible = visible;
        node.IsExpanded = q.Length > 0 && node.IsPackage && childHit;
        if (q.Length == 0) node.IsExpanded = false;
        return visible;
    }

    private static void Compact(ClassNode node)
    {
        while (node.IsPackage && node.Children.Count == 1 && node.Children[0].IsPackage)
        {
            var child = node.Children[0];
            node.Name += "." + child.Name;
            node.FullPath = child.FullPath;
            node.Children.Clear();
            foreach (var grand in child.Children)
            {
                grand.Parent = node;
                node.Children.Add(grand);
            }
        }
        foreach (var child in node.Children) Compact(child);
    }

    private static void Sort(List<ClassNode> nodes)
    {
        nodes.Sort(Compare);
        foreach (var n in nodes) Sort(n.Children);
    }

    private static int Compare(ClassNode a, ClassNode b)
    {
        if (a.IsPackage != b.IsPackage) return a.IsPackage ? -1 : 1;
        return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
    }
}
