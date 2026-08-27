using System.Text.RegularExpressions;
using System.Drawing.Drawing2D;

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

    private const double MinScale = 0.05;
    private const double MaxScale = 10.0;

    /// <summary>Reserved subdirectory names: diff is the expression diff overlay, lang is the i18n plugin language directory; neither participates in frame loading</summary>
    private static readonly HashSet<string> ReservedDirs =
        new(StringComparer.OrdinalIgnoreCase) { "diff", "lang" };

    private readonly string _avatarRoot;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly Random _rng = new();

    private List<Frame> _frames = new();
    private int _frameIndex;

    public string CurrentStatus { get; private set; } = "";

    /// <summary>Horizontal flip of the current avatar frame.</summary>
    public bool FlipX { get; private set; }
    /// <summary>Vertical flip of the current avatar frame.</summary>
    public bool FlipY { get; private set; }
    /// <summary>Rotation angle in degrees, normalized to [0, 360).</summary>
    public double RotationDeg { get; private set; }
    /// <summary>Uniform scale factor of the current avatar frame.</summary>
    public double Scale { get; private set; } = 1.0;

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

    /// <summary>Decodes frames at native resolution and the window size follows the frames</summary>
    public Animator(string avatarRoot)
    {
        _avatarRoot = avatarRoot;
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
        // Fallback from variant to category default, e.g. action/sitting.reading -> action/sitting
        if (frames.Count == 0 && !status.EndsWith("/Nomal", StringComparison.OrdinalIgnoreCase))
        {
            var category = status.Split('/')[0];
            frames = LoadFrames(category + "/Nomal");
        }
        if (frames.Count == 0) return false;

        UnloadFrames();
        // Any successful status switch resets the runtime transform to identity.
        // This prevents stale flips/rotations/scales from leaking across actions.
        FlipX = false;
        FlipY = false;
        RotationDeg = 0.0;
        Scale = 1.0;
        CurrentStatus = status;
        _frames = frames;
        _frameIndex = 0;
        Emit();
        StatusChanged?.Invoke(status);
        return true;
    }

    /// <summary>Flip the current frame horizontally and/or vertically. The change is applied immediately and cached frames are re-decoded.</summary>
    public void SetFlip(bool flipX, bool flipY)
    {
        if (FlipX == flipX && FlipY == flipY) return;
        FlipX = flipX;
        FlipY = flipY;
        ApplyTransform();
    }

    /// <summary>Rotate the current frame by the given angle in degrees. Value is normalized to [0, 360). The change is applied immediately and cached frames are re-decoded.</summary>
    public void SetRotate(double degrees)
    {
        var normalized = degrees % 360.0;
        if (normalized < 0) normalized += 360.0;
        if (RotationDeg == normalized) return;
        RotationDeg = normalized;
        ApplyTransform();
    }

    /// <summary>Scale the current frame uniformly. Value is clamped to [0.05, 10]. The change is applied immediately and cached frames are re-decoded.</summary>
    public void SetScale(double scale)
    {
        scale = Math.Clamp(scale, MinScale, MaxScale);
        if (Math.Abs(Scale - scale) < double.Epsilon) return;
        Scale = scale;
        ApplyTransform();
    }

    /// <summary>Reset all runtime transforms to identity and re-emit the current frame.</summary>
    public void ResetTransform()
    {
        if (!FlipX && !FlipY && RotationDeg == 0.0 && Scale == 1.0) return;
        FlipX = false;
        FlipY = false;
        RotationDeg = 0.0;
        Scale = 1.0;
        ApplyTransform();
    }

    private void ApplyTransform()
    {
        InvalidateCachedFrames();
        if (_frames.Count == 0) return;
        Emit();
    }

    private void InvalidateCachedFrames()
    {
        foreach (var f in _frames)
        {
            f.Bitmap?.Dispose();
            f.Bitmap = null;
        }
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

        // Fast path: no transform at all (default after every SetStatus).
        if (!FlipX && !FlipY && RotationDeg == 0.0 && Scale == 1.0)
        {
            var identity = new Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(identity);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, 0, 0, src.Width, src.Height);
            return identity;
        }

        // Compute the bounding box of the scaled-and-rotated source rectangle.
        var rad = RotationDeg * Math.PI / 180.0;
        var cos = Math.Abs(Math.Cos(rad));
        var sin = Math.Abs(Math.Sin(rad));
        var halfW = src.Width * Scale * 0.5;
        var halfH = src.Height * Scale * 0.5;
        var outHalfW = halfW * cos + halfH * sin;
        var outHalfH = halfW * sin + halfH * cos;
        var outW = Math.Max(1, (int)Math.Ceiling(outHalfW * 2.0));
        var outH = Math.Max(1, (int)Math.Ceiling(outHalfH * 2.0));

        var dst = new Bitmap(outW, outH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;

            using var matrix = new Matrix();
            // Translate output center to origin, rotate, then flip/scale, then bring source center to origin.
            matrix.Translate(outW * 0.5f, outH * 0.5f);
            matrix.Rotate((float)RotationDeg);
            matrix.Scale(FlipX ? -(float)Scale : (float)Scale, FlipY ? -(float)Scale : (float)Scale);
            matrix.Translate(-src.Width * 0.5f, -src.Height * 0.5f);
            g.Transform = matrix;

            g.DrawImage(src, 0, 0, src.Width, src.Height);
        }
        return dst;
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
