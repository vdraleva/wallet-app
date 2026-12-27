namespace Wallet.Core.Commands;

public record CommandResult(bool Success, string Message, bool ShouldExit = false)
{
    public static CommandResult Ok(string message) => new(true, message);
    public static CommandResult Fail(string message) => new(false, message);
    public static CommandResult Exit(string message) => new(true, message, ShouldExit: true);
}
