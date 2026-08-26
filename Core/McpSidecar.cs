using System.Diagnostics;
using System.Runtime.InteropServices;

namespace desq.Core;

/// <summary>
/// MCP sidecar process management: spawns the Python MCP Streamable HTTP service
/// (integrations/mcp/desq-pet/server.py in the output directory, copied by the csproj).
/// Listen address / upstream Debug API address / auth token (reuses hermes_token) are injected via environment variables;
/// the Python side never touches DPAPI or config.json; stdout/stderr are piped into DebugLog("mcp");
/// the child process is attached to a KILL_ON_JOB_CLOSE Job Object, so it is reaped with the process even if deskq is force-killed or crashes.
/// If Python is missing or dependencies are not installed, only a log entry is written; the main program is unaffected.
/// v1 does not auto-restart; crash state is visible via /api/state.mcp.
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
        // Aligned with hermes_bind semantics: "+" means listen on all interfaces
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
            DebugLog.Error("mcp", I18n.T("log.mcp.script_missing", script));
            return;
        }

        // Prefer the py launcher (-3 selects the newest Python 3), then python on PATH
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
                    DebugLog.Error("mcp", I18n.T("log.mcp.exited", proc.ExitCode));

                if (!proc.Start()) continue;
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                _proc = proc;
                AssignToKillOnCloseJob(proc);
                DebugLog.Info("mcp", I18n.T("log.mcp.started", exe, proc.Id, _bind, _port, _apiBase));
                return;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Launcher does not exist; try the next one
            }
            catch (Exception ex)
            {
                DebugLog.Error("mcp", I18n.T("log.mcp.start_failed", ex.Message));
                return;
            }
        }
        DebugLog.Error("mcp", I18n.T("log.mcp.no_python"));
    }

    /// <summary>Attach the child process to a KILL_ON_JOB_CLOSE Job Object:
    /// even if deskq is taskkill /F'd or crashes (never reaching Dispose), the sidecar is reaped by the system.</summary>
    private void AssignToKillOnCloseJob(Process proc)
    {
        try
        {
            if (_jobHandle == IntPtr.Zero)
            {
                _jobHandle = CreateJobObject(IntPtr.Zero, null);
                if (_jobHandle == IntPtr.Zero)
                {
                    DebugLog.Error("mcp", I18n.T("log.mcp.job_create_failed"));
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
                        DebugLog.Error("mcp", I18n.T("log.mcp.job_info_failed", Marshal.GetLastWin32Error()));
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
            if (!AssignProcessToJobObject(_jobHandle, proc.Handle))
                DebugLog.Error("mcp", I18n.T("log.mcp.job_assign_failed", Marshal.GetLastWin32Error()));
        }
        catch (Exception ex)
        {
            DebugLog.Error("mcp", I18n.T("log.mcp.job_failed", ex.Message));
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
