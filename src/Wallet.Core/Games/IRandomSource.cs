namespace Wallet.Core.Games;

public interface IRandomSource
{
    /// <summary>Returns a random int in [minInclusive, maxExclusive).</summary>
    int GetInt32(int minInclusive, int maxExclusive);
}
