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

    public void Speak(string text)
    {
        _synth.SpeakAsyncCancelAll();
        _synth.SpeakAsync(text);
    }

    public void Dispose() => _synth.Dispose();
}
