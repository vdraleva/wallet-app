using Wallet.Core.Games;
using Wallet.Core.Wallet;

namespace Wallet.Core.Commands;

public sealed class WalletCommandHandler
{
    private readonly IWalletRegistry _registry;
    private readonly IGame _game;

    public WalletCommandHandler(IWalletRegistry registry, IGame game)
    {
        _registry = registry;
        _game = game;
    }

    public async Task<CommandResult> HandleAsync(
        PlayerId playerId,
        ParsedCommand command,
        CancellationToken ct = default)
    {
        var wallet = _registry.GetOrCreate(playerId);

        return command switch
        {
            DepositCommand cmd => await HandleDepositAsync(wallet, cmd, ct),
            WithdrawCommand cmd => await HandleWithdrawAsync(wallet, cmd, ct),
            BetCommand cmd => await HandleBetAsync(wallet, cmd, ct),
            ExitCommand => CommandResult.Exit("Thank you for playing! Hope to see you again soon."),
            _ => CommandResult.From("Unknown command.")
        };
    }

    private static async Task<CommandResult> HandleDepositAsync(
        IWallet wallet, DepositCommand cmd, CancellationToken ct)
    {
        var result = await wallet.DepositAsync(cmd.Amount, ct);
        return result.Success
            ? CommandResult.From($"Your deposit of {cmd.Amount} was successful. Your current balance is: {result.Balance}")
            : Refused("Deposit", result);
    }

    private static async Task<CommandResult> HandleWithdrawAsync(
        IWallet wallet, WithdrawCommand cmd, CancellationToken ct)
    {
        var result = await wallet.WithdrawAsync(cmd.Amount, ct);
        return result.Success
            ? CommandResult.From($"Your withdrawal of {cmd.Amount} was successful. Your current balance is: {result.Balance}")
            : Refused("Withdrawal", result);
    }

    private async Task<CommandResult> HandleBetAsync(
        IWallet wallet, BetCommand cmd, CancellationToken ct)
    {
        // Checked here as well as in the parser, so callers that skip the parser
        // cannot bypass the game's limits.
        if (cmd.Stake < SlotGame.MinBet || cmd.Stake > SlotGame.MaxBet)
            return CommandResult.From($"Bet must be between {SlotGame.MinBet} and {SlotGame.MaxBet}.");

        // The wallet runs the spin under its own lock, so a spin is drawn only
        // when the stake is covered and is never thrown away.
        var outcome = GameOutcome.Loss;
        var result = await wallet.PlaceBetAsync(cmd.Stake, stake =>
        {
            var spin = _game.Play(stake);
            outcome = spin.Outcome;
            return spin.Win;
        }, ct);

        if (!result.Success)
            return Refused("Bet", result);

        return outcome == GameOutcome.Loss
            ? CommandResult.From($"No luck this time! Your current balance is: {result.Balance}")
            : CommandResult.From($"Congrats - you won {result.WinAmount}! Your current balance is: {result.Balance}");
    }

    private static CommandResult Refused(string operation, OperationResult result) =>
        CommandResult.From($"{operation} failed: {result.Error} Your current balance is: {result.Balance}");
}
