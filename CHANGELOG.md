# Changelog

Release notes are listed newest first. The Windows version has its own
[changelog](windows/CHANGELOG.md).

## 1.1.0

- Adds a 3 hour option to **Stop after**.
- Adds a 40% option to **Stop at battery**.
- Keeps the menu open after you choose a time or battery level, and after **Start** or **Stop**. If either one fails, the menu shows why.
- Asks you to update the helper once after you install this version. Choose **Update Helper** in the menu.
- Tries again on its own when macOS does not set up the updated helper right away.
- Fixes **Quit** doing nothing when Liddddd opened its own menu, such as right after launch or from the Dock.

## 1.0.0

First signed and notarized release.

- Keeps your Mac awake with the lid closed for 15 minutes to 8 hours.
- Stops on its own at 10%, 20%, or 30% battery, at 90°C, or when macOS reports the Mac is too hot.
- Turns sleep back on after a restart or if another app changes the sleep setting.
