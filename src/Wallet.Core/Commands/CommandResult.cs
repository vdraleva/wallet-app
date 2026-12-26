namespace Wallet.Core.Commands;

public record CommandResult(string Message, bool ShouldExit = false)
{
    public static CommandResult From(string message) => new(message);
    public static CommandResult Exit(string message) => new(message, true);
}
