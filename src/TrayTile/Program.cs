namespace TrayTile;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0) return Cli.Run(args);

        // One tray icon is enough: a second start leaves the first running.
        using var instance = new Mutex(true, @"Local\TrayTile.SingleInstance", out bool first);
        if (!first) return 0;

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new TrayApp());
        return 0;
    }
}
