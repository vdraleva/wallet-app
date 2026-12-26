namespace Wallet.Core.Wallet;

public enum OperationType { Deposit, Withdrawal, BetStake, BetWin }

public record LedgerEntry(
    int Sequence,
    OperationType Type,
    Money Amount,
    Money BalanceAfter,
    DateTimeOffset Timestamp);
