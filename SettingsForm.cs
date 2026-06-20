using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace KeyboardProfileManager;

/// <summary>
/// Lets the user choose where profiles live, override the PowerToys folders, and
/// toggle the automatic PowerToys restart.
/// </summary>
internal sealed class SettingsForm : Form
{
    private readonly AppSettings _settings;
    private readonly TextBox _profilesBox;
    private readonly TextBox _kbmBox;
    private readonly TextBox _programBox;
    private readonly CheckBox _restartBox;

    public SettingsForm(AppSettings settings)
    {
        _settings = settings;

        Text = "Settings";
        if (AppIcon.Value is not null)
            Icon = AppIcon.Value;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(560, 400);

        var y = 14;

        // ---- Profiles folder ----
        _profilesBox = AddFolderField(
            ref y,
            "Profiles folder — where saved profiles are stored:",
            _settings.ProfilesDirectory ?? "",
            "Default: " + AppPaths.DefaultProfilesDir,
            "Choose a folder to store keyboard profiles");

        // ---- PowerToys Keyboard Manager (config source) folder ----
        _kbmBox = AddFolderField(
            ref y,
            "PowerToys Keyboard Manager folder — the source of the configuration files:",
            _settings.PowerToysKbmFolder ?? "",
            "Leave blank for the default: " + AppPaths.KbmDir,
            "Locate the PowerToys Keyboard Manager folder");

        // ---- PowerToys program folder (for restart) ----
        _programBox = AddFolderField(
            ref y,
            "PowerToys program folder — contains PowerToys.exe (used to restart PowerToys):",
            _settings.PowerToysProgramFolder ?? "",
            "Leave blank to detect automatically (e.g. %LOCALAPPDATA%\\PowerToys).",
            "Locate the folder that contains PowerToys.exe");

        // ---- Restart toggle ----
        _restartBox = new CheckBox
        {
            Text = "Restart PowerToys automatically after activating a profile",
            Checked = _settings.RestartPowerToysOnActivate,
            AutoSize = true,
            Location = new Point(12, y),
        };
        Controls.Add(_restartBox);
        y += 24;

        Controls.Add(new Label
        {
            Text = "Recommended — PowerToys only reloads key mappings when it restarts.",
            AutoSize = false,
            ForeColor = SystemColors.GrayText,
            Location = new Point(30, y),
            Size = new Size(516, 18),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        });
        y += 30;

        // ---- Buttons ----
        var ok = new Button
        {
            Text = "Save",
            DialogResult = DialogResult.OK,
            Location = new Point(380, y),
            Size = new Size(80, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
        };
        ok.Click += OnSave;

        var cancel = new Button
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            Location = new Point(468, y),
            Size = new Size(80, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
        };

        Controls.Add(ok);
        Controls.Add(cancel);

        // Size the form to the laid-out content. Buttons are Top-anchored so this
        // final resize does not move them (a Bottom anchor here would shift them up
        // over the text above).
        ClientSize = new Size(560, y + 28 + 14);

        AcceptButton = ok;
        CancelButton = cancel;
    }

    /// <summary>Adds a label + textbox + Browse button + hint, advancing <paramref name="y"/>.</summary>
    private TextBox AddFolderField(ref int y, string label, string value, string hint, string browseTitle)
    {
        Controls.Add(new Label
        {
            Text = label,
            AutoSize = false,
            Location = new Point(12, y),
            Size = new Size(536, 18),
        });
        y += 22;

        var box = new TextBox
        {
            Text = value,
            Location = new Point(12, y),
            Size = new Size(436, 23),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        Controls.Add(box);

        var browse = new Button
        {
            Text = "Browse…",
            Location = new Point(456, y - 1),
            Size = new Size(90, 25),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
        };
        browse.Click += (_, _) => BrowseInto(box, browseTitle);
        Controls.Add(browse);
        y += 28;

        Controls.Add(new Label
        {
            Text = hint,
            AutoSize = false,
            ForeColor = SystemColors.GrayText,
            Location = new Point(12, y),
            Size = new Size(536, 18),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        });
        y += 30;

        return box;
    }

    private void BrowseInto(TextBox target, string title)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = title,
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
        };

        if (!string.IsNullOrWhiteSpace(target.Text) && Directory.Exists(target.Text))
            dialog.SelectedPath = target.Text;

        if (dialog.ShowDialog(this) == DialogResult.OK)
            target.Text = dialog.SelectedPath;
    }

    private void OnSave(object? sender, EventArgs e)
    {
        var profiles = _profilesBox.Text.Trim();
        var kbm = _kbmBox.Text.Trim();
        var program = _programBox.Text.Trim();

        // The profiles folder must be usable, since we write to it.
        if (profiles.Length > 0)
        {
            try
            {
                Directory.CreateDirectory(profiles);
            }
            catch (Exception ex)
            {
                Warn("That profiles folder cannot be used:\n\n" + ex.Message);
                DialogResult = DialogResult.None;
                return;
            }
        }

        // The other two folders are soft-validated: warn but allow (the target may not
        // exist yet, or PowerToys may be installed later).
        if (kbm.Length > 0 && !Directory.Exists(kbm))
        {
            if (!Confirm($"The Keyboard Manager folder does not exist yet:\n\n{kbm}\n\nSave it anyway?"))
            {
                DialogResult = DialogResult.None;
                return;
            }
        }

        if (program.Length > 0 && !File.Exists(Path.Combine(program, "PowerToys.exe")))
        {
            if (!Confirm($"PowerToys.exe was not found in:\n\n{program}\n\nSave it anyway?"))
            {
                DialogResult = DialogResult.None;
                return;
            }
        }

        _settings.ProfilesDirectory = profiles.Length == 0 ? null : profiles;
        _settings.PowerToysKbmFolder = kbm.Length == 0 ? null : kbm;
        _settings.PowerToysProgramFolder = program.Length == 0 ? null : program;
        _settings.RestartPowerToysOnActivate = _restartBox.Checked;
        _settings.Save();
    }

    private void Warn(string message) =>
        MessageBox.Show(this, message, "Settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private bool Confirm(string message) =>
        MessageBox.Show(this, message, "Settings", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
            == DialogResult.Yes;
}
