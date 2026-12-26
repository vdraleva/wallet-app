# WalletApp

A .NET 9 console application simulating a player wallet for a casino gaming experience.  
Built to be production-shaped: correct under concurrency, testable at every layer, and ready to scale.

---

## Quick start

**Prerequisites:** [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)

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
- Decimal amounts are accepted (`deposit 9.99`).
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

Expected: **80 tests, all green** in under 3 seconds.

### Stress tests only

```bash
dotnet test --filter "TestCategory=Stress"
```

Expected: **5 tests, all green** in under 10 seconds. Each test prints a throughput summary.

### Everything

```bash
dotnet test
```

Expected: **85 tests, all green**.

---

## Test suite overview

| Category | File | What it proves |
|---|---|---|
| Unit | `MoneyTests` | Parsing, arithmetic, rounding, formatting — 14 `[DataRow]` cases |
| Unit | `CommandParserTests` | All valid and invalid inputs — 22 `[DataRow]` cases |
| Unit | `WalletTests` | Deposit, withdraw, bet settlement, ledger invariants |
| Unit | `SlotGameTests` | Tier boundary rolls, win amounts, 1 M-round chi-square + RTP |
| Unit | `WalletRegistryTests` | Same instance per player, concurrent creation |
| Unit | `WalletCommandHandlerTests` | Command routing with Moq fakes |
| Concurrency | `WalletConcurrencyTests` | 100 parallel ops: balance exact, sequence gap-free, never negative |
| E2E | `EndToEndTests` | Full pipeline via `StringReader`/`StringWriter` + scripted RNG |
| **Stress** | `StressTests` | Volume and throughput — see numbers below |

### Stress test results (measured on this machine)

| Test | Scale | Result |
|---|---|---|
| Multi-player isolation | 500 players × 200 ops | **~1,100,000 ops/sec**, all balances correct |
| Single wallet concurrency | 2,000 concurrent ops | **~19,000 ops/sec**, sequence gap-free |
| Registry lookup | 10,000 concurrent calls, 100 players | **~93,000 lookups/sec**, exactly 100 unique wallets |
| Bet storm | 200 players × 50 concurrent bets | **~133,000 bets/sec**, no corruption |
| Sequential throughput | 50,000 ops each | Deposit: **~383k/sec**, Withdraw: **~1.4M/sec**, Bet: **~662k/sec** |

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
│   │   │                         OperationResult, LedgerEntry
│   │   ├── Games/              — IGame, SlotGame, IRandomSource,
│   │   │                         SecureRandomSource, GameResult
│   │   └── Commands/           — CommandParser, WalletCommandHandler,
│   │                             ParsedCommand, ParseResult, CommandResult
│   └── Wallet.Console/         — ConsoleRunner, Program.cs (composition root)
└── tests/Wallet.Tests/
    ├── Unit/
    ├── Concurrency/
    ├── EndToEnd/
    ├── Stress/
    └── Helpers/                — ScriptedRandomSource, SessionBuilder
```

### Component flow

```
Player input
  → ConsoleRunner              reads TextReader, writes TextWriter
      → CommandParser          raw string → typed ParsedCommand
          → WalletCommandHandler   stateless: takes PlayerId + command
              → IWalletRegistry    ConcurrentDictionary<PlayerId, IWallet>
                  → PlayerWallet   owns its own SemaphoreSlim lock
              → IGame / SlotGame   pure function → GameResult
                  → IRandomSource  CSPRNG in production, scripted double in tests
```

---

## Key design decisions

### 1. Per-wallet lock — not a global lock

Each `PlayerWallet` owns a `SemaphoreSlim(1,1)`. Operations on different players run fully in parallel. A global lock would mean Player A's deposit blocks Player B's bet — a scalability cliff at any meaningful load.

The stress test `MultiPlayer_500Players_200OpsEach` proves this: 100,000 operations across 500 isolated wallets, all correct.

### 2. Stateless command handler

`WalletCommandHandler` holds no mutable state. It receives a `PlayerId`, looks up the right wallet from the registry, and applies the command. You can run any number of handler instances simultaneously without changing anything.

**Scaling story:** swap `InMemoryWalletRegistry` for a SQL-backed implementation, and the handler never changes. Add a second service node and the architecture is unchanged — only the registry implementation needs a distributed lock (Redlock).

### 3. SemaphoreSlim over Interlocked/CAS

The critical section covers three things atomically: balance check, balance update, and ledger append. `Interlocked`/CAS only guards a single field — the moment the ledger entry is added alongside the balance, CAS breaks. `SemaphoreSlim` keeps all three atomic and stays correct if the section grows (e.g. an async database write in a future implementation).

### 4. CQS with typed results

Each command (`DepositCommand`, `WithdrawCommand`, `BetCommand`, `ExitCommand`) is a plain record. Each operation returns an `OperationResult` with a success flag, the new balance, an optional win amount, and an optional error message. No exceptions for business failures. The result can grow without changing any caller.

### 5. Money as a value type in cents

`Money` is a `readonly record struct` backed by `long` cents.
- No `float` or `double` on the hot path — no floating-point drift.
- `checked` arithmetic — overflow throws instead of wrapping silently.
- Parsing rejects: negative values, zero, more than two decimal places.
- Rounding (for multiplier calculations) is half-up at the cent boundary.

### 6. Cryptographically secure RNG

`IRandomSource` is backed by `RandomNumberGenerator.GetInt32`, which uses rejection sampling and is unpredictable. `System.Random` and `Random.Shared` are not acceptable for game outcomes: `Random` is not thread-safe and `Random.Shared`, while thread-safe, uses a weak predictable PRNG.

Regulatory context: Ontario's AGCO requires software RNGs that exclusively determine outcomes to be cryptographically strong, with outcomes independent of wager amount and not adjusted based on payout history. This design follows those principles. No GLI certification is claimed.

The `IRandomSource` interface allows tests to inject a `ScriptedRandomSource` with pre-set return values, making the game fully deterministic in tests.

### 7. Append-only ledger with sequence numbers

Every wallet operation appends a `LedgerEntry` (type, amount, balance after, sequence, timestamp) inside the same lock that updates the balance. Two invariants are provable in tests and enforced by the concurrency test:

- `balance == ledger.Sum(signed amounts)`
- sequence is `1, 2, 3 … N` with no gaps

This mirrors the transactional outbox pattern used in production distributed systems: a per-hop sequence that lets you reconstruct the full timeline of a wallet from a log.

### 8. Validate money at every boundary

The parser, the `Money` type, and the wallet each independently reject invalid amounts. Defence in depth: no single missing check can allow a negative or zero amount through.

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

The `SlotGameTests.Statistical_TierDistribution_ChiSquare` test runs 1,000,000 rounds and asserts:
- Chi-square on the three tiers is below the critical value at p < 0.001 (df = 2, critical = 13.816)
- RTP is within ±1 point of the theoretical 100.25%

---

## What I would add next (and why I left it out)

| Item | Reason left out | What I'd add |
|---|---|---|
| **Persistence** | Console app — in-memory by design | SQL row per player, `IWallet` swapped for a DB-backed impl |
| **Idempotency keys** | Console stdin is never retried | Per-command key on HTTP endpoints; safe to replay |
| **Transactional outbox** | No downstream services | Outbox table in the same DB transaction; reliable publish to bonusing/analytics |
| **Distributed lock** | Single process | Redlock via Redis when running on multiple pods |
| **Metrics / OpenTelemetry** | No scrape target | Counters for bets, win tiers, RTP; latency histograms |
| **RTP configuration** | Spec is fixed | Load tier weights from config; tune RTP without a code change |

---

## Notes on the sample transcript

The sample transcript in the brief contains an arithmetic inconsistency: a `bet 10` loss from `$42.25` shows `$44.15` instead of `$32.25`. The subsequent `withdraw 44.00` leaving `$0.15` only works from the incorrect `$44.15`. The transcript appears to have been produced with edited numbers.

This implementation follows the stated formula (`new balance = old balance − stake + win`) exactly. The E2E tests use a self-consistent scripted session that you can verify by inspection.

Output uses two decimal places consistently (`$5.00`, not `$5`).
