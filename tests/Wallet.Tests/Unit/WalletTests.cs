using Wallet.Core;
using Wallet.Core.Wallet;

namespace Wallet.Tests.Unit;

[TestClass]
public class WalletTests
{
    private static Money M(string v) { Money.TryParse(v, out var m); return m; }

    [TestMethod]
    public async Task Deposit_IncreasesBalance()
    {
        var wallet = new PlayerWallet();
        var result = await wallet.DepositAsync(M("10.00"));
        Assert.IsTrue(result.Success);
        Assert.AreEqual(1000L, result.Balance.Cents);
    }

    [TestMethod]
    public async Task Withdraw_DecreasesBalance()
    {
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(M("10.00"));
        var result = await wallet.WithdrawAsync(M("4.00"));
        Assert.IsTrue(result.Success);
        Assert.AreEqual(600L, result.Balance.Cents);
    }

    [TestMethod]
    public async Task Withdraw_ExactBalance_LeavesZero()
    {
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(M("10.00"));
        var result = await wallet.WithdrawAsync(M("10.00"));
        Assert.IsTrue(result.Success);
        Assert.AreEqual(0L, result.Balance.Cents);
    }

    [TestMethod]
    public async Task Withdraw_AboveBalance_Fails()
    {
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(M("5.00"));
        var result = await wallet.WithdrawAsync(M("5.01"));
        Assert.IsFalse(result.Success);
        Assert.AreEqual(500L, result.Balance.Cents);
    }

    [TestMethod]
    public async Task PlaceBet_Win_CorrectBalance()
    {
        // balance - stake + win = 10.00 - 5.00 + 7.15 = 12.15
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(M("10.00"));
        var result = await wallet.PlaceBetAsync(M("5.00"), _ => M("7.15"));
        Assert.IsTrue(result.Success);
        Assert.AreEqual(1215L, result.Balance.Cents);
    }

    [TestMethod]
    public async Task PlaceBet_Loss_DeductsStake()
    {
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(M("10.00"));
        var result = await wallet.PlaceBetAsync(M("5.00"), _ => Money.Zero);
        Assert.IsTrue(result.Success);
        Assert.AreEqual(500L, result.Balance.Cents);
    }

    [TestMethod]
    public async Task PlaceBet_InsufficientFunds_Fails()
    {
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(M("4.00"));
        var result = await wallet.PlaceBetAsync(M("5.00"), _ => Money.Zero);
        Assert.IsFalse(result.Success);
    }

    [TestMethod]
    public async Task TransactionHistory_SumEqualsBalance()
    {
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(M("10.00"));
        await wallet.DepositAsync(M("5.00"));
        await wallet.WithdrawAsync(M("3.00"));
        await wallet.PlaceBetAsync(M("2.00"), _ => M("4.00"));

        var transactions = wallet.GetTransactionHistory();
        long sum = 0;
        foreach (var entry in transactions)
        {
            sum += entry.Type switch
            {
                OperationType.Deposit => entry.Amount.Cents,
                OperationType.BetWin => entry.Amount.Cents,
                OperationType.Withdrawal => -entry.Amount.Cents,
                OperationType.BetStake => -entry.Amount.Cents,
                _ => 0
            };
        }
        Assert.AreEqual(wallet.GetBalance().Cents, sum);
    }

    [TestMethod]
    public async Task TransactionHistory_SequenceHasNoGaps()
    {
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(M("10.00"));
        await wallet.WithdrawAsync(M("2.00"));
        await wallet.PlaceBetAsync(M("3.00"), _ => M("6.00"));

        var transactions = wallet.GetTransactionHistory();
        for (int i = 0; i < transactions.Count; i++)
            Assert.AreEqual(i + 1, transactions[i].Sequence);
    }

    [TestMethod]
    public async Task TransactionHistory_BalanceAfterMatchesActualBalance()
    {
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(M("10.00"));
        await wallet.WithdrawAsync(M("3.00"));

        var last = wallet.GetTransactionHistory()[^1];
        Assert.AreEqual(wallet.GetBalance().Cents, last.BalanceAfter.Cents);
    }
}
