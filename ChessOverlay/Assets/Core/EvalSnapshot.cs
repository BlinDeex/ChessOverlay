namespace ChessOverlay.Assets.Core;

/// <summary>
/// A single evaluation reading, always normalized to White's perspective:
/// positive = White is better, negative = Black is better.
/// Exactly one of Pawns or MateIn is meaningful; MateIn takes precedence when set.
/// </summary>
public record EvalSnapshot(double Pawns, int? MateIn, int Depth)
{
    /// <summary>
    /// Maps the evaluation to a 0..1 position on the bar (0 = fully Black, 1 = fully White).
    /// Uses tanh to get a smooth S-curve that stays responsive near equality and saturates at extremes.
    /// </summary>
    public double BarPosition
    {
        get
        {
            if (MateIn.HasValue)
                return MateIn.Value > 0 ? 1.0 : 0.0;

            // tanh(pawns / 4) maps:
            //   0.0 pawns → 0.50 (dead equal)
            //   1.0 pawns → 0.62 (slight advantage)
            //   3.0 pawns → 0.83 (clearly winning)
            //   6.0 pawns → 0.97 (crushing)
            return 0.5 + 0.5 * Math.Tanh(Pawns / 4.0);
        }
    }
}