using System.ComponentModel;
using System.Reflection;

namespace desq.Core;

// The always-on avatar window: pure chrome (borderless layered topmost-noactivate), frame rendering,
// and left-drag movement. All services live in AppHost — the window notifies it via events
// (DragStarted/DragEnded/AvatarMenuRequested) and calls Host.Start()/Shutdown() from its lifecycle overrides.
public sealed class PetWindow : Form
{
    private AppHost? _host;
    private bool _dragging;
    private Point _dragOffset;
    private bool _firstFrameSeen;
    // Topmost state maintained manually: Form.TopMost is not used (its setter's SetWindowPos steals focus; see ISSUE.md)
    private bool _topMost = true;

    /// <summary>Composition root; attached right after construction, used only for Start()/Shutdown().</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal AppHost? Host { get => _host; set => _host = value; }

    /// <summary>Left-button drag in progress (Lua pet.is_dragging: avoidance logic must yield to the user)</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool IsDragging => _dragging;

    /// <summary>Startup position came from config (window_x/window_y): skip the first-frame bottom-right relocation</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool HasSavedPosition { get; set; }

    /// <summary>Left-drag started/ended (AppHost pauses/resumes the stats tick and hover card)</summary>
    internal event Action? DragStarted;
    internal event Action? DragEnded;

    /// <summary>Right-click on the avatar (AppHost opens the avatar menu at that point)</summary>
    internal event Action<Point>? AvatarMenuRequested;

    public PetWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        // Topmost via CreateParams' WS_EX_TOPMOST: the TopMost property setter's SetWindowPos
        // lacks SWP_NOACTIVATE and would steal focus (see ISSUE.md); use SetTopMost() for runtime switching
        StartPosition = FormStartPosition.Manual;
        var screen = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(screen.Right - 200, screen.Bottom - 200);
        Size = new Size(150, 150);

        // Load the embedded 256x256 icon for the window/Alt-Tab; the application icon is set via ApplicationIcon in the project file.
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("desq.icon.icon_256x256.ico")!)
        {
            Icon = new Icon(stream);
        }

        MouseDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseUp += (_, _) =>
        {
            _dragging = false;
            DragEnded?.Invoke();
        };
    }

    // ===== Window chrome: layered, toolwindow, never activated =====
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // The always-on avatar window must not take focus: otherwise after clicking the avatar / closing a menu,
            // focus stays pinned on PetWindow and steals input focus from the chat window (dragging uses mouse capture, unaffected)
            cp.ExStyle |= NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW
                          | NativeMethods.WS_EX_NOACTIVATE;
            if (_topMost) cp.ExStyle |= NativeMethods.WS_EX_TOPMOST;
            return cp;
        }
    }

    // ===== Lifecycle: the host starts/stops all runtime services =====
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _host?.Start();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _host?.Shutdown();
        base.OnFormClosing(e);
    }

    // ===== Frame rendering: push each animator frame into the layered window =====
    internal void SetFrame(Bitmap frame)
    {
        if (frame == null || IsDisposed || !IsHandleCreated) return;
        // Animator may switch status and dispose the old frame before BeginInvoke executes,
        // so a copy must be made at this synchronous point to avoid the lambda accessing a disposed Bitmap.
        Bitmap clone;
        try { clone = new Bitmap(frame); }
        catch { return; }
        try
        {
            BeginInvoke(() =>
            {
                try
                {
                    if (IsDisposed) return;
                    if (Width != clone.Width || Height != clone.Height)
                        ResizeToFrame(clone);
                    NativeMethods.SetLayeredBitmap(Handle, clone);
                }
                finally
                {
                    clone.Dispose();
                }
            });
        }
        catch
        {
            clone.Dispose();
        }
    }

    private void ResizeToFrame(Bitmap frame)
    {
        Size = new Size(frame.Width, frame.Height);
        if (_firstFrameSeen) return;
        _firstFrameSeen = true;
        // Skip the bottom-right relocation when the user has set a startup position via the tray "record position"
        if (HasSavedPosition) return;
        var screen = Screen.FromControl(this).WorkingArea;
        Location = new Point(screen.Right - frame.Width - 50,
            screen.Bottom - frame.Height - 50);
    }

    // ===== Mouse: left-drag to move (host pauses the stats tick), right-click raises the avatar menu request =====
    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            AvatarMenuRequested?.Invoke(e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        _dragging = true;
        _dragOffset = e.Location;
        DragStarted?.Invoke();
    }

    private void OnMouseMove(object? sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        var pt = PointToScreen(e.Location);
        Location = new Point(pt.X - _dragOffset.X, pt.Y - _dragOffset.Y);
    }

    // ===== Visibility / topmost =====
    public void ToggleVisibility() => Visible = !Visible;

    internal bool TopMostCurrent => _topMost;
    internal void SetTopMost(bool value)
    {
        if (_topMost == value) return;
        _topMost = value;
        if (IsHandleCreated) NativeMethods.SetTopMostNoActivate(Handle, value);
    }

    public void ResetPosition()
    {
        var screen = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(screen.Right - 200, screen.Bottom - 200);
    }
}
