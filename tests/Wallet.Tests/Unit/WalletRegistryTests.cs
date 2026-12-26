using Wallet.Core.Wallet;

namespace Wallet.Tests.Unit;

[TestClass]
public class WalletRegistryTests
{
    [TestMethod]
    public void GetOrCreate_SamePlayerId_ReturnsSameInstance()
    {
        var registry = new InMemoryWalletRegistry();
        var id = PlayerId.New();
        var first = registry.GetOrCreate(id);
        var second = registry.GetOrCreate(id);
        Assert.AreSame(first, second);
    }

    [TestMethod]
    public void GetOrCreate_DifferentPlayerIds_ReturnsDifferentInstances()
    {
        var registry = new InMemoryWalletRegistry();
        var a = registry.GetOrCreate(PlayerId.New());
        var b = registry.GetOrCreate(PlayerId.New());
        Assert.AreNotSame(a, b);
    }

    [TestMethod]
    public void GetOrCreate_ConcurrentCallsSameId_ReturnsSameInstance()
    {
        var registry = new InMemoryWalletRegistry();
        var id = PlayerId.New();
        IWallet? captured = null;
        var allSame = true;

        var tasks = Enumerable.Range(0, 50).Select(_ => Task.Run(() =>
        {
            var w = registry.GetOrCreate(id);
            if (captured is null)
                Interlocked.CompareExchange(ref captured, w, null);
            else if (!ReferenceEquals(captured, w))
                allSame = false;
        })).ToArray();

        Task.WaitAll(tasks);
        Assert.IsTrue(allSame, "Concurrent GetOrCreate returned different wallet instances for the same PlayerId.");
    }
}
