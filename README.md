# TrayTile

Windows 11 dropped the taskbar's **Cascade**, **Show windows stacked** and **Show windows
side by side**, including the Shift + right-click versions that arranged only one app's
windows. TrayTile brings them back as a tray icon:

```
Windows ▸  Google Chrome (3)  ▸  Cascade
           Bitvise SSH (21)   ▸  Stacked
           Paint (1)             Side by side
                                 ─────────────
                                 Minimize all
                                 Maximize all
                                 Restore all
Start with Windows
Exit
```

Click the icon (left or right) and point at **Windows**. It lists every app with open
windows, the way the taskbar groups them, and arranges only the one you choose.

- **Cascade**: the windows overlap, each one title bar down and right of the last.
  The window that was in front stays in front.
- **Stacked**: full-width rows, one above the other.
- **Side by side**: full-height columns.
- With four or more windows, Stacked and Side by side make a grid.
- Windows are arranged on the monitor that holds the app's front window. Minimized and
  maximized windows are restored first.
- **Maximize all**: each window maximizes on the monitor it is on, minimized ones too.
  A window with no maximize button is left as it is.
- **Restore all** brings back minimized windows; it doesn't un-maximize them. Cascade,
  Stacked and Side by side do.

Only windows on the current virtual desktop are listed. Windows of programs running as
administrator can't be moved unless TrayTile runs as administrator too.

## Install

Needs the .NET 10 Desktop Runtime, or newer.

```powershell
.\build.ps1 -Run                       # builds dist\TrayTile.exe and starts it
.\dist\TrayTile.exe --startup on       # start at login (or tick "Start with Windows" in the menu)
```

Windows 11 puts new tray icons in the overflow (^). To keep TrayTile on the taskbar,
drag it out, or turn it on in Settings > Personalization > Taskbar > Other system tray icons.

`build.ps1` stops a running copy first, since it locks the file, and starts it again afterwards.

## Command line

The same actions, for shortcuts, hotkeys and scripts:

```
TrayTile.exe --list [app]           List open apps and their windows.
TrayTile.exe --arrange <app> <how>  how: cascade, stacked, side, minimize, maximize or restore
TrayTile.exe --startup on|off       Start TrayTile when you log in, or stop.
```

`<app>` is a program name such as `chrome`, or all or part of the name the menu shows.
From PowerShell, pipe the output (`TrayTile.exe --list | Out-Host`) so PowerShell waits for it.

`--snapshot-menu <file.png>` is a developer aid: it opens the menu in the middle of the
main screen, steps into Windows ▸ the first app with more than one window, and saves a
picture of it.

## Development

```powershell
dotnet run --project tests\TrayTile.Tests   # opens four test windows for a few seconds
.\tools\generate-icon.ps1                   # redraws src\TrayTile\Assets\app.ico
```

How it works:

- `WindowGroups.cs` finds the windows the taskbar shows and groups them as the taskbar
  does: by the app ID a window carries, else its package's (Store apps), else its program.
- `TrayMenu.cs` builds a native Windows menu, so it looks like the system's own menus.
  Names and icons come from Start's app list when the app is there.
- `Arranger.cs` places each window so its visible frame, not its invisible resize border,
  fills its slot.
