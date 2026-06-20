# Keyboard Profile Manager

A lightweight, **portable** Windows app for saving, switching, and managing
[PowerToys Keyboard Manager](https://learn.microsoft.com/windows/powertoys/keyboard-manager)
configurations as named **profiles**.

Build your remaps in PowerToys, capture them here under a profile name, then
swap whole keyboard layouts in and out with one click.

## Download

**Just want the program?** Download the latest `KeyboardProfileManager.exe` from the
[**Releases**](../../releases/latest) page and run it — no installation, and no .NET runtime
needed on the target PC. It is a single portable file; put it anywhere (including a USB stick).

The rest of this repository is the source code, for anyone who wants to build it themselves.

## Features

- **Save** the current PowerToys Keyboard Manager configuration as a named profile.
- **Activate** a profile — replaces the live PowerToys configuration with the saved one
  (your current configuration is auto-backed up first).
- **Rename** and **Delete** profiles (delete asks for confirmation and removes all saved files).
- **Active profile** is detected automatically and highlighted in the list.
- **Portable** — a single self-contained `.exe`; profiles are stored next to it, so the whole
  thing runs from a USB stick with no installation and no .NET runtime required on the target PC.
- Optional **alternate profiles folder** and automatic **PowerToys restart** on activation.

## How it works

PowerToys Keyboard Manager keeps its configuration as JSON files in:

```
%LOCALAPPDATA%\Microsoft\PowerToys\Keyboard Manager
```

(`default.json` = the active remaps, `settings.json` = the active configuration,
`editorSettings.json` = the editor's working state.)

A profile is a snapshot of those top-level JSON files. The app's own binaries and
log subfolders are never touched. Each profile is stored as:

```
<ProfilesFolder>\<ProfileName>\
    profile.json        # metadata (name, dates) — never copied into PowerToys
    data\               # the captured PowerToys JSON files
        default.json
        settings.json
        editorSettings.json
        editorSettings.json.bak
```

By default `<ProfilesFolder>` is a `Profiles` folder beside the executable. You can
point it elsewhere in **Settings**.

Activating a profile copies the files in its `data\` folder back over the live
configuration. The previous live configuration is first copied to
`<ProfilesFolder>\_AutoBackup` so you can recover it.

> **Applying changes:** PowerToys loads its key mappings at startup, so after activating a
> profile PowerToys is restarted to apply them (this is on by default and can be turned off
> in Settings). The restart stops the whole PowerToys process family, waits for it to fully
> exit (so its single-instance lock is released), relaunches it, and confirms it came back.
> If you disable the restart, toggle Keyboard Manager off and on — or restart PowerToys —
> for the new mappings to take effect. If PowerToys is running elevated and the app is not,
> the automatic restart may be blocked; restart PowerToys manually in that case.

## Usage

1. Set up your key remaps in PowerToys → Keyboard Manager.
2. Open **Keyboard Profile Manager** and click **Save Current as Profile…**, give it a name.
3. Repeat for as many layouts as you like.
4. Select a profile and click **Activate** to switch to it.

## Building from source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
pwsh -File build.ps1
```

The portable executable is produced at `dist\KeyboardProfileManager.exe`.

To run during development:

```powershell
dotnet run
```

## Settings & environment

All settings live in `KeyboardProfileManager.settings.json` next to the executable and are
editable from the **Settings** dialog:

- **Profiles folder** — where profiles are stored (default: `Profiles` beside the executable).
- **PowerToys Keyboard Manager folder** — the source of the configuration files
  (default: `%LOCALAPPDATA%\Microsoft\PowerToys\Keyboard Manager`). Override if Microsoft ever
  changes the location, or for a non-standard install.
- **PowerToys program folder** — the folder containing `PowerToys.exe`, used to restart
  PowerToys. Leave blank to detect automatically (the running process, then the common install
  locations such as `%LOCALAPPDATA%\PowerToys` and `%ProgramFiles%\PowerToys`).
- **Restart PowerToys on activate** — on by default.

The **`KPM_KBM_DIR`** environment variable also overrides the Keyboard Manager folder (the
Settings value takes precedence over it).

## Notes

- No administrator rights required; the app only reads/writes `%LOCALAPPDATA%` and its own
  profiles folder.
- Targets Windows 10/11 (x64).
