namespace Wallet.Core.Commands;

public abstract record ParsedCommand;
public record DepositCommand(Money Amount) : ParsedCommand;
public record WithdrawCommand(Money Amount) : ParsedCommand;
public record BetCommand(Money Stake) : ParsedCommand;
public record ExitCommand : ParsedCommand;
