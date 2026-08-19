namespace desq.Tts;

public interface ITtsEngine : IDisposable
{
    void Speak(string text);
    IReadOnlyList<string> GetVoices();
    string? CurrentVoice { get; }
    bool SetVoice(string? name);
}
