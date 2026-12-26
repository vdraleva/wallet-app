using System.Diagnostics;
using Wallet.Core;
using Wallet.Core.Games;
using Wallet.Core.Wallet;
using Wallet.Tests.Helpers;

namespace Wallet.Tests.Stress;

/// <summary>
/// Stress tests — run separately from the main suite:
///   dotnet test --filter "TestCategory=Stress"
///
/// They push volume and measure throughput. Each test prints a summary line
/// to TestContext so the numbers appear in the test output.
/// </summary>
[TestClass]
[TestCategory("Stress")]
public class StressTests
{
    public TestContext TestContext { get; set; } = null!;

    private static Money M(string v) { Money.TryParse(v, out var m); return m; }

    // -------------------------------------------------------------------------
    // 1. Multi-player isolation under load
    //    500 players, each doing 200 mixed operations in parallel.
    //    Every player's final balance must equal their expected value.
    //    No player must ever go below $0.
    // -------------------------------------------------------------------------
    [TestMethod]
    public async Task MultiPlayer_500Players_200OpsEach_AllBalancesCorrect()
    {
        const int playerCount = 500;
        const int opsPerPlayer = 200; // 100 deposits + 100 withdrawals each
        var depositAmount = M("1.00");
        var withdrawAmount = M("1.00");
        var seed = M("100.00");

        var registry = new InMemoryWalletRegistry();
        var playerIds = Enumerable.Range(0, playerCount).Select(_ => PlayerId.New()).ToList();

        // Seed all wallets first
        foreach (var id in playerIds)
            await registry.GetOrCreate(id).DepositAsync(seed);

        var sw = Stopwatch.StartNew();

        var playerTasks = playerIds.Select(id => Task.Run(async () =>
        {
            var wallet = registry.GetOrCreate(id);
            var tasks = new List<Task>();

            for (int i = 0; i < opsPerPlayer / 2; i++)
                tasks.Add(wallet.DepositAsync(depositAmount));

            for (int i = 0; i < opsPerPlayer / 2; i++)
                tasks.Add(wallet.WithdrawAsync(withdrawAmount));

            await Task.WhenAll(tasks);
        }));

        await Task.WhenAll(playerTasks);
        sw.Stop();

        long totalOps = (long)playerCount * opsPerPlayer;
        double opsPerSec = totalOps / sw.Elapsed.TotalSeconds;

        TestContext.WriteLine($"[MultiPlayer] {playerCount} players × {opsPerPlayer} ops = {totalOps:N0} ops " +
                              $"in {sw.ElapsedMilliseconds} ms — {opsPerSec:N0} ops/sec");

        // Verify every player: seed + deposits - withdrawals, no negative entries
        int failures = 0;
        foreach (var id in playerIds)
        {
            var wallet = registry.GetOrCreate(id);
            long expected = seed.Cents
                + (opsPerPlayer / 2 * depositAmount.Cents)
                - (opsPerPlayer / 2 * withdrawAmount.Cents);

            if (wallet.GetBalance().Cents != expected) failures++;

            foreach (var entry in wallet.GetTransactionHistory())
                if (entry.BalanceAfter < Money.Zero) failures++;
        }

        Assert.AreEqual(0, failures, $"{failures} player(s) had incorrect balance or went negative.");
    }

    // -------------------------------------------------------------------------
    // 2. Single wallet — 2000 concurrent operations
    //    Proves the per-wallet lock holds at high concurrency.
    //    Reports throughput and verifies sequence integrity.
    // -------------------------------------------------------------------------
    [TestMethod]
    public async Task SingleWallet_2000ConcurrentOps_CorrectAndSequential()
    {
        const int depositCount = 1000;
        const int withdrawCount = 1000;
        var amount = M("1.00");
        var seed = M("1000.00");

        var wallet = new PlayerWallet();
        await wallet.DepositAsync(seed);

        long expectedBalance = seed.Cents
            + depositCount * amount.Cents
            - withdrawCount * amount.Cents;

        var tasks = new List<Task>(depositCount + withdrawCount);
        for (int i = 0; i < depositCount; i++) tasks.Add(Task.Run(async () => await wallet.DepositAsync(amount)));
        for (int i = 0; i < withdrawCount; i++) tasks.Add(Task.Run(async () => await wallet.WithdrawAsync(amount)));

        var sw = Stopwatch.StartNew();
        await Task.WhenAll(tasks);
        sw.Stop();

        double opsPerSec = (depositCount + withdrawCount) / sw.Elapsed.TotalSeconds;
        TestContext.WriteLine($"[SingleWallet] 2000 ops in {sw.ElapsedMilliseconds} ms — {opsPerSec:N0} ops/sec");

        Assert.AreEqual(expectedBalance, wallet.GetBalance().Cents, "Balance mismatch after concurrent ops.");

        var transactions = wallet.GetTransactionHistory();
        for (int i = 0; i < transactions.Count; i++)
            Assert.AreEqual(i + 1, transactions[i].Sequence, $"Sequence gap at position {i}.");

        foreach (var entry in transactions)
            Assert.IsTrue(entry.BalanceAfter >= Money.Zero, $"Balance went negative at sequence {entry.Sequence}.");
    }

    // -------------------------------------------------------------------------
    // 3. Registry — 10 000 concurrent GetOrCreate calls across 100 players
    //    Proves ConcurrentDictionary never creates duplicate wallets.
    // -------------------------------------------------------------------------
    [TestMethod]
    public async Task Registry_10000ConcurrentLookups_ExactlyNUniqueWallets()
    {
        const int uniquePlayers = 100;
        const int totalLookups = 10_000;

        var registry = new InMemoryWalletRegistry();
        var ids = Enumerable.Range(0, uniquePlayers).Select(_ => PlayerId.New()).ToArray();
        var seen = new System.Collections.Concurrent.ConcurrentDictionary<IWallet, byte>();

        var sw = Stopwatch.StartNew();

        var tasks = Enumerable.Range(0, totalLookups).Select(i => Task.Run(() =>
        {
            var wallet = registry.GetOrCreate(ids[i % uniquePlayers]);
            seen.TryAdd(wallet, 0);
        }));

        await Task.WhenAll(tasks);
        sw.Stop();

        double lookupsPerSec = totalLookups / sw.Elapsed.TotalSeconds;
        TestContext.WriteLine($"[Registry] {totalLookups:N0} lookups / {uniquePlayers} players " +
                              $"in {sw.ElapsedMilliseconds} ms — {lookupsPerSec:N0} lookups/sec");

        Assert.AreEqual(uniquePlayers, seen.Count,
            $"Expected {uniquePlayers} unique wallet instances, got {seen.Count}.");
    }

    // -------------------------------------------------------------------------
    // 4. Throughput baseline — sequential ops on one wallet
    //    Measures raw single-threaded throughput of the wallet.
    //    Numbers are printed to TestContext for the README benchmark section.
    // -------------------------------------------------------------------------
    [TestMethod]
    public async Task Throughput_SequentialOps_MeasuredOpsPerSec()
    {
        const int rounds = 50_000;
        var wallet = new PlayerWallet();
        await wallet.DepositAsync(M("99999.99")); // large seed

        // Deposit throughput
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < rounds; i++) await wallet.DepositAsync(M("0.01"));
        sw.Stop();
        double depositOpsPerSec = rounds / sw.Elapsed.TotalSeconds;

        // Withdraw throughput
        sw.Restart();
        for (int i = 0; i < rounds; i++) await wallet.WithdrawAsync(M("0.01"));
        sw.Stop();
        double withdrawOpsPerSec = rounds / sw.Elapsed.TotalSeconds;

        // Bet throughput (always win so balance stays positive)
        var game = new SlotGame(new ScriptedRandomSource(
            Enumerable.Range(0, rounds * 2).SelectMany(_ => new[] { 50, 200 }).ToArray()));

        sw.Restart();
        for (int i = 0; i < rounds; i++)
        {
            var result = game.Play(M("0.01"));
            await wallet.SettleBetAsync(M("0.01"), result.Win);
        }
        sw.Stop();
        double betOpsPerSec = rounds / sw.Elapsed.TotalSeconds;

        TestContext.WriteLine($"[Throughput] {rounds:N0} sequential ops each:");
        TestContext.WriteLine($"  Deposit : {depositOpsPerSec:N0} ops/sec");
        TestContext.WriteLine($"  Withdraw: {withdrawOpsPerSec:N0} ops/sec");
        TestContext.WriteLine($"  Bet     : {betOpsPerSec:N0} ops/sec");

        // Just prove it ran — the numbers are for reference only
        Assert.IsTrue(depositOpsPerSec > 1000, "Deposit throughput unexpectedly low.");
        Assert.IsTrue(withdrawOpsPerSec > 1000, "Withdraw throughput unexpectedly low.");
        Assert.IsTrue(betOpsPerSec > 1000, "Bet throughput unexpectedly low.");
    }

    // -------------------------------------------------------------------------
    // 5. Bet storm — 200 concurrent players each placing 50 bets simultaneously
    //    Uses the real SecureRandomSource. Proves the game + wallet hold up
    //    under concurrent bet traffic from many players at once.
    // -------------------------------------------------------------------------
    [TestMethod]
    public async Task BetStorm_200Players_50BetsEach_NoCorruption()
    {
        const int playerCount = 200;
        const int betsPerPlayer = 50;

        var registry = new InMemoryWalletRegistry();
        var game = new SlotGame(new SecureRandomSource());
        var ids = Enumerable.Range(0, playerCount).Select(_ => PlayerId.New()).ToList();

        foreach (var id in ids)
            await registry.GetOrCreate(id).DepositAsync(M("100.00"));

        var sw = Stopwatch.StartNew();

        var playerTasks = ids.Select(id => Task.Run(async () =>
        {
            var wallet = registry.GetOrCreate(id);
            var bets = Enumerable.Range(0, betsPerPlayer).Select(_ => Task.Run(async () =>
            {
                var result = game.Play(M("1.00"));
                await wallet.SettleBetAsync(M("1.00"), result.Win);
            }));
            await Task.WhenAll(bets);
        }));

        await Task.WhenAll(playerTasks);
        sw.Stop();

        long totalBets = (long)playerCount * betsPerPlayer;
        double betsPerSec = totalBets / sw.Elapsed.TotalSeconds;

        TestContext.WriteLine($"[BetStorm] {playerCount} players × {betsPerPlayer} bets = " +
                              $"{totalBets:N0} bets in {sw.ElapsedMilliseconds} ms — {betsPerSec:N0} bets/sec");

        int failures = 0;
        foreach (var id in ids)
        {
            var wallet = registry.GetOrCreate(id);
            var transactions = wallet.GetTransactionHistory();

            for (int i = 0; i < transactions.Count; i++)
                if (transactions[i].Sequence != i + 1) failures++;

            foreach (var entry in transactions)
                if (entry.BalanceAfter < Money.Zero) failures++;
        }

        Assert.AreEqual(0, failures, $"{failures} integrity violation(s) detected across all players.");
    }
}
