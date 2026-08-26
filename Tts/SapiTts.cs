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

    public IReadOnlyList<string> GetVoices()
    {
        // filter by UI language; fall back to the full list when nothing matches (avoids an empty menu)
        var all = _synth.GetInstalledVoices().Where(v => v.Enabled).ToList();
        var lang = Core.I18n.Culture.TwoLetterISOLanguageName;
        var filtered = all
            .Where(v => v.VoiceInfo.Culture.TwoLetterISOLanguageName
                .Equals(lang, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return (filtered.Count > 0 ? filtered : all)
            .Select(v => v.VoiceInfo.Name)
            .ToList();
    }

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
            Core.DebugLog.Error("tts", Core.I18n.T("log.tts.set_voice_failed", name, ex.Message));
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
