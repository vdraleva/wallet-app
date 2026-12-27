using System.Collections.Concurrent;
using Wallet.Console;
using Wallet.Core;
using Wallet.Core.Commands;
using Wallet.Core.Games;
using Wallet.Core.Wallet;
using Wallet.Tests.Helpers;

namespace Wallet.Tests.Acceptance;

[TestClass]
public class AcceptanceTests
{
    // ---------- large amounts ----------

    [DataRow("92233720368547758.08")]
    [DataRow("100000000000000000")]
    [DataRow("9999999999999999999999999999")]
    [TestMethod]
    public void TryParse_AmountTooLarge_ReturnsFalse(string input) =>
        Assert.IsFalse(Money.TryParse(input, out _));

    [TestMethod]
    public async Task Session_HugeAmount_IsRefusedAndTheSessionGoesOn()
    {
        var text = await RunSession("deposit 50\ndeposit 99999999999999999999\nwithdraw 50\nexit");
        StringAssert.Contains(text, "Your withdrawal of $50.00 was successful");
    }

    [TestMethod]
    public async Task Session_BalanceWouldOverflow_TheSessionGoesOn()
    {
        var text = await RunSession("deposit 92233720368547758.07\ndeposit 0.01\nexit");
        StringAssert.Contains(text, "Thank you");
    }

    [TestMethod]
    public async Task Deposit_AboveMaxBalance_IsRefused_ButWinsAreStillPaid()
    {
        var wallet = new PlayerWallet();
        Assert.IsTrue((await wallet.DepositAsync(PlayerWallet.MaxBalance)).Success);
        Assert.IsFalse((await wallet.DepositAsync(C(1))).Success);
        Assert.IsTrue((await wallet.PlaceBetAsync(C(100), _ => C(1000))).Success);
        Assert.AreEqual(PlayerWallet.MaxBalance.Cents + 900, wallet.GetBalance().Cents);
        Assert.IsFalse((await wallet.DepositAsync(C(1))).Success);
    }

    // ---------- the sample in the PDF ----------

    [TestMethod]
    public async Task Session_ReplaysThePdfSample()
    {
        var text = await RunSession(
            "deposit 10\nbet 5\nbet 10\nbet 10\nbet 10\nbet 10\nwithdraw 44.00\nexit",
            95, 707, 60, 119, 60, 166, 60, 153, 10);

        string[] replies =
        [
            "Your deposit of $10.00 was successful. Your current balance is: $10.00",
            "Congrats - you won $35.35! Your current balance is: $40.35",
            "Congrats - you won $11.90! Your current balance is: $42.25",
            "Congrats - you won $16.60! Your current balance is: $48.85",
            "Congrats - you won $15.30! Your current balance is: $54.15",
            "No luck this time! Your current balance is: $44.15",
            "Your withdrawal of $44.00 was successful. Your current balance is: $0.15",
            "Thank you for playing! Hope to see you again soon."
        ];
        var expected = string.Join("\n\n", replies.Select(r => "Please, submit action:\n" + r)) + "\n";
        Assert.AreEqual(expected, text);
    }

    // ---------- a bet is one step ----------

    [TestMethod]
    public async Task ConcurrentBets_AffordableBet_IsNeverRefused()
    {
        // $10 balance and every $10 bet pays $10 back: in any order, every bet is affordable.
        var (handler, id, _) = await NewPlayer(1000, new FixedGame(new GameResult(C(1000), GameOutcome.LowWin)));
        var refused = 0;
        await RunTogether(8, async () =>
        {
            for (var i = 0; i < 20_000; i++)
            {
                var reply = await handler.HandleAsync(id, new BetCommand(C(1000)));
                if (!reply.Message.StartsWith("Congrats")) Interlocked.Increment(ref refused);
            }
        });
        Assert.AreEqual(0, refused);
    }

    [TestMethod]
    public async Task ConcurrentBets_UnfundedBet_DrawsNoSpin()
    {
        // $10 balance, two $10 bets. The first is held inside Play while the second arrives.
        var game = new HeldGame();
        var (handler, id, _) = await NewPlayer(1000, game);

        var first = Task.Run(() => handler.HandleAsync(id, new BetCommand(C(1000))));
        await game.Entered.Task;
        var second = Task.Run(() => handler.HandleAsync(id, new BetCommand(C(1000))));
        SpinWait.SpinUntil(() => game.Plays == 2, 1000);
        game.Release.Set();
        await Task.WhenAll(first, second);

        Assert.AreEqual(1, game.Plays);
    }

    [TestMethod]
    public async Task FailedSettlement_LeavesNoHalfBet()
    {
        // The win overflows the balance, so the settlement fails after the draw.
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(C(1500));
        await Assert.ThrowsExactlyAsync<OverflowException>(
            () => wallet.PlaceBetAsync(C(1000), _ => C(long.MaxValue)));

        Assert.AreEqual(1500L, wallet.GetBalance().Cents);
        Assert.AreEqual(1, wallet.GetTransactionHistory().Count);
    }

    // ---------- the wallet lock ----------

    [TestMethod]
    public async Task ConcurrentBets_OnlyAffordableOnesSettle()
    {
        // $20,000 covers 20,000 losing $1 bets; 8 workers try 40,000.
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(C(2_000_000));
        var settled = 0;
        await RunTogether(8, async () =>
        {
            for (var i = 0; i < 5_000; i++)
                if ((await wallet.PlaceBetAsync(C(100), _ => Money.Zero)).Success) Interlocked.Increment(ref settled);
        });
        Assert.AreEqual(20_000, settled);
        Assert.AreEqual(0L, wallet.GetBalance().Cents);
        AssertHistoryAddsUp(wallet, expectedRows: 1 + 2 * 20_000);
    }

    [TestMethod]
    public async Task ConcurrentDepositsAndWithdrawals_HistoryAddsUp()
    {
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(C(1_000_000));
        await RunTogether(8, async () =>
        {
            for (var i = 0; i < 5_000; i++)
            {
                await wallet.DepositAsync(C(100));
                await wallet.WithdrawAsync(C(100));
            }
        });
        Assert.AreEqual(1_000_000L, wallet.GetBalance().Cents);
        AssertHistoryAddsUp(wallet, expectedRows: 1 + 2 * 8 * 5_000);
    }

    // ---------- rules below the parser ----------

    [DataRow(1L)]
    [DataRow(99L)]
    [DataRow(1001L)]
    [DataRow(500_000L)]
    [TestMethod]
    public async Task Handler_BetOutsideOneToTenDollars_IsRefused(long cents)
    {
        var (handler, id, wallet) = await NewPlayer(1_000_000, new FixedGame(new GameResult(Money.Zero, GameOutcome.Loss)));
        var reply = await handler.HandleAsync(id, new BetCommand(C(cents)));
        Assert.IsFalse(reply.Success);
        Assert.AreEqual(1_000_000L, wallet.GetBalance().Cents);
    }

    [TestMethod]
    public async Task Wallet_ZeroAmounts_AreRefused()
    {
        var wallet = new PlayerWallet();
        Assert.IsFalse((await wallet.DepositAsync(Money.Zero)).Success);
        Assert.IsFalse((await wallet.WithdrawAsync(Money.Zero)).Success);
        Assert.IsFalse((await wallet.PlaceBetAsync(Money.Zero, _ => C(5000))).Success);
        Assert.AreEqual(0, wallet.GetTransactionHistory().Count);
    }

    // ---------- Ctrl+C ----------

    [TestMethod]
    public async Task CtrlC_WhileWaitingForInput_EndsTheSession()
    {
        using var cts = new CancellationTokenSource(200);
        using var never = new ManualResetEventSlim();
        var runner = NewRunner(new BlockingReader(never));
        try { await Task.Run(() => runner.RunAsync(cts.Token)).WaitAsync(TimeSpan.FromSeconds(3)); }
        finally { never.Set(); }
    }

    [TestMethod]
    public async Task CtrlC_ThenACommand_EndsTheSessionWithoutAnException()
    {
        using var cts = new CancellationTokenSource();
        await NewRunner(new CancelDuringRead("deposit 10", cts)).RunAsync(cts.Token);
    }

    // ---------- session, rounding, ranges and refusals ----------

    [DataRow(101L, 50, 51L)] // 50.50 cents
    [DataRow(101L, 49, 49L)] // 49.49 cents
    [DataRow(150L, 1, 2L)]   //  1.50 cents
    [DataRow(149L, 1, 1L)]   //  1.49 cents
    [TestMethod]
    public void MultiplyByHundredths_RoundsHalfUp(long cents, int hundredths, long expected) =>
        Assert.AreEqual(expected, C(cents).MultiplyByHundredths(hundredths).Cents);

    [TestMethod]
    public void SlotGame_DrawsFromTheSpecifiedRanges()
    {
        var low = new RecordingRandom(50, 1);
        new SlotGame(low).Play(C(100));
        CollectionAssert.AreEqual(new[] { (0, 100), (1, 201) }, low.Ranges);

        var high = new RecordingRandom(90, 201);
        new SlotGame(high).Play(C(100));
        CollectionAssert.AreEqual(new[] { (0, 100), (201, 1001) }, high.Ranges);
    }

    [TestMethod]
    public async Task Session_RefusedBetAndWithdrawal_ChangeNothing()
    {
        // No scripted rolls: drawing a spin for the refused bet would throw.
        var text = await RunSession("deposit 5\nbet 10\nwithdraw 6\nwithdraw 5\nexit");
        Assert.AreEqual(2, text.Split("Insufficient funds").Length - 1);
        StringAssert.Contains(text, "Your withdrawal of $5.00 was successful. Your current balance is: $0.00");
    }

    [TestMethod]
    public async Task Wallet_RefusedOperations_LeaveNoTrace()
    {
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(C(500));
        Assert.IsFalse((await wallet.WithdrawAsync(C(600))).Success);
        Assert.IsFalse((await wallet.PlaceBetAsync(C(1000), _ => Money.Zero)).Success);
        Assert.AreEqual(500L, wallet.GetBalance().Cents);
        Assert.AreEqual(1, wallet.GetTransactionHistory().Count);
    }

    [TestMethod, Timeout(5000)]
    public async Task EndOfInput_EndsTheSession() =>
        StringAssert.Contains(await RunSession("deposit 10"), "$10.00");

    [TestMethod]
    public async Task Registry_ConcurrentCreate_ReturnsOneWalletPerPlayer()
    {
        const int workers = 8, players = 2_000;
        var registry = new InMemoryWalletRegistry();
        var ids = Enumerable.Range(0, players).Select(_ => PlayerId.New()).ToArray();
        var seen = new ConcurrentDictionary<IWallet, byte>();
        using var sameMoment = new Barrier(workers);
        await RunTogether(workers, () =>
        {
            foreach (var id in ids)
            {
                sameMoment.SignalAndWait();
                seen.TryAdd(registry.GetOrCreate(id), 0);
            }
            return Task.CompletedTask;
        });
        Assert.AreEqual(players, seen.Count);
    }

    // ---------- replies, exit reason, overflow, readers ----------

    [TestMethod]
    public async Task Session_RefusalsShowTheBalance_AndEveryReplyEndsWithABlankLine()
    {
        var text = await RunSession("deposit 5\nbet 10\nwithdraw 6\nnonsense\nexit");
        StringAssert.Contains(text, "Bet failed: Insufficient funds. Your current balance is: $5.00\n\nPlease");
        StringAssert.Contains(text, "Withdrawal failed: Insufficient funds. Your current balance is: $5.00\n\nPlease");
        StringAssert.Contains(text, "Unknown command 'nonsense'. Try: deposit, withdraw, bet, exit.\n\nPlease");
    }

    [TestMethod, Timeout(5000)]
    public async Task RunAsync_ReturnsTrueOnlyAfterExit()
    {
        using var cts = new CancellationTokenSource();
        Assert.IsTrue(await NewRunner(new StringReader("exit")).RunAsync());
        Assert.IsFalse(await NewRunner(new StringReader("")).RunAsync());
        Assert.IsFalse(await NewRunner(new CancelDuringRead("deposit 10", cts)).RunAsync(cts.Token));
    }

    [TestMethod]
    public void MultiplyByHundredths_Overflow_Throws() =>
        // Without the check this returns $0.09.
        Assert.ThrowsExactly<OverflowException>(() => C(92_233_720_368_547_759).MultiplyByHundredths(1000));

    [TestMethod]
    public async Task ConcurrentReaders_NeverSeeAHalfFinishedBet()
    {
        // $10 balance and every $10 bet pays $10 back, so a reader must always see $10.
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(C(1000));
        using var done = new CancellationTokenSource();
        var reader = Task.Factory.StartNew(() =>
        {
            var wrong = 0;
            while (!done.IsCancellationRequested)
                if (wallet.GetBalance() != C(1000)) wrong++;
            return wrong;
        }, TaskCreationOptions.LongRunning);

        for (var i = 0; i < 50_000; i++)
            await wallet.PlaceBetAsync(C(1000), _ => C(1000));

        done.Cancel();
        Assert.AreEqual(0, await reader);
    }

    // ---------- helpers ----------

    private static Money C(long cents) => Money.FromCents(cents);

    private static async Task<string> RunSession(string commands, params int[] rolls)
    {
        var (runner, output) = SessionBuilder.Build(commands, new ScriptedRandomSource(rolls));
        await runner.RunAsync();
        return output.ToString().ReplaceLineEndings("\n");
    }

    private static ConsoleRunner NewRunner(TextReader input) => new(
        new WalletCommandHandler(new InMemoryWalletRegistry(), new SlotGame(new SecureRandomSource())),
        input, TextWriter.Null, PlayerId.New());

    private static async Task<(WalletCommandHandler Handler, PlayerId Id, IWallet Wallet)> NewPlayer(long cents, IGame game)
    {
        var registry = new InMemoryWalletRegistry();
        var id = PlayerId.New();
        var wallet = registry.GetOrCreate(id);
        await wallet.DepositAsync(C(cents));
        return (new WalletCommandHandler(registry, game), id, wallet);
    }

    /// <summary>Runs the body on N dedicated threads that are released at the same moment.</summary>
    private static async Task RunTogether(int workers, Func<Task> body)
    {
        using var gate = new Barrier(workers);
        await Task.WhenAll(Enumerable.Range(0, workers).Select(_ => Task.Factory.StartNew(async () =>
        {
            gate.SignalAndWait();
            await body();
        }, TaskCreationOptions.LongRunning).Unwrap()));
    }

    private static void AssertHistoryAddsUp(IWallet wallet, int expectedRows)
    {
        var history = wallet.GetTransactionHistory();
        Assert.AreEqual(expectedRows, history.Count);
        long running = 0;
        for (var i = 0; i < history.Count; i++)
        {
            var row = history[i];
            running += row.Type is OperationType.Deposit or OperationType.BetWin ? row.Amount.Cents : -row.Amount.Cents;
            Assert.AreEqual(i + 1, row.Sequence);
            Assert.AreEqual(running, row.BalanceAfter.Cents, $"row {row.Sequence}");
        }
        Assert.AreEqual(running, wallet.GetBalance().Cents);
    }

    private sealed class FixedGame(GameResult result) : IGame
    {
        public GameResult Play(Money stake) => result;
    }

    private sealed class HeldGame : IGame
    {
        private int _plays;
        public int Plays => Volatile.Read(ref _plays);
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim Release { get; } = new();
        public GameResult Play(Money stake)
        {
            Interlocked.Increment(ref _plays);
            Entered.TrySetResult();
            Release.Wait(5000);
            return new GameResult(Money.Zero, GameOutcome.Loss);
        }
    }

    private sealed class RecordingRandom(params int[] values) : IRandomSource
    {
        private int _next;
        public List<(int, int)> Ranges { get; } = [];
        public int GetInt32(int minInclusive, int maxExclusive)
        {
            Ranges.Add((minInclusive, maxExclusive));
            return values[_next++];
        }
    }

    /// <summary>Blocks and ignores the token, which is what Console.In does.</summary>
    private sealed class BlockingReader(ManualResetEventSlim never) : TextReader
    {
        public override string? ReadLine() { never.Wait(10_000); return null; }
        public override ValueTask<string?> ReadLineAsync(CancellationToken ct) => new(ReadLine());
    }

    /// <summary>Ctrl+C arrives during the read, then the line comes through anyway.</summary>
    private sealed class CancelDuringRead(string line, CancellationTokenSource cts) : TextReader
    {
        private bool _done;
        public override string? ReadLine()
        {
            if (_done) return null;
            _done = true;
            cts.Cancel();
            return line;
        }
        public override ValueTask<string?> ReadLineAsync(CancellationToken ct) => new(ReadLine());
    }
}
