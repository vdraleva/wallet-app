using Moq;
using Wallet.Core;
using Wallet.Core.Commands;
using Wallet.Core.Games;
using Wallet.Core.Wallet;

namespace Wallet.Tests.Unit;

[TestClass]
public class WalletCommandHandlerTests
{
    private static Money M(string v) { Money.TryParse(v, out var m); return m; }

    private static (WalletCommandHandler Handler, Mock<IWallet> WalletMock) BuildHandler(
        IGame? game = null)
    {
        var walletMock = new Mock<IWallet>();
        var registryMock = new Mock<IWalletRegistry>();
        registryMock.Setup(r => r.GetOrCreate(It.IsAny<PlayerId>())).Returns(walletMock.Object);

        var actualGame = game ?? new SlotGame(new Mock<IRandomSource>().Object);
        return (new WalletCommandHandler(registryMock.Object, actualGame), walletMock);
    }

    [TestMethod]
    public async Task Deposit_CallsWalletDeposit_AndReturnsSuccessMessage()
    {
        var (handler, walletMock) = BuildHandler();
        walletMock.Setup(w => w.DepositAsync(It.IsAny<Money>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(OperationResult.Ok(M("10.00")));

        var result = await handler.HandleAsync(PlayerId.New(), new DepositCommand(M("10.00")));

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.Message.Contains("deposit", StringComparison.OrdinalIgnoreCase));
        Assert.IsTrue(result.Message.Contains("$10.00"));
        walletMock.Verify(w => w.DepositAsync(M("10.00"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task Withdraw_Success_ReturnsSuccessMessage()
    {
        var (handler, walletMock) = BuildHandler();
        walletMock.Setup(w => w.WithdrawAsync(It.IsAny<Money>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(OperationResult.Ok(M("5.00")));

        var result = await handler.HandleAsync(PlayerId.New(), new WithdrawCommand(M("5.00")));

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.Message.Contains("withdrawal", StringComparison.OrdinalIgnoreCase));
        Assert.IsFalse(result.ShouldExit);
    }

    [TestMethod]
    public async Task Withdraw_Failure_ReturnsErrorMessage()
    {
        var (handler, walletMock) = BuildHandler();
        walletMock.Setup(w => w.WithdrawAsync(It.IsAny<Money>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(OperationResult.Fail(M("5.00"), "Insufficient funds."));

        var result = await handler.HandleAsync(PlayerId.New(), new WithdrawCommand(M("10.00")));

        Assert.IsFalse(result.Success);
        Assert.IsTrue(result.Message.Contains("failed", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public async Task Bet_Win_ReturnsCongratsMessage()
    {
        var gameMock = new Mock<IGame>();
        gameMock.Setup(g => g.Play(It.IsAny<Money>()))
            .Returns(new GameResult(M("7.15"), GameOutcome.LowWin));

        var (handler, walletMock) = BuildHandler(gameMock.Object);
        walletMock.Setup(w => w.PlaceBetAsync(It.IsAny<Money>(), It.IsAny<Func<Money, Money>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Money stake, Func<Money, Money> play, CancellationToken _) =>
                OperationResult.Ok(M("12.15"), play(stake)));

        var result = await handler.HandleAsync(PlayerId.New(), new BetCommand(M("5.00")));

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.Message.StartsWith("Congrats"));
        Assert.IsTrue(result.Message.Contains("$7.15"));
    }

    [TestMethod]
    public async Task Bet_Loss_ReturnsNoLuckMessage()
    {
        var gameMock = new Mock<IGame>();
        gameMock.Setup(g => g.Play(It.IsAny<Money>()))
            .Returns(new GameResult(Money.Zero, GameOutcome.Loss));

        var (handler, walletMock) = BuildHandler(gameMock.Object);
        walletMock.Setup(w => w.PlaceBetAsync(It.IsAny<Money>(), It.IsAny<Func<Money, Money>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Money stake, Func<Money, Money> play, CancellationToken _) =>
                OperationResult.Ok(M("5.00"), play(stake)));

        var result = await handler.HandleAsync(PlayerId.New(), new BetCommand(M("5.00")));

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.Message.Contains("No luck", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public async Task Exit_ReturnsShouldExit()
    {
        var (handler, _) = BuildHandler();
        var result = await handler.HandleAsync(PlayerId.New(), new ExitCommand());
        Assert.IsTrue(result.ShouldExit);
        Assert.IsTrue(result.Message.Contains("Thank you"));
    }
}
