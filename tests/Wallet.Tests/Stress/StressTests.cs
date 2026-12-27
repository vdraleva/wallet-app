using System.Diagnostics;
using Wallet.Core;
using Wallet.Core.Games;
using Wallet.Core.Wallet;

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

        // Verify every player: seed + deposits - withdrawals
        int failures = 0;
        foreach (var id in playerIds)
        {
            var wallet = registry.GetOrCreate(id);
            long expected = seed.Cents
                + (opsPerPlayer / 2 * depositAmount.Cents)
                - (opsPerPlayer / 2 * withdrawAmount.Cents);

            if (wallet.GetBalance().Cents != expected) failures++;
        }

        Assert.AreEqual(0, failures, $"{failures} player(s) had an incorrect balance.");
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

        var sw = Stopwatch.StartNew();
        var tasks = new List<Task>(depositCount + withdrawCount);
        for (int i = 0; i < depositCount; i++) tasks.Add(Task.Run(async () => await wallet.DepositAsync(amount)));
        for (int i = 0; i < withdrawCount; i++) tasks.Add(Task.Run(async () => await wallet.WithdrawAsync(amount)));

        await Task.WhenAll(tasks);
        sw.Stop();

        double opsPerSec = (depositCount + withdrawCount) / sw.Elapsed.TotalSeconds;
        TestContext.WriteLine($"[SingleWallet] 2000 ops in {sw.ElapsedMilliseconds} ms — {opsPerSec:N0} ops/sec");

        Assert.AreEqual(expectedBalance, wallet.GetBalance().Cents, "Balance mismatch after concurrent ops.");

        var transactions = wallet.GetTransactionHistory();
        for (int i = 0; i < transactions.Count; i++)
            Assert.AreEqual(i + 1, transactions[i].Sequence, $"Sequence gap at position {i}.");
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
    // 4. Bet storm — 200 concurrent players each placing 50 bets simultaneously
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
                await wallet.PlaceBetAsync(M("1.00"), stake => game.Play(stake).Win);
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
        }

        Assert.AreEqual(0, failures, $"{failures} integrity violation(s) detected across all players.");
    }
}
