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
    public string SignMode { get; set; } = "debug";
    public string KeystorePath { get; set; } = "";
    public string KeyAlias { get; set; } = "apkeditor";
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

    public static string KeysDirectory => Path.Combine(Root, "keys");

    public static string DebugKeystorePath => Path.Combine(KeysDirectory, "debug.keystore");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new AppSettings();
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Json));
    }
}
