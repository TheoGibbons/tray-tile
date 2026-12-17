using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TrayTile;

/// <summary>A window the taskbar would show. ZOrder counts from the front.</summary>
internal sealed record AppWindow(nint Handle, int ZOrder, string Title);

/// <summary>The windows behind one taskbar button.</summary>
internal sealed class WindowGroup(string key, string? appId, string? exePath)
{
    public string Key { get; } = key;
    public string? AppId { get; } = appId;
    public string? ExePath { get; } = exePath;
    public string Name { get; set; } = "";
    /// <summary>The app is in Start's app list, which supplies its name and icon.</summary>
    public bool InAppsFolder { get; set; }
    /// <summary>Front to back.</summary>
    public List<AppWindow> Windows { get; } = [];
    public List<nint> Handles => Windows.Select(w => w.Handle).ToList();
}

internal static class WindowGroups
{
    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow",
    };

    private static readonly Dictionary<string, (string Name, bool InAppsFolder)> Names =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Open windows grouped the way the taskbar groups them: by the app ID a window
    /// carries, or else by the program that owns it. Sorted by name.
    /// </summary>
    public static List<WindowGroup> Get(bool includeOwnProcess = false)
    {
        uint self = (uint)Environment.ProcessId;
        var groups = new Dictionary<string, WindowGroup>(StringComparer.OrdinalIgnoreCase);
        var processes = new Dictionary<uint, (string? Path, string? PackagedAppId)>();
        int zOrder = 0;
        Native.EnumWindows((hwnd, _) =>
        {
            int z = zOrder++;
            if (!IsTaskbarWindow(hwnd)) return true;
            Native.GetWindowThreadProcessId(hwnd, out uint processId);
            if (processId == self && !includeOwnProcess) return true;
            if (!processes.TryGetValue(processId, out var process)) processes[processId] = process = Native.GetProcessInfo(processId);
            string? exe = process.Path;
            string title = Native.GetTitle(hwnd);
            // As the taskbar decides: an ID the window carries, else its package's, else none.
            string? appId = GetAppId(hwnd) ?? process.PackagedAppId ?? (IsExplorer(exe) ? "Microsoft.Windows.Explorer" : null);
            string key = appId is not null ? "app:" + appId
                : exe is not null && !IsFrameHost(exe) ? "exe:" + exe
                : "title:" + title;
            if (!groups.TryGetValue(key, out var group)) groups[key] = group = new WindowGroup(key, appId, exe);
            group.Windows.Add(new AppWindow(hwnd, z, title));
            return true;
        }, 0);

        var list = groups.Values.ToList();
        foreach (var group in list) Describe(group);
        list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return list;
    }

    /// <summary>The same test the taskbar uses to decide a window gets a button.</summary>
    private static bool IsTaskbarWindow(nint hwnd)
    {
        if (!Native.IsWindowVisible(hwnd)) return false;
        long style = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE);
        if ((style & Native.WS_EX_APPWINDOW) == 0)
        {
            if ((style & (Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE)) != 0) return false;
            if (Native.GetWindow(hwnd, Native.GW_OWNER) != 0) return false;
        }
        // Cloaked: on another virtual desktop, or a suspended Store app.
        if (Native.IsCloaked(hwnd)) return false;
        if (Native.GetWindowTextLength(hwnd) == 0) return false;
        return !ShellClasses.Contains(Native.GetClassName(hwnd));
    }

    private static string? GetAppId(nint hwnd)
    {
        Guid iid = typeof(IPropertyStore).GUID;
        if (Native.SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) != 0 || store is null) return null;
        try
        {
            var key = new PROPERTYKEY { FormatId = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), PropertyId = 5 };
            if (store.GetValue(ref key, out var value) != 0) return null;
            try
            {
                const ushort VT_LPWSTR = 31;
                string? id = value.Type == VT_LPWSTR && value.Pointer != 0 ? Marshal.PtrToStringUni(value.Pointer) : null;
                return string.IsNullOrWhiteSpace(id) ? null : id;
            }
            finally { Native.PropVariantClear(ref value); }
        }
        catch (COMException) { return null; }
        finally { Marshal.ReleaseComObject(store); }
    }

    private static void Describe(WindowGroup group)
    {
        if (!Names.TryGetValue(group.Key, out var info))
        {
            string? name = group.AppId is null ? null : ShellApps.GetDisplayName(group.AppId);
            bool inAppsFolder = name is not null;
            name ??= DescribeExe(group.ExePath) ?? group.Windows[0].Title;
            Names[group.Key] = info = (name.Trim(), inAppsFolder);
        }
        (group.Name, group.InAppsFolder) = info;
    }

    private static string? DescribeExe(string? path)
    {
        if (path is null || IsFrameHost(path)) return null;
        try
        {
            var version = FileVersionInfo.GetVersionInfo(path);
            if (!string.IsNullOrWhiteSpace(version.FileDescription)) return version.FileDescription;
            if (!string.IsNullOrWhiteSpace(version.ProductName)) return version.ProductName;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return Path.GetFileNameWithoutExtension(path);
    }

    // Hosts the windows of Store apps; never a useful name or group by itself.
    private static bool IsFrameHost(string path) =>
        Path.GetFileName(path).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);

    // File Explorer's windows carry no app ID, but the taskbar knows them by this one.
    private static bool IsExplorer(string? path) =>
        path is not null && path.Equals(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), StringComparison.OrdinalIgnoreCase);
}
