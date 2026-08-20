namespace desq.Llm;

public sealed record PetStatusContext(
    string CurrentStatus,
    IReadOnlyDictionary<string, int> Stats,
    int ExpToNext,
    IReadOnlyDictionary<string, string> StatusDescriptions,
    IReadOnlyDictionary<string, string>? Expressions = null);
