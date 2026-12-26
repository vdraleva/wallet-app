namespace Wallet.Core.Games;

public enum GameOutcome { Loss, LowWin, HighWin }

public readonly record struct GameResult(Money Win, GameOutcome Outcome);
