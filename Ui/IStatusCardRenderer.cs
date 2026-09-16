namespace desq.Ui;

public sealed record StatusCardData(
    int Level, int Energy, int Hunger, int Thirst, int Mood, int Favorability, int Exp, int ExpToNext, int Money);

public interface IStatusCardRenderer
{
    Size Measure(Theme theme);
    void Render(Graphics g, Theme theme, StatusCardData data);
}
