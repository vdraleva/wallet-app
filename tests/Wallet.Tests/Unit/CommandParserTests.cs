using Wallet.Core.Commands;

namespace Wallet.Tests.Unit;

[TestClass]
public class CommandParserTests
{
    [DataRow("deposit 10")]
    [DataRow("deposit 0.01")]
    [DataRow("deposit 10.00")]
    [TestMethod]
    public void Parse_ValidDeposit_ReturnsDepositCommand(string input)
    {
        var result = CommandParser.Parse(input);
        Assert.IsTrue(result.IsOk);
        Assert.IsInstanceOfType<DepositCommand>(result.Command);
    }

    [DataRow("withdraw 5")]
    [DataRow("withdraw 5.50")]
    [TestMethod]
    public void Parse_ValidWithdraw_ReturnsWithdrawCommand(string input)
    {
        var result = CommandParser.Parse(input);
        Assert.IsTrue(result.IsOk);
        Assert.IsInstanceOfType<WithdrawCommand>(result.Command);
    }

    [DataRow("bet 1")]
    [DataRow("bet 5")]
    [DataRow("bet 10")]
    [TestMethod]
    public void Parse_ValidBet_ReturnsBetCommand(string input)
    {
        var result = CommandParser.Parse(input);
        Assert.IsTrue(result.IsOk);
        Assert.IsInstanceOfType<BetCommand>(result.Command);
    }

    [TestMethod]
    public void Parse_Exit_ReturnsExitCommand()
    {
        var result = CommandParser.Parse("exit");
        Assert.IsTrue(result.IsOk);
        Assert.IsInstanceOfType<ExitCommand>(result.Command);
    }

    [DataRow("bet 0")]
    [DataRow("bet 11")]
    [DataRow("bet 10.01")]
    [DataRow("bet 0.99")]
    [TestMethod]
    public void Parse_BetOutOfRange_Fails(string input)
    {
        var result = CommandParser.Parse(input);
        Assert.IsFalse(result.IsOk);
    }

    [DataRow("deposit -5")]
    [DataRow("deposit 0")]
    [DataRow("deposit abc")]
    [DataRow("deposit")]
    [DataRow("withdraw -1")]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("unknown")]
    [TestMethod]
    public void Parse_InvalidInput_Fails(string input)
    {
        var result = CommandParser.Parse(input);
        Assert.IsFalse(result.IsOk);
        Assert.IsNotNull(result.Error);
    }

    [TestMethod]
    public void Parse_Deposit_AmountParsedCorrectly()
    {
        var result = CommandParser.Parse("deposit 7.50");
        var cmd = (DepositCommand)result.Command!;
        Assert.AreEqual(750L, cmd.Amount.Cents);
    }

    [TestMethod]
    public void Parse_IsCaseInsensitive()
    {
        Assert.IsTrue(CommandParser.Parse("EXIT").IsOk);
        Assert.IsTrue(CommandParser.Parse("Deposit 5").IsOk);
        Assert.IsTrue(CommandParser.Parse("BET 5").IsOk);
    }
}
