namespace TrayTile;

internal enum ArrangeAction { Cascade, Stacked, SideBySide, MinimizeAll, MaximizeAll, RestoreAll }

/// <summary>Where each window goes, as visible frames inside a monitor's work area.</summary>
internal static class Layouts
{
    public static Rectangle[] Compute(ArrangeAction layout, int count, Rectangle work, int dpi)
    {
        if (count <= 0) return [];
        return layout == ArrangeAction.Cascade ? Cascade(count, work, dpi) : Grid(layout == ArrangeAction.SideBySide, count, work);
    }

    // Each window one title bar down and right of the last, the front one at the bottom right.
    private static Rectangle[] Cascade(int count, Rectangle work, int dpi)
    {
        int step = Math.Max(1, 32 * dpi / 96);
        int width = Math.Clamp(work.Width - step * (count - 1), work.Width * 3 / 5, work.Width * 3 / 4);
        int height = Math.Clamp(work.Height - step * (count - 1), work.Height * 3 / 5, work.Height * 3 / 4);
        // With many windows, start again from the top left rather than run off the screen.
        int steps = Math.Min((work.Width - width) / step, (work.Height - height) / step) + 1;
        var slots = new Rectangle[count];
        for (int i = 0; i < count; i++)
        {
            int offset = i % steps * step;
            slots[i] = new Rectangle(work.Left + offset, work.Top + offset, width, height);
        }
        return slots;
    }

    // Up to three windows share one row (side by side) or one column (stacked). More
    // make a near-square grid, and the last row or column shares its space evenly.
    private static Rectangle[] Grid(bool sideBySide, int count, Rectangle work)
    {
        int perLine = count <= 3 ? count : (int)Math.Ceiling(Math.Sqrt(count));
        int lines = (count + perLine - 1) / perLine;
        var slots = new Rectangle[count];
        for (int i = 0; i < count; i++)
        {
            int line = i / perLine, position = i % perLine;
            int inLine = Math.Min(perLine, count - line * perLine);
            var (across, along) = sideBySide ? (work.Height, work.Width) : (work.Width, work.Height);
            int lineStart = across * line / lines, lineEnd = across * (line + 1) / lines;
            int start = along * position / inLine, end = along * (position + 1) / inLine;
            slots[i] = sideBySide
                ? Rectangle.FromLTRB(work.Left + start, work.Top + lineStart, work.Left + end, work.Top + lineEnd)
                : Rectangle.FromLTRB(work.Left + lineStart, work.Top + start, work.Left + lineEnd, work.Top + end);
        }
        return slots;
    }
}

internal static class Arranger
{
    /// <summary>Applies an action to windows given front to back.</summary>
    public static void Run(IReadOnlyList<nint> windows, ArrangeAction action)
    {
        // A hung window would block us until it recovers; leave it where it is.
        var live = windows.Where(h => Native.IsWindow(h) && !Native.IsHungAppWindow(h)).ToList();
        if (live.Count == 0) return;
        switch (action)
        {
            case ArrangeAction.MinimizeAll:
                foreach (nint hwnd in live)
                    if (!Native.IsIconic(hwnd)) Native.ShowWindow(hwnd, Native.SW_MINIMIZE);
                break;
            case ArrangeAction.MaximizeAll:
                // Each on the monitor it is on, as its own maximize button would. A window
                // without that button is a fixed size, so it is left as it is.
                for (int i = live.Count - 1; i >= 0; i--)
                    if (CanMaximize(live[i]) && !Native.IsZoomed(live[i])) Native.ShowWindow(live[i], Native.SW_MAXIMIZE);
                BringToFront(live);
                break;
            case ArrangeAction.RestoreAll:
                for (int i = live.Count - 1; i >= 0; i--)
                    if (Native.IsIconic(live[i])) Native.ShowWindow(live[i], Native.SW_RESTORE);
                BringToFront(live);
                break;
            default:
                Tile(live, action);
                break;
        }
    }

    private static void Tile(List<nint> windows, ArrangeAction layout)
    {
        // Arrange on the monitor that holds the front window.
        var (work, dpi) = Native.GetWorkArea(Native.MonitorFromWindow(windows[0], Native.MONITOR_DEFAULTTONEAREST));
        foreach (nint hwnd in windows) Restore(hwnd);

        var slots = Layouts.Compute(layout, windows.Count, work, dpi);
        // A cascade's last slot is in front, so the front window takes it.
        var order = layout == ArrangeAction.Cascade ? Enumerable.Reverse(windows).ToList() : windows;
        for (int i = 0; i < order.Count; i++) Place(order[i], slots[i]);

        // Keep the app's own front-to-back order. For a cascade that is also the order
        // that shows every title bar: the front window sits in the last slot.
        BringToFront(windows);
    }

    /// <summary>Brings windows in front of other apps' windows, the first in front, and activates it.</summary>
    private static void BringToFront(IReadOnlyList<nint> frontToBack)
    {
        // Windows won't let one program lift another's window above the window you are
        // using with HWND_TOP. Making a window topmost and then not topmost always leaves
        // it at the top of the ordinary windows. Back to front, so the first ends in front.
        const uint Flags = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;
        for (int i = frontToBack.Count - 1; i >= 0; i--)
        {
            nint hwnd = frontToBack[i];
            // An always-on-top window is in front already, and must stay always on top.
            if ((Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) != 0) continue;
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Flags);
            Native.SetWindowPos(hwnd, Native.HWND_NOTOPMOST, 0, 0, 0, 0, Flags);
        }
        Native.SetForegroundWindow(frontToBack[0]);
    }

    private static bool CanMaximize(nint hwnd) =>
        (Native.GetWindowLongPtr(hwnd, Native.GWL_STYLE) & Native.WS_MAXIMIZEBOX) != 0;

    private static void Restore(nint hwnd)
    {
        if (Native.IsIconic(hwnd)) Native.ShowWindow(hwnd, Native.SW_RESTORE);
        // A window minimized while maximized restores to maximized first.
        if (Native.IsZoomed(hwnd)) Native.ShowWindow(hwnd, Native.SW_RESTORE);
    }

    /// <summary>Moves a window so its visible frame fills the slot.</summary>
    private static void Place(nint hwnd, Rectangle slot)
    {
        // A second try settles a window that moved to a monitor with other scaling,
        // which changes its invisible borders.
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (!Native.GetWindowRect(hwnd, out RECT outer)) return;
            var window = outer.ToRectangle();
            var frame = Native.GetFrameBounds(hwnd) ?? window;
            int left = Border(frame.Left - window.Left), top = Border(frame.Top - window.Top);
            int right = Border(window.Right - frame.Right), bottom = Border(window.Bottom - frame.Bottom);
            Native.SetWindowPos(hwnd, 0, slot.X - left, slot.Y - top, slot.Width + left + right, slot.Height + top + bottom,
                Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
            if (Native.GetFrameBounds(hwnd) is not { } placed || placed == slot) return;
        }
    }

    private static int Border(int width) => width is >= 0 and <= 64 ? width : 0;
}
