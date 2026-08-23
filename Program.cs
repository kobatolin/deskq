using desq.Core;

namespace desq;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        // 单实例检查：双开会抢 Debug API 端口并双写同一个 SQLite，直接拦截
        using var mutex = new Mutex(true, "desq-single-instance", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show("desq 已在运行", "desq",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new PetWindow());
        GC.KeepAlive(mutex);
    }
}
