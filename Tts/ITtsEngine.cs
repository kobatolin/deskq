namespace desq.Tts;

public interface ITtsEngine : IDisposable
{
    void Speak(string text);
}
