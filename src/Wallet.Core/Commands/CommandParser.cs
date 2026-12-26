namespace Wallet.Core.Commands;

public static class CommandParser
{
    private static readonly Money MinBet = Money.FromCents(100);
    private static readonly Money MaxBet = Money.FromCents(1000);

    public static ParseResult Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return ParseResult.Fail("Please enter a command.");

        var parts = raw.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var verb = parts[0].ToLowerInvariant();

        return verb switch
        {
            "exit" => ParseResult.Ok(new ExitCommand()),
            "deposit" => ParseAmount(parts, verb, amount => ParseResult.Ok(new DepositCommand(amount))),
            "withdraw" => ParseAmount(parts, verb, amount => ParseResult.Ok(new WithdrawCommand(amount))),
            "bet" => ParseAmount(parts, verb, amount =>
            {
                if (amount < MinBet || amount > MaxBet)
                    return ParseResult.Fail($"Bet must be between {MinBet} and {MaxBet}.");
                return ParseResult.Ok(new BetCommand(amount));
            }),
            _ => ParseResult.Fail($"Unknown command '{parts[0]}'. Try: deposit, withdraw, bet, exit.")
        };
    }

    private static ParseResult ParseAmount(string[] parts, string verb, Func<Money, ParseResult> next)
    {
        if (parts.Length < 2)
            return ParseResult.Fail($"Usage: {verb} <amount>");

        if (!Money.TryParse(parts[1], out var amount))
            return ParseResult.Fail($"'{parts[1]}' is not a valid positive amount.");

        return next(amount);
    }
}
