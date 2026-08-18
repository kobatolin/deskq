using desq.Core;

namespace desq;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new PetWindow());
    }
}
