using System.Runtime.InteropServices;

namespace desq.Core;

/// <summary>
/// System status sampler: CPU% (GetSystemTimes delta between two samples, immune to localized
/// performance counter names) and RAM% (GlobalMemoryStatusEx). A background thread samples on an
/// interval and caches a snapshot; Lua (pet.sys_info) and the debug API read the cache at zero cost.
/// CPU is null until the second sample (delta needs a baseline).
/// </summary>
public sealed class SystemProbe : IDisposable
{
    private readonly int _intervalMs;
    private readonly Thread _thread;
    private volatile bool _stop;
    private readonly object _lock = new();
    private Snapshot _snapshot = new(null, 0, 0);
    private ulong _prevIdle, _prevKernel, _prevUser;

    public readonly record struct Snapshot(double? Cpu, double Ram, long Ts);

    public SystemProbe(int intervalMs)
    {
        _intervalMs = Math.Max(500, intervalMs);
        _thread = new Thread(Loop) { IsBackground = true, Name = "sys-probe" };
    }

    public void Start()
    {
        _thread.Start();
        DebugLog.Info("sysprobe", I18n.T("log.sysprobe.started", _intervalMs));
    }

    /// <summary>Latest snapshot; Cpu is null before the second sample</summary>
    public Snapshot Current { get { lock (_lock) return _snapshot; } }

    private void Loop()
    {
        while (!_stop)
        {
            try { Sample(); }
            catch (Exception ex) { DebugLog.Error("sysprobe", ex.Message); }
            Thread.Sleep(_intervalMs);
        }
    }

    private void Sample()
    {
        GetSystemTimes(out var idle, out var kernel, out var user);
        ulong i = ToUInt64(idle), k = ToUInt64(kernel), u = ToUInt64(user);
        double? cpu = null;
        if (_prevKernel != 0 || _prevUser != 0)
        {
            ulong di = i - _prevIdle, dk = k - _prevKernel, du = u - _prevUser;
            ulong total = dk + du;
            // kernel time already includes idle time
            if (total > 0) cpu = Math.Round((double)(total - di) / total * 100.0, 1);
        }
        _prevIdle = i; _prevKernel = k; _prevUser = u;

        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        double ram = 0;
        if (GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
            ram = Math.Round((double)(mem.ullTotalPhys - mem.ullAvailPhys) / mem.ullTotalPhys * 100.0, 1);

        lock (_lock)
            _snapshot = new Snapshot(cpu, ram, DateTimeOffset.Now.ToUnixTimeSeconds());
    }

    private static ulong ToUInt64(FILETIME ft) => ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime;

    public void Dispose() => _stop = true;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME { public uint dwLowDateTime; public uint dwHighDateTime; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
}
