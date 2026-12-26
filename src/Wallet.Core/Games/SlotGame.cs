namespace Wallet.Core.Games;

/// <summary>
/// PAR sheet:
///   Tier 0 (loss):    rolls 0–49   → win = 0
///   Tier 1 (low win): rolls 50–89  → multiplier 1–200 hundredths (0.01x–2.00x)
///   Tier 2 (high win):rolls 90–99  → multiplier 201–1000 hundredths (2.01x–10.00x)
/// Win is total payout (stake × multiplier). Balance formula: balance - stake + win.
/// </summary>
public sealed class SlotGame : IGame
{
    public static readonly Money MinBet = Money.FromCents(100);
    public static readonly Money MaxBet = Money.FromCents(1000);

    private readonly IRandomSource _rng;

    public SlotGame(IRandomSource rng) => _rng = rng;

    public GameResult Play(Money stake)
    {
        var tier = _rng.GetInt32(0, 100);

        if (tier < 50)
            return new GameResult(Money.Zero, GameOutcome.Loss);

        if (tier < 90)
        {
            var hundredths = _rng.GetInt32(1, 201);   // 0.01x to 2.00x
            return new GameResult(stake.MultiplyByHundredths(hundredths), GameOutcome.LowWin);
        }

        var highHundredths = _rng.GetInt32(201, 1001); // 2.01x to 10.00x
        return new GameResult(stake.MultiplyByHundredths(highHundredths), GameOutcome.HighWin);
    }
}
