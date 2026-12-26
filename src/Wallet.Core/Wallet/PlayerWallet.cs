namespace Wallet.Core.Wallet;

public sealed class PlayerWallet : IWallet
{
    /// <summary>
    /// Deposits may not take the balance above this. Wins are always paid, even
    /// past it: the largest win is $100, so the balance cannot overflow in practice.
    /// </summary>
    public static readonly Money MaxBalance = Money.FromCents(100_000_000_000); // $1,000,000,000

    // Serialises operations, so each one checks and changes the balance as one step.
    private readonly SemaphoreSlim _lock = new(1, 1);

    // Also the guard for publishing and reading _balance and the history together.
    private readonly List<TransactionEntry> _transactions = [];
    private Money _balance = Money.Zero;
    private int _sequence;

    public Money GetBalance()
    {
        lock (_transactions) return _balance;
    }

    public IReadOnlyList<TransactionEntry> GetTransactionHistory()
    {
        lock (_transactions) return _transactions.ToList();
    }

    public async Task<OperationResult> DepositAsync(Money amount, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            if (amount <= Money.Zero)
                return OperationResult.Fail(_balance, "Amount must be positive.");

            // In cents, because a win can leave the balance above the maximum.
            if (amount.Cents > MaxBalance.Cents - _balance.Cents)
                return OperationResult.Fail(_balance, $"Balance cannot exceed {MaxBalance}.");

            var newBalance = _balance + amount;
            Commit((OperationType.Deposit, amount, newBalance));
            return OperationResult.Ok(newBalance);
        }
        finally { _lock.Release(); }
    }

    public async Task<OperationResult> WithdrawAsync(Money amount, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            if (amount <= Money.Zero)
                return OperationResult.Fail(_balance, "Amount must be positive.");

            if (amount > _balance)
                return OperationResult.Fail(_balance, "Insufficient funds.");

            var newBalance = _balance - amount;
            Commit((OperationType.Withdrawal, amount, newBalance));
            return OperationResult.Ok(newBalance);
        }
        finally { _lock.Release(); }
    }

    public async Task<OperationResult> PlaceBetAsync(
        Money stake, Func<Money, Money> play, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            if (stake <= Money.Zero)
                return OperationResult.Fail(_balance, "Amount must be positive.");

            if (stake > _balance)
                return OperationResult.Fail(_balance, "Insufficient funds.");

            // No cancellation past this point: once drawn, a round is settled.
            var win = play(stake);
            var afterStake = _balance - stake;
            var afterWin = afterStake + win;

            Commit(
                (OperationType.BetStake, stake, afterStake),
                (OperationType.BetWin, win, afterWin));
            return OperationResult.Ok(afterWin, win);
        }
        finally { _lock.Release(); }
    }

    // Publishes the new balance and its history rows together, so a reader never
    // sees a half-finished operation.
    private void Commit(params (OperationType Type, Money Amount, Money BalanceAfter)[] rows)
    {
        lock (_transactions)
        {
            foreach (var row in rows)
            {
                _transactions.Add(new TransactionEntry(
                    Sequence: ++_sequence,
                    Type: row.Type,
                    Amount: row.Amount,
                    BalanceAfter: row.BalanceAfter,
                    Timestamp: DateTimeOffset.UtcNow));
            }

            _balance = rows[^1].BalanceAfter;
        }
    }
}
