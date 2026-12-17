using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TrayTile;

/// <summary>Names and icons from Start's app list (shell:AppsFolder), looked up by app ID.</summary>
internal static class ShellApps
{
    public static string? GetDisplayName(string appId)
    {
        var item = Find(appId);
        if (item is null) return null;
        try
        {
            const uint NormalDisplay = 0;
            if (item.GetDisplayName(NormalDisplay, out nint text) != 0 || text == 0) return null;
            try
            {
                string? name = Marshal.PtrToStringUni(text);
                // An ID the folder does not know can come back as itself.
                return string.IsNullOrWhiteSpace(name) || name == appId ? null : name;
            }
            finally { Marshal.FreeCoTaskMem(text); }
        }
        finally { Marshal.ReleaseComObject(item); }
    }

    public static Bitmap? GetImage(string appId, int size)
    {
        var item = Find(appId);
        if (item is null) return null;
        try
        {
            const int IconOnly = 0x4;
            if (item is not IShellItemImageFactory factory) return null;
            if (factory.GetImage(new SIZE { Width = size, Height = size }, IconOnly, out nint bitmap) != 0 || bitmap == 0) return null;
            try { return FromAlphaBitmap(bitmap); }
            finally { Native.DeleteObject(bitmap); }
        }
        catch (COMException) { return null; }
        finally { Marshal.ReleaseComObject(item); }
    }

    private static IShellItem? Find(string appId)
    {
        Guid iid = typeof(IShellItem).GUID;
        try
        {
            return Native.SHCreateItemFromParsingName(@"shell:AppsFolder\" + appId, 0, ref iid, out var item) == 0 ? item : null;
        }
        catch (COMException) { return null; }
    }

    // Image.FromHbitmap drops transparency but keeps the alpha bytes; read them back.
    private static Bitmap FromAlphaBitmap(nint handle)
    {
        using var raw = Image.FromHbitmap(handle);
        if (Image.GetPixelFormatSize(raw.PixelFormat) != 32) return new Bitmap(raw);
        var area = new Rectangle(0, 0, raw.Width, raw.Height);
        int row = raw.Width * 4;
        var pixels = new byte[row * raw.Height];
        var source = raw.LockBits(area, ImageLockMode.ReadOnly, raw.PixelFormat);
        try
        {
            // Row by row: the stride is negative when the rows are stored bottom up.
            for (int y = 0; y < raw.Height; y++) Marshal.Copy(source.Scan0 + y * source.Stride, pixels, y * row, row);
        }
        finally { raw.UnlockBits(source); }

        bool hasAlpha = false;
        for (int i = 3; i < pixels.Length && !hasAlpha; i += 4) hasAlpha = pixels[i] != 0;
        if (!hasAlpha) return new Bitmap(raw);

        var result = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppArgb);
        var target = result.LockBits(area, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < raw.Height; y++) Marshal.Copy(pixels, y * row, target.Scan0 + y * target.Stride, row);
        }
        finally { result.UnlockBits(target); }
        return result;
    }
}
