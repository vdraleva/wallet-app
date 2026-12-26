using Wallet.Core.Games;

namespace Wallet.Tests.Helpers;

/// <summary>Returns values from a pre-set queue. Throws if the queue is exhausted.</summary>
public sealed class ScriptedRandomSource : IRandomSource
{
    private readonly Queue<int> _values;

    public ScriptedRandomSource(params int[] values) => _values = new Queue<int>(values);

    public int GetInt32(int minInclusive, int maxExclusive)
    {
        if (_values.Count == 0)
            throw new InvalidOperationException("ScriptedRandomSource ran out of values.");
        return _values.Dequeue();
    }
}
