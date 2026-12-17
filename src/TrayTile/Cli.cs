namespace TrayTile;

/// <summary>Command-line use, for shortcuts, hotkeys and scripts.</summary>
internal static class Cli
{
    private const string Usage = """
        TrayTile: arrange one app's windows from the system tray.

          TrayTile.exe                        Run in the tray. Click the icon for the menu.
          TrayTile.exe --list [app]           List open apps and their windows.
          TrayTile.exe --arrange <app> <how>  Arrange an app's windows without the menu.
                                              how: cascade, stacked, side, minimize, maximize or restore
          TrayTile.exe --startup on|off       Start TrayTile when you log in, or stop.

        <app> is a program name such as chrome, or all or part of the name the menu shows.
        From PowerShell, pipe the output (TrayTile.exe --list | Out-Host) so it waits for it.
        """;

    public static int Run(string[] args)
    {
        ConnectConsole();
        try
        {
            string command = args[0].ToLowerInvariant();
            switch (command)
            {
                case "--list" when args.Length <= 2:
                    return List(args.Length == 2 ? args[1] : null);
                case "--arrange" when args.Length == 3:
                    return Arrange(args[1], args[2]);
                case "--startup" when args.Length == 2 && args[1].ToLowerInvariant() is "on" or "off":
                    Startup.SetEnabled(args[1].Equals("on", StringComparison.OrdinalIgnoreCase));
                    Console.WriteLine(Startup.IsEnabled ? $"TrayTile will start when you log in: {Environment.ProcessPath}" : "TrayTile will not start when you log in.");
                    return 0;
                case "--snapshot-menu" when args.Length == 2:
                    return MenuSnapshot.Capture(args[1]);
                default:
                    Console.WriteLine(Usage);
                    return command is "--help" or "-h" or "/?" ? 0 : 2;
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("TrayTile: " + e.Message);
            return 1;
        }
        finally
        {
            Console.Out.Flush();
        }
    }

    private static int List(string? query)
    {
        var groups = query is null ? WindowGroups.Get() : Find(query);
        if (groups.Count == 0) Console.WriteLine(query is null ? "No windows open." : $"No open app matches \"{query}\".");
        foreach (var group in groups)
        {
            string program = group.ExePath is null ? "" : "  " + Path.GetFileName(group.ExePath);
            string appId = group.AppId is null ? "" : $"  [{group.AppId}]";
            Console.WriteLine($"{group.Name} ({group.Windows.Count}){program}{appId}");
            foreach (var window in group.Windows)
            {
                string where = Native.IsIconic(window.Handle) ? "minimized"
                    : Native.GetFrameBounds(window.Handle) is { } frame ? $"{frame.X},{frame.Y} {frame.Width}x{frame.Height}"
                    : "?";
                Console.WriteLine($"    0x{window.Handle:X8}  {where,-22}  {window.Title}");
            }
        }
        return 0;
    }

    private static int Arrange(string query, string how)
    {
        ArrangeAction? action = how.ToLowerInvariant() switch
        {
            "cascade" => ArrangeAction.Cascade,
            "stacked" or "stack" => ArrangeAction.Stacked,
            "side" or "sidebyside" or "side-by-side" => ArrangeAction.SideBySide,
            "minimize" or "minimise" => ArrangeAction.MinimizeAll,
            "maximize" or "maximise" => ArrangeAction.MaximizeAll,
            "restore" => ArrangeAction.RestoreAll,
            _ => null,
        };
        if (action is null)
        {
            Console.Error.WriteLine($"TrayTile: \"{how}\" is not cascade, stacked, side, minimize, maximize or restore.");
            return 2;
        }
        var groups = Find(query);
        if (groups.Count == 0)
        {
            Console.Error.WriteLine($"TrayTile: no open app matches \"{query}\".");
            return 1;
        }
        // Several groups can match, such as two Chrome profiles: arrange them as one.
        var windows = groups.SelectMany(g => g.Windows).OrderBy(w => w.ZOrder).Select(w => w.Handle).ToList();
        Arranger.Run(windows, action.Value);
        return 0;
    }

    /// <summary>Program name first (chrome), then the menu's name, then part of it.</summary>
    private static List<WindowGroup> Find(string query)
    {
        var groups = WindowGroups.Get();
        var byProgram = groups.Where(g => g.ExePath is not null
            && Path.GetFileNameWithoutExtension(g.ExePath).Equals(query, StringComparison.OrdinalIgnoreCase)).ToList();
        if (byProgram.Count > 0) return byProgram;
        var byName = groups.Where(g => g.Name.Equals(query, StringComparison.OrdinalIgnoreCase)).ToList();
        if (byName.Count > 0) return byName;
        return groups.Where(g => g.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    // TrayTile is a windowed program, so it has no console of its own. Write to the
    // pipe or file it was given, or else to the console it was started from.
    private static void ConnectConsole()
    {
        const int StdOutput = -11;
        const uint Disk = 1, Pipe = 3;
        uint type = Native.GetFileType(Native.GetStdHandle(StdOutput));
        if (type is not (Disk or Pipe)) Native.AttachConsole(-1);
    }
}
