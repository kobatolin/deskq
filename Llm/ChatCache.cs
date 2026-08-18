using System.Text.Json;

namespace desq.Llm;

public sealed record ChatMessage(string Role, string Content);

public sealed class ChatCache
{
    private const int MaxMessages = 20;
    private const int MaxMessageChars = 1000;

    private readonly string _path;
    private readonly List<ChatMessage> _messages = new();

    public IReadOnlyList<ChatMessage> Messages => _messages;

    public ChatCache(string path)
    {
        _path = path;
        if (!File.Exists(path)) return;
        try
        {
            var loaded = JsonSerializer.Deserialize<List<ChatMessage>>(File.ReadAllText(path));
            if (loaded != null) _messages.AddRange(loaded.TakeLast(MaxMessages));
        }
        catch (JsonException)
        {
        }
    }

    public void Add(string role, string content)
    {
        if (content.Length > MaxMessageChars)
            content = content[..MaxMessageChars];
        _messages.Add(new ChatMessage(role, content));
        if (_messages.Count > MaxMessages)
            _messages.RemoveRange(0, _messages.Count - MaxMessages);
        Save();
    }

    public void Clear()
    {
        _messages.Clear();
        Save();
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(_messages));
    }
}
