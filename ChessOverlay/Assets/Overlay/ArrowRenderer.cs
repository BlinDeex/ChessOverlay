using System.Drawing;
using ChessOverlay.Assets.Core;
using SkiaSharp;

namespace ChessOverlay.Assets.Overlay;

/// <summary>
/// Renders Stockfish's top moves on the overlay. The best move gets a bold
/// arrow with its absolute evaluation. Alternative moves get numbered dots
/// on the destination square, small matching-color dots on the
/// origin square (to disambiguate which piece is moving), and a delta label
/// indicating how much worse they are than the best move. 
/// Colors are grouped by the origin piece. Overlapping destination dots 
/// dynamically scale down and tile to avoid occluding each other.
/// </summary>
public static class ArrowRenderer
{
    // Sizing ratios — all proportional to board size so visuals scale cleanly
    // Reduced by ~15% to prevent grouped dots from clipping outside the square
    private const float BestArrowThicknessRatio = 0.012f;   // ~7px on 600px board
    private const float DestDotRadiusRatio = 0.041f;        // ~25px on 600px board (Was 0.048f)
    private const float OriginDotRadiusRatio = 0.019f;      // ~11px (Was 0.022f)
    private const float BestLabelFontRatio = 0.032f;        // ~19px
    private const float DeltaInCircleFontRatio = 0.027f;    // ~16px (Was 0.032f)

    // Predefined palette for alternative moves grouped by piece
    private static readonly SKColor[] PieceColors = new SKColor[]
    {
        new SKColor(156,  39, 176, 230), // Purple
        new SKColor(160,  82,  45, 230), // Brown (Sienna)
        new SKColor(230, 210,  60, 230), // Yellow
        new SKColor(240, 150,  40, 230)  // Orange
    };

    public static void Render(SKCanvas canvas, List<EngineMove> moves,
        BoardBounds board, BoardOrientation orientation)
    {
        if (moves.Count == 0) return;

        EngineMove best = moves[0];

        // Map each unique origin square (from alternative moves) to a color
        Dictionary<string, SKColor> originColors = new();
        int colorIndex = 0;

        for (int i = 1; i < moves.Count; i++)
        {
            string uci = moves[i].UciMove;
            if (uci.Length < 4) continue;
            string origin = uci.Substring(0, 2);

            if (!originColors.ContainsKey(origin))
            {
                originColors[origin] = PieceColors[colorIndex % PieceColors.Length];
                colorIndex++;
            }
        }

        HashSet<string> drawnOrigins = new();

        // Group alternative moves by their destination square to handle overlaps
        var altMoves = moves.Skip(1).Where(m => m.UciMove.Length >= 4).ToList();
        var destGroups = altMoves.GroupBy(m => m.UciMove.Substring(2, 2)).ToList();

        // Draw alternatives first (behind), so best arrow sits cleanly on top.
        foreach (var group in destGroups)
        {
            var groupMoves = group.ToList();
            int totalInSquare = groupMoves.Count;

            Point centerPt = board.GetSquareCenter(group.Key, orientation);
            float baseRadius = board.Size * DestDotRadiusRatio;

            for (int i = 0; i < totalInSquare; i++)
            {
                EngineMove move = groupMoves[i];
                string origin = move.UciMove.Substring(0, 2);

                SKColor color = originColors[origin];
                bool isFirstTimeDrawingOrigin = drawnOrigins.Add(origin);

                // Calculate the dynamic layout for this specific dot
                var layout = GetDestLayout(totalInSquare, i, centerPt.X, centerPt.Y, baseRadius);

                DrawAlternative(canvas, move, best, board, orientation, color, isFirstTimeDrawingOrigin,
                    layout.X, layout.Y, layout.Radius, layout.TextScale);
            }
        }

        DrawBestArrow(canvas, best, board, orientation);
    }

    /// <summary>
    /// Calculates the position, radius, and text scale to fit multiple dots into a single square.
    /// </summary>
    private static (float X, float Y, float Radius, float TextScale) GetDestLayout(
        int total, int index, float cx, float cy, float baseRadius)
    {
        if (total <= 1) return (cx, cy, baseRadius, 1f);

        if (total == 2)
        {
            float r = baseRadius * 0.65f;
            float offset = r * 1.1f; // 10% padding between edges
            return index == 0
                ? (cx - offset, cy, r, 0.65f)
                : (cx + offset, cy, r, 0.65f);
        }
        else if (total == 3)
        {
            float r = baseRadius * 0.55f;
            float offset = r * 1.1f;
            return index switch
            {
                0 => (cx, cy - offset, r, 0.55f),               // Top center
                1 => (cx - offset, cy + offset, r, 0.55f),      // Bottom left
                _ => (cx + offset, cy + offset, r, 0.55f)       // Bottom right
            };
        }
        else // 4 or more moves to the same square (grid layout)
        {
            float r = baseRadius * 0.5f;
            float offset = r * 1.1f;
            return index switch
            {
                0 => (cx - offset, cy - offset, r, 0.5f),       // Top left
                1 => (cx + offset, cy - offset, r, 0.5f),       // Top right
                2 => (cx - offset, cy + offset, r, 0.5f),       // Bottom left
                _ => (cx + offset, cy + offset, r, 0.5f)        // Bottom right
            };
        }
    }

    private static double ScoreToPawns(EngineMove move)
    {
        if (move.MateIn.HasValue)
            return move.MateIn.Value > 0 ? 1000 - move.MateIn.Value : -1000 - move.MateIn.Value;
        return move.ScoreCp / 100.0;
    }

    // ---------------------------------------------------------------------
    // Best move — bold arrow with absolute eval label
    // ---------------------------------------------------------------------

    private static void DrawBestArrow(SKCanvas canvas, EngineMove move,
        BoardBounds board, BoardOrientation orientation)
    {
        string uci = move.UciMove;
        if (uci.Length < 4) return;

        Point fromCenter = board.GetSquareCenter(uci.Substring(0, 2), orientation);
        Point toCenter = board.GetSquareCenter(uci.Substring(2, 2), orientation);

        float x1 = fromCenter.X, y1 = fromCenter.Y;
        float x2 = toCenter.X, y2 = toCenter.Y;
        float squareSize = board.Size / 8f;

        float dx = x2 - x1, dy = y2 - y1;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 1) return;

        float ux = dx / len, uy = dy / len;
        float retract = squareSize * 0.28f;

        float sx1 = x1 + ux * retract;
        float sy1 = y1 + uy * retract;
        float sx2 = x2 - ux * retract;
        float sy2 = y2 - uy * retract;

        SKColor bestColor = new(0, 200, 220, 240); // cyan
        float thickness = board.Size * BestArrowThicknessRatio;

        DrawArrow(canvas, sx1, sy1, sx2, sy2, ux, uy, squareSize, thickness, bestColor);

        // Absolute eval label near the destination
        string scoreText = FormatAbsolute(move);
        float fontSize = board.Size * BestLabelFontRatio;
        DrawTextWithOutline(canvas, scoreText,
            sx2 - ux * squareSize * 0.45f,
            sy2 - uy * squareSize * 0.45f,
            fontSize, SKColors.White);
    }

    private static void DrawArrow(SKCanvas canvas,
        float x1, float y1, float x2, float y2,
        float ux, float uy, float squareSize,
        float thickness, SKColor color)
    {
        float headLength = squareSize * 0.38f;
        float headWidth = squareSize * 0.28f;

        float shaftEndX = x2 - ux * headLength;
        float shaftEndY = y2 - uy * headLength;

        using SKPaint shaft = new()
        {
            Color = color,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = thickness,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true
        };
        canvas.DrawLine(x1, y1, shaftEndX, shaftEndY, shaft);

        using SKPaint head = new()
        {
            Color = color,
            Style = SKPaintStyle.Fill,
            IsAntialias = true
        };

        float perpX = -uy, perpY = ux;
        using SKPath headPath = new();
        headPath.MoveTo(x2, y2);
        headPath.LineTo(shaftEndX + perpX * headWidth, shaftEndY + perpY * headWidth);
        headPath.LineTo(shaftEndX - perpX * headWidth, shaftEndY - perpY * headWidth);
        headPath.Close();
        canvas.DrawPath(headPath, head);
    }

    // ---------------------------------------------------------------------
    // Alternative moves — dynamic destination dot + origin dot + delta label
    // ---------------------------------------------------------------------

    private static void DrawAlternative(SKCanvas canvas, EngineMove move, EngineMove best,
        BoardBounds board, BoardOrientation orientation, SKColor color, bool drawOrigin,
        float destCx, float destCy, float destRadius, float textScale)
    {
        string uci = move.UciMove;
        
        if (drawOrigin)
        {
            Point fromCenter = board.GetSquareCenter(uci.Substring(0, 2), orientation);
            float originRadius = board.Size * OriginDotRadiusRatio;

            // Origin marker — smaller, more transparent, same hue
            using (SKPaint originFill = new())
            {
                originFill.Color = color.WithAlpha(90);
                originFill.Style = SKPaintStyle.Fill;
                originFill.IsAntialias = true;
                canvas.DrawCircle(fromCenter.X, fromCenter.Y, originRadius, originFill);
            }
            using (SKPaint originStroke = new())
            {
                originStroke.Color = new SKColor(0, 0, 0, 140);
                originStroke.Style = SKPaintStyle.Stroke;
                originStroke.StrokeWidth = 1.2f;
                originStroke.IsAntialias = true;
                canvas.DrawCircle(fromCenter.X, fromCenter.Y, originRadius, originStroke);
            }
        }

        // Destination marker — semi-transparent fill so the piece underneath stays readable
        using (SKPaint destFill = new())
        {
            destFill.Color = color.WithAlpha(128); // ~50% opacity
            destFill.Style = SKPaintStyle.Fill;
            destFill.IsAntialias = true;
            canvas.DrawCircle(destCx, destCy, destRadius, destFill);
        }
        using (SKPaint destStroke = new())
        {
            destStroke.Color = color.WithAlpha(230);
            destStroke.Style = SKPaintStyle.Stroke;
            destStroke.StrokeWidth = 2f * textScale; // Scale the stroke width too
            destStroke.IsAntialias = true;
            canvas.DrawCircle(destCx, destCy, destRadius, destStroke);
        }

        // Delta label inside the circle
        string deltaText = FormatDelta(move, best);
        float deltaFontSize = board.Size * DeltaInCircleFontRatio * textScale;
        DrawCenteredText(canvas, deltaText,
            destCx, destCy, deltaFontSize, SKColors.White, withOutline: true);
    }

    // ---------------------------------------------------------------------
    // Text helpers
    // ---------------------------------------------------------------------

    private static void DrawCenteredText(SKCanvas canvas, string text,
        float cx, float cy, float fontSize, SKColor color, bool withOutline)
    {
        SKTypeface? typeface = SKTypeface.FromFamilyName("Segoe UI",
            SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);

        using SKPaint fill = new()
        {
            Color = color,
            Style = SKPaintStyle.Fill,
            IsAntialias = true,
            TextSize = fontSize,
            Typeface = typeface,
            TextAlign = SKTextAlign.Center,
            SubpixelText = true
        };

        SKRect bounds = new();
        fill.MeasureText(text, ref bounds);
        float drawY = cy - bounds.MidY;

        if (withOutline)
        {
            using SKPaint outline = new()
            {
                Color = new SKColor(0, 0, 0, 220),
                Style = SKPaintStyle.Stroke,
                StrokeWidth = fontSize * 0.14f,
                StrokeJoin = SKStrokeJoin.Round,
                IsAntialias = true,
                TextSize = fontSize,
                Typeface = typeface,
                TextAlign = SKTextAlign.Center,
                SubpixelText = true
            };
            canvas.DrawText(text, cx, drawY, outline);
        }
        canvas.DrawText(text, cx, drawY, fill);
    }

    private static void DrawTextWithOutline(SKCanvas canvas, string text,
        float x, float y, float fontSize, SKColor color)
    {
        SKTypeface? typeface = SKTypeface.FromFamilyName("Segoe UI",
            SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);

        using SKPaint outline = new()
        {
            Color = new SKColor(0, 0, 0, 230),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = fontSize * 0.18f,
            StrokeJoin = SKStrokeJoin.Round,
            IsAntialias = true,
            TextSize = fontSize,
            Typeface = typeface,
            TextAlign = SKTextAlign.Center,
            SubpixelText = true
        };
        using SKPaint fill = new()
        {
            Color = color,
            Style = SKPaintStyle.Fill,
            IsAntialias = true,
            TextSize = fontSize,
            Typeface = typeface,
            TextAlign = SKTextAlign.Center,
            SubpixelText = true
        };

        canvas.DrawText(text, x, y, outline);
        canvas.DrawText(text, x, y, fill);
    }

    // ---------------------------------------------------------------------
    // Score formatting
    // ---------------------------------------------------------------------

    private static string FormatAbsolute(EngineMove move)
    {
        if (move.MateIn.HasValue)
            return move.MateIn.Value > 0 ? $"M{move.MateIn}" : $"-M{-move.MateIn}";
        return (move.ScoreCp / 100.0).ToString("+0.00;-0.00;0.00");
    }

    private static string FormatDelta(EngineMove move, EngineMove best)
    {
        // If this move is mate (and best isn't), that's a very distinctive case
        if (move.MateIn.HasValue && !best.MateIn.HasValue)
            return move.MateIn.Value > 0 ? $"M{move.MateIn}" : $"-M{-move.MateIn}";

        double delta = ScoreToPawns(move) - ScoreToPawns(best); // always <= 0
        if (Math.Abs(delta) < 0.005) return "=";
        return delta.ToString("+0.00;-0.00;0.00");
    }
}