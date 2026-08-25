using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace desq.Core;

/// <summary>
/// 焦点诊断器：周期性检查前台窗口，发生切换且任一端属于本进程时写 DebugLog（module=focus）。
/// 本进程窗口经 Application.OpenForms 按 Handle 匹配出具体窗体类型名
/// （WinForms 窗口类名都一样，靠类名无法区分），外部窗口记 进程:类名:"标题"。
/// 用于定位「谁抢走了对话窗焦点」类问题，随 DebugApi 同条件启停。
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
        DebugLog.Info("focus", "FocusWatch 已启动");
    }

    private void Tick()
    {
        var now = GetForegroundWindow();
        if (now == _last) return;
        var prev = _last;
        _last = now;
        if (!IsOurs(prev) && !IsOurs(now)) return; // 两端都是外部窗口，不关心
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
            // 按 Handle 匹配本进程窗体，给出类型名；匹配不到（如菜单/下拉窗）给类名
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
