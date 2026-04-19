using System.Runtime.InteropServices;

namespace ChessOverlay.Assets.Core;

public partial class DpiHelper
{
    [LibraryImport("user32.dll")]
    internal static partial IntPtr GetDC(IntPtr hWnd);

    [LibraryImport("gdi32.dll")]
    internal static partial int GetDeviceCaps(IntPtr hdc, int nIndex);

    [LibraryImport("user32.dll")]
    internal static partial int ReleaseDC(IntPtr hWnd, IntPtr hDC);
}