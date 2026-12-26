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

    /// <summary>Returns true if the player typed exit, false on Ctrl+C or end of input.</summary>
    public async Task<bool> RunAsync(CancellationToken ct = default)
    {
        while (!ct.IsCancellationRequested)
        {
            await _output.WriteLineAsync("Please, submit action:");

            string? line;
            try
            {
                // Console.In ignores cancellation tokens, so read on a worker thread
                // and let the token end the wait instead.
                line = await Task.Run(_input.ReadLine, CancellationToken.None).WaitAsync(ct);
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
                await _output.WriteLineAsync();
                continue;
            }

            CommandResult result;
            try
            {
                result = await _handler.HandleAsync(_playerId, parsed.Command!, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }

            await _output.WriteLineAsync(result.Message);

            if (result.ShouldExit)
                return true;

            await _output.WriteLineAsync();
        }

        return false;
    }
}
