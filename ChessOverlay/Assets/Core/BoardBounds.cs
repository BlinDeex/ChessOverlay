using System.Drawing;

namespace ChessOverlay.Assets.Core;

public record BoardBounds(int X, int Y, int Size)
{
    private Rectangle GetSquareBounds(string square, BoardOrientation orientation)
    {
        if (square.Length != 2) throw new ArgumentException($"Invalid square: {square}");
        int file = square[0] - 'a';
        int rank = square[1] - '1';

        int squareSize = Size / 8;
        int col, row;
        if (orientation == BoardOrientation.WhiteAtBottom)
        {
            col = file;
            row = 7 - rank;
        }
        else
        {
            col = 7 - file;
            row = rank;
        }

        return new Rectangle(
            X + col * squareSize,
            Y + row * squareSize,
            squareSize, squareSize);
    }

    public Point GetSquareCenter(string square, BoardOrientation orientation)
    {
        Rectangle b = GetSquareBounds(square, orientation);
        return new Point(b.X + b.Width / 2, b.Y + b.Height / 2);
    }
}