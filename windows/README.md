<h1 align="center">Liddddd for Windows</h1>

<p align="center">Keep your PC awake with its lid closed. Preview, not yet tested on a real laptop.</p>

<p align="center">
  <a href="https://github.com/leejaywon/liddddd/releases/download/windows-v0.9.0/Liddddd-Setup.exe"><img src="https://img.shields.io/badge/Download-Windows_(preview)-0078D4?style=for-the-badge" alt="Download the Liddddd preview for Windows"></a>
</p>

<p align="center">
  <img src="../Artwork/liddddd-windows-menu.png" alt="The Liddddd menu on Windows while off and while on" width="525">
</p>

## Install

Open `Liddddd-Setup.exe`. It is not signed yet, so Windows may warn you: choose
**More info**, then **Run anyway**. Liddddd then sits in the taskbar's
notification area, possibly behind the **^** arrow. Choose **Start**, then
close the lid.

Needs Windows 11 on an x64 or ARM64 PC. No administrator rights.

## Features

- Stops on its own after 15 minutes to 24 hours
- Stops at 10%, 20%, 30%, or 40% battery
- Stops at 90°C or when Windows keeps throttling for heat
- Puts your lid and sleep settings back when it stops, also after a crash
- On a desktop PC, keeps the PC and optionally the display awake

A closed laptop cools badly. Leave it on a hard, open surface.

## If your PC will not sleep

Open Liddddd once. It finishes an interrupted session and puts your settings
back. Or set the lid action back to sleep yourself:

```powershell
powercfg /setacvalueindex SCHEME_CURRENT SUB_BUTTONS LIDACTION 1
powercfg /setdcvalueindex SCHEME_CURRENT SUB_BUTTONS LIDACTION 1
powercfg /setactive SCHEME_CURRENT
```

## Remove

**Settings → Apps → Installed apps → Liddddd → Uninstall**.

## Development

- `src/Liddddd.Core`: sessions, safety rules and the menu's content, without any Windows calls
- `src/Liddddd`: the app itself. It draws its menu with Direct2D, because Windows cannot show its own
  popup menus in the style of Windows 11.
- `tests/Liddddd.Core.Tests`: unit tests for the core
- `installer/Liddddd.iss`: the Inno Setup script
- `scripts/build-installer.ps1`: publishes the app and builds the installer
- `scripts/generate-icons.ps1`: regenerates the icons in `src/Liddddd/Assets`

The version is only set in `Directory.Build.props`.

### Build requirements

- .NET 10 SDK
- Visual Studio with **Desktop development with C++**, to publish
- Visual Studio's **C++ ARM64 build tools**, to publish for ARM64
- [Inno Setup 6](https://jrsoftware.org/isinfo.php), to build the installer

### Build and test

```powershell
dotnet build Liddddd.slnx
dotnet test tests/Liddddd.Core.Tests
```

### Publish

```powershell
# The .NET SDK looks for the native linker with vswhere, but only on PATH.
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
dotnet publish src/Liddddd -c Release -r win-x64
```

### Installer

```powershell
powershell -ExecutionPolicy Bypass -File scripts/build-installer.ps1
```

This publishes for x64 and ARM64 and writes `artifacts/Liddddd-Setup.exe`. Add `-X64Only` if the
ARM64 build tools are not installed. Releases are built by GitHub Actions. See
[RELEASING.md](../RELEASING.md#windows).

### Test on a PC

Three environment variables help with testing:

- `LIDDDDD_FORCE_LID=1` treats a PC without a lid as a laptop. The app then really changes the lid
  action and the sleep timeout of the active power plan.
- `LIDDDDD_DATA_DIR` replaces `%LOCALAPPDATA%\Liddddd` as the folder for preferences and the saved
  session.
- `LIDDDDD_THEME=light` or `dark` shows the menu in that theme instead of the system's.

These commands show the two settings:

```powershell
powercfg /qh SCHEME_CURRENT SUB_BUTTONS LIDACTION
powercfg /qh SCHEME_CURRENT SUB_SLEEP STANDBYIDLE
```

### Command line

The installer uses the first two. All return 0 on success.

- `Liddddd.exe --quit` stops the session and the running app.
- `Liddddd.exe --uninstall` also removes the login entry and the saved files.
- `Liddddd.exe --login` starts the app without opening its menu. Start at Login uses it.
- `Liddddd.exe --watchdog <pid>` is started by the app during a session. It puts the settings back if
  the app dies.
