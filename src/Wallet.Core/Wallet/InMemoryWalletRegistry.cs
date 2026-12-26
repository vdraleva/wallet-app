using System.Collections.Concurrent;

namespace Wallet.Core.Wallet;

public sealed class InMemoryWalletRegistry : IWalletRegistry
{
    private readonly ConcurrentDictionary<PlayerId, IWallet> _wallets = new();

    public IWallet GetOrCreate(PlayerId playerId) =>
        _wallets.GetOrAdd(playerId, _ => new PlayerWallet());
}
