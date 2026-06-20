using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace KeyboardProfileManager;

/// <summary>
/// Core logic: discover, create, rename, delete and activate keyboard profiles.
/// A profile folder looks like:
///
///     &lt;ProfilesDir&gt;\&lt;Name&gt;\
///         profile.json        (our metadata — never copied to PowerToys)
///         data\               (snapshot of the KBM JSON files)
///             default.json
///             settings.json
///             editorSettings.json
///             editorSettings.json.bak
/// </summary>
internal sealed class ProfileManager
{
    private const string DataFolderName = "data";
    private const string MetadataFileName = "profile.json";
    private const string AutoBackupFolderName = "_AutoBackup";

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static readonly char[] InvalidNameChars = Path.GetInvalidFileNameChars();

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private readonly AppSettings _settings;

    public ProfileManager(AppSettings settings) => _settings = settings;

    public string ProfilesDir => _settings.EffectiveProfilesDirectory;

    public string KbmDir =>
        string.IsNullOrWhiteSpace(_settings.PowerToysKbmFolder)
            ? AppPaths.KbmDir
            : _settings.PowerToysKbmFolder!.Trim();

    public bool KbmFolderExists => Directory.Exists(KbmDir);

    public void EnsureProfilesDir() => Directory.CreateDirectory(ProfilesDir);

    // ---- Discovery ---------------------------------------------------------

    public IReadOnlyList<Profile> ListProfiles()
    {
        var result = new List<Profile>();
        if (!Directory.Exists(ProfilesDir))
            return result;

        foreach (var dir in Directory.GetDirectories(ProfilesDir))
        {
            var name = Path.GetFileName(dir);

            // Skip internal/reserved folders such as _AutoBackup.
            if (name.StartsWith('_') || name.StartsWith('.'))
                continue;

            var dataPath = Path.Combine(dir, DataFolderName);
            if (!Directory.Exists(dataPath))
                continue;

            var meta = LoadMetadata(dir, name);
            var fileCount = Directory.GetFiles(dataPath).Length;

            result.Add(new Profile
            {
                Name = name,
                FolderPath = dir,
                DataPath = dataPath,
                Metadata = meta,
                FileCount = fileCount,
            });
        }

        var active = FindActiveProfileName(result);
        foreach (var p in result)
            p.IsActive = active is not null
                && string.Equals(p.Name, active, StringComparison.OrdinalIgnoreCase);

        return result
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // ---- Create ------------------------------------------------------------

    public Profile SaveCurrent(string name)
    {
        ValidateName(name);

        if (!KbmFolderExists)
            throw new InvalidOperationException(
                "The PowerToys Keyboard Manager folder was not found:\n\n" + KbmDir +
                "\n\nMake sure PowerToys is installed and Keyboard Manager has been used at least once.");

        var folder = Path.Combine(ProfilesDir, name);
        if (Directory.Exists(folder))
            throw new InvalidOperationException($"A profile named \"{name}\" already exists.");

        var data = Path.Combine(folder, DataFolderName);
        Directory.CreateDirectory(data);

        var copied = CopyConfigFiles(KbmDir, data);
        if (copied == 0)
        {
            // Nothing captured — don't leave an empty profile behind.
            TryDeleteDirectory(folder);
            throw new InvalidOperationException(
                "No Keyboard Manager configuration files were found to save.");
        }

        var now = DateTime.UtcNow;
        var meta = new ProfileMetadata
        {
            Name = name,
            CreatedUtc = now,
            UpdatedUtc = now,
            SourcePowerToysVersion = DetectPowerToysVersion(),
        };
        SaveMetadata(folder, meta);

        return new Profile
        {
            Name = name,
            FolderPath = folder,
            DataPath = data,
            Metadata = meta,
            FileCount = copied,
        };
    }

    // ---- Rename ------------------------------------------------------------

    public void Rename(string oldName, string newName)
    {
        ValidateName(newName);

        var oldFolder = Path.Combine(ProfilesDir, oldName);
        var newFolder = Path.Combine(ProfilesDir, newName);

        if (!Directory.Exists(oldFolder))
            throw new InvalidOperationException($"Profile \"{oldName}\" no longer exists.");

        if (string.Equals(oldName, newName, StringComparison.Ordinal))
            return; // no change

        var caseOnlyChange = string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase);

        if (!caseOnlyChange && Directory.Exists(newFolder))
            throw new InvalidOperationException($"A profile named \"{newName}\" already exists.");

        if (caseOnlyChange)
        {
            // Windows treats names case-insensitively; round-trip via a temp name.
            var tmp = Path.Combine(ProfilesDir, "_rename_" + Guid.NewGuid().ToString("N"));
            Directory.Move(oldFolder, tmp);
            Directory.Move(tmp, newFolder);
        }
        else
        {
            Directory.Move(oldFolder, newFolder);
        }

        var meta = LoadMetadata(newFolder, newName);
        meta.Name = newName;
        meta.UpdatedUtc = DateTime.UtcNow;
        SaveMetadata(newFolder, meta);
    }

    // ---- Delete ------------------------------------------------------------

    public void Delete(string name)
    {
        var folder = Path.Combine(ProfilesDir, name);
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }

    // ---- Activate ----------------------------------------------------------

    /// <summary>
    /// Copies a profile's stored files over the live KBM configuration.
    /// The current live configuration is first backed up to _AutoBackup.
    /// </summary>
    public void Activate(string name)
    {
        var folder = Path.Combine(ProfilesDir, name);
        var data = Path.Combine(folder, DataFolderName);

        if (!Directory.Exists(data))
            throw new InvalidOperationException($"Profile \"{name}\" has no stored data.");

        if (!KbmFolderExists)
            throw new InvalidOperationException(
                "The PowerToys Keyboard Manager folder was not found:\n\n" + KbmDir);

        BackupLiveConfig();

        var copied = CopyConfigFiles(data, KbmDir);
        if (copied == 0)
            throw new InvalidOperationException(
                $"Profile \"{name}\" did not contain any configuration files to activate.");
    }

    /// <summary>Snapshots the current live config to &lt;ProfilesDir&gt;\_AutoBackup (last one wins).</summary>
    private void BackupLiveConfig()
    {
        if (!KbmFolderExists)
            return;

        var backup = Path.Combine(ProfilesDir, AutoBackupFolderName);
        Directory.CreateDirectory(backup);
        CopyConfigFiles(KbmDir, backup);
    }

    // ---- PowerToys -----------------------------------------------------------

    /// <summary>
    /// Stops the entire PowerToys process family and restarts it so a newly activated
    /// configuration is loaded. PowerToys only loads its key mappings at startup and
    /// enforces a single instance, so we must wait for every PowerToys process to exit
    /// (releasing the single-instance lock) before relaunching, then confirm it came back.
    /// </summary>
    public (bool restarted, string message) RestartPowerToys()
    {
        var exe = ResolvePowerToysExe();

        Process[] family;
        try
        {
            family = Process.GetProcesses()
                .Where(p => SafeNameStartsWith(p, "PowerToys"))
                .ToArray();
        }
        catch (Exception ex)
        {
            return (false, "Could not query PowerToys processes: " + ex.Message);
        }

        var wasRunning = family.Length > 0;
        var killFailed = false;

        // Stop the runner and every module process (FancyZones, Settings, the KBM engine, …).
        foreach (var p in family)
        {
            try { p.Kill(entireProcessTree: true); }
            catch { killFailed = true; }
        }
        foreach (var p in family)
        {
            try { p.WaitForExit(5000); }
            catch { /* ignore */ }
            finally { p.Dispose(); }
        }

        if (exe is null)
            return (false, wasRunning
                ? "The profile was activated and PowerToys was stopped, but the PowerToys program " +
                  "file could not be located, so it was not restarted automatically. Set the PowerToys " +
                  "program folder in Settings, then start PowerToys manually."
                : "The profile was activated. PowerToys could not be found to start it — set the " +
                  "PowerToys program folder in Settings if it is installed in a non-standard location.");

        if (killFailed)
            return (false,
                "The profile was activated, but PowerToys could not be fully stopped (it may be running " +
                "with administrator rights). Please restart PowerToys manually for the new mappings to take effect.");

        // Give Windows a moment to release the single-instance lock held by the now-exited processes.
        Thread.Sleep(800);

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? string.Empty,
            });
        }
        catch (Exception ex)
        {
            return (false,
                "The profile was activated, but PowerToys could not be restarted automatically: " +
                ex.Message + "\n\nPlease start PowerToys manually.");
        }

        // Confirm the runner actually came back up (it silently exits if the lock is still held).
        for (var i = 0; i < 12; i++)
        {
            Thread.Sleep(300);
            if (Process.GetProcessesByName("PowerToys").Length > 0)
                return (true, "PowerToys was restarted to apply the new configuration.");
        }

        return (false,
            "The profile was activated and PowerToys was launched, but it did not reappear within a few " +
            "seconds. If your new mappings aren't active, please start PowerToys manually.");
    }

    /// <summary>
    /// Finds PowerToys.exe: the configured program folder first, then the running process,
    /// then the common install locations.
    /// </summary>
    public string? ResolvePowerToysExe()
    {
        if (!string.IsNullOrWhiteSpace(_settings.PowerToysProgramFolder))
        {
            var configured = Path.Combine(_settings.PowerToysProgramFolder!.Trim(), "PowerToys.exe");
            if (File.Exists(configured))
                return configured;
        }

        try
        {
            foreach (var p in Process.GetProcessesByName("PowerToys"))
            {
                try
                {
                    var f = p.MainModule?.FileName;
                    if (!string.IsNullOrEmpty(f) && File.Exists(f))
                        return f;
                }
                catch { /* elevated process — fall back to known locations */ }
                finally { p.Dispose(); }
            }
        }
        catch { /* ignore */ }

        foreach (var candidate in DefaultPowerToysExeCandidates())
            if (File.Exists(candidate))
                return candidate;

        return null;
    }

    private static IEnumerable<string> DefaultPowerToysExeCandidates()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        yield return Path.Combine(local, "PowerToys", "PowerToys.exe");
        if (!string.IsNullOrEmpty(programFiles))
            yield return Path.Combine(programFiles, "PowerToys", "PowerToys.exe");
        if (!string.IsNullOrEmpty(programFilesX86))
            yield return Path.Combine(programFilesX86, "PowerToys", "PowerToys.exe");
    }

    private static bool SafeNameStartsWith(Process p, string prefix)
    {
        try { return p.ProcessName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    private static string? DetectPowerToysVersion()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("PowerToys"))
            {
                try
                {
                    var v = p.MainModule?.FileVersionInfo.ProductVersion;
                    if (!string.IsNullOrWhiteSpace(v))
                        return v;
                }
                catch { /* ignore */ }
                finally { p.Dispose(); }
            }
        }
        catch { /* ignore */ }
        return null;
    }

    // ---- Active-profile detection -----------------------------------------

    private string? FindActiveProfileName(IEnumerable<Profile> profiles)
    {
        if (!KbmFolderExists)
            return null;

        foreach (var p in profiles)
        {
            if (MatchesLiveConfig(p.DataPath))
                return p.Name;
        }
        return null;
    }

    /// <summary>
    /// A profile matches the live config when its key files are byte-identical
    /// to the ones in the KBM folder.
    /// </summary>
    private bool MatchesLiveConfig(string dataDir)
    {
        var keyFiles = new[] { "default.json", "settings.json" };
        var comparedAny = false;

        foreach (var key in keyFiles)
        {
            var stored = Path.Combine(dataDir, key);
            var live = Path.Combine(KbmDir, key);

            if (!File.Exists(stored))
                continue; // profile doesn't carry this file — ignore it

            if (!File.Exists(live) || !FilesEqual(stored, live))
                return false;

            comparedAny = true;
        }

        return comparedAny;
    }

    // ---- Helpers -----------------------------------------------------------

    /// <summary>
    /// Copies the top-level *.json / *.bak files from <paramref name="source"/> to
    /// <paramref name="dest"/>. Subfolders (PowerToys' own binaries and logs) are ignored.
    /// </summary>
    private static int CopyConfigFiles(string source, string dest)
    {
        Directory.CreateDirectory(dest);
        var count = 0;

        foreach (var file in Directory.GetFiles(source))
        {
            if (!IsConfigFile(file))
                continue;

            var target = Path.Combine(dest, Path.GetFileName(file));
            File.Copy(file, target, overwrite: true);
            count++;
        }

        return count;
    }

    private static bool IsConfigFile(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.Equals(".json", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".bak", StringComparison.OrdinalIgnoreCase);
    }

    private static bool FilesEqual(string a, string b)
    {
        try
        {
            var fa = new FileInfo(a);
            var fb = new FileInfo(b);
            if (fa.Length != fb.Length)
                return false;

            using var sa = fa.OpenRead();
            using var sb = fb.OpenRead();

            var bufA = new byte[8192];
            var bufB = new byte[8192];
            int readA;
            while ((readA = sa.Read(bufA, 0, bufA.Length)) > 0)
            {
                var readB = ReadFully(sb, bufB, readA);
                if (readA != readB)
                    return false;
                for (var i = 0; i < readA; i++)
                    if (bufA[i] != bufB[i])
                        return false;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static int ReadFully(Stream s, byte[] buffer, int count)
    {
        var total = 0;
        while (total < count)
        {
            var read = s.Read(buffer, total, count - total);
            if (read == 0)
                break;
            total += read;
        }
        return total;
    }

    private static ProfileMetadata LoadMetadata(string folder, string fallbackName)
    {
        var path = Path.Combine(folder, MetadataFileName);
        try
        {
            if (File.Exists(path))
            {
                var meta = JsonSerializer.Deserialize<ProfileMetadata>(File.ReadAllText(path));
                if (meta is not null)
                {
                    if (string.IsNullOrWhiteSpace(meta.Name))
                        meta.Name = fallbackName;
                    return meta;
                }
            }
        }
        catch { /* fall through to defaults */ }

        var created = Directory.Exists(folder)
            ? Directory.GetCreationTimeUtc(folder)
            : DateTime.UtcNow;

        return new ProfileMetadata
        {
            Name = fallbackName,
            CreatedUtc = created,
            UpdatedUtc = created,
        };
    }

    private static void SaveMetadata(string folder, ProfileMetadata meta)
    {
        var path = Path.Combine(folder, MetadataFileName);
        File.WriteAllText(path, JsonSerializer.Serialize(meta, JsonOpts));
    }

    private static void TryDeleteDirectory(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch { /* best effort */ }
    }

    public static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Please enter a profile name.");

        name = name.Trim();

        if (name.Length > 100)
            throw new ArgumentException("Profile name is too long (max 100 characters).");

        if (name.IndexOfAny(InvalidNameChars) >= 0)
            throw new ArgumentException("Profile name cannot contain any of: \\ / : * ? \" < > |");

        if (name.StartsWith('_') || name.StartsWith('.'))
            throw new ArgumentException("Profile name cannot start with '_' or '.'.");

        if (name.EndsWith('.') || name.EndsWith(' '))
            throw new ArgumentException("Profile name cannot end with a space or a period.");

        if (ReservedNames.Contains(name))
            throw new ArgumentException($"\"{name}\" is a name reserved by Windows.");
    }
}
