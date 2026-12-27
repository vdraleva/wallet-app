using Wallet.Core.Games;

namespace Wallet.Tests.Helpers;

/// <summary>Repeatable pseudo-random values, so statistical tests give the same result every run.</summary>
public sealed class SeededRandomSource(int seed) : IRandomSource
{
    private readonly Random _random = new(seed);

    public int GetInt32(int minInclusive, int maxExclusive) => _random.Next(minInclusive, maxExclusive);
}
