namespace Wallet.Core.Wallet;

public sealed class PlayerWallet : IWallet
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly List<LedgerEntry> _ledger = [];
    private Money _balance = Money.Zero;
    private int _sequence;

    public Money GetBalance()
    {
        lock (_ledger) return _balance;
    }

    public IReadOnlyList<LedgerEntry> GetLedger()
    {
        lock (_ledger) return _ledger.ToList();
    }

    public async Task<OperationResult> DepositAsync(Money amount, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            _balance = _balance + amount;
            Append(OperationType.Deposit, amount);
            return OperationResult.Ok(_balance);
        }
        finally { _lock.Release(); }
    }

    public async Task<OperationResult> WithdrawAsync(Money amount, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            if (amount > _balance)
                return OperationResult.Fail(_balance, "Insufficient funds.");

            _balance = _balance - amount;
            Append(OperationType.Withdrawal, amount);
            return OperationResult.Ok(_balance);
        }
        finally { _lock.Release(); }
    }

    public async Task<OperationResult> SettleBetAsync(Money stake, Money win, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            if (stake > _balance)
                return OperationResult.Fail(_balance, "Insufficient funds to place bet.");

            _balance = _balance - stake;
            Append(OperationType.BetStake, stake);

            _balance = _balance + win;
            Append(OperationType.BetWin, win);

            return OperationResult.Ok(_balance, win);
        }
        finally { _lock.Release(); }
    }

    private void Append(OperationType type, Money amount)
    {
        // lock (_ledger) keeps Append and GetLedger/GetBalance on the same guard.
        // The semaphore above serialises all callers, so this lock is uncontested
        // in practice — it only provides the memory visibility guarantee.
        lock (_ledger)
        {
            _ledger.Add(new LedgerEntry(
                Sequence: ++_sequence,
                Type: type,
                Amount: amount,
                BalanceAfter: _balance,
                Timestamp: DateTimeOffset.UtcNow));
        }
    }
}
