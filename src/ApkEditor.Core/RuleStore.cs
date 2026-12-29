using System.Text.Json;
using System.Text.Json.Serialization;

namespace ApkEditor.Core;

public static class RuleStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static string UserDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "apkEditor", "rules");

    public static IReadOnlyList<string> SearchDirectories()
    {
        var list = new List<string>();
        void add(string? p)
        {
            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p) && !list.Contains(p, StringComparer.OrdinalIgnoreCase))
                list.Add(p);
        }

        add(Path.Combine(AppContext.BaseDirectory, "rules"));
        add(Path.Combine(Directory.GetCurrentDirectory(), "rules", "samples"));
        add(Path.Combine(Directory.GetCurrentDirectory(), "rules"));
        var cur = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && cur is not null; i++, cur = cur.Parent)
        {
            add(Path.Combine(cur.FullName, "rules", "samples"));
            add(Path.Combine(cur.FullName, "rules"));
        }
        add(UserDirectory);
        return list;
    }

    public static List<PatchRule> LoadAll()
    {
        var byId = new Dictionary<string, PatchRule>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in SearchDirectories())
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*.json", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    var rule = JsonSerializer.Deserialize<PatchRule>(File.ReadAllText(file), Json);
                    if (rule is null) continue;
                    if (string.IsNullOrWhiteSpace(rule.Id))
                        rule.Id = Path.GetFileNameWithoutExtension(file);
                    byId[rule.Id] = rule;
                }
                catch
                {
                    // skip a bad sample rather than failing the toolbox
                }
            }
        }

        if (byId.Count == 0)
        {
            byId["sample-return-true"] = new PatchRule
            {
                Id = "sample-return-true",
                Name = "示例：方法恒返回 true",
                Description = "把 match.class / method 改成目标后再运行。",
                Enabled = false,
                Match = new RuleMatch { Class = "Lcom/example/LicenseChecker;", Method = "isLicensed", Proto = "()Z" },
                Action = new RuleAction { Type = "return-true" }
            };
        }

        return byId.Values.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static void Save(PatchRule rule)
    {
        Directory.CreateDirectory(UserDirectory);
        if (string.IsNullOrWhiteSpace(rule.Id)) rule.Id = Guid.NewGuid().ToString("N")[..8];
        var path = Path.Combine(UserDirectory, rule.Id + ".json");
        File.WriteAllText(path, JsonSerializer.Serialize(rule, Json));
    }

    public static void Delete(PatchRule rule)
    {
        var path = Path.Combine(UserDirectory, rule.Id + ".json");
        if (File.Exists(path)) File.Delete(path);
    }
}
