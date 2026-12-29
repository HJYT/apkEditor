using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ApkEditor.Core;

public sealed class AppSettings
{
    public bool OpenLastApk { get; set; }
    public bool LogOpenByDefault { get; set; } = true;
    public bool ConfirmOnCloseDirty { get; set; } = true;
    public int RecentLimit { get; set; } = 8;

    public string ExportDirectory { get; set; } = "";
    public string ExportSuffix { get; set; } = "-edited";
    public bool ConfirmBeforeExport { get; set; } = true;
    public bool Zipalign { get; set; } = true;

    public bool SignOnExport { get; set; } = true;
    public string SignMode { get; set; } = "custom";
    public string KeystorePath { get; set; } = "";
    public string KeyAlias { get; set; } = "";
    public string StorePassword { get; set; } = "";
    public string KeyPassword { get; set; } = "";
    public bool SignV1 { get; set; } = true;
    public bool SignV2 { get; set; } = true;
    public bool SignV3 { get; set; } = true;

    public int EditorFontSize { get; set; } = 13;
    public bool EditorWordWrap { get; set; }
    public bool AutoSaveSmali { get; set; } = true;
    public int SearchLimit { get; set; } = 300;

    public string JavaPath { get; set; } = "";
    public string JavaHeap { get; set; } = "4g";
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string Root =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "apkEditor");

    public static string FilePath => Path.Combine(Root, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new AppSettings();
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new AppSettings();
            settings.StorePassword = Unprotect(settings.StorePassword);
            settings.KeyPassword = Unprotect(settings.KeyPassword);
            return settings;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Root);
        var disk = Clone(settings);
        disk.StorePassword = Protect(settings.StorePassword);
        disk.KeyPassword = Protect(settings.KeyPassword);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(disk, Json));
    }

    private static AppSettings Clone(AppSettings settings) => new()
    {
        OpenLastApk = settings.OpenLastApk,
        LogOpenByDefault = settings.LogOpenByDefault,
        ConfirmOnCloseDirty = settings.ConfirmOnCloseDirty,
        RecentLimit = settings.RecentLimit,
        ExportDirectory = settings.ExportDirectory,
        ExportSuffix = settings.ExportSuffix,
        ConfirmBeforeExport = settings.ConfirmBeforeExport,
        Zipalign = settings.Zipalign,
        SignOnExport = settings.SignOnExport,
        SignMode = settings.SignMode,
        KeystorePath = settings.KeystorePath,
        KeyAlias = settings.KeyAlias,
        StorePassword = settings.StorePassword,
        KeyPassword = settings.KeyPassword,
        SignV1 = settings.SignV1,
        SignV2 = settings.SignV2,
        SignV3 = settings.SignV3,
        EditorFontSize = settings.EditorFontSize,
        EditorWordWrap = settings.EditorWordWrap,
        AutoSaveSmali = settings.AutoSaveSmali,
        SearchLimit = settings.SearchLimit,
        JavaPath = settings.JavaPath,
        JavaHeap = settings.JavaHeap
    };

    private const string ProtectedPrefix = "dpapi:";

    private static string Protect(string? plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        if (plain.StartsWith(ProtectedPrefix, StringComparison.Ordinal)) return plain;
        var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), optionalEntropy: null, DataProtectionScope.CurrentUser);
        return ProtectedPrefix + Convert.ToBase64String(bytes);
    }

    private static string Unprotect(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return "";
        if (!stored.StartsWith(ProtectedPrefix, StringComparison.Ordinal)) return stored;
        try
        {
            var bytes = Convert.FromBase64String(stored[ProtectedPrefix.Length..]);
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(bytes, optionalEntropy: null, DataProtectionScope.CurrentUser));
        }
        catch
        {
            return "";
        }
    }
}
