namespace Wallet.Core.Games;

public interface IGame
{
    GameResult Play(Money stake);
}
