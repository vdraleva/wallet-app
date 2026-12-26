using Wallet.Core;

namespace Wallet.Tests.Unit;

[TestClass]
public class MoneyTests
{
    [DataRow("1")]
    [DataRow("1.00")]
    [DataRow("0.01")]
    [DataRow("10")]
    [DataRow("10.00")]
    [DataRow("9.99")]
    [TestMethod]
    public void TryParse_ValidInput_Succeeds(string input)
    {
        Assert.IsTrue(Money.TryParse(input, out _));
    }

    [DataRow("-1")]
    [DataRow("0")]
    [DataRow("0.00")]
    [DataRow("abc")]
    [DataRow("")]
    [DataRow("1.001")]
    [DataRow("1,5")]
    [TestMethod]
    public void TryParse_InvalidInput_Fails(string input)
    {
        Assert.IsFalse(Money.TryParse(input, out _));
    }

    [TestMethod]
    public void TryParse_1_50_GivesCorrectCents()
    {
        Money.TryParse("1.50", out var m);
        Assert.AreEqual(150L, m.Cents);
    }

    [TestMethod]
    public void Addition_IsCorrect()
    {
        Money.TryParse("1.50", out var a);
        Money.TryParse("2.50", out var b);
        Assert.AreEqual(400L, (a + b).Cents);
    }

    [TestMethod]
    public void Subtraction_IsCorrect()
    {
        Money.TryParse("5.00", out var a);
        Money.TryParse("1.50", out var b);
        Assert.AreEqual(350L, (a - b).Cents);
    }

    [TestMethod]
    public void ToString_AlwaysTwoDecimals()
    {
        Money.TryParse("5", out var m);
        Assert.AreEqual("$5.00", m.ToString());
    }

    [TestMethod]
    public void ToString_FormatsCorrectly()
    {
        Money.TryParse("1234.56", out var m);
        Assert.AreEqual("$1234.56", m.ToString());
    }

    [TestMethod]
    public void MultiplyByHundredths_RoundsHalfUp()
    {
        // $1.01 × 0.50 = 50.5 cents → rounds up to $0.51
        Money.TryParse("1.01", out var stake);
        var result = stake.MultiplyByHundredths(50);
        Assert.AreEqual(51L, result.Cents);
    }

    [TestMethod]
    public void MultiplyByHundredths_143x_OnFiveDollars()
    {
        // $5.00 × 1.43 = $7.15
        Money.TryParse("5.00", out var stake);
        var result = stake.MultiplyByHundredths(143);
        Assert.AreEqual(715L, result.Cents);
    }

    [TestMethod]
    public void Zero_IsZeroCents()
    {
        Assert.AreEqual(0L, Money.Zero.Cents);
    }
}
