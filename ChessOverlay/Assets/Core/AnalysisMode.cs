namespace ChessOverlay.Assets.Core;

/// <summary>
/// Describes how the main analysis engine should search: either a fixed-time
/// search per position, or a continuous infinite search that streams updates.
/// </summary>
public record AnalysisMode(bool Continuous, int MoveTimeMs)
{
    public static AnalysisMode FromMs(int ms) => new(false, ms);
    public static AnalysisMode ContinuousStream { get; } = new(true, 0);
}