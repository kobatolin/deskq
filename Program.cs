using desq.Core;

namespace desq;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        // i18n first: the single-instance prompt must also follow the language; LlmConfig.Load has no side effects (no disk write)
        var earlyCfg = Llm.LlmConfig.Load(Path.Combine(AppContext.BaseDirectory, "config.json"));
        Core.I18n.Init(earlyCfg.UiLanguage, AppContext.BaseDirectory);

        // single-instance check: a second instance would fight over the Debug API port and double-write the same SQLite, so block it outright
        using var mutex = new Mutex(true, "desq-single-instance", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(Core.I18n.T("app.already_running"), "desq",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        var host = new Core.AppHost();
        Application.Run(host.Window);
        GC.KeepAlive(mutex);
    }
}
