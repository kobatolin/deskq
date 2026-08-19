using System.Speech.Synthesis;

namespace desq.Tts;

public sealed class SapiTts : ITtsEngine
{
    private readonly SpeechSynthesizer _synth = new();

    public int Rate
    {
        get => _synth.Rate;
        set => _synth.Rate = Math.Clamp(value, -10, 10);
    }

    public string? CurrentVoice => _synth.Voice.Name;

    public IReadOnlyList<string> GetVoices() =>
        _synth.GetInstalledVoices()
            .Where(v => v.Enabled)
            .Select(v => v.VoiceInfo.Name)
            .ToList();

    public bool SetVoice(string? name)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                _synth.SelectVoiceByHints(VoiceGender.NotSet, VoiceAge.NotSet);
                return true;
            }
            _synth.SelectVoice(name);
            return true;
        }
        catch (Exception ex)
        {
            Core.DebugLog.Error("tts", $"切换音色失败 [{name}]: {ex.Message}");
            return false;
        }
    }

    public void Speak(string text)
    {
        _synth.SpeakAsyncCancelAll();
        _synth.SpeakAsync(text);
    }

    public void Dispose() => _synth.Dispose();
}
