namespace Wallet.Core.Commands;

public record ParseResult(ParsedCommand? Command, string? Error)
{
    public bool IsOk => Command is not null;

    public static ParseResult Ok(ParsedCommand command) => new(command, null);
    public static ParseResult Fail(string error) => new(null, error);
}
