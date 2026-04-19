using System.Runtime.InteropServices;
using System.Text;

namespace ChessOverlay.Assets.Core;

public static class BrowserWindowLocator
{
    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc enumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);
    
    private static IntPtr _cachedViewportHwnd = IntPtr.Zero;

    /// <summary>
    /// Gets physical coordinates instantly using a cached HWND. 
    /// Only searches the window tree if the cache is empty or invalid.
    /// </summary>
    public static (int X, int Y) GetViewportTopLeftPhysical()
    {
        // If the window was closed, invalidate cache
        if (_cachedViewportHwnd != IntPtr.Zero && !IsWindow(_cachedViewportHwnd))
        {
            _cachedViewportHwnd = IntPtr.Zero;
        }

        if (_cachedViewportHwnd == IntPtr.Zero)
        {
            IntPtr hwnd = FindChromeWindowWithChess();
            if (hwnd == IntPtr.Zero) return (0, 0);

            IntPtr bestRenderWidget = IntPtr.Zero;
            int maxArea = -1;

            EnumChildWindows(hwnd, (child, _) =>
            {
                if (!IsWindowVisible(child)) return true;

                StringBuilder className = new(256);
                GetClassName(child, className, className.Capacity);

                if (className.ToString() == "Chrome_RenderWidgetHostHWND")
                {
                    if (GetClientRect(child, out RECT rect))
                    {
                        int area = (rect.Right - rect.Left) * (rect.Bottom - rect.Top);
                        if (area > maxArea)
                        {
                            maxArea = area;
                            bestRenderWidget = child;
                        }
                    }
                }

                return true;
            }, IntPtr.Zero);

            _cachedViewportHwnd = bestRenderWidget != IntPtr.Zero ? bestRenderWidget : hwnd;
        }

        if (_cachedViewportHwnd == IntPtr.Zero) return (0, 0);

        POINT origin = new() { X = 0, Y = 0 };
        ClientToScreen(_cachedViewportHwnd, ref origin);
        return (origin.X, origin.Y);
    }   

    private static IntPtr FindChromeWindowWithChess()
    {
        IntPtr found = IntPtr.Zero;

        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd)) return true;

            StringBuilder className = new(256);
            GetClassName(hWnd, className, className.Capacity);

            if (!className.ToString().Contains("Chrome", StringComparison.OrdinalIgnoreCase))
                return true;

            StringBuilder title = new(512);
            GetWindowText(hWnd, title, title.Capacity);
            
            if (title.ToString().Contains("Chess", StringComparison.OrdinalIgnoreCase))
            {
                found = hWnd;
                return false; 
            }

            return true;
        }, IntPtr.Zero);

        return found;
    }
}