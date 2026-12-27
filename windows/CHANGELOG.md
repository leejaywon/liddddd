# Changelog for Windows

Release notes are listed newest first.

## 0.9.0

First preview for Windows 11. It has not been tested on a real laptop yet.

- Keeps your PC awake with the lid closed for 15 minutes to 24 hours.
- Sets the lid close action to "Do nothing" and the sleep timeout to "Never" during a session, and puts your own settings back afterwards, also after a crash or restart.
- Stops on its own at 10%, 20%, 30%, or 40% battery, at 90°C, or when Windows keeps reporting thermal throttling.
- Stops if another app changes the lid or sleep setting.
- Does what closing the lid normally does if it stops on its own while the lid is closed.
- Works on desktop PCs too, where it only prevents sleep when idle. **Keep display on** keeps the screen on.
- Can start at login.

Known limit: a screen reader reads the menu's name and the selected row, but cannot browse the rows as a list.

The installer is not signed. If Windows shows "Windows protected your PC", choose **More info**, then **Run anyway**.
