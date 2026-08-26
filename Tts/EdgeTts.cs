using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Windows.Media;

namespace desq.Tts;

public sealed class EdgeTts : ITtsEngine
{
    private const string TrustedClientToken = "6A5AA1D4EAFF4E9FB37E23D68491D6F4";
    private const string VoiceListUrl =
        "https://speech.platform.bing.com/consumer/speech/synthesize/readaloud/voices/list" +
        $"?trustedclienttoken={TrustedClientToken}";
    private const string WssBase =
        "wss://speech.platform.bing.com/consumer/speech/synthesize/readaloud/edge/v1" +
        $"?TrustedClientToken={TrustedClientToken}&ConnectionId=";
    private const string OutputFormat = "audio-24khz-48kbitrate-mono-mp3";
    private const string ChromiumVersion = "143.0.3650.75";
    private const string ChromiumMajor = "143";
    private const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) " +
        $"Chrome/{ChromiumMajor}.0.0.0 Safari/537.36 Edg/{ChromiumMajor}.0.0.0";
    private static readonly string[] MenuLocales = { "zh", "en" };
    /// <summary>Default voice chosen by UI language (when tts_voice is not configured)</summary>
    private static string DefaultShortName =>
        Core.I18n.Culture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase)
            ? "zh-CN-XiaoxiaoNeural" : "en-US-AriaNeural";

    private readonly HttpClient _http = new();
    private readonly SynchronizationContext _sync;
    private readonly MediaPlayer _player = new();
    private readonly List<(string Friendly, string Short, string Locale)> _voices = new();
    private CancellationTokenSource? _speakCts;
    private string? _tempFile;
    private string? _voiceShort;
    private string? _voiceFriendly;

    public EdgeTts()
    {
        _sync = SynchronizationContext.Current ?? new SynchronizationContext();
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    public string? CurrentVoice => _voiceFriendly;

    public IReadOnlyList<string> GetVoices()
    {
        EnsureVoices();
        // filter by UI language (zh-cn→zh, en→en, patch languages→their prefix); fall back to the original whitelist when nothing matches
        var lang = Core.I18n.Culture.TwoLetterISOLanguageName;
        var filtered = _voices
            .Where(v => v.Locale.StartsWith(lang, StringComparison.OrdinalIgnoreCase))
            .Select(v => v.Friendly)
            .ToList();
        if (filtered.Count > 0) return filtered;
        return _voices
            .Where(v => MenuLocales.Any(l =>
                v.Locale.StartsWith(l, StringComparison.OrdinalIgnoreCase)))
            .Select(v => v.Friendly)
            .ToList();
    }

    public bool SetVoice(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            _voiceShort = null;
            _voiceFriendly = null;
            return true;
        }
        EnsureVoices();
        var match = _voices.FirstOrDefault(v =>
            v.Friendly.Equals(name, StringComparison.OrdinalIgnoreCase) ||
            v.Short.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (match.Friendly == null)
        {
            Core.DebugLog.Error("tts", Core.I18n.T("log.tts.edge_voice_missing", name));
            return false;
        }
        _voiceShort = match.Short;
        _voiceFriendly = match.Friendly;
        return true;
    }

    public void Speak(string text)
    {
        _speakCts?.Cancel();
        _speakCts = new CancellationTokenSource();
        var ct = _speakCts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                var mp3 = await SynthesizeAsync(text, _voiceShort ?? DefaultShortName, ct);
                if (mp3.Length == 0 || ct.IsCancellationRequested) return;
                Core.DebugLog.Info("tts", Core.I18n.T("log.tts.edge_synth", mp3.Length));
                PlayMp3(mp3);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Core.DebugLog.Error("tts", Core.I18n.T("log.tts.edge_synth_failed", ex.Message));
            }
        }, ct);
    }

    private void EnsureVoices()
    {
        if (_voices.Count > 0) return;
        try
        {
            var json = _http.GetStringAsync(VoiceListUrl).GetAwaiter().GetResult();
            using var doc = JsonDocument.Parse(json);
            foreach (var v in doc.RootElement.EnumerateArray())
            {
                var friendly = v.TryGetProperty("FriendlyName", out var f) ? f.GetString() : null;
                var shortName = v.TryGetProperty("ShortName", out var s) ? s.GetString() : null;
                var locale = v.TryGetProperty("Locale", out var l) ? l.GetString() : null;
                if (friendly != null && shortName != null && locale != null)
                    _voices.Add((friendly, shortName, locale));
            }
        }
        catch (Exception ex)
        {
            Core.DebugLog.Error("tts", Core.I18n.T("log.tts.edge_voices_failed", ex.Message));
        }
    }

    private async Task<byte[]> SynthesizeAsync(string text, string voice, CancellationToken ct)
    {
        using var ws = new ClientWebSocket();
        ws.Options.SetRequestHeader("User-Agent", UserAgent);
        ws.Options.SetRequestHeader("Origin",
            "chrome-extension://jdiccldimpdaibmpdkjnbmckianbfold");
        ws.Options.SetRequestHeader("Pragma", "no-cache");
        ws.Options.SetRequestHeader("Cache-Control", "no-cache");
        ws.Options.SetRequestHeader("Accept-Language", "en-US,en;q=0.9");
        ws.Options.SetRequestHeader("Cookie",
            $"muid={Convert.ToHexString(Guid.NewGuid().ToByteArray())};");
        var url = $"{WssBase}{NewId()}&Sec-MS-GEC={GenerateSecMsGec()}" +
            $"&Sec-MS-GEC-Version=1-{ChromiumVersion}";
        await ws.ConnectAsync(new Uri(url), ct);

        var timestamp = DateToString();
        var config =
            $"X-Timestamp:{timestamp}\r\n" +
            "Content-Type:application/json; charset=utf-8\r\n" +
            "Path:speech.config\r\n\r\n" +
            "{\"context\":{\"synthesis\":{\"audio\":{\"metadataoptions\":" +
            "{\"sentenceBoundaryEnabled\":\"true\",\"wordBoundaryEnabled\":\"false\"}," +
            $"\"outputFormat\":\"{OutputFormat}\"}}}}}}}}\r\n";
        await ws.SendAsync(Encoding.UTF8.GetBytes(config),
            WebSocketMessageType.Text, true, ct);

        var escaped = System.Security.SecurityElement.Escape(text);
        var ssml =
            $"X-RequestId:{NewId()}\r\n" +
            "Content-Type:application/ssml+xml\r\n" +
            $"X-Timestamp:{timestamp}\r\n" +
            "Path:ssml\r\n\r\n" +
            "<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='en-US'>" +
            $"<voice name='{voice}'><prosody pitch='+0Hz' rate='+0%' volume='+0%'>" +
            $"{escaped}</prosody></voice></speak>";
        await ws.SendAsync(Encoding.UTF8.GetBytes(ssml),
            WebSocketMessageType.Text, true, ct);

        using var audio = new MemoryStream();
        var buffer = new byte[64 * 1024];
        using var message = new MemoryStream();
        while (ws.State == WebSocketState.Open)
        {
            message.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                    return audio.ToArray();
                message.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            var data = message.GetBuffer();
            var length = (int)message.Length;
            if (result.MessageType == WebSocketMessageType.Binary)
            {
                if (length < 2) continue;
                var headerLength = (data[0] << 8) | data[1];
                if (2 + headerLength > length) continue;
                var header = Encoding.UTF8.GetString(data, 2, headerLength);
                if (header.Contains("Path:audio"))
                    audio.Write(data, 2 + headerLength, length - 2 - headerLength);
            }
            else
            {
                var text2 = Encoding.UTF8.GetString(data, 0, length);
                if (text2.Contains("Path:turn.end")) break;
            }
        }
        return audio.ToArray();
    }

    private void PlayMp3(byte[] mp3)
    {
        var path = Path.Combine(Path.GetTempPath(), $"desq-tts-{Guid.NewGuid():N}.mp3");
        File.WriteAllBytes(path, mp3);
        _sync.Post(_ =>
        {
            try
            {
                _player.Stop();
                _player.Open(new Uri(path));
                _player.Play();
                if (_tempFile != null && _tempFile != path && File.Exists(_tempFile))
                    File.Delete(_tempFile);
                _tempFile = path;
            }
            catch (Exception ex)
            {
                Core.DebugLog.Error("tts", Core.I18n.T("log.tts.edge_play_failed", ex.Message));
            }
        }, null);
    }

    private static string NewId() => Guid.NewGuid().ToString("N");

    private static string DateToString() =>
        DateTime.UtcNow.ToString(
            "ddd MMM dd yyyy HH:mm:ss 'GMT+0000 (Coordinated Universal Time)'",
            System.Globalization.CultureInfo.InvariantCulture);

    private static string GenerateSecMsGec()
    {
        var ticks = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 10_000 + 116_444_736_000_000_000L;
        ticks -= ticks % 3_000_000_000L;
        var bytes = System.Security.Cryptography.SHA256.HashData(
            Encoding.UTF8.GetBytes($"{ticks}{TrustedClientToken}"));
        return Convert.ToHexString(bytes);
    }

    public void Dispose()
    {
        _speakCts?.Cancel();
        _player.Stop();
        _player.Close();
        _http.Dispose();
        if (_tempFile != null && File.Exists(_tempFile))
        {
            try { File.Delete(_tempFile); } catch (IOException) { }
        }
    }
}
