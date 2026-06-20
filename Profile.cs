using System;

namespace KeyboardProfileManager;

/// <summary>
/// Metadata stored alongside each profile (in profile.json). Kept separate from
/// the captured PowerToys files so it is never copied into the live KBM folder.
/// </summary>
internal sealed class ProfileMetadata
{
    public string Name { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public DateTime UpdatedUtc { get; set; }
    public string? SourcePowerToysVersion { get; set; }
}

/// <summary>
/// A saved keyboard profile discovered on disk.
/// </summary>
internal sealed class Profile
{
    public required string Name { get; init; }

    /// <summary>The profile's root folder (&lt;ProfilesDir&gt;\&lt;Name&gt;).</summary>
    public required string FolderPath { get; init; }

    /// <summary>The "data" subfolder holding the captured PowerToys JSON files.</summary>
    public required string DataPath { get; init; }

    public ProfileMetadata Metadata { get; init; } = new();

    public int FileCount { get; init; }

    /// <summary>True when this profile's files match the live KBM configuration.</summary>
    public bool IsActive { get; set; }
}
