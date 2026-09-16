namespace desq.Core;

// Data commands wired to the tray "data" menu: periodic/explicit state save, zip export/import,
// stats reset, dialogue/push log clearing. Outcomes are reported via the balloon callback (tray).
internal sealed class DataCommands
{
    private readonly Persistence _persistence;
    private readonly Stats _stats;
    private readonly Dictionary<string, bool> _flags;
    private readonly Dictionary<string, string> _store;
    private readonly Action<string> _balloon;

    public DataCommands(Persistence persistence, Stats stats,
        Dictionary<string, bool> flags, Dictionary<string, string> store,
        Action<string> balloon)
    {
        _persistence = persistence;
        _stats = stats;
        _flags = flags;
        _store = store;
        _balloon = balloon;
    }

    public void SaveState() => _persistence.SaveState(_stats, _flags, _store);

    public void ExportData()
    {
        SaveState();
        using var dlg = new SaveFileDialog
        {
            Filter = I18n.T("data.zip_filter") + " (*.zip)|*.zip",
            FileName = $"desq-backup-{DateTime.Now:yyyyMMdd-HHmmss}.zip"
        };
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            _persistence.ExportZip(dlg.FileName);
            _balloon(I18n.T("balloon.data_exported"));
        }
    }

    public void ImportData()
    {
        using var dlg = new OpenFileDialog { Filter = I18n.T("data.zip_filter") + " (*.zip)|*.zip" };
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            if (_persistence.ImportZip(dlg.FileName))
            {
                _persistence.LoadState(_stats, _flags, _store);
                _balloon(I18n.T("balloon.data_imported"));
            }
            else
            {
                _balloon(I18n.T("balloon.import_failed"));
            }
        }
    }

    public void ResetStats()
    {
        _stats.Energy = 80;
        _stats.Hunger = 80;
        _stats.Thirst = 80;
        _stats.Mood = 80;
        _stats.Favorability = 10;
        _flags.Clear();
        SaveState();
        _balloon(I18n.T("balloon.stats_reset"));
    }

    public void ClearDialogueLog()
    {
        _persistence.ClearDialogueLog();
        _balloon(I18n.T("balloon.dialogue_cleared"));
    }

    public void ClearPushLog()
    {
        _persistence.ClearPushLog();
        _balloon(I18n.T("balloon.pushlog_cleared"));
    }
}
