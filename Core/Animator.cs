using System.Text.RegularExpressions;

namespace desq.Core;

public sealed class Animator : IDisposable
{
    private sealed class Frame
    {
        public required string Path;
        public required int DurationMs;
        public Bitmap? Bitmap;
    }

    private static readonly Regex FrameNameRegex =
        new(@"^(?<name>.*?)(?<seq>\d+)_(?<dur>\d+)\.png$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private const int DefaultFrameMs = 125;

    /// <summary>Reserved subdirectory names: diff is the expression diff overlay, lang is the i18n plugin language directory; neither participates in frame loading</summary>
    private static readonly HashSet<string> ReservedDirs =
        new(StringComparer.OrdinalIgnoreCase) { "diff", "lang" };

    private readonly string _avatarRoot;
    private readonly int _displaySize;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly Random _rng = new();

    private List<Frame> _frames = new();
    private int _frameIndex;

    public string CurrentStatus { get; private set; } = "Default/Nomal";

    public IReadOnlyList<string> AvailableStatuses
    {
        get
        {
            var list = new List<string>();
            if (!Directory.Exists(_avatarRoot)) return list;
            foreach (var categoryDir in Directory.GetDirectories(_avatarRoot))
            {
                var category = Path.GetFileName(categoryDir)!;
                foreach (var variantDir in Directory.GetDirectories(categoryDir))
                    list.Add($"{category}/{Path.GetFileName(variantDir)}");
            }
            return list;
        }
    }

    public event Action<Bitmap>? FrameChanged;
    public event Action<string>? StatusChanged;

    /// <summary>With displaySize &lt;= 0 frames are decoded at native resolution (pack mode) and the window size follows the frames</summary>
    public Animator(string avatarRoot, int displaySize = 150)
    {
        _avatarRoot = avatarRoot;
        _displaySize = displaySize;
        _timer = new System.Windows.Forms.Timer();
        _timer.Tick += (_, _) => Advance();
    }

    /// <summary>Re-emits the current frame immediately and starts timing (during the ctor phase the first frame event is dropped because the handle is not yet created)</summary>
    public void Start()
    {
        if (_frames.Count == 0) return;
        Emit();
    }
    public void Stop() => _timer.Stop();

    public bool SetStatus(string status)
    {
        var frames = LoadFrames(status);
        if (frames.Count == 0 && !status.EndsWith("/Nomal", StringComparison.OrdinalIgnoreCase))
        {
            var category = status.Split('/')[0];
            frames = LoadFrames(category + "/Nomal");
        }
        if (frames.Count == 0 &&
            !string.Equals(status, "Default/Nomal", StringComparison.OrdinalIgnoreCase))
        {
            frames = LoadFrames("Default/Nomal");
        }
        if (frames.Count == 0) return false;

        UnloadFrames();
        CurrentStatus = status;
        _frames = frames;
        _frameIndex = 0;
        Emit();
        StatusChanged?.Invoke(status);
        return true;
    }

    private void Advance()
    {
        if (_frames.Count == 0) return;
        _frameIndex = (_frameIndex + 1) % _frames.Count;
        Emit();
    }

    private void Emit()
    {
        var frame = _frames[_frameIndex];
        frame.Bitmap ??= Decode(frame.Path);
        FrameChanged?.Invoke(frame.Bitmap);
        ScheduleCurrent();
    }

    private void ScheduleCurrent()
    {
        if (_frames.Count == 0) return;
        _timer.Stop();
        _timer.Interval = Math.Max(16, _frames[_frameIndex].DurationMs);
        _timer.Start();
    }

    private Bitmap Decode(string path)
    {
        using var src = Image.FromFile(path);
        var w = _displaySize > 0 ? _displaySize : src.Width;
        var h = _displaySize > 0 ? _displaySize : src.Height;
        var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        g.DrawImage(src, 0, 0, w, h);
        return bmp;
    }

    private List<Frame> LoadFrames(string status)
    {
        var dir = Path.Combine(_avatarRoot,
            status.Replace('/', Path.DirectorySeparatorChar));
        if (!Directory.Exists(dir)) return new List<Frame>();

        var subDirs = Directory.GetDirectories(dir)
            .Where(d => !ReservedDirs.Contains(Path.GetFileName(d)!))
            .ToArray();
        if (subDirs.Length > 0)
        {
            bool numeric = subDirs.All(d =>
                int.TryParse(Path.GetFileName(d), out _));
            if (numeric)
            {
                return subDirs
                    .OrderBy(d => int.Parse(Path.GetFileName(d)!))
                    .SelectMany(LoadDirFrames)
                    .ToList();
            }
            return LoadDirFrames(subDirs[_rng.Next(subDirs.Length)]);
        }
        return LoadDirFrames(dir);
    }

    private List<Frame> LoadDirFrames(string dir)
    {
        return Directory.GetFiles(dir, "*.png")
            .Select(ParseFrame)
            .OrderBy(f => f.Seq)
            .ThenBy(f => f.Frame.Path, StringComparer.OrdinalIgnoreCase)
            .Select(f => f.Frame)
            .ToList();
    }

    private static (Frame Frame, int Seq) ParseFrame(string path)
    {
        var match = FrameNameRegex.Match(Path.GetFileName(path));
        if (match.Success)
        {
            return (new Frame
            {
                Path = path,
                DurationMs = int.Parse(match.Groups["dur"].Value)
            }, int.Parse(match.Groups["seq"].Value));
        }
        return (new Frame { Path = path, DurationMs = DefaultFrameMs }, int.MaxValue);
    }

    private void UnloadFrames()
    {
        foreach (var f in _frames)
        {
            f.Bitmap?.Dispose();
            f.Bitmap = null;
        }
        _frames = new List<Frame>();
    }

    public void Dispose()
    {
        _timer.Dispose();
        UnloadFrames();
    }
}
