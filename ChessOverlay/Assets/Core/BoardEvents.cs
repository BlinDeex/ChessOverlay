namespace ChessOverlay.Assets.Core;

/// <summary>
/// Typed events fired by BoardWatcher. Subscribers pick the ones they care
/// about — e.g. the eval service cares about every FEN change, while the
/// analysis service only acts on the user's turn.
/// </summary>
public record BoardEvent
{
    public sealed record Appeared : BoardEvent;
    public sealed record Disappeared(string Reason) : BoardEvent;
    public sealed record FenChanged(
        string Fen,
        bool WhiteToMove,
        BoardOrientation Orientation,
        BoardBounds Bounds) : BoardEvent;
    public sealed record BoundsChanged(BoardBounds Bounds, BoardOrientation Orientation) : BoardEvent;
}