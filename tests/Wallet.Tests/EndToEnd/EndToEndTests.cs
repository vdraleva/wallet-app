using Wallet.Tests.Helpers;

namespace Wallet.Tests.EndToEnd;

[TestClass]
public class EndToEndTests
{
    [TestMethod]
    public async Task HappyPath_DepositBetWithdrawExit()
    {
        // Scripted RNG: tier=90 (high win), multiplier=700 (7.00x) → $5 × 7.00 = $35.00
        var (runner, output) = SessionBuilder.Build(
            "deposit 10\nbet 5\nwithdraw 10\nexit",
            new ScriptedRandomSource(90, 700));

        await runner.RunAsync();
        var text = output.ToString();

        Assert.IsTrue(text.Contains("Your deposit of $10.00 was successful"));
        Assert.IsTrue(text.Contains("Congrats - you won $35.00!"));
        // balance after bet: 10.00 - 5.00 + 35.00 = 40.00; after withdraw: 30.00
        Assert.IsTrue(text.Contains("$30.00"));
        Assert.IsTrue(text.Contains("Thank you for playing"));
    }

    [TestMethod]
    public async Task LossPath_NoLuckMessage()
    {
        // Tier=49 → loss
        var (runner, output) = SessionBuilder.Build(
            "deposit 10\nbet 5\nexit",
            new ScriptedRandomSource(49));

        await runner.RunAsync();
        var text = output.ToString();

        Assert.IsTrue(text.Contains("No luck this time!"));
        Assert.IsTrue(text.Contains("$5.00")); // balance after losing $5 bet
    }

    [TestMethod]
    public async Task ValidationPath_InvalidCommandsRejected()
    {
        var (runner, output) = SessionBuilder.Build(
            "bet 11\nbet 0\nwithdraw 5\ndeposit abc\nexit",
            new ScriptedRandomSource());

        await runner.RunAsync();
        var text = output.ToString();

        Assert.IsTrue(text.Contains("Bet must be between"));  // bet 11 rejected
        Assert.IsTrue(text.Contains("not a valid positive amount") || text.Contains("Bet must be between")); // bet 0
        Assert.IsTrue(text.Contains("Insufficient funds"));   // withdraw 5 on $0 balance
        Assert.IsTrue(text.Contains("not a valid positive amount")); // deposit abc
    }

    [TestMethod]
    public async Task WithdrawExactBalance_LeavesZero()
    {
        var (runner, output) = SessionBuilder.Build(
            "deposit 10\nwithdraw 10\nexit",
            new ScriptedRandomSource());

        await runner.RunAsync();
        var text = output.ToString();

        Assert.IsTrue(text.Contains("Your current balance is: $0.00"));
    }

    [TestMethod]
    public async Task MultipleDeposits_BalanceAccumulates()
    {
        var (runner, output) = SessionBuilder.Build(
            "deposit 5\ndeposit 3\nexit",
            new ScriptedRandomSource());

        await runner.RunAsync();
        var text = output.ToString();

        Assert.IsTrue(text.Contains("$5.00"));
        Assert.IsTrue(text.Contains("$8.00"));
    }
}
