using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using ChessOverlay.Assets.Core;
using SkiaSharp;
using SkiaSharp.Views.Desktop;

namespace ChessOverlay.Assets.Overlay;

public partial class OverlayWindow
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int nIndex);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowDisplayAffinity(IntPtr hwnd, uint dwAffinity);
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static partial IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    private List<EngineMove>? _moves;
    private EvalSnapshot? _eval;
    private BoardBounds? _bounds;
    private BoardOrientation _orientation;

    public OverlayWindow()
    {
        InitializeComponent();

        int screenWidthPhys = GetSystemMetrics(SM_CXSCREEN);
        int screenHeightPhys = GetSystemMetrics(SM_CYSCREEN);

        double dpiScale = GetDpiScale();
        Left = 0;
        Top = 0;
        Width = screenWidthPhys / dpiScale;
        Height = screenHeightPhys / dpiScale;

        LoggingService.Instance.Info("OverlayWindow", $"overlay size: {Width} x {Height} DIPs");
    }

    private const int LOGPIXELSX = 88;

    private static double GetDpiScale()
    {
        IntPtr hdc = DpiHelper.GetDC(IntPtr.Zero);
        try
        {
            int dpi = DpiHelper.GetDeviceCaps(hdc, LOGPIXELSX);
            return dpi / 96.0;
        }
        finally
        {
            DpiHelper.ReleaseDC(IntPtr.Zero, hdc);
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var hwnd = new WindowInteropHelper(this).Handle;
        var style = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        var newStyle = (IntPtr)(style.ToInt64() | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, newStyle);

        SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
    }

    /// <summary>
    /// Updates the full render state in one atomic call. Any subset can be null —
    /// the paint method skips renderers whose data is missing.
    /// </summary>
    public void UpdateRenderState(List<EngineMove>? moves, EvalSnapshot? eval,
        BoardBounds bounds, BoardOrientation orientation)
    {
        _moves = moves;
        _eval = eval;
        _bounds = bounds;
        _orientation = orientation;
        Canvas.InvalidateVisual();
    }

    public void Clear()
    {
        _moves = null;
        _eval = null;
        _bounds = null;
        Canvas.InvalidateVisual();
    }

    private void OnPaintSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        SKCanvas? canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        if (_bounds == null) return;

        if (_eval != null)
            EvalBarRenderer.Render(canvas, _eval, _bounds);

        if (_moves is { Count: > 0 })
            ArrowRenderer.Render(canvas, _moves, _bounds, _orientation);
    }
}