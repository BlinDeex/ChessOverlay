using System.Runtime.InteropServices;
using System.Windows;
using ChessOverlay.Assets.Core;

namespace ChessOverlay;

public partial class App
{
    private enum PROCESS_DPI_AWARENESS
    {
        PROCESS_DPI_UNAWARE = 0,
        PROCESS_SYSTEM_DPI_AWARE = 1,
        PROCESS_PER_MONITOR_DPI_AWARE = 2
    }

    [LibraryImport("shcore.dll")]
    private static partial int SetProcessDpiAwareness(PROCESS_DPI_AWARENESS awareness);

    [LibraryImport("shcore.dll")]
    private static partial int GetProcessDpiAwareness(IntPtr hprocess, out PROCESS_DPI_AWARENESS awareness);

    protected override void OnStartup(StartupEventArgs e)
    {
        int result = SetProcessDpiAwareness(PROCESS_DPI_AWARENESS.PROCESS_PER_MONITOR_DPI_AWARE);
        LoggingService.Instance.Info("App", $"SetProcessDpiAwareness result: {result} (0 = success)");

        GetProcessDpiAwareness(IntPtr.Zero, out PROCESS_DPI_AWARENESS awareness);
        LoggingService.Instance.Info("App", $"Current awareness: {awareness}");

        base.OnStartup(e);
    }
}