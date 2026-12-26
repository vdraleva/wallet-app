using System.Security.Cryptography;

namespace Wallet.Core.Games;

public sealed class SecureRandomSource : IRandomSource
{
    public int GetInt32(int minInclusive, int maxExclusive) =>
        RandomNumberGenerator.GetInt32(minInclusive, maxExclusive);
}
