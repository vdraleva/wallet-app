namespace Wallet.Core.Wallet;

public record OperationResult(
    bool Success,
    Money Balance,
    Money? WinAmount = null,
    string? Error = null)
{
    public static OperationResult Ok(Money balance, Money? winAmount = null) =>
        new(true, balance, winAmount);

    public static OperationResult Fail(Money balance, string error) =>
        new(false, balance, null, error);
}
