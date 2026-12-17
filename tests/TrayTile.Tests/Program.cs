using System.Diagnostics;
using TrayTile;

// Runs with `dotnet run --project tests\TrayTile.Tests`. The window tests open small
// windows of their own for a few seconds and arrange only those. `-- --no-windows`
// skips them, for the release workflow: they need a desktop someone is signed in to.
internal static class Program
{
    private static int failures;

    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        if (args.Length >= 3 && args[0] == "--host") return Host(int.Parse(args[1]), args[2], args.Contains("--front"));
        LayoutTests();
        if (!args.Contains("--no-windows"))
        {
            WindowTests();
            OtherAppTests();
        }
        IconTests();
        Console.WriteLine(failures == 0 ? "All checks passed." : $"{failures} check(s) failed.");
        return failures == 0 ? 0 : 1;
    }

    private static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "PASS: " : "FAIL: ") + what);
        if (!ok) failures++;
    }

    private static void LayoutTests()
    {
        var work = new Rectangle(100, 50, 2560, 1392);
        foreach (var layout in new[] { ArrangeAction.Stacked, ArrangeAction.SideBySide })
        {
            bool allTile = true;
            for (int count = 1; count <= 12; count++)
                allTile &= TilesExactly(Layouts.Compute(layout, count, work, 144), work, count);
            Check(allTile, $"{layout}: 1 to 12 windows fill the work area with no overlap");
        }

        var side = Layouts.Compute(ArrangeAction.SideBySide, 3, work, 96);
        Check(side.All(s => s.Height == work.Height && s.Top == work.Top), "side by side: three windows are full-height columns");
        var stacked = Layouts.Compute(ArrangeAction.Stacked, 3, work, 96);
        Check(stacked.All(s => s.Width == work.Width && s.Left == work.Left), "stacked: three windows are full-width rows");
        var five = Layouts.Compute(ArrangeAction.SideBySide, 5, work, 96);
        Check(five.Take(3).All(s => s.Top == work.Top) && five.Skip(3).All(s => s.Width == work.Width / 2),
            "side by side: five windows are a row of three over a row of two");

        var cascade = Layouts.Compute(ArrangeAction.Cascade, 5, work, 144);
        bool stepped = Enumerable.Range(1, 4).All(i =>
            cascade[i].X - cascade[i - 1].X == 48 && cascade[i].Y - cascade[i - 1].Y == 48 && cascade[i].Size == cascade[0].Size);
        Check(stepped, "cascade: each window one title bar (48 px at 150%) down and right");
        var many = Layouts.Compute(ArrangeAction.Cascade, 30, work, 144);
        Check(many.All(work.Contains), "cascade: 30 windows stay on the screen");
    }

    private static bool TilesExactly(Rectangle[] slots, Rectangle work, int count)
    {
        if (slots.Length != count || !slots.All(work.Contains)) return false;
        long area = slots.Sum(s => (long)s.Width * s.Height);
        for (int i = 0; i < slots.Length; i++)
            for (int j = i + 1; j < slots.Length; j++)
                if (slots[i].IntersectsWith(slots[j])) return false;
        return area == (long)work.Width * work.Height;
    }

    private static void WindowTests()
    {
        var forms = Enumerable.Range(1, 4).Select(i => new Form
        {
            Text = $"TrayTile test window {i}",
            StartPosition = FormStartPosition.Manual,
            Location = new Point(200 + 40 * i, 200 + 40 * i),
            Size = new Size(500, 350),
        }).ToList();
        try
        {
            foreach (var form in forms) form.Show();
            Application.DoEvents();
            forms[1].WindowState = FormWindowState.Minimized;
            forms[2].WindowState = FormWindowState.Maximized;
            Application.DoEvents();

            var handles = forms.Select(f => f.Handle).ToHashSet();
            var group = WindowGroups.Get(includeOwnProcess: true).FirstOrDefault(g => g.Windows.Any(w => handles.Contains(w.Handle)));
            Check(group is not null && group.Windows.Count == 4 && group.Windows.All(w => handles.Contains(w.Handle)),
                "the four test windows are found as one group");
            if (group is null) return;
            Check(group.Name.Length > 0, $"the group has a name (\"{group.Name}\")");

            var windows = group.Handles;
            var (work, dpi) = Native.GetWorkArea(Native.MonitorFromWindow(windows[0], Native.MONITOR_DEFAULTTONEAREST));
            foreach (var layout in new[] { ArrangeAction.Stacked, ArrangeAction.SideBySide, ArrangeAction.Cascade })
            {
                Arranger.Run(windows, layout);
                Application.DoEvents();
                var expected = Layouts.Compute(layout, windows.Count, work, dpi).OrderBy(r => (r.Y, r.X)).ToList();
                var actual = windows.Select(h => Native.GetFrameBounds(h) ?? Rectangle.Empty).OrderBy(r => (r.Y, r.X)).ToList();
                bool normal = windows.All(h => !Native.IsIconic(h) && !Native.IsZoomed(h));
                Check(normal && expected.SequenceEqual(actual),
                    $"{layout}: minimized and maximized windows are restored and every visible frame lands on its slot");
            }

            var front = Native.GetFrameBounds(windows[0]);
            var last = Layouts.Compute(ArrangeAction.Cascade, windows.Count, work, dpi)[^1];
            Check(front == last, "cascade: the front window ends at the bottom right, on top");

            Arranger.Run(windows, ArrangeAction.MinimizeAll);
            Application.DoEvents();
            Check(windows.All(Native.IsIconic), "minimize all minimizes every window");
            Arranger.Run(windows, ArrangeAction.RestoreAll);
            Application.DoEvents();
            Check(windows.All(h => !Native.IsIconic(h)), "restore all brings every window back");

            Native.ShowWindow(windows[^1], Native.SW_MINIMIZE);
            Application.DoEvents();
            Arranger.Run(windows, ArrangeAction.MaximizeAll);
            Application.DoEvents();
            Check(windows.All(Native.IsZoomed), "maximize all maximizes every window, a minimized one too");
            var z = ZOrder();
            Check(windows.OrderBy(z.IndexOf).SequenceEqual(windows), "maximize all keeps the app's front-to-back order");
            using (var fixedSize = new Form { Text = "TrayTile fixed-size window", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false })
            {
                fixedSize.Show();
                Application.DoEvents();
                Arranger.Run([fixedSize.Handle], ArrangeAction.MaximizeAll);
                Application.DoEvents();
                Check(!Native.IsZoomed(fixedSize.Handle), "maximize all leaves a window with no maximize button as it is");
            }

            using var menu = TrayMenu.Build(dpi, startupEnabled: false, includeOwnProcess: true);
            int index = menu.Groups.ToList().FindIndex(g => g.Key == group.Key);
            Check(index >= 0, "the menu lists the test windows' app");
            Check(menu.IconCount == menu.Groups.Count, $"every app in the menu has an icon ({menu.IconCount} of {menu.Groups.Count})");
            int single = menu.Groups.Count(g => g.Windows.Count == 1);
            Check(menu.Groups.Select((g, i) => menu.IsGroupEnabled(i) == g.Windows.Count > 1).All(ok => ok),
                $"apps with one window are greyed out ({single} of {menu.Groups.Count}), the rest are not");
            Check(menu.TryGetAction(100 + index * 8 + 2, out var chosen, out var action) && chosen.Key == group.Key && action == ArrangeAction.SideBySide,
                "a menu choice maps back to its app and action");
            Check(!menu.TryGetAction(TrayMenu.ExitId, out _, out _), "Exit is not an arrange action");
        }
        finally
        {
            foreach (var form in forms) form.Dispose();
        }
    }

    // The real case: the windows belong to another program, and a third program's window
    // is in front (Windows Terminal, say). Every arranged window must end up in front of it.
    private static void OtherAppTests()
    {
        using var app = Helper.Start(4, "TrayTile other app");
        foreach (var layout in new[] { ArrangeAction.Cascade, ArrangeAction.Stacked, ArrangeAction.SideBySide, ArrangeAction.RestoreAll, ArrangeAction.MaximizeAll })
        {
            using var blocker = Helper.Start(1, "TrayTile window in front", front: true);
            var z = ZOrder();
            Console.WriteLine($"  ({layout}: the window in front is {(Native.GetForegroundWindow() == blocker.Handles[0] ? "" : "not ")}the foreground window)");
            var windows = app.Handles.OrderBy(z.IndexOf).ToList();
            Arranger.Run(windows, layout);
            Application.DoEvents();

            z = ZOrder();
            int blockerZ = z.IndexOf(blocker.Handles[0]);
            Check(windows.All(h => z.IndexOf(h) < blockerZ), $"{layout}: all four of another app's windows come in front of the window that was in front");
            var byZ = windows.OrderBy(z.IndexOf).ToList();
            Check(byZ[0] == windows[0], $"{layout}: the app's front window is still its front window");
            if (layout == ArrangeAction.MaximizeAll)
                Check(windows.All(Native.IsZoomed), "maximize all maximizes another app's windows");
            if (layout == ArrangeAction.Cascade)
            {
                var (work, dpi) = Native.GetWorkArea(Native.MonitorFromWindow(windows[0], Native.MONITOR_DEFAULTTONEAREST));
                var slots = Layouts.Compute(layout, windows.Count, work, dpi).Reverse();
                Check(byZ.Select(h => Native.GetFrameBounds(h) ?? Rectangle.Empty).SequenceEqual(slots),
                    "cascade: stacked back to front, so every title bar shows");
            }
        }
    }

    private static List<nint> ZOrder()
    {
        var order = new List<nint>();
        Native.EnumWindows((hwnd, _) => { order.Add(hwnd); return true; }, 0);
        return order;
    }

    // Helper mode: windows in a separate process. Prints their handles, then stays open
    // until its input closes. --front makes its window the foreground window and lets
    // any process take the foreground back, as TrayTile may after a menu click.
    private static int Host(int count, string title, bool front)
    {
        var forms = Enumerable.Range(1, count).Select(i => new Form
        {
            Text = $"{title} {i}",
            StartPosition = FormStartPosition.Manual,
            Location = new Point(300 + 60 * i, 300 + 60 * i),
            Size = new Size(900, 600),
        }).ToList();
        foreach (var form in forms) form.Show();
        if (front)
        {
            forms[0].Activate();
            Native.SetForegroundWindow(forms[0].Handle);
            Native.AllowSetForegroundWindow(-1);
        }
        Application.DoEvents();
        Console.WriteLine(string.Join(" ", forms.Select(f => f.Handle.ToInt64())));
        Console.Out.Flush();
        new Thread(() =>
        {
            Console.In.ReadToEnd();
            forms[0].BeginInvoke(new Action(Application.ExitThread));
        }) { IsBackground = true }.Start();
        Application.Run();
        return 0;
    }

    private sealed class Helper(Process process, List<nint> handles) : IDisposable
    {
        public List<nint> Handles { get; } = handles;

        public static Helper Start(int count, string title, bool front = false)
        {
            var info = new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
            };
            foreach (string arg in new[] { "--host", count.ToString(), title }) info.ArgumentList.Add(arg);
            if (front) info.ArgumentList.Add("--front");
            var process = Process.Start(info)!;
            var handles = (process.StandardOutput.ReadLine() ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(h => (nint)long.Parse(h)).ToList();
            return new Helper(process, handles);
        }

        public void Dispose()
        {
            process.StandardInput.Close();
            if (!process.WaitForExit(5000)) process.Kill();
            process.Dispose();
        }
    }

    private static void IconTests()
    {
        string? folder = AppContext.BaseDirectory;
        while (folder is not null && !File.Exists(Path.Combine(folder, "src", "TrayTile", "Assets", "app.ico")))
            folder = Path.GetDirectoryName(folder.TrimEnd(Path.DirectorySeparatorChar));
        Check(folder is not null, "app.ico is in src\\TrayTile\\Assets");
        if (folder is null) return;
        string path = Path.Combine(folder, "src", "TrayTile", "Assets", "app.ico");
        foreach (int size in new[] { 16, 20, 24, 32 })
        {
            using var icon = new Icon(path, size, size);
            using var bitmap = icon.ToBitmap();
            bool transparentCorner = bitmap.GetPixel(0, 0).A == 0;
            bool solidMiddle = bitmap.GetPixel(size / 4, size / 2).A == 255;
            Check(icon.Width == size && transparentCorner && solidMiddle, $"tray icon at {size} px: right size, clear corners, solid tiles");
        }
    }
}
