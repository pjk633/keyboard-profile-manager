using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KeyboardProfileManager;

internal sealed class MainForm : Form
{
    private readonly AppSettings _settings;
    private readonly ProfileManager _manager;

    private readonly ListView _list;
    private readonly Button _saveButton;
    private readonly Button _activateButton;
    private readonly Button _renameButton;
    private readonly Button _deleteButton;
    private readonly Label _kbmStatus;
    private readonly ToolStripStatusLabel _profilesPathLabel;
    private readonly ToolStripStatusLabel _countLabel;

    public MainForm()
    {
        _settings = AppSettings.Load();
        _manager = new ProfileManager(_settings);

        Text = "Keyboard Profile Manager";
        if (AppIcon.Value is not null)
            Icon = AppIcon.Value;
        MinimumSize = new Size(680, 420);
        ClientSize = new Size(780, 460);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9f);

        // ---- Header ----
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 56,
            Padding = new Padding(12, 8, 12, 8),
        };
        _kbmStatus = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
        };
        header.Controls.Add(_kbmStatus);

        // ---- Right-hand button column ----
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Width = 170,
            Padding = new Padding(10, 12, 12, 12),
        };

        _saveButton = MakeButton("Save Current as Profile…", OnSaveCurrent);
        _activateButton = MakeButton("Activate", OnActivate);
        _renameButton = MakeButton("Rename…", OnRename);
        _deleteButton = MakeButton("Delete…", OnDelete);
        var refreshButton = MakeButton("Refresh", (_, _) => RefreshProfiles());
        var openFolderButton = MakeButton("Open Profiles Folder", OnOpenFolder);
        var settingsButton = MakeButton("Settings…", OnSettings);

        buttons.Controls.Add(_saveButton);
        buttons.Controls.Add(MakeSpacer());
        buttons.Controls.Add(_activateButton);
        buttons.Controls.Add(_renameButton);
        buttons.Controls.Add(_deleteButton);
        buttons.Controls.Add(MakeSpacer());
        buttons.Controls.Add(refreshButton);
        buttons.Controls.Add(openFolderButton);
        buttons.Controls.Add(settingsButton);

        // ---- Profile list ----
        _list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
            HideSelection = false,
            GridLines = false,
        };
        _list.Columns.Add("Profile", 230);
        _list.Columns.Add("Status", 90);
        _list.Columns.Add("Files", 60);
        _list.Columns.Add("Saved", 150);
        _list.SelectedIndexChanged += (_, _) => UpdateButtonStates();
        _list.DoubleClick += OnActivate;

        var listHost = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 4, 0, 8),
        };
        listHost.Controls.Add(_list);

        // ---- Status bar ----
        var statusStrip = new StatusStrip();
        _profilesPathLabel = new ToolStripStatusLabel
        {
            Spring = true,
            TextAlign = ContentAlignment.MiddleLeft,
            IsLink = true,
        };
        _profilesPathLabel.Click += OnOpenFolder;
        _countLabel = new ToolStripStatusLabel();
        statusStrip.Items.Add(_profilesPathLabel);
        statusStrip.Items.Add(_countLabel);

        // ---- Assemble (add in reverse dock order) ----
        Controls.Add(listHost);
        Controls.Add(buttons);
        Controls.Add(header);
        Controls.Add(statusStrip);

        Load += (_, _) => RefreshProfiles();
    }

    // ---- Actions -----------------------------------------------------------

    private void OnSaveCurrent(object? sender, EventArgs e)
    {
        if (!_manager.KbmFolderExists)
        {
            MessageBox.Show(this,
                "The PowerToys Keyboard Manager folder was not found:\n\n" + _manager.KbmDir +
                "\n\nMake sure PowerToys is installed and Keyboard Manager has been used at least once.",
                "Save Profile", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var name = InputDialog.Show(this,
            "Save Current Configuration",
            "Enter a name for this keyboard profile:");
        if (name is null)
            return;

        RunGuarded(() =>
        {
            var profile = _manager.SaveCurrent(name);
            RefreshProfiles();
            SelectProfile(profile.Name);
        });
    }

    private void OnActivate(object? sender, EventArgs e)
    {
        var profile = SelectedProfile();
        if (profile is null)
            return;

        var confirm = MessageBox.Show(this,
            $"Activate the profile \"{profile.Name}\"?\n\n" +
            "This replaces your current PowerToys Keyboard Manager configuration. " +
            "Your current configuration is backed up to the _AutoBackup folder first." +
            (_settings.RestartPowerToysOnActivate
                ? "\n\nPowerToys will be restarted to apply the change."
                : ""),
            "Activate Profile",
            MessageBoxButtons.OKCancel,
            MessageBoxIcon.Question);
        if (confirm != DialogResult.OK)
            return;

        RunGuarded(() =>
        {
            _manager.Activate(profile.Name);

            string message = $"Profile \"{profile.Name}\" was activated.";
            var icon = MessageBoxIcon.Information;

            if (_settings.RestartPowerToysOnActivate)
            {
                var (restarted, ptMessage) = _manager.RestartPowerToys();
                message += "\n\n" + ptMessage;
                if (!restarted)
                    icon = MessageBoxIcon.Warning;
            }
            else
            {
                message += "\n\nRestart PowerToys (or toggle Keyboard Manager off and on) " +
                           "for the new mappings to take effect.";
            }

            RefreshProfiles();
            SelectProfile(profile.Name);

            MessageBox.Show(this, message, "Activate Profile",
                MessageBoxButtons.OK, icon);
        });
    }

    private void OnRename(object? sender, EventArgs e)
    {
        var profile = SelectedProfile();
        if (profile is null)
            return;

        var newName = InputDialog.Show(this,
            "Rename Profile",
            "Enter a new name for this profile:",
            profile.Name);
        if (newName is null || newName == profile.Name)
            return;

        RunGuarded(() =>
        {
            _manager.Rename(profile.Name, newName);
            RefreshProfiles();
            SelectProfile(newName);
        });
    }

    private void OnDelete(object? sender, EventArgs e)
    {
        var profile = SelectedProfile();
        if (profile is null)
            return;

        var confirm = MessageBox.Show(this,
            $"Delete the profile \"{profile.Name}\"?\n\n" +
            "This permanently removes the profile and all of its saved configuration files. " +
            "This cannot be undone.",
            "Delete Profile",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);
        if (confirm != DialogResult.Yes)
            return;

        RunGuarded(() =>
        {
            _manager.Delete(profile.Name);
            RefreshProfiles();
        });
    }

    private void OnOpenFolder(object? sender, EventArgs e)
    {
        RunGuarded(() =>
        {
            _manager.EnsureProfilesDir();
            Process.Start(new ProcessStartInfo
            {
                FileName = _manager.ProfilesDir,
                UseShellExecute = true,
            });
        });
    }

    private void OnSettings(object? sender, EventArgs e)
    {
        using var dialog = new SettingsForm(_settings);
        if (dialog.ShowDialog(this) == DialogResult.OK)
            RefreshProfiles();
    }

    // ---- List management ---------------------------------------------------

    private void RefreshProfiles()
    {
        UpdateHeader();

        var selectedName = SelectedProfile()?.Name;

        _list.BeginUpdate();
        _list.Items.Clear();

        try
        {
            var profiles = _manager.ListProfiles();
            foreach (var p in profiles)
            {
                var item = new ListViewItem(p.Name) { Tag = p.Name };
                item.SubItems.Add(p.IsActive ? "● Active" : "");
                item.SubItems.Add(p.FileCount.ToString());
                item.SubItems.Add(p.Metadata.CreatedUtc == default
                    ? ""
                    : p.Metadata.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));

                if (p.IsActive)
                {
                    item.UseItemStyleForSubItems = false;
                    item.SubItems[1].ForeColor = Color.ForestGreen;
                    item.Font = new Font(_list.Font, FontStyle.Bold);
                }

                _list.Items.Add(item);
            }

            _countLabel.Text = profiles.Count == 1
                ? "1 profile"
                : $"{profiles.Count} profiles";
        }
        catch (Exception ex)
        {
            _countLabel.Text = "Error reading profiles";
            MessageBox.Show(this, ex.Message, "Keyboard Profile Manager",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _list.EndUpdate();
        }

        if (selectedName is not null)
            SelectProfile(selectedName);

        _profilesPathLabel.Text = "Profiles folder: " + _manager.ProfilesDir;
        UpdateButtonStates();
    }

    private void UpdateHeader()
    {
        if (_manager.KbmFolderExists)
        {
            _kbmStatus.ForeColor = SystemColors.ControlText;
            _kbmStatus.Text = "PowerToys Keyboard Manager folder detected. " +
                              "Configure your mappings in PowerToys, then save them here as a profile.";
        }
        else
        {
            _kbmStatus.ForeColor = Color.Firebrick;
            _kbmStatus.Text = "⚠ PowerToys Keyboard Manager folder not found — " +
                              "install PowerToys and use Keyboard Manager at least once.";
        }
    }

    private void UpdateButtonStates()
    {
        var hasSelection = _list.SelectedItems.Count > 0;
        _activateButton.Enabled = hasSelection;
        _renameButton.Enabled = hasSelection;
        _deleteButton.Enabled = hasSelection;
        _saveButton.Enabled = _manager.KbmFolderExists;
    }

    private Profile? SelectedProfile()
    {
        if (_list.SelectedItems.Count == 0)
            return null;

        var name = _list.SelectedItems[0].Tag as string;
        if (name is null)
            return null;

        return _manager.ListProfiles().FirstOrDefault(p =>
            string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private void SelectProfile(string name)
    {
        foreach (ListViewItem item in _list.Items)
        {
            if (string.Equals(item.Tag as string, name, StringComparison.OrdinalIgnoreCase))
            {
                item.Selected = true;
                item.Focused = true;
                item.EnsureVisible();
                _list.Focus();
                return;
            }
        }
    }

    // ---- Plumbing ----------------------------------------------------------

    private Button MakeButton(string text, EventHandler onClick)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = false,
            Width = 146,
            Height = 32,
            Margin = new Padding(0, 0, 0, 6),
            TextAlign = ContentAlignment.MiddleCenter,
        };
        button.Click += onClick;
        return button;
    }

    private static Control MakeSpacer() => new Label { Width = 1, Height = 10, Margin = Padding.Empty };

    /// <summary>Runs an action, surfacing any failure as a message box instead of crashing.</summary>
    private void RunGuarded(Action action)
    {
        try
        {
            Cursor = Cursors.WaitCursor;
            action();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Keyboard Profile Manager",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }
}
