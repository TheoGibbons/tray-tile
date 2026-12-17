# TrayTile

A Windows tray app that brings back **Cascade windows**, **Show windows stacked** and **Show windows side by side**, one app at a time. Windows 11 dropped them from the taskbar, along with the Shift + right-click versions that arranged only one app's windows, such as all your Chrome windows.

## Download

[Latest release](https://github.com/TheoGibbons/tray-tile/releases/latest) — `TrayTile-Windows-x64.exe`, a single file with nothing to install

The same release has `TrayTile-Windows-x64-framework-dependent.exe`: the same app at a fraction of the size, for PCs that have the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) installed.

## Repo

https://github.com/TheoGibbons/tray-tile

## What it does

Launch `TrayTile.exe` and click its tray icon, with either mouse button:

```text
Windows ▸             Google Chrome (3)  ▸   Cascade
──────────────────    File Explorer (5)  ▸   Stacked
Start with Windows    Paint (1)              Side by side
Exit                                         ─────────────
                                             Minimize all
                                             Maximize all
                                             Restore all
```

**Windows** lists every app with open windows, grouped the way the taskbar groups them, with its icon and how many windows it has. Point at an app and choose what to do with its windows; other apps' windows aren't touched. An app with only one window is greyed out.

| Action | What it does |
|---|---|
| **Cascade** | The windows overlap, each one title bar down and to the right of the last, so every title bar shows. The window that was in front stays in front. |
| **Stacked** | Full-width rows, one above the other. Four or more windows make a grid. |
| **Side by side** | Full-height columns. Four or more windows make a grid. |
| **Minimize all** | Minimizes every window. |
| **Maximize all** | Maximizes each window on the monitor it's on. A window with no maximize button is left as it is. |
| **Restore all** | Brings back minimized windows. It doesn't un-maximize them; Cascade, Stacked and Side by side do. |

Cascade, Stacked and Side by side arrange the windows on the monitor that holds the app's front window, restoring minimized and maximized windows first. Each window's visible edge, not its invisible resize border, lines up with the screen and its neighbours. Every action brings the app's windows in front of other apps' windows and keeps their order.

`TrayTile-Windows-x64.exe` is self-contained for Windows x64: copy just the `.exe` to another PC; no .NET installation is needed. It requires 64-bit Windows 10 or Windows 11. Only one tray icon runs at a time; a second launch exits silently. Releases aren't signed, so Windows SmartScreen may warn the first time you run one: choose **More info**, then **Run anyway**.

**Start with Windows** in the menu starts TrayTile when you log in. It adds a startup entry for your user (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`) that points at the `.exe` where it is now, so put the file somewhere permanent first. That entry is the only thing TrayTile writes. It doesn't use the network and needs no installation.

Windows 11 puts new tray icons in the overflow (^). To keep TrayTile on the taskbar, drag it out, or turn it on in **Settings > Personalization > Taskbar > Other system tray icons**.

Only windows on the current virtual desktop are listed. Windows of programs running as administrator can't be moved unless TrayTile runs as administrator too.

## Command line

The same actions, for shortcuts, hotkeys and scripts. These run once and exit, whether or not the tray icon is running.

| Argument | What it does |
|---|---|
| `--list [app]` | Lists open apps and their windows, or only the app given. |
| `--arrange <app> <how>` | Arranges one app's windows. `<how>` is `cascade`, `stacked`, `side`, `minimize`, `maximize` or `restore`. |
| `--startup on` / `--startup off` | Turns **Start with Windows** on or off. |

`<app>` is a program name such as `chrome`, or all or part of the name the menu shows. If it matches more than one app, such as two Chrome profiles, their windows are arranged together. From PowerShell, pipe the output (`TrayTile.exe --list | Out-Host`) so PowerShell waits for it.

### From a shortcut

1. Right-click the desktop and choose **New > Shortcut**.
2. For the location, enter the path to the `.exe` in quotes, followed by the arguments:

   ```text
   "C:\Tools\TrayTile-Windows-x64.exe" --arrange chrome side
   ```

3. Name the shortcut and choose **Finish**.

To run it with a key combination, right-click the shortcut, choose **Properties**, click in **Shortcut key** and press the keys, such as Ctrl+Alt+S. Windows only honours a shortcut key for shortcuts on the desktop or in the Start menu.

## Build

With the .NET 10 SDK installed on Windows:

```powershell
./build.ps1
```

The only published file is `dist\TrayTile.exe`, a small single file that runs on the installed .NET 10 Desktop Runtime or newer. `./build.ps1 -SelfContained` builds the larger file with .NET inside it, as the release does, and `-Version 1.2.3` also stamps the version. A running copy of `dist\TrayTile.exe` is stopped first, since it locks the file, and started again afterwards; `-Run` starts it even if it wasn't running.

The executable includes a three-tile icon for the tray, Windows Explorer and shortcuts. To regenerate the icon, run `./tools/generate-icon.ps1`, then rebuild with `./build.ps1`.

How it works:

- `WindowGroups.cs` finds the windows the taskbar shows and groups them as the taskbar does: by the app ID a window carries, else its package's (Store apps), else its program.
- `TrayMenu.cs` builds a native Windows menu, so it looks like the system's own menus. Names and icons come from Start's app list when the app is there.
- `Arranger.cs` places each window so its visible frame, not its invisible resize border, fills its slot. Windows won't let one program bring another program's window in front of the window you're using, so it makes each window always-on-top for a moment and then not, which leaves it at the top of the ordinary windows.

`--snapshot-menu <file.png>` is a developer aid: it opens the menu in the middle of the main screen, steps into **Windows** ▸ the first app with more than one window, and saves a picture of it.

## Verify

```powershell
dotnet run --project tests/TrayTile.Tests
dotnet run --project tests/TrayTile.Tests -- --no-windows
```

The first command runs every check, and opens small windows of its own for a few seconds: four in the test program, and four more in a second copy of it, behind a window from a third copy. It checks the layouts, the grouping, the menu and its greyed items, and that another program's windows come in front of the window you're using, in order, for every action. The second command runs only the checks that open no windows, the layouts and the icon, as the release workflow does.

## Releasing

Push a tag such as `v1.2.3`. The [release workflow](.github/workflows/release.yml) runs the checks that open no windows, builds both executables and publishes them with a `SHA256SUMS.txt` to a GitHub release:

```bash
git tag v1.2.3
git push origin v1.2.3
```

Running the workflow by hand from the Actions tab tests and builds a branch without publishing anything.
