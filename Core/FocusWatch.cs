using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace desq.Core;

/// <summary>
/// Focus diagnostician: periodically checks the foreground window and writes DebugLog (module=focus) when it changes and either side belongs to this process.
/// Own-process windows are matched by Handle against Application.OpenForms to get the concrete form type name
/// (all WinForms windows share the same class name, so the class name cannot tell them apart); external windows are logged as process:class:"title".
/// Used to track down "who stole focus from the chat window" problems; starts/stops under the same conditions as DebugApi.
/// </summary>
public sealed class FocusWatch : IDisposable
{
    private readonly System.Windows.Forms.Timer _timer;
    private IntPtr _last;
    private static readonly int OwnPid = Process.GetCurrentProcess().Id;

    public FocusWatch()
    {
        _timer = new System.Windows.Forms.Timer { Interval = 50 };
        _timer.Tick += (_, _) => Tick();
    }

    public void Start()
    {
        _last = GetForegroundWindow();
        _timer.Start();
        DebugLog.Info("focus", I18n.T("log.focus.started"));
    }

    private void Tick()
    {
        var now = GetForegroundWindow();
        if (now == _last) return;
        var prev = _last;
        _last = now;
        if (!IsOurs(prev) && !IsOurs(now)) return; // both ends are external windows; not interested
        DebugLog.Info("focus", $"{Describe(prev)} -> {Describe(now)}");
    }

    private static bool IsOurs(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out var pid);
        return pid == (uint)OwnPid;
    }

    private static string Describe(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "(none)";
        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == (uint)OwnPid)
        {
            // match own-process forms by Handle and report the type name; fall back to the class name when unmatched (e.g. menus/dropdowns)
            foreach (Form f in Application.OpenForms)
            {
                if (f.IsDisposed) continue;
                if (f.Handle == hwnd) return $"desq:{f.GetType().Name}";
            }
            return $"desq:<{ClassName(hwnd)}>";
        }
        string proc;
        try { proc = Process.GetProcessById((int)pid).ProcessName; }
        catch { proc = $"pid{pid}"; }
        var title = Title(hwnd);
        return title.Length > 0
            ? $"{proc}:{ClassName(hwnd)}:\"{title}\""
            : $"{proc}:{ClassName(hwnd)}";
    }

    private static string ClassName(IntPtr hwnd)
    {
        var sb = new StringBuilder(64);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string Title(IntPtr hwnd)
    {
        var len = GetWindowTextLength(hwnd);
        if (len <= 0) return "";
        var sb = new StringBuilder(len + 1);
        GetWindowText(hwnd, sb, sb.Capacity);
        var t = sb.ToString();
        return t.Length > 40 ? t[..40] + "…" : t;
    }

    public void Dispose() => _timer.Dispose();

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);
}
