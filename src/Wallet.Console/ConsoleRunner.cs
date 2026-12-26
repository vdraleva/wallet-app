using Wallet.Core.Commands;
using Wallet.Core.Wallet;

namespace Wallet.Console;

public sealed class ConsoleRunner
{
    private readonly WalletCommandHandler _handler;
    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly PlayerId _playerId;

    public ConsoleRunner(
        WalletCommandHandler handler,
        TextReader input,
        TextWriter output,
        PlayerId playerId)
    {
        _handler = handler;
        _input = input;
        _output = output;
        _playerId = playerId;
    }

    public async Task RunAsync(CancellationToken ct = default)
    {
        while (!ct.IsCancellationRequested)
        {
            await _output.WriteLineAsync("Please submit your action:");

            string? line;
            try
            {
                line = await _input.ReadLineAsync(ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (line is null)
                break;

            var parsed = CommandParser.Parse(line);

            if (!parsed.IsOk)
            {
                await _output.WriteLineAsync(parsed.Error);
                continue;
            }

            var result = await _handler.HandleAsync(_playerId, parsed.Command!, ct);
            await _output.WriteLineAsync(result.Message);

            if (result.ShouldExit)
                break;
        }
    }
}
