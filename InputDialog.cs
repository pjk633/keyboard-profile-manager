using System;
using System.Drawing;
using System.Windows.Forms;

namespace KeyboardProfileManager;

/// <summary>
/// A small reusable modal prompt for a single line of text.
/// </summary>
internal sealed class InputDialog : Form
{
    private readonly TextBox _textBox;

    public string Value => _textBox.Text.Trim();

    private InputDialog(string title, string prompt, string initial)
    {
        Text = title;
        if (AppIcon.Value is not null)
            Icon = AppIcon.Value;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(420, 130);

        var label = new Label
        {
            Text = prompt,
            AutoSize = false,
            Location = new Point(12, 12),
            Size = new Size(396, 20),
        };

        _textBox = new TextBox
        {
            Text = initial,
            Location = new Point(12, 38),
            Size = new Size(396, 23),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        _textBox.SelectAll();

        var ok = new Button
        {
            Text = "OK",
            DialogResult = DialogResult.OK,
            Location = new Point(252, 86),
            Size = new Size(75, 28),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
        };

        var cancel = new Button
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            Location = new Point(333, 86),
            Size = new Size(75, 28),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
        };

        Controls.Add(label);
        Controls.Add(_textBox);
        Controls.Add(ok);
        Controls.Add(cancel);

        AcceptButton = ok;
        CancelButton = cancel;
    }

    /// <summary>Shows the dialog; returns the trimmed text, or null if cancelled.</summary>
    public static string? Show(IWin32Window owner, string title, string prompt, string initial = "")
    {
        using var dialog = new InputDialog(title, prompt, initial);
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.Value : null;
    }
}
