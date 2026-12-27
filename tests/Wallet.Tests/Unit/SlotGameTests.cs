using Wallet.Core;
using Wallet.Core.Games;
using Wallet.Tests.Helpers;

namespace Wallet.Tests.Unit;

[TestClass]
public class SlotGameTests
{
    private static Money Stake(string v) { Money.TryParse(v, out var m); return m; }

    // --- Tier boundary tests ---

    [TestMethod]
    public void Roll49_IsLoss()
    {
        var game = new SlotGame(new ScriptedRandomSource(49));
        var result = game.Play(Stake("5.00"));
        Assert.AreEqual(GameOutcome.Loss, result.Outcome);
        Assert.AreEqual(0L, result.Win.Cents);
    }

    [TestMethod]
    public void Roll50_IsLowWin()
    {
        var game = new SlotGame(new ScriptedRandomSource(50, 100)); // 1.00x
        var result = game.Play(Stake("5.00"));
        Assert.AreEqual(GameOutcome.LowWin, result.Outcome);
    }

    [TestMethod]
    public void Roll89_IsLowWin()
    {
        var game = new SlotGame(new ScriptedRandomSource(89, 200)); // 2.00x
        var result = game.Play(Stake("5.00"));
        Assert.AreEqual(GameOutcome.LowWin, result.Outcome);
    }

    [TestMethod]
    public void Roll90_IsHighWin()
    {
        var game = new SlotGame(new ScriptedRandomSource(90, 201)); // 2.01x
        var result = game.Play(Stake("5.00"));
        Assert.AreEqual(GameOutcome.HighWin, result.Outcome);
    }

    [TestMethod]
    public void Roll99_IsHighWin()
    {
        var game = new SlotGame(new ScriptedRandomSource(99, 1000)); // 10.00x
        var result = game.Play(Stake("5.00"));
        Assert.AreEqual(GameOutcome.HighWin, result.Outcome);
    }

    // --- Win amount tests ---

    [TestMethod]
    public void LowWin_200Hundredths_DoublesStake()
    {
        // 2.00x on $5.00 = $10.00
        var game = new SlotGame(new ScriptedRandomSource(50, 200));
        var result = game.Play(Stake("5.00"));
        Assert.AreEqual(1000L, result.Win.Cents);
    }

    [TestMethod]
    public void HighWin_1000Hundredths_TenTimesStake()
    {
        // 10.00x on $5.00 = $50.00
        var game = new SlotGame(new ScriptedRandomSource(90, 1000));
        var result = game.Play(Stake("5.00"));
        Assert.AreEqual(5000L, result.Win.Cents);
    }

    [TestMethod]
    public void LowWin_CanPayLessThanStake()
    {
        // 0.01x (1 hundredth) on $5.00 = $0.05 — less than the $5 stake, still a "win"
        var game = new SlotGame(new ScriptedRandomSource(50, 1));
        var result = game.Play(Stake("5.00"));
        Assert.AreEqual(GameOutcome.LowWin, result.Outcome);
        Assert.IsTrue(result.Win < Stake("5.00"));
    }

    [TestMethod]
    public void BetSizeIndependence_SameTierRoll_GivesProportionalWin()
    {
        // Same tier/multiplier rolls → $10 bet gives exactly 2× the win of $5 bet
        var game1 = new SlotGame(new ScriptedRandomSource(90, 500));
        var game2 = new SlotGame(new ScriptedRandomSource(90, 500));
        var win5 = game1.Play(Stake("5.00")).Win;
        var win10 = game2.Play(Stake("10.00")).Win;
        Assert.AreEqual(win5.Cents * 2, win10.Cents);
    }

    // --- Statistical test: 1,000,000 rounds ---

    [TestMethod]
    public void Statistical_TierDistribution_ChiSquare()
    {
        const int rounds = 1_000_000;
        var rng = new SeededRandomSource(2026);
        var game = new SlotGame(rng);
        var stake = Stake("1.00");

        int losses = 0, lowWins = 0, highWins = 0;
        long totalWinCents = 0;

        for (int i = 0; i < rounds; i++)
        {
            var r = game.Play(stake);
            totalWinCents += r.Win.Cents;
            switch (r.Outcome)
            {
                case GameOutcome.Loss: losses++; break;
                case GameOutcome.LowWin: lowWins++; break;
                case GameOutcome.HighWin: highWins++; break;
            }
        }

        // Chi-square: expected 500000 / 400000 / 100000
        double chiSq =
            Math.Pow(losses - 500000, 2) / 500000.0 +
            Math.Pow(lowWins - 400000, 2) / 400000.0 +
            Math.Pow(highWins - 100000, 2) / 100000.0;

        // Critical value at p < 0.001 with 2 df = 13.816
        Assert.IsTrue(chiSq < 13.816,
            $"Chi-square {chiSq:F3} exceeds critical value 13.816. Losses={losses}, LowWins={lowWins}, HighWins={highWins}");

        // RTP: total win / total stake. Expected ~100.25% for $1 bets.
        double rtp = (double)totalWinCents / (rounds * 100L) * 100.0;
        Assert.IsTrue(Math.Abs(rtp - 100.25) < 1.0,
            $"RTP {rtp:F2}% is more than 1 point from expected 100.25%.");
    }
}
