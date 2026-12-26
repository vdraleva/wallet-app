namespace Wallet.Core.Wallet;

public enum OperationType { Deposit, Withdrawal, BetStake, BetWin }

public record TransactionEntry(
    int Sequence,
    OperationType Type,
    Money Amount,
    Money BalanceAfter,
    DateTimeOffset Timestamp);
