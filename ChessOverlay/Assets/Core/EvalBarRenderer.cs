using ChessOverlay.Assets.Core;
using SkiaSharp;

namespace ChessOverlay.Assets.Overlay;

/// <summary>
/// Draws a vertical evaluation bar hugging the left edge of the board.
/// White fill at the bottom, black fill at the top, with a numeric label
/// displayed on whichever side has the advantage (or centered at equality).
/// </summary>
public static class EvalBarRenderer
{
    private const float BarWidthRatio = 0.035f; // 3.5% of board width
    private const float LabelFontRatio = 0.22f; // label font relative to bar width

    public static void Render(SKCanvas canvas, EvalSnapshot eval, BoardBounds board)
    {
        float boardSize = board.Size;
        float barWidth = boardSize * BarWidthRatio;
        float barHeight = boardSize;

        // Position: hugging the left edge of the board
        float barRight = board.X;
        float barLeft = barRight - barWidth;
        float barTop = board.Y;
        float barBottom = barTop + barHeight;

        // Background (black fill — full bar starts black, white overlay drawn on top)
        using (SKPaint blackPaint = new())
        {
            blackPaint.Color = new SKColor(30, 30, 30, 240);
            blackPaint.Style = SKPaintStyle.Fill;
            blackPaint.IsAntialias = true;
            canvas.DrawRect(barLeft, barTop, barWidth, barHeight, blackPaint);
        }

        // White fill: starts from the bottom, height proportional to eval
        double pos = eval.BarPosition; // 0 = full black, 1 = full white
        float whiteHeight = (float)(barHeight * pos);
        float whiteTop = barBottom - whiteHeight;

        using (SKPaint whitePaint = new())
        {
            whitePaint.Color = new SKColor(245, 245, 245, 240);
            whitePaint.Style = SKPaintStyle.Fill;
            whitePaint.IsAntialias = true;
            canvas.DrawRect(barLeft, whiteTop, barWidth, whiteHeight, whitePaint);
        }

        // Subtle border so the bar stays visible against any background
        using (SKPaint borderPaint = new())
        {
            borderPaint.Color = new SKColor(0, 0, 0, 180);
            borderPaint.Style = SKPaintStyle.Stroke;
            borderPaint.StrokeWidth = 1f;
            borderPaint.IsAntialias = true;
            canvas.DrawRect(barLeft, barTop, barWidth, barHeight, borderPaint);
        }

        // Middle line — the visual divider between white and black fill
        using (SKPaint midLinePaint = new())
        {
            midLinePaint.Color = new SKColor(80, 180, 80, 255);
            midLinePaint.Style = SKPaintStyle.Stroke;
            midLinePaint.StrokeWidth = 1.5f;
            midLinePaint.IsAntialias = true;
            canvas.DrawLine(barLeft, whiteTop, barRight, whiteTop, midLinePaint);
        }

        DrawLabel(canvas, eval, barLeft, barTop, barRight, barBottom, barWidth, pos);
    }

    private static void DrawLabel(SKCanvas canvas, EvalSnapshot eval,
        float barLeft, float barTop, float barRight, float barBottom,
        float barWidth, double pos)
    {
        string text = FormatEval(eval);
        float fontSize = barWidth * 0.44f; // half of the previous ~0.88

        SKTypeface? typeface = SKTypeface.FromFamilyName("Segoe UI",
            SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);

        bool whiteAdvantage = pos >= 0.5;
        SKColor textColor = whiteAdvantage ? new SKColor(30, 30, 30) : new SKColor(240, 240, 240);

        using SKPaint fillPaint = new();
        fillPaint.Color = textColor;
        fillPaint.Style = SKPaintStyle.Fill;
        fillPaint.IsAntialias = true;
        fillPaint.TextSize = fontSize;
        fillPaint.Typeface = typeface;
        fillPaint.TextAlign = SKTextAlign.Center;
        fillPaint.SubpixelText = true;

        // Measure text bounds to center vertically on the visual glyph, not the font box
        SKRect textBounds = new();
        fillPaint.MeasureText(text, ref textBounds);

        float labelX = (barLeft + barRight) / 2f;

        // Vertical position: small inset from the top/bottom edge, on the winning side
        float inset = fontSize * 0.6f;
        float labelY = whiteAdvantage
            ? barBottom - inset                       // sits at the bottom of the white portion
            : barTop + inset + textBounds.Height;     // sits at the top of the black portion

        canvas.DrawText(text, labelX, labelY, fillPaint);
    }

    private static string FormatEval(EvalSnapshot eval)
    {
        if (eval.MateIn.HasValue)
        {
            int m = Math.Abs(eval.MateIn.Value);
            return $"M{m}";
        }

        // Always show from White's perspective. Clamp display to 2 decimals,
        // strip leading zero on small numbers for compactness.
        double abs = Math.Abs(eval.Pawns);
        if (abs < 10)
            return eval.Pawns.ToString("+0.0;-0.0;0.0");
        return eval.Pawns.ToString("+0;-0;0");
    }
}