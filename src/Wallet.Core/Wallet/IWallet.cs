namespace Wallet.Core.Wallet;

public interface IWallet
{
    Money GetBalance();
    IReadOnlyList<TransactionEntry> GetTransactionHistory();
    Task<OperationResult> DepositAsync(Money amount, CancellationToken ct = default);
    Task<OperationResult> WithdrawAsync(Money amount, CancellationToken ct = default);
    Task<OperationResult> SettleBetAsync(Money stake, Money win, CancellationToken ct = default);
}
