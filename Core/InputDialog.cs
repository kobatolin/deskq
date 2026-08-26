namespace desq.Core;

public static class InputDialog
{
    public static string? Show(string title, string prompt, IWin32Window? owner = null)
    {
        using var form = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterScreen,
            MinimizeBox = false,
            MaximizeBox = false,
            TopMost = true,
            Width = 380,
            Height = 160
        };
        var label = new Label { Text = prompt, Left = 12, Top = 12, Width = 340 };
        var input = new TextBox { Left = 12, Top = 36, Width = 340 };
        var ok = new Button
        {
            Text = I18n.T("dialog.ok"),
            DialogResult = DialogResult.OK,
            Left = 192,
            Top = 72,
            Width = 80
        };
        var cancel = new Button
        {
            Text = I18n.T("dialog.cancel"),
            DialogResult = DialogResult.Cancel,
            Left = 280,
            Top = 72,
            Width = 80
        };
        form.Controls.AddRange(new Control[] { label, input, ok, cancel });
        form.AcceptButton = ok;
        form.CancelButton = cancel;

        return form.ShowDialog(owner) == DialogResult.OK && !string.IsNullOrWhiteSpace(input.Text)
            ? input.Text.Trim()
            : null;
    }
}
