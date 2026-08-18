namespace desq.Core;

public static class DebugLog
{
    public sealed record Entry(string Ts, string Level, string Module, string Message);

    private const int Capacity = 200;
    private static readonly LinkedList<Entry> Entries = new();
    private static readonly object Gate = new();

    public static void Info(string module, string message) => Add("INFO", module, message);
    public static void Warn(string module, string message) => Add("WARN", module, message);
    public static void Error(string module, string message) => Add("ERROR", module, message);

    private static void Add(string level, string module, string message)
    {
        lock (Gate)
        {
            Entries.AddLast(new Entry(
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), level, module, message));
            while (Entries.Count > Capacity)
                Entries.RemoveFirst();
        }
    }

    public static IReadOnlyList<Entry> Snapshot(int limit = 100)
    {
        lock (Gate)
        {
            return Entries.TakeLast(Math.Clamp(limit, 1, Capacity)).ToList();
        }
    }
}
