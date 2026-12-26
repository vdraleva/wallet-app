using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Wallet.Console;
using Wallet.Core.Commands;
using Wallet.Core.Games;
using Wallet.Core.Wallet;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
Console.InputEncoding = System.Text.Encoding.UTF8;
Console.OutputEncoding = System.Text.Encoding.UTF8;

using var cts = new CancellationTokenSource();
ConsoleCancelEventHandler onCancel = (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};
Console.CancelKeyPress += onCancel;

var services = new ServiceCollection()
    .AddSingleton<IRandomSource, SecureRandomSource>()
    .AddSingleton<IGame, SlotGame>()
    .AddSingleton<IWalletRegistry, InMemoryWalletRegistry>()
    .AddSingleton<WalletCommandHandler>()
    .BuildServiceProvider(validateScopes: true);

var handler = services.GetRequiredService<WalletCommandHandler>();
var runner = new ConsoleRunner(handler, Console.In, Console.Out, PlayerId.New());

var exitedByCommand = await runner.RunAsync(cts.Token);
Console.CancelKeyPress -= onCancel; // from here Ctrl+C ends the process as usual

if (exitedByCommand && !Console.IsInputRedirected)
{
    Console.WriteLine("\nPress any key to exit.");
    Console.ReadKey(intercept: true);
}
