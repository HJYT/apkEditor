using System.Text.Json.Serialization;

namespace ApkEditor.Core;

public sealed class EngineResponse<T>
{
    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("data")] public T? Data { get; set; }
}

public sealed class PingInfo
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("smali")] public string Smali { get; set; } = "";
}

public sealed class SigningCheckResult
{
    [JsonPropertyName("signer")] public string Signer { get; set; } = "";
}

public sealed class ApkInfo
{
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    [JsonPropertyName("fileName")] public string FileName { get; set; } = "";
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("packageName")] public string PackageName { get; set; } = "";
    [JsonPropertyName("versionName")] public string VersionName { get; set; } = "";
    [JsonPropertyName("versionCode")] public string VersionCode { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("minSdk")] public string MinSdk { get; set; } = "";
    [JsonPropertyName("targetSdk")] public string TargetSdk { get; set; } = "";
    [JsonPropertyName("dirty")] public bool Dirty { get; set; }
    [JsonPropertyName("manifestDirty")] public bool ManifestDirty { get; set; }
    [JsonPropertyName("entryCount")] public int EntryCount { get; set; }
    [JsonPropertyName("entries")] public List<ApkEntry> Entries { get; set; } = [];
    [JsonPropertyName("dexFiles")] public List<DexFileInfo> DexFiles { get; set; } = [];
}

public sealed class ApkEntry
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("dex")] public bool Dex { get; set; }
}

public sealed class DexFileInfo
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("classCount")] public int ClassCount { get; set; }
    [JsonPropertyName("api")] public int Api { get; set; }
    [JsonPropertyName("version")] public int Version { get; set; }
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("dirty")] public bool Dirty { get; set; }
}

public sealed class ClassList
{
    [JsonPropertyName("dex")] public string Dex { get; set; } = "";
    [JsonPropertyName("classes")] public List<string> Classes { get; set; } = [];
    [JsonPropertyName("count")] public int Count { get; set; }
}

public sealed class MethodList
{
    [JsonPropertyName("dex")] public string Dex { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("methods")] public List<MethodInfo> Methods { get; set; } = [];
}

public sealed class MethodInfo
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("proto")] public string Proto { get; set; } = "";
    [JsonPropertyName("access")] public int Access { get; set; }
    [JsonPropertyName("virtual")] public bool Virtual { get; set; }
    [JsonPropertyName("hasCode")] public bool HasCode { get; set; }

    public string Signature => Name + Proto;
    public string Kind => Virtual ? "virtual" : "direct";
}

public sealed class SmaliPayload
{
    [JsonPropertyName("dex")] public string Dex { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("pretty")] public string Pretty { get; set; } = "";
    [JsonPropertyName("smali")] public string Smali { get; set; } = "";
}

public sealed class RuleRunResult
{
    [JsonPropertyName("results")] public List<RuleHit> Results { get; set; } = [];
    [JsonPropertyName("ok")] public int Ok { get; set; }
    [JsonPropertyName("fail")] public int Fail { get; set; }
    [JsonPropertyName("dirty")] public bool Dirty { get; set; }
}

public sealed class RuleHit
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = "";
    [JsonPropertyName("dex")] public string? Dex { get; set; }
    [JsonPropertyName("type")] public string? Type { get; set; }
}

public sealed class SearchResults
{
    [JsonPropertyName("hits")] public List<SearchHit> Hits { get; set; } = [];
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("query")] public string Query { get; set; } = "";
    [JsonPropertyName("scope")] public string Scope { get; set; } = "";
}

public sealed class SearchHit
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("dex")] public string Dex { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("preview")] public string Preview { get; set; } = "";

    public string KindLabel => Kind switch
    {
        "class" => "类",
        "method" => "方法",
        "field" => "字段",
        "string" => "字符串",
        _ => Kind
    };
}

public sealed class ManifestPayload
{
    [JsonPropertyName("xml")] public string Xml { get; set; } = "";
    [JsonPropertyName("dirty")] public bool Dirty { get; set; }
    [JsonPropertyName("attrCount")] public int AttrCount { get; set; }
    [JsonPropertyName("size")] public int Size { get; set; }
    [JsonPropertyName("saved")] public bool Saved { get; set; }
}

public sealed class BundleInfo
{
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    [JsonPropertyName("fileName")] public string FileName { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("packageName")] public string PackageName { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("versionName")] public string VersionName { get; set; } = "";
    [JsonPropertyName("versionCode")] public string VersionCode { get; set; } = "";
    [JsonPropertyName("minSdk")] public string MinSdk { get; set; } = "";
    [JsonPropertyName("targetSdk")] public string TargetSdk { get; set; } = "";
    [JsonPropertyName("baseName")] public string BaseName { get; set; } = "";
    [JsonPropertyName("splitCount")] public int SplitCount { get; set; }
    [JsonPropertyName("hasObb")] public bool HasObb { get; set; }
    [JsonPropertyName("obbCount")] public int ObbCount { get; set; }
    [JsonPropertyName("splits")] public List<BundleSplit> Splits { get; set; } = [];
    [JsonPropertyName("obbs")] public List<BundleObb> Obbs { get; set; } = [];

    public string KindLabel => Kind switch
    {
        "apks" => "APKS",
        "xapk" => "XAPK",
        "apk" => "APK",
        _ => Kind
    };
}

public sealed class BundleSplit
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("base")] public bool Base { get; set; }
    public string SizeLabel => SizeText.From(Size);
    public string Role => Base ? "base" : Id;
}

public sealed class BundleObb
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("size")] public long Size { get; set; }
    public string SizeLabel => SizeText.From(Size);
    public string Leaf
    {
        get
        {
            var n = Name.Replace('\\', '/');
            var i = n.LastIndexOf('/');
            return i < 0 ? n : n[(i + 1)..];
        }
    }
}

public sealed class ConvertResult
{
    [JsonPropertyName("out")] public string Out { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("sourceKind")] public string SourceKind { get; set; } = "";
    [JsonPropertyName("signed")] public bool Signed { get; set; }
}

public sealed class ExportResult
{
    [JsonPropertyName("out")] public string Out { get; set; } = "";
    [JsonPropertyName("replaced")] public int Replaced { get; set; }
    [JsonPropertyName("zipalign")] public bool Zipalign { get; set; }
    [JsonPropertyName("stored")] public int Stored { get; set; }
    [JsonPropertyName("deflated")] public int Deflated { get; set; }
    [JsonPropertyName("soAlign")] public int SoAlign { get; set; }
    [JsonPropertyName("signed")] public bool Signed { get; set; }
    [JsonPropertyName("signer")] public string? Signer { get; set; }
}

public sealed class PatchRule
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    [JsonPropertyName("name")] public string Name { get; set; } = "未命名规则";
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("enabled")] public bool Enabled { get; set; } = true;
    [JsonPropertyName("match")] public RuleMatch Match { get; set; } = new();
    [JsonPropertyName("action")] public RuleAction Action { get; set; } = new();
}

public sealed class RuleMatch
{
    [JsonPropertyName("class")] public string Class { get; set; } = "";
    [JsonPropertyName("method")] public string Method { get; set; } = "";
    [JsonPropertyName("proto")] public string? Proto { get; set; }
    [JsonPropertyName("dex")] public string? Dex { get; set; }
}

public sealed class RuleAction
{
    [JsonPropertyName("type")] public string Type { get; set; } = "return-true";
    [JsonPropertyName("smali")] public string? Smali { get; set; }
    [JsonPropertyName("registers")] public int? Registers { get; set; }
}

public static class SizeText
{
    public static string From(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.#} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024):0.##} MB";
        return $"{bytes / (1024.0 * 1024 * 1024):0.##} GB";
    }
}
