using System;
using System.IO;

namespace KeyboardProfileManager;

/// <summary>
/// Central place for all the filesystem locations the app cares about.
/// Everything is resolved relative to the executable so the app stays portable.
/// </summary>
internal static class AppPaths
{
    /// <summary>Folder that contains the running executable.</summary>
    public static string AppDir { get; } =
        AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);

    /// <summary>The app's own settings file, kept next to the executable.</summary>
    public static string SettingsFile =>
        Path.Combine(AppDir, "KeyboardProfileManager.settings.json");

    /// <summary>Default location for saved profiles (overridable in settings).</summary>
    public static string DefaultProfilesDir =>
        Path.Combine(AppDir, "Profiles");

    /// <summary>
    /// The live PowerToys Keyboard Manager configuration folder. Can be overridden
    /// with the KPM_KBM_DIR environment variable (useful for non-standard PowerToys
    /// installs or testing).
    /// </summary>
    public static string KbmDir =>
        Environment.GetEnvironmentVariable("KPM_KBM_DIR") is { Length: > 0 } overridePath
            ? overridePath
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft", "PowerToys", "Keyboard Manager");
}
