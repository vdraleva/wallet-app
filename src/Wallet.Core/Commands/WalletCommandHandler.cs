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
            : CommandResult.From($"Deposit failed: {result.Error}");
    }

    private static async Task<CommandResult> HandleWithdrawAsync(
        IWallet wallet, WithdrawCommand cmd, CancellationToken ct)
    {
        var result = await wallet.WithdrawAsync(cmd.Amount, ct);
        return result.Success
            ? CommandResult.From($"Your withdrawal of {cmd.Amount} was successful. Your current balance is: {result.Balance}")
            : CommandResult.From($"Withdrawal failed: {result.Error}");
    }

    private async Task<CommandResult> HandleBetAsync(
        IWallet wallet, BetCommand cmd, CancellationToken ct)
    {
        // Guard before consuming the RNG: the outcome must not be decided
        // before funds are confirmed. This is a fast-path check; SettleBetAsync
        // re-checks atomically under its lock, so there is no TOCTOU risk on
        // correctness — only on the compliance requirement that no spin is wasted.
        if (wallet.GetBalance() < cmd.Stake)
            return CommandResult.From("Insufficient funds to place bet.");

        var gameResult = _game.Play(cmd.Stake);
        var result = await wallet.SettleBetAsync(cmd.Stake, gameResult.Win, ct);

        if (!result.Success)
            return CommandResult.From($"Bet failed: {result.Error}");

        return gameResult.Outcome == GameOutcome.Loss
            ? CommandResult.From($"No luck this time! Your current balance is: {result.Balance}")
            : CommandResult.From($"Congrats - you won {gameResult.Win}! Your current balance is: {result.Balance}");
    }
}
