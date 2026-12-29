using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ApkEditor.Core;

public sealed class EngineException : Exception
{
    public EngineException(string message) : base(message) { }
}

public sealed class EngineClient : IAsyncDisposable, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly KillOnCloseJob _job = new();
    private Process? _process;
    private StreamWriter? _stdin;
    private StreamReader? _stdout;
    private long _nextId = 1;
    private int _disposed;

    public bool IsRunning => _process is { HasExited: false };
    public string? JarPath { get; private set; }
    public string? LastError { get; private set; }
    public event Action<string>? Log;

    public async Task<bool> RestartAsync(string? javaPath = null, string? heap = null, CancellationToken ct = default)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            LastError = "引擎客户端已关闭";
            return false;
        }

        await StopProcessAsync();
        return await StartAsync(javaPath, heap, ct);
    }

    public async Task<bool> StartAsync(string? javaPath = null, string? heap = null, CancellationToken ct = default)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            LastError = "引擎客户端已关闭";
            return false;
        }

        if (IsRunning) return true;
        JarPath = FindJar();
        if (JarPath is null)
        {
            LastError = "还没有编译 DEX 引擎。请先运行仓库根目录的 build.ps1。";
            Log?.Invoke(LastError);
            return false;
        }

        var java = ResolveJava(javaPath);
        var xmx = string.IsNullOrWhiteSpace(heap) ? "4g" : heap.Trim();
        if (!xmx.StartsWith("-Xmx", StringComparison.OrdinalIgnoreCase)) xmx = "-Xmx" + xmx;
        var psi = new ProcessStartInfo
        {
            FileName = java,
            Arguments = $"{xmx} -Dfile.encoding=UTF-8 -jar \"{JarPath}\"",
            WorkingDirectory = Path.GetDirectoryName(JarPath) ?? AppContext.BaseDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false)
        };

        try
        {
            _process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            _process.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data)) Log?.Invoke(e.Data);
            };
            _process.Exited += (_, _) => Log?.Invoke("引擎进程已退出");
            if (!_process.Start())
            {
                LastError = "无法启动 Java 引擎进程";
                StopProcess();
                return false;
            }
            _job.Assign(_process);
            _process.BeginErrorReadLine();
            _stdin = _process.StandardInput;
            _stdout = _process.StandardOutput;
            var ping = await CallAsync<PingInfo>("ping", null, ct);
            Log?.Invoke($"引擎就绪  {ping.Name} {ping.Version}  ·  {ping.Smali}");
            LastError = null;
            return true;
        }
        catch (Exception ex)
        {
            LastError = "启动引擎失败：" + ex.Message + "（需要本机 Java 17+）";
            Log?.Invoke(LastError);
            StopProcess();
            return false;
        }
    }

    public Task<ApkInfo> OpenAsync(string apk, CancellationToken ct = default) =>
        CallAsync<ApkInfo>("open", new() { ["apk"] = apk }, ct);

    public Task<ApkInfo> InspectAsync(CancellationToken ct = default) =>
        CallAsync<ApkInfo>("inspect", null, ct);

    public Task<SearchResults> SearchAsync(string dex, string query, string scope, int limit = 300, CancellationToken ct = default) =>
        CallAsync<SearchResults>("search", new() { ["dex"] = dex, ["query"] = query, ["scope"] = scope, ["limit"] = limit }, ct);

    public Task<ClassList> ClassesAsync(string dex, string? query = null, CancellationToken ct = default) =>
        CallAsync<ClassList>("classes", new() { ["dex"] = dex, ["query"] = query ?? "" }, ct);

    public Task<MethodList> MethodsAsync(string dex, string type, CancellationToken ct = default) =>
        CallAsync<MethodList>("methods", new() { ["dex"] = dex, ["type"] = type }, ct);

    public Task<SmaliPayload> SmaliAsync(string dex, string type, CancellationToken ct = default) =>
        CallAsync<SmaliPayload>("smali", new() { ["dex"] = dex, ["type"] = type }, ct);

    public Task<JsonElement> SaveSmaliAsync(string dex, string smali, CancellationToken ct = default) =>
        CallAsync<JsonElement>("save-smali", new() { ["dex"] = dex, ["smali"] = smali }, ct);

    public Task<RuleRunResult> ApplyRulesAsync(IEnumerable<PatchRule> rules, CancellationToken ct = default) =>
        CallAsync<RuleRunResult>("apply-rules", new() { ["rules"] = rules }, ct);

    public Task<ExportResult> ExportAsync(string output, bool zipalign = true, object? sign = null, CancellationToken ct = default) =>
        CallAsync<ExportResult>("export", new() { ["out"] = output, ["zipalign"] = zipalign, ["sign"] = sign }, ct);

    public Task<SigningCheckResult> CheckSigningAsync(object sign, CancellationToken ct = default) =>
        CallAsync<SigningCheckResult>("check-signing", new() { ["sign"] = sign }, ct);

    public Task<ManifestPayload> ManifestAsync(bool reload = false, CancellationToken ct = default) =>
        CallAsync<ManifestPayload>("manifest", new() { ["reload"] = reload }, ct);

    public Task<ManifestPayload> SaveManifestAsync(string xml, CancellationToken ct = default) =>
        CallAsync<ManifestPayload>("save-manifest", new() { ["xml"] = xml }, ct);

    public Task<BundleInfo> InspectBundleAsync(string path, CancellationToken ct = default) =>
        CallAsync<BundleInfo>("inspect-bundle", new() { ["path"] = path }, ct);

    public Task<ConvertResult> ConvertAsync(
        string path,
        string to,
        string output,
        bool compress = false,
        IEnumerable<string>? obbs = null,
        object? sign = null,
        CancellationToken ct = default) =>
        CallAsync<ConvertResult>("convert", new()
        {
            ["path"] = path,
            ["to"] = to,
            ["out"] = output,
            ["compress"] = compress,
            ["obbs"] = obbs?.Where(p => !string.IsNullOrWhiteSpace(p)).ToList() ?? [],
            ["sign"] = sign
        }, ct);

    public Task CloseApkAsync(CancellationToken ct = default) =>
        CallAsync<JsonElement>("close", null, ct);

    public async Task<T> CallAsync<T>(string cmd, Dictionary<string, object?>? args, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (!IsRunning || _stdin is null || _stdout is null)
                throw new EngineException(LastError ?? "引擎未启动");

            var id = Interlocked.Increment(ref _nextId);
            var node = new JsonObject { ["id"] = id, ["cmd"] = cmd };
            if (args is not null)
            {
                foreach (var (k, v) in args)
                {
                    node[k] = v is null ? null : JsonSerializer.SerializeToNode(v, JsonOptions);
                }
            }

            var line = node.ToJsonString(JsonOptions);
            await _stdin.WriteLineAsync(line.AsMemory(), ct);
            await _stdin.FlushAsync(ct);
            var responseLine = await _stdout.ReadLineAsync(ct);
            if (responseLine is null)
                throw new EngineException("引擎没有返回数据（进程可能已退出）");

            var parsed = JsonSerializer.Deserialize<EngineResponse<T>>(responseLine, JsonOptions);
            if (parsed is null) throw new EngineException("引擎返回了无法解析的 JSON");
            if (parsed.Id != id)
                throw new EngineException($"引擎返回了不匹配的响应（期望 {id}，收到 {parsed.Id}）");
            if (!parsed.Ok) throw new EngineException(parsed.Error ?? "引擎命令失败");
            if (parsed.Data is null) throw new EngineException("引擎没有返回 data");
            return parsed.Data;
        }
        finally
        {
            _gate.Release();
        }
    }

    public static string? FindJar()
    {
        var names = new[] { "apk-engine.jar" };
        foreach (var dir in CandidateDirs())
        {
            foreach (var name in names)
            {
                var p = Path.Combine(dir, name);
                if (File.Exists(p)) return p;
                p = Path.Combine(dir, "engine", name);
                if (File.Exists(p)) return p;
                p = Path.Combine(dir, "engine", "build", "libs", name);
                if (File.Exists(p)) return p;
            }
        }
        return null;
    }

    private static IEnumerable<string> CandidateDirs()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        void add(string? p)
        {
            if (string.IsNullOrWhiteSpace(p)) return;
            try
            {
                var full = Path.GetFullPath(p);
                if (seen.Add(full) && Directory.Exists(full)) list.Add(full);
            }
            catch
            {
                // ignore invalid paths
            }
        }

        add(AppContext.BaseDirectory);
        add(Directory.GetCurrentDirectory());
        var cur = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && cur is not null; i++, cur = cur.Parent)
        {
            add(cur.FullName);
        }

        return list;
    }

    public static string DetectJava() => ResolveJava(null);

    public static string ResolveJava(string? overridePath)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            var p = overridePath.Trim().Trim('"');
            if (File.Exists(p)) return p;
            var nested = Path.Combine(p, "bin", "java.exe");
            if (File.Exists(nested)) return nested;
        }

        var home = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrWhiteSpace(home))
        {
            var exe = Path.Combine(home, "bin", "java.exe");
            if (File.Exists(exe)) return exe;
        }
        return "java";
    }

    public static string? FindKeytool(string? javaPath = null)
    {
        var java = ResolveJava(javaPath);
        var dir = Path.GetDirectoryName(java);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            var kt = Path.Combine(dir, "keytool.exe");
            if (File.Exists(kt)) return kt;
        }
        var home = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrWhiteSpace(home))
        {
            var kt = Path.Combine(home, "bin", "keytool.exe");
            if (File.Exists(kt)) return kt;
        }
        return null;
    }

    private async Task StopProcessAsync()
    {
        StopProcess();
        await Task.CompletedTask;
    }

    private void StopProcess()
    {
        var stdin = _stdin;
        _stdin = null;
        _stdout = null;
        try { stdin?.Close(); } catch { /* ignore */ }

        var process = _process;
        _process = null;
        if (process is { HasExited: false })
        {
            try { process.Kill(entireProcessTree: true); } catch { /* ignore */ }
            try { process.WaitForExit(5000); } catch { /* ignore */ }
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(3000);
                }
                catch { /* ignore */ }
            }
        }
        try { process?.Dispose(); } catch { /* ignore */ }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        StopProcess();
        _job.Dispose();
        _gate.Dispose();
        GC.SuppressFinalize(this);
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Windows job that kills assigned children when this handle is closed
    /// (normal exit, crash, or the parent process disappearing).
    /// </summary>
    private sealed class KillOnCloseJob : IDisposable
    {
        private const int JobObjectExtendedLimitInfoClass = 9;
        private const uint JobObjectLimitKillOnJobClose = 0x2000;
        private IntPtr _handle;

        public KillOnCloseJob()
        {
            _handle = CreateJobObject(IntPtr.Zero, null);
            if (_handle == IntPtr.Zero) return;
            var info = new JobObjectExtendedLimitInformation
            {
                BasicLimitInformation = new JobObjectBasicLimitInformation
                {
                    LimitFlags = JobObjectLimitKillOnJobClose
                }
            };
            var size = Marshal.SizeOf<JobObjectExtendedLimitInformation>();
            var ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(info, ptr, false);
                SetInformationJobObject(_handle, JobObjectExtendedLimitInfoClass, ptr, (uint)size);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        public void Assign(Process process)
        {
            if (_handle == IntPtr.Zero || process.HasExited) return;
            AssignProcessToJobObject(_handle, process.Handle);
        }

        public void Dispose()
        {
            if (_handle == IntPtr.Zero) return;
            CloseHandle(_handle);
            _handle = IntPtr.Zero;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr attributes, string? name);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint infoLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        private struct JobObjectBasicLimitInformation
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IoCounters
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JobObjectExtendedLimitInformation
        {
            public JobObjectBasicLimitInformation BasicLimitInformation;
            public IoCounters IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }
    }
}
