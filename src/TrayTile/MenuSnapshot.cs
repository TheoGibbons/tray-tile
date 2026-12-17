using System.Drawing.Imaging;

namespace TrayTile;

/// <summary>
/// Developer aid (--snapshot-menu): opens the menu in the middle of the main screen,
/// walks into Windows ▸ the first app with more than one window, with arrow keys posted
/// to the menu itself (nothing typed into other apps), saves a picture of the open menus
/// and closes them.
/// </summary>
internal static class MenuSnapshot
{
    public static int Capture(string path)
    {
        var work = Screen.PrimaryScreen!.WorkingArea;
        var at = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        using var owner = new MenuOwner();
        using var menu = TrayMenu.Build(Native.DpiAt(at), Startup.IsEnabled);
        // A greyed app (one window) won't open, so step down to the first that will.
        int first = Math.Max(0, menu.Groups.ToList().FindIndex(g => g.Windows.Count > 1));
        int[] keys = [Native.VK_DOWN, Native.VK_RIGHT, .. Enumerable.Repeat(Native.VK_DOWN, first), Native.VK_RIGHT];
        int step = 0;
        Exception? failure = null;
        using var timer = new System.Windows.Forms.Timer { Interval = 500 };
        timer.Tick += (_, _) =>
        {
            var open = MenuWindows();
            if (step < keys.Length && open.Count > 0)
            {
                Native.PostMessage(open[0], Native.WM_KEYDOWN, keys[step++], 0);
                return;
            }
            timer.Stop();
            try { Save(open, path); }
            catch (Exception e) { failure = e; }
            finally { Native.EndMenu(); }
        };
        timer.Start();
        menu.Show(owner.Handle, at);
        if (failure is not null) throw failure;
        Console.WriteLine($"Saved {Path.GetFullPath(path)}");
        return 0;
    }

    // This thread's open menus, front first.
    private static List<nint> MenuWindows()
    {
        var found = new List<nint>();
        Native.EnumWindows((hwnd, _) =>
        {
            Native.GetWindowThreadProcessId(hwnd, out uint processId);
            if (processId == Environment.ProcessId && Native.IsWindowVisible(hwnd) && Native.GetClassName(hwnd) == "#32768")
                found.Add(hwnd);
            return true;
        }, 0);
        return found;
    }

    private static void Save(List<nint> menus, string path)
    {
        if (menus.Count == 0) throw new InvalidOperationException("The menu did not open.");
        var area = Rectangle.Empty;
        foreach (nint hwnd in menus)
        {
            Native.GetWindowRect(hwnd, out RECT rect);
            area = area.IsEmpty ? rect.ToRectangle() : Rectangle.Union(area, rect.ToRectangle());
        }
        area.Inflate(16, 16);
        using var picture = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(picture)) graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
        picture.Save(path, ImageFormat.Png);
    }
}
