namespace Wallet.Core.Wallet;

public interface IWalletRegistry
{
    IWallet GetOrCreate(PlayerId playerId);
}
