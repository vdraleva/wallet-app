namespace Wallet.Core.Wallet;

public interface IWallet
{
    Money GetBalance();
    IReadOnlyList<TransactionEntry> GetTransactionHistory();
    Task<OperationResult> DepositAsync(Money amount, CancellationToken ct = default);
    Task<OperationResult> WithdrawAsync(Money amount, CancellationToken ct = default);

    /// <summary>
    /// Checks funds, plays the round and settles it as one atomic step.
    /// <paramref name="play"/> receives the stake and returns the win. It is called
    /// only when the stake is covered, and its outcome is always settled.
    /// </summary>
    Task<OperationResult> PlaceBetAsync(Money stake, Func<Money, Money> play, CancellationToken ct = default);
}
