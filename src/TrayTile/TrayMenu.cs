using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace TrayTile;

/// <summary>
/// The tray icon's menu, a native Windows menu so it looks like the system's own:
/// Windows ▸ (one item per app) ▸ Cascade, Stacked, Side by side, Minimize all, Maximize all, Restore all.
/// An app with a single window is listed greyed out.
/// </summary>
internal sealed class TrayMenu : IDisposable
{
    public const int ExitId = 1, StartupId = 2;
    private const int GroupBase = 100, IdsPerGroup = 8;

    private static readonly (ArrangeAction Action, string Label, bool SeparatorBefore)[] Actions =
    [
        (ArrangeAction.Cascade, "&Cascade", false),
        (ArrangeAction.Stacked, "S&tacked", false),
        (ArrangeAction.SideBySide, "&Side by side", false),
        (ArrangeAction.MinimizeAll, "&Minimize all", true),
        (ArrangeAction.MaximizeAll, "Ma&ximize all", false),
        (ArrangeAction.RestoreAll, "&Restore all", false),
    ];

    private readonly nint handle;
    private readonly List<nint> bitmaps = [];

    private TrayMenu(nint handle, List<WindowGroup> groups)
    {
        this.handle = handle;
        Groups = groups;
    }

    public IReadOnlyList<WindowGroup> Groups { get; }
    public int IconCount => bitmaps.Count;

    /// <param name="dpi">Scaling of the monitor the menu opens on, for icon size.</param>
    public static TrayMenu Build(int dpi, bool startupEnabled, bool includeOwnProcess = false)
    {
        var groups = WindowGroups.Get(includeOwnProcess);
        var menu = new TrayMenu(Native.CreatePopupMenu(), groups);
        try
        {
            nint windows = Native.CreatePopupMenu();
            Native.AppendMenu(menu.handle, Native.MF_POPUP, windows, "&Windows");
            if (groups.Count == 0) Native.AppendMenu(windows, Native.MF_STRING | Native.MF_GRAYED, 0, "No windows open");

            int iconSize = Native.GetSystemMetricsForDpi(Native.SM_CXSMICON, (uint)dpi);
            for (int g = 0; g < groups.Count; g++)
            {
                nint actions = Native.CreatePopupMenu();
                // One window has nothing to arrange: show the app, greyed out.
                uint state = groups[g].Windows.Count == 1 ? Native.MF_GRAYED : 0;
                Native.AppendMenu(windows, Native.MF_POPUP | state, actions, Label(groups[g]));
                for (int a = 0; a < Actions.Length; a++)
                {
                    if (Actions[a].SeparatorBefore) Native.AppendMenu(actions, Native.MF_SEPARATOR, 0, null);
                    Native.AppendMenu(actions, Native.MF_STRING, GroupBase + g * IdsPerGroup + a, Actions[a].Label);
                }
                menu.SetIcon(windows, g, groups[g], iconSize);
            }

            Native.AppendMenu(menu.handle, Native.MF_SEPARATOR, 0, null);
            Native.AppendMenu(menu.handle, Native.MF_STRING | (startupEnabled ? Native.MF_CHECKED : 0), StartupId, "&Start with Windows");
            Native.AppendMenu(menu.handle, Native.MF_STRING, ExitId, "E&xit");
            return menu;
        }
        catch
        {
            menu.Dispose();
            throw;
        }
    }

    /// <summary>Shows the menu and waits for a choice. Returns its ID, or 0 if dismissed.</summary>
    public int Show(nint owner, Point at)
    {
        // Without these two steps a tray menu stays open when you click elsewhere.
        Native.SetForegroundWindow(owner);
        int command = Native.TrackPopupMenuEx(handle, Native.TPM_RETURNCMD | Native.TPM_RIGHTBUTTON | Native.TPM_NONOTIFY, at.X, at.Y, owner, 0);
        Native.PostMessage(owner, Native.WM_NULL, 0, 0);
        return command;
    }

    public bool TryGetAction(int command, [NotNullWhen(true)] out WindowGroup? group, out ArrangeAction action)
    {
        int offset = command - GroupBase;
        if (offset >= 0 && offset / IdsPerGroup < Groups.Count && offset % IdsPerGroup < Actions.Length)
        {
            group = Groups[offset / IdsPerGroup];
            action = Actions[offset % IdsPerGroup].Action;
            return true;
        }
        group = null;
        action = default;
        return false;
    }

    /// <summary>Whether an app's item under Windows can be opened.</summary>
    public bool IsGroupEnabled(int index)
    {
        const uint ByPosition = 0x400;
        uint state = Native.GetMenuState(Native.GetSubMenu(handle, 0), (uint)index, ByPosition);
        return (state & Native.MF_GRAYED) == 0;
    }

    private static string Label(WindowGroup group)
    {
        string name = group.Name.Replace('\t', ' ');
        if (name.Length > 60) name = name[..59] + "…";
        // & marks a menu shortcut key; && shows a real one.
        return $"{name.Replace("&", "&&")} ({group.Windows.Count})";
    }

    private void SetIcon(nint menu, int position, WindowGroup group, int size)
    {
        nint bitmap;
        try
        {
            using var image = AppIcons.For(group, size);
            if (image is null) return;
            bitmap = AppIcons.ToMenuBitmap(image, size);
        }
        catch (Exception)
        {
            return; // An icon is decoration: the app still gets its menu item.
        }
        if (bitmap == 0) return;
        bitmaps.Add(bitmap);
        var info = new MENUITEMINFO { Size = Marshal.SizeOf<MENUITEMINFO>(), Mask = Native.MIIM_BITMAP, Bitmap = bitmap };
        Native.SetMenuItemInfo(menu, (uint)position, true, ref info);
    }

    public void Dispose()
    {
        Native.DestroyMenu(handle); // and every submenu in it
        foreach (nint bitmap in bitmaps) Native.DeleteObject(bitmap);
        bitmaps.Clear();
    }
}

/// <summary>An invisible window to own the menu: a tray menu needs a window in front.</summary>
internal sealed class MenuOwner : NativeWindow, IDisposable
{
    public MenuOwner() => CreateHandle(new CreateParams());
    public void Dispose() => DestroyHandle();
}
