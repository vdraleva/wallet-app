using Wallet.Console;
using Wallet.Core.Commands;
using Wallet.Core.Games;
using Wallet.Core.Wallet;

namespace Wallet.Tests.Helpers;

public static class SessionBuilder
{
    public static (ConsoleRunner Runner, StringWriter Output) Build(
        string commands,
        IRandomSource rng)
    {
        var registry = new InMemoryWalletRegistry();
        var game = new SlotGame(rng);
        var handler = new WalletCommandHandler(registry, game);
        var input = new StringReader(commands);
        var output = new StringWriter();
        var runner = new ConsoleRunner(handler, input, output, PlayerId.New());
        return (runner, output);
    }
}
