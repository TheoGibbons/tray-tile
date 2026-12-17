using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TrayTile;

internal static class AppIcons
{
    /// <summary>
    /// The icon the taskbar would show for a group: from Start's app list if the app is
    /// there, else the window's own icon, else the program file's.
    /// </summary>
    public static Bitmap? For(WindowGroup group, int size)
    {
        if (group.InAppsFolder && group.AppId is not null && ShellApps.GetImage(group.AppId, size) is { } shell) return shell;

        nint handle = WindowIcon(group.Windows[0].Handle, size);
        if (handle != 0)
        {
            try
            {
                using var icon = Icon.FromHandle(handle);
                return icon.ToBitmap();
            }
            catch (Exception e) when (e is ArgumentException or ExternalException) { }
        }

        if (group.ExePath is not null)
        {
            try
            {
                using var icon = Icon.ExtractIcon(group.ExePath, 0, size);
                if (icon is not null) return icon.ToBitmap();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return null;
    }

    // Borrowed from the window: not ours to destroy.
    private static nint WindowIcon(nint hwnd, int size)
    {
        int[] kinds = size <= 20
            ? [Native.ICON_SMALL, Native.ICON_SMALL2, Native.ICON_BIG]
            : [Native.ICON_BIG, Native.ICON_SMALL, Native.ICON_SMALL2];
        foreach (int kind in kinds)
        {
            if (Native.SendMessageTimeout(hwnd, Native.WM_GETICON, kind, 0, Native.SMTO_ABORTIFHUNG, 100, out nint icon) != 0 && icon != 0)
                return icon;
        }
        nint small = Native.GetClassLongPtr(hwnd, Native.GCLP_HICONSM);
        nint big = Native.GetClassLongPtr(hwnd, Native.GCLP_HICON);
        return size <= 20 ? (small != 0 ? small : big) : (big != 0 ? big : small);
    }

    /// <summary>
    /// A bitmap a native menu draws with transparency: 32-bit, top-down, premultiplied alpha.
    /// The caller deletes it.
    /// </summary>
    public static nint ToMenuBitmap(Image image, int size)
    {
        using var canvas = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(canvas))
        {
            graphics.Clear(Color.Transparent);
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.DrawImage(image, new Rectangle(0, 0, size, size));
        }

        var header = new BITMAPINFOHEADER
        {
            Size = Marshal.SizeOf<BITMAPINFOHEADER>(),
            Width = size,
            Height = -size,
            Planes = 1,
            BitCount = 32,
        };
        nint bitmap = Native.CreateDIBSection(0, ref header, 0, out nint bits, 0, 0);
        if (bitmap == 0) return 0;

        var data = canvas.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var row = new byte[size * 4];
            for (int y = 0; y < size; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                Marshal.Copy(row, 0, bits + y * row.Length, row.Length);
            }
        }
        finally { canvas.UnlockBits(data); }
        return bitmap;
    }
}
