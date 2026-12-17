namespace TrayTile;

/// <summary>The tray icon. A left or right click opens the menu.</summary>
internal sealed class TrayApp : ApplicationContext
{
    private readonly MenuOwner owner = new();
    private readonly Icon icon;
    private readonly NotifyIcon tray;

    public TrayApp()
    {
        int size = Native.GetSystemMetrics(Native.SM_CXSMICON);
        icon = Icon.ExtractIcon(Environment.ProcessPath!, 0, size) ?? (Icon)SystemIcons.Application.Clone();
        tray = new NotifyIcon { Icon = icon, Text = "TrayTile: arrange an app's windows", Visible = true };
        tray.MouseUp += (_, e) =>
        {
            if (e.Button is MouseButtons.Left or MouseButtons.Right) ShowMenu();
        };
    }

    private void ShowMenu()
    {
        try
        {
            Native.GetCursorPos(out POINT cursor);
            var at = new Point(cursor.X, cursor.Y);
            using var menu = TrayMenu.Build(Native.DpiAt(at), Startup.IsEnabled);
            int command = menu.Show(owner.Handle, at);
            if (command == TrayMenu.ExitId)
            {
                ExitThread();
            }
            else if (command == TrayMenu.StartupId)
            {
                Startup.SetEnabled(!Startup.IsEnabled);
            }
            else if (menu.TryGetAction(command, out var chosen, out var action))
            {
                // Windows may have opened or closed while the menu was up: use the group as it is now.
                var current = WindowGroups.Get().FirstOrDefault(g => g.Key == chosen.Key);
                if (current is not null) Arranger.Run(current.Handles, action);
            }
        }
        catch (Exception e)
        {
            tray.ShowBalloonTip(5000, "TrayTile", e.Message, ToolTipIcon.Error);
        }
    }

    protected override void ExitThreadCore()
    {
        tray.Visible = false;
        tray.Dispose();
        icon.Dispose();
        owner.Dispose();
        base.ExitThreadCore();
    }
}
