# WalletApp

A .NET 9 console application simulating a player wallet for a casino gaming experience.  
Built to be production-shaped: correct under concurrency, testable at every layer, and clear about what running on several servers would need.

---

## Quick start

**Prerequisites:** [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)

The project targets .NET 9, the SDK it was developed and tested with. .NET 9 left support in November 2026, so a production service should move to .NET 10 (LTS). `RollForward` is set so it can also start on a newer .NET runtime.

```bash
# Build
dotnet build

# Run the app
dotnet run --project src/Wallet.Console
```

---

## Using the app

After launch you will see `Please, submit action:` on each line. Type any command and press Enter.

| Command | Example | Effect |
|---|---|---|
| `deposit <amount>` | `deposit 10` | Add funds to your balance |
| `withdraw <amount>` | `withdraw 5.50` | Remove funds from your balance |
| `bet <amount>` | `bet 5` | Play one slot round ($1.00–$10.00) |
| `exit` | `exit` | End the session |

- Amounts are always **positive numbers** (`withdraw 5`, not `-5`).
- Up to two decimals are accepted (`deposit 9.99`).
- A deposit may not take the balance above $1,000,000,000. Wins are always paid.
- A refused deposit, withdrawal or bet leaves the balance unchanged.
- Press `Ctrl+C` to quit at any time.

**Example session:**

```
Please, submit action:
deposit 100
Your deposit of $100.00 was successful. Your current balance is: $100.00

Please, submit action:
bet 10
No luck this time! Your current balance is: $90.00

Please, submit action:
bet 10
Congrats - you won $9.80! Your current balance is: $89.80

Please, submit action:
bet 5
Congrats - you won $34.05! Your current balance is: $118.85

Please, submit action:
withdraw 50
Your withdrawal of $50.00 was successful. Your current balance is: $68.85

Please, submit action:
exit
Thank you for playing! Hope to see you again soon.
```

---

## Running the tests

### All tests except stress

```bash
dotnet test --filter "TestCategory!=Stress"
```

Expected: **111 tests, all green** in a few seconds.

### Stress tests only

```bash
dotnet test --filter "TestCategory=Stress"
```

Expected: **4 tests, all green** in under 10 seconds.

### Everything

```bash
dotnet test
```

Expected: **115 tests, all green**.

---

## Test suite overview

| Category | File | What it proves |
|---|---|---|
| Unit | `MoneyTests` | Parsing, arithmetic, rounding, formatting |
| Unit | `CommandParserTests` | Valid and invalid input for each command |
| Unit | `WalletTests` | Deposit, withdraw, bet settlement, transaction history invariants |
| Unit | `SlotGameTests` | Tier boundary rolls, win amounts, 1 M-round chi-square + RTP |
| Unit | `WalletRegistryTests` | Same instance per player, concurrent creation |
| Unit | `WalletCommandHandlerTests` | Command routing with Moq fakes |
| Concurrency | `WalletConcurrencyTests` | 100 parallel ops: balance exact, sequence gap-free |
| Acceptance | `AcceptanceTests` | The brief's sample session, atomic bets, overspending under contention, limits, large amounts, cancellation |
| E2E | `EndToEndTests` | Full pipeline via `StringReader`/`StringWriter` + scripted RNG |
| **Stress** | `StressTests` | Correct balances and history at higher volume |

---

## Architecture

### Project layout

```
WalletApp/
├── src/
│   ├── Wallet.Core/            — all logic, zero I/O
│   │   ├── Money.cs
│   │   ├── Wallet/             — IWallet, PlayerWallet, IWalletRegistry,
│   │   │                         InMemoryWalletRegistry, PlayerId,
│   │   │                         OperationResult, TransactionEntry
│   │   ├── Games/              — IGame, SlotGame, IRandomSource,
│   │   │                         SecureRandomSource, GameResult
│   │   └── Commands/           — CommandParser, WalletCommandHandler,
│   │                             ParsedCommand, ParseResult, CommandResult
│   └── Wallet.Console/         — ConsoleRunner, Program.cs (composition root)
└── tests/Wallet.Tests/
    ├── Unit/
    ├── Acceptance/
    ├── Concurrency/
    ├── EndToEnd/
    ├── Stress/
    └── Helpers/                — ScriptedRandomSource, SeededRandomSource, SessionBuilder
```

### Component flow

```mermaid
flowchart TD
    subgraph Console["Wallet.Console"]
        Runner["ConsoleRunner<br/>reads input, prints replies"]
    end

    subgraph Core["Wallet.Core"]
        Parser["CommandParser<br/>text to typed command"]
        Handler["WalletCommandHandler<br/>checks the bet limits"]
        Registry["InMemoryWalletRegistry<br/>one wallet per player"]
        Wallet["PlayerWallet<br/>balance, history, lock"]
        Game["SlotGame<br/>decides win or loss"]
        Random["SecureRandomSource<br/>random numbers"]
    end

    Runner -->|"(1) parse"| Parser
    Runner -->|"(2) handle"| Handler
    Handler -->|"(3) find the wallet"| Registry
    Handler -->|"(4) deposit, withdraw, bet"| Wallet
    Wallet -.->|"(5) spin, inside the lock"| Game
    Game --> Random
```

The registry, wallet, game and random source sit behind interfaces, so tests can replace them. The dotted arrow is a function the handler passes in: the wallet runs the spin without knowing the game.

---

## Key design decisions

### 1. Per-wallet lock — not a global lock

Each `PlayerWallet` owns a `SemaphoreSlim(1,1)`. Operations on different players run fully in parallel. A global lock would mean Player A's deposit blocks Player B's bet — a scalability cliff at any meaningful load.

The stress test `MultiPlayer_500Players_200OpsEach_AllBalancesCorrect` checks isolation: 100,000 operations across 500 wallets, with every balance correct. It does not measure lock granularity; that follows from the lock being an instance field.

### 2. Stateless command handler

`WalletCommandHandler` holds no mutable state. It receives a `PlayerId`, looks up the right wallet from the registry, and applies the command. You can run any number of handler instances simultaneously without changing anything.

**Running on several servers** needs more than a new registry. The lock lives inside `PlayerWallet`, so it only protects one process. A database-backed version would:

- make the registry lookup asynchronous, which changes `IWalletRegistry` and one line of the handler;
- move the guard into the database: a transaction that updates the balance with a version check and inserts the history rows;
- draw the spin and store its outcome so that a retry reuses it and never draws again.

### 3. A bet is one atomic step

`PlaceBetAsync` checks the funds, draws the spin and settles it while holding the wallet's lock. So a spin is drawn only when the stake is covered, and a drawn spin is always settled. The new balance and both history rows are published together, so a reader never sees the stake taken without the win. The game is a short, CPU-only call, so holding a per-player lock around it costs little.

`SemaphoreSlim` was chosen over `lock` because it can be awaited: waiting callers do not block a thread, and the section could later contain an async database write. A compare-and-swap on one immutable state object would also work, but could draw a spin and then have to retry.

### 4. CQS with typed results

Each command (`DepositCommand`, `WithdrawCommand`, `BetCommand`, `ExitCommand`) is a plain record. Each operation returns an `OperationResult` with a success flag, the new balance, an optional win amount, and an optional error message. No exceptions for business failures. The result can grow without changing any caller.

### 5. Money as a value type in cents

`Money` is a `readonly record struct` backed by `long` cents.
- No `float` or `double` on the hot path — no floating-point drift.
- `checked` arithmetic — overflow throws instead of wrapping silently. Amounts too large to represent are refused when parsed.
- Parsing rejects: negative values, zero, more than two decimal places.
- Rounding (for multiplier calculations) is half-up at the cent boundary.

### 6. Cryptographically secure RNG

`IRandomSource` is backed by `RandomNumberGenerator.GetInt32`, which uses rejection sampling and is unpredictable. `System.Random` and `Random.Shared` are not acceptable for game outcomes: `Random` is not thread-safe and `Random.Shared`, while thread-safe, uses a weak predictable PRNG.

The `IRandomSource` interface allows tests to inject a `ScriptedRandomSource` with pre-set return values, making the game fully deterministic in tests.

### 7. Append-only transaction history with sequence numbers

Every wallet operation appends a `TransactionEntry` (type, amount, balance after, sequence, timestamp) inside the same lock that updates the balance. Two invariants are checked by tests, including under concurrent load:

- `balance == transactionHistory.Sum(signed amounts)`
- sequence is `1, 2, 3 … N` with no gaps

This is an append-only ledger: rows are only ever added, so the balance can be rebuilt and checked at any point. It lives in memory and is lost when the app closes.

### 8. Validate at more than one boundary

- The parser rejects malformed, zero, negative and too-large amounts, with a helpful message.
- `Money` cannot hold a negative value.
- The wallet refuses zero amounts and overspending.
- The handler enforces the game's $1–$10 limits (defined on `SlotGame`), so a caller that skips the parser cannot bypass them.

---

## Game math (PAR sheet)

| Tier | Roll range | Probability | Multiplier range | Mean multiplier |
|---|---|---|---|---|
| Loss | 0–49 | 50% | 0 | 0 |
| Low win | 50–89 | 40% | 0.01×–2.00× | ~1.005× |
| High win | 90–99 | 10% | 2.01×–10.00× | ~6.005× |

**Balance formula:** `new balance = old balance − stake + win`  
Win is the **total payout** (stake × multiplier), not just the profit. A "low win" can pay less than the stake.

**Theoretical RTP:** 0.4 × 1.005 + 0.1 × 6.005 ≈ **100.25%**  
The player has a slight theoretical edge. This follows the specification literally; real operators would tune below 100%.

The `SlotGameTests.Statistical_TierDistribution_ChiSquare` test runs 1,000,000 rounds with a fixed seed and asserts:
- Chi-square on the three tiers is below the critical value at p < 0.001 (df = 2, critical = 13.816)
- RTP is within ±1 point of the theoretical 100.25%

---

## What I would add next (and why I left it out)

| Item | Reason left out | What I'd add |
|---|---|---|
| **Persistence** | Console app — in-memory by design | SQL balance and history tables, updated in one transaction |
| **Idempotency keys** | Console stdin is never retried | Per-command key on HTTP endpoints; safe to replay |
| **Transactional outbox** | No downstream services | Outbox table in the same DB transaction; reliable publish to bonusing/analytics |
| **Multi-server safety** | Single process | Version check on the balance row, inside the database transaction |
| **Metrics / OpenTelemetry** | No scrape target | Counters for bets, win tiers, RTP; latency histograms |
| **RTP configuration** | Spec is fixed | Load tier weights from config; tune RTP without a code change |

---

## Notes on the sample transcript

This implementation follows the stated formula (`new balance = old balance − stake + win`) exactly. `AcceptanceTests.Session_ReplaysThePdfSample` replays the sample session with scripted spins and checks the whole output.

Output uses two decimal places consistently (`$5.00`, not `$5`) — the sample transcript mixes formats; this implementation is uniform.
