namespace ChessOverlay.Assets.Core;

/// <summary>
/// Configuration knobs for a Stockfish process. Preset factories cover the
/// two current use cases: deep analysis for move suggestions, shallow eval
/// for the evaluation bar.
/// </summary>
public record EngineConfig(int MultiPv, int Threads, int HashMb)
{
    public static EngineConfig ForAnalysis => new(MultiPv: 5, Threads: 2, HashMb: 128);
    public static EngineConfig ForEval => new(MultiPv: 1, Threads: 1, HashMb: 32);
}