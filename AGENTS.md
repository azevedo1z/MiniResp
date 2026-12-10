# AGENTS.md

This file provides guidance to coding agents (Claude Code, Codex, Copilot) when working with code in this repository.

## What this is

MiniResp is an in-process RESP2 server for .NET tests: a test double that answers the way Redis 8.12.0 does, byte for byte, for the commands it implements. Two NuGet packages ship from `src/`: `MiniResp` (BCL only, no package dependencies; keep it that way) and `MiniResp.StackExchangeRedis` (in-memory `Tunnel` for StackExchange.Redis).

## Commands

    dotnet build
    dotnet test --project tests/MiniResp.Tests
    dotnet test --project tests/MiniResp.Conformance
    dotnet run -c Release --project benchmarks/MiniResp.Benchmarks -- --filter '*' --inProcess --memory

- Tests use xunit.v3 on Microsoft.Testing.Platform (`global.json`), so `dotnet test` needs `--project` and the xunit v3 filters, not `--filter`:

      dotnet test --project tests/MiniResp.Tests -f net11.0 --filter-method "*Counters_start_at_zero*"
      dotnet test --project tests/MiniResp.Tests -f net11.0 --filter-class "*CounterCommandsTests"

- Test projects target `net10.0;net11.0`; the libraries target `net10.0`. Without `-f`, both frameworks run. On a machine with only the .NET 11 runtime, pass `-f net11.0`. CI runs both.
- Conformance tests start `redis:8.12.0-alpine` through Testcontainers and need Docker. Unit tests do not.
- There is no separate lint step: `TreatWarningsAsErrors`, `EnforceCodeStyleInBuild` and `AnalysisLevel=latest-recommended` make the build the linter, including formatting (IDE0055) and the naming rules in `.editorconfig`.
- Package versions are central, in `Directory.Packages.props`.
- A `v*` tag triggers `release.yml`, which takes the version from the tag, packs both packages and pushes to NuGet.

## Architecture

Request flow, all inside `src/MiniResp`:

    TcpAcceptor / InMemoryDuplexStream   (Transport: both yield an IDuplexPipe)
      -> ConnectionHandler.RunAsync      (one task per connection, reads the pipe)
      -> RequestParser.ParseNext         (fills the connection's reused CommandArguments)
      -> Engine.Execute                  (takes the lock, refreshes the clock, logs, dispatches)
      -> CommandTable -> CommandDefinition.Handler(CommandContext)
      -> Database / ReplyWriter          (handler mutates state and writes the reply to the pipe)

Things that span files:

- **One lock.** `Engine` owns a single `Lock` over all 16 databases. Command handlers, `Database` and `Connection` state are never synchronized on their own; they assume the engine lock is held. `StateAccessor` (behind the public accessors in `MiniRespServer.Accessors.cs`) enters the same lock through `Engine.EnterAccessorScope`, which is why accessors obey the same expiry and `WATCH` rules as commands.
- **Time.** `Clock.Now` is Unix milliseconds, refreshed from the injected `TimeProvider` once per command or accessor call, never read mid-command. Expiry is lazy: `Database.FindLive` removes an expired entry when touched and notifies watchers. There is no background sweep, and nothing may depend on wall-clock time.
- **Command registration.** Each `Commands/*Commands.cs` class exposes `Definitions` (and optionally `Groups`), and `CommandTable` concatenates them into frozen dictionaries; a new class must be added there. A `CommandDefinition` takes the lower-case name as Redis prints it in errors, a Redis-style arity (counts the command name; negative means "at least"), the handler and `CommandFlags`. Subcommands of a `CommandGroup` (`CLIENT`, `CONFIG`, ...) are named `container|sub`.
- **Dispatch order** in `Engine.Dispatch`: lookup, arity, subscribed-context check, `MULTI` queueing, handler. Rejections inside `MULTI` mark the transaction rejected. `EXEC` replays queued commands through `Engine.ExecuteQueued`, already under the lock.
- **Unknown commands** get the Redis error and are recorded in `server.UnknownCommands`.
- **Bytes, not strings.** Keys, values and fields are `byte[]` / `ReadOnlySpan<byte>` end to end; dictionaries use `ByteStringComparer` with span alternate lookups; replies and error texts are `u8` literals. Stored values are `byte[]` (string) or `HashValue`.
- **Hot path allocates nothing.** `EngineAllocationTests` asserts zero allocated bytes for `PING`, `GET`, `TTL` and `EXPIRE`. `CommandContext`, `CommandArguments` and `ReplyWriter` are reused per connection for this reason; do not introduce per-command allocations (boxing, LINQ, string conversion) on that path.
- **Fidelity helpers.** `Text/LongDouble.cs` emulates the x86-64 80-bit `long double` so `INCRBYFLOAT`/`HINCRBYFLOAT` match Redis digit for digit; `Protocol/CanonicalInteger.cs` accepts only the integer forms Redis does.
- **Server faults surface.** A connection task that fails with an unexpected exception rethrows from `MiniRespServer.DisposeAsync`, so a bug in the server fails the test that hit it.

## Tests

- `tests/MiniResp.Tests`: derive from `ServerTest` (real server plus a raw TCP `RespConnection`; `SendAsync("SET k v")` splits on spaces and returns the raw reply string, asserted as exact RESP text) or `FakeClockServerTest` (adds a `FakeTimeProvider` as `Clock`). Internals are visible to this project only.
- `tests/MiniResp.Conformance`: each case in `Cases/*Cases.cs` is a name plus command lines, sent as raw RESP to MiniResp and to the reference container, replies compared byte for byte. `CaseBuilder` helpers relax a step where Redis leaves order undefined (`UnorderedElements`, `UnorderedPairs`, `UnorderedScan`) or where a deviation is documented (`SameType` with a reason). Escapes in a step: `''` empty, `\s` space, `\r`, `\n`, `\0`, `\xNN`. A new `*Cases` class must be added to `RawConformanceTests.CasesByName`. The assembly runs without parallelism and shares one container.
- `tests/Shared/RespConnection.cs` is compiled into both test projects.

A new or changed command needs a unit test, a conformance case, and its entry under "Supported commands" (or "Known differences from Redis") in the README.

## Conventions

- Everything in this repository is written in English: code comments, commit messages, README, docs, PRs.
- No `//` explanatory comments. Use `<summary>` XML docs, and only where the member has something non-obvious to tell. Public API in `src/` always needs XML docs (`GenerateDocumentationFile` with warnings as errors).
- The README is deliberately plain text (setext headings, indented code blocks). No badges or decorative markup. It is also the NuGet package readme.
- Behavior is learned from the public Redis command documentation and from running the server, never from Redis source code.
- Commit subjects follow `type: summary` (`feat:`, `fix:`, `refactor:`, `test:`, `docs:`, `chore:`, `ci:`).
