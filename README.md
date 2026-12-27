<p align="center">
  <img src="Artwork/liddddd-appicon.png" alt="Liddddd app icon" width="160">
</p>

<h1 align="center">Liddddd</h1>

<p align="center">
  <img src="https://img.shields.io/badge/Swift-6.0-F05138?logo=swift&logoColor=white" alt="Swift 6.0">
  <img src="https://img.shields.io/badge/UI-AppKit-000000?logo=apple&logoColor=white" alt="AppKit">
  <img src="https://img.shields.io/badge/Build-SwiftPM-F05138?logo=swift&logoColor=white" alt="Swift Package Manager">
  <img src="https://img.shields.io/badge/Windows-C%23-512BD4?logo=dotnet&logoColor=white" alt="C# on Windows">
</p>

Keep your Mac or PC awake with its lid closed. Super light & super useful.

<p align="center">
  <a href="https://github.com/leejaywon/liddddd/releases/latest/download/Liddddd.dmg"><img src="https://img.shields.io/badge/Download-macOS-2f6fe0?style=for-the-badge&logo=apple&logoColor=white" alt="Download Liddddd for macOS"></a>
  <a href="https://github.com/leejaywon/liddddd/releases/download/windows-v0.9.0/Liddddd-Setup.exe"><img src="https://img.shields.io/badge/Download-Windows_(preview)-0078D4?style=for-the-badge" alt="Download the Liddddd preview for Windows"></a>
</p>

<p align="center">
  <img src="Artwork/liddddd-menu.svg" alt="The Liddddd menu while off and while on" width="760">
</p>

On Windows? See the [Windows guide](windows/README.md). The rest of this page is about the Mac app.

## Install

1. [Download Liddddd.dmg](https://github.com/leejaywon/liddddd/releases/latest/download/Liddddd.dmg).
   Older versions are on the [Releases](https://github.com/leejaywon/liddddd/releases) page.
2. Open it and drag Liddddd to the Applications folder.
3. Open Liddddd from Applications. macOS asks you to allow its background item
   in **System Settings → General → Login Items & Extensions**. Liddddd needs
   this helper because turning off sleep requires administrator rights.

Liddddd lives in the menu bar. Choose **Start**, then close the lid.

## Features

- Stops on its own after 15 minutes to 8 hours
- Stops when the battery falls to 10%, 20%, 30%, or 40%
- Stops when the chip reaches 90°C, or when macOS reports that the Mac is too
  hot if the temperature cannot be read
- Stops if another app or command changes the sleep setting
- No analytics, accounts, network requests, or stored personal data

## Requirements

- MacBook with Apple silicon
- macOS 15 or later
- An administrator account to approve the helper

## Heat

A Mac that runs with its lid closed cannot cool itself as well as an open one.
Leave it on a hard, open surface. Do not put it in a bag or under a blanket
while Liddddd is on.

## If your Mac will not sleep

Liddddd turns sleep back on whenever it stops. If the app was deleted during a
session, or sleep stays off for any other reason, turn it back on yourself in
Terminal:

```bash
sudo pmset -a disablesleep 0
```

## Remove

Choose **More → Remove Helper** from the Liddddd menu. Liddddd stops, removes
its helper and saved session state, and quits. Then move `Liddddd.app` to the
Trash.

## Privacy and security

Liddddd works entirely on your computer. It does not use analytics, accounts, or
network services. Please report security issues privately as described in
[SECURITY.md](SECURITY.md).

## License

Liddddd is available under the [MIT License](LICENSE).
