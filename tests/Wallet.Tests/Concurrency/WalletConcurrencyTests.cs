using Wallet.Core;
using Wallet.Core.Wallet;

namespace Wallet.Tests.Concurrency;

[TestClass]
public class WalletConcurrencyTests
{
    private static Money M(string v) { Money.TryParse(v, out var m); return m; }

    [TestMethod]
    public async Task ParallelOperations_BalanceIsExact_SequenceHasNoGaps()
    {
        const int depositTasks = 50;
        const int withdrawTasks = 50;
        var depositAmount = M("1.00");
        var withdrawAmount = M("1.00");

        var wallet = new PlayerWallet();
        // Seed enough to cover all withdrawals
        await wallet.DepositAsync(M("50.00"));
        long expectedBalance = 5000L + (depositTasks * 100L) - (withdrawTasks * 100L);

        var tasks = new List<Task>();

        for (int i = 0; i < depositTasks; i++)
            tasks.Add(Task.Run(async () => await wallet.DepositAsync(depositAmount)));

        for (int i = 0; i < withdrawTasks; i++)
            tasks.Add(Task.Run(async () => await wallet.WithdrawAsync(withdrawAmount)));

        await Task.WhenAll(tasks);

        Assert.AreEqual(expectedBalance, wallet.GetBalance().Cents,
            "Final balance does not match expected value after parallel operations.");

        var transactions = wallet.GetTransactionHistory();

        // Sequence must have no gaps
        for (int i = 0; i < transactions.Count; i++)
            Assert.AreEqual(i + 1, transactions[i].Sequence,
                $"Sequence gap at position {i}: expected {i + 1}, got {transactions[i].Sequence}");

        // No entry should record a negative balance
        foreach (var entry in transactions)
            Assert.IsTrue(entry.BalanceAfter >= Money.Zero,
                $"Transaction entry {entry.Sequence} recorded a negative balance: {entry.BalanceAfter}");
    }

    [TestMethod]
    public async Task ParallelBets_BalanceNeverNegative()
    {
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(M("100.00"));

        var tasks = Enumerable.Range(0, 100).Select(_ => Task.Run(async () =>
            await wallet.SettleBetAsync(M("1.00"), Money.Zero)
        )).ToArray();

        await Task.WhenAll(tasks);

        var transactions = wallet.GetTransactionHistory();
        foreach (var entry in transactions)
            Assert.IsTrue(entry.BalanceAfter >= Money.Zero,
                $"Balance went negative at sequence {entry.Sequence}: {entry.BalanceAfter}");
    }
}
