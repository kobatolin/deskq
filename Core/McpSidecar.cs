using System.Diagnostics;
using System.Runtime.InteropServices;

namespace desq.Core;

/// <summary>
/// MCP sidecar 进程管理：spawn Python MCP Streamable HTTP 服务
/// （输出目录 integrations/mcp/desq-pet/server.py，由 csproj 拷贝）。
/// 监听地址 / 上游 Debug API 地址 / 认证 token（复用 hermes_token）经环境变量注入，
/// Python 侧不碰 DPAPI 与 config.json；stdout/stderr 接入 DebugLog("mcp")；
/// 子进程挂 KILL_ON_JOB_CLOSE Job Object，deskq 被强杀/崩溃也会随进程回收。
/// Python 缺失或依赖未装时仅记日志，不影响主程序。
/// v1 不自动重启，崩溃状态经 /api/state.mcp 可见。
/// </summary>
public sealed class McpSidecar : IDisposable
{
    private readonly string _bind;
    private readonly int _port;
    private readonly string _apiBase;
    private readonly string? _token;
    private Process? _proc;
    private IntPtr _jobHandle;

    public McpSidecar(string bind, int port, int debugApiPort, string? token)
    {
        // 与 hermes_bind 语义对齐："+" 表示监听所有网卡
        _bind = string.IsNullOrWhiteSpace(bind) ? "127.0.0.1" : bind.Trim() == "+" ? "0.0.0.0" : bind.Trim();
        _port = port;
        _apiBase = $"http://127.0.0.1:{debugApiPort}/api";
        _token = token;
    }

    public bool Running => _proc is { HasExited: false };
    public int? Pid => Running ? _proc!.Id : null;
    public string Bind => _bind;
    public int Port => _port;

    public void Start()
    {
        var script = Path.Combine(AppContext.BaseDirectory,
            "integrations", "mcp", "desq-pet", "server.py");
        if (!File.Exists(script))
        {
            DebugLog.Error("mcp", $"server.py 不存在: {script}");
            return;
        }

        // 优先 py 启动器（-3 选最新 Python 3），其次 PATH 上的 python
        foreach (var (exe, args) in new[] { ("py", $"-3 \"{script}\""), ("python", $"\"{script}\"") })
        {
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Path.GetDirectoryName(script)!
                };
                psi.Environment["DESKQ_MCP_BIND"] = _bind;
                psi.Environment["DESKQ_MCP_PORT"] = _port.ToString();
                psi.Environment["DESKQ_API_BASE"] = _apiBase;
                if (!string.IsNullOrEmpty(_token))
                    psi.Environment["DESKQ_MCP_TOKEN"] = _token;

                var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
                proc.OutputDataReceived += (_, e) =>
                { if (e.Data != null) DebugLog.Info("mcp", e.Data); };
                proc.ErrorDataReceived += (_, e) =>
                { if (e.Data != null) DebugLog.Error("mcp", e.Data); };
                proc.Exited += (_, _) =>
                    DebugLog.Error("mcp", $"sidecar 已退出 (code={proc.ExitCode})");

                if (!proc.Start()) continue;
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                _proc = proc;
                AssignToKillOnCloseJob(proc);
                DebugLog.Info("mcp", $"sidecar 已启动: {exe} (pid={proc.Id}) 监听 {_bind}:{_port} 上游 {_apiBase}");
                return;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // 启动器不存在，尝试下一个
            }
            catch (Exception ex)
            {
                DebugLog.Error("mcp", $"sidecar 启动失败: {ex.Message}");
                return;
            }
        }
        DebugLog.Error("mcp", "未找到 Python（py / python 均不可用），MCP sidecar 未启动");
    }

    /// <summary>把子进程挂到 KILL_ON_JOB_CLOSE 的 Job Object：
    /// 即使 deskq 被 taskkill /F 或崩溃（走不到 Dispose），sidecar 也会被系统回收。</summary>
    private void AssignToKillOnCloseJob(Process proc)
    {
        try
        {
            if (_jobHandle == IntPtr.Zero)
            {
                _jobHandle = CreateJobObject(IntPtr.Zero, null);
                if (_jobHandle == IntPtr.Zero)
                {
                    DebugLog.Error("mcp", "CreateJobObject 失败，sidecar 将不受崩溃回收保护");
                    return;
                }
                var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
                var size = Marshal.SizeOf(info);
                var ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(info, ptr, false);
                    if (!SetInformationJobObject(_jobHandle, JobObjectExtendedLimitInformation, ptr, (uint)size))
                        DebugLog.Error("mcp", $"SetInformationJobObject 失败 (err={Marshal.GetLastWin32Error()})");
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
            if (!AssignProcessToJobObject(_jobHandle, proc.Handle))
                DebugLog.Error("mcp", $"AssignProcessToJobObject 失败 (err={Marshal.GetLastWin32Error()})");
        }
        catch (Exception ex)
        {
            DebugLog.Error("mcp", $"Job Object 设置失败: {ex.Message}");
        }
    }

    public void Dispose()
    {
        var proc = _proc;
        _proc = null;
        if (proc != null)
        {
            try
            {
                if (!proc.HasExited)
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(3000);
                }
            }
            catch (Exception)
            {
            }
            proc.Dispose();
        }
        if (_jobHandle != IntPtr.Zero)
        {
            CloseHandle(_jobHandle);
            _jobHandle = IntPtr.Zero;
        }
    }

    // ---------------------------------------------------------------- Job Object P/Invoke

    private const int JobObjectExtendedLimitInformation = 9;
    private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string? lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr hJob, int infoType,
        IntPtr lpJobObjectInfo, uint cbJobObjectInfoLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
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
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }
}
