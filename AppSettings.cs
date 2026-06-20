using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KeyboardProfileManager;

/// <summary>
/// Portable application settings, serialized next to the executable.
/// </summary>
internal sealed class AppSettings
{
    /// <summary>
    /// Optional override for where profiles are stored. When null/empty the
    /// default "Profiles" folder beside the executable is used.
    /// </summary>
    public string? ProfilesDirectory { get; set; }

    /// <summary>
    /// Optional override for the PowerToys Keyboard Manager configuration folder
    /// (the "source" of the profiles). When null/empty the standard location under
    /// %LOCALAPPDATA% is used (or the KPM_KBM_DIR environment variable, if set).
    /// </summary>
    public string? PowerToysKbmFolder { get; set; }

    /// <summary>
    /// Optional override for the folder that contains PowerToys.exe, used to restart
    /// PowerToys after activation. When null/empty the running process and the common
    /// install locations are checked automatically.
    /// </summary>
    public string? PowerToysProgramFolder { get; set; }

    /// <summary>
    /// When true, PowerToys is restarted after activating a profile so the new
    /// key mappings take effect immediately.
    /// </summary>
    public bool RestartPowerToysOnActivate { get; set; } = true;

    [JsonIgnore]
    public string EffectiveProfilesDirectory =>
        string.IsNullOrWhiteSpace(ProfilesDirectory)
            ? AppPaths.DefaultProfilesDir
            : ProfilesDirectory!.Trim();

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                var json = File.ReadAllText(AppPaths.SettingsFile);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded is not null)
                    return loaded;
            }
        }
        catch
        {
            // Corrupt or unreadable settings — fall back to defaults.
        }

        return new AppSettings();
    }

    public void Save()
    {
        var json = JsonSerializer.Serialize(this, Options);
        File.WriteAllText(AppPaths.SettingsFile, json);
    }
}
