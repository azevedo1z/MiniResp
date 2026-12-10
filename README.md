MiniResp
========

MiniResp is a small server that speaks the Redis protocol (RESP2) from inside
a .NET test process. Point your Redis client at it and test the code that uses
Redis without Docker, without a network service and without waiting for real
time to pass.

For the commands it implements, MiniResp answers the way Redis 8.12.0 does,
byte for byte. A conformance suite checks this against `redis:8.12.0-alpine`.
It is a test double, not a database: there is no persistence, replication or
cluster.

MiniResp is an independent project, not affiliated with or endorsed by Redis
Ltd.


What it gives you
-----------------

  * No Docker. The server runs in the test process; the core package depends
    only on the .NET base class library.
  * Control of time. Expiry follows an injected `TimeProvider`, so a test
    moves a `FakeTimeProvider` forward instead of sleeping.
  * Direct access. Tests read and write keys without going through a client,
    and can list every command the code under test sent.
  * One server per test. A server starts in under a millisecond, and servers
    in the same process share nothing.


Installation
------------

    dotnet add package MiniResp
    dotnet add package MiniResp.StackExchangeRedis

The second package is only needed for in-memory connections from
StackExchange.Redis. MiniResp targets `net10.0`.


Usage
-----

Start a server and connect over TCP, on a loopback port chosen by the
operating system:

    await using var server = await MiniRespServer.StartAsync();
    await using var redis = await ConnectionMultiplexer.ConnectAsync(server.EndPoint.ToString());

    await redis.GetDatabase().StringSetAsync("greeting", "hello");

    Assert.Equal("hello", server.StringGet("greeting"));

Or connect in memory, with no socket at all (package
MiniResp.StackExchangeRedis):

    await using var server = await MiniRespServer.StartAsync();
    await using var redis = await ConnectionMultiplexer.ConnectAsync(server.CreateInMemoryConfiguration());

`CreateInMemoryConfiguration()` returns StackExchange.Redis
`ConfigurationOptions` whose `Tunnel` opens an in-memory stream to the server.
Change any other option before connecting. Clients other than
StackExchange.Redis can use `server.ConnectInMemory()`, a duplex `Stream`
served by the same engine.


Time
----

Pass a `TimeProvider` and the server follows it:

    var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
    await using var server = await MiniRespServer.StartAsync(new MiniRespOptions { TimeProvider = clock });
    var db = (await ConnectionMultiplexer.ConnectAsync(server.EndPoint.ToString())).GetDatabase();

    await db.StringSetAsync("session", "token", TimeSpan.FromMinutes(30));
    clock.Advance(TimeSpan.FromMinutes(30) + TimeSpan.FromMilliseconds(1));

    Assert.False(await db.KeyExistsAsync("session"));

The clock drives TTLs, `EXPIREAT`/`PEXPIREAT`, `TIME` and the `INFO` uptime.
As in Redis, a key still exists at its expiry time and is gone one millisecond
later. Expired keys are removed when something touches them; there is no
background sweep.

`MiniRespOptions.RandomSeed` makes `RANDOMKEY` repeatable.


Reading and writing state from a test
-------------------------------------

The accessors work under the same lock and expiry rules as commands. Each
takes an optional database index (0 to 15, default 0). Text overloads use
UTF-8; `byte[]` overloads keep the bytes exact.

    server.StringSet("feature:dark-mode", "on");
    server.HashSet("user:42", "name", "Ada");
    server.SetTtl("feature:dark-mode", TimeSpan.FromSeconds(10));

    string? value = server.StringGet("feature:dark-mode");
    IReadOnlyDictionary<string, string> user = server.HashGetAll("user:42");
    TimeSpan? ttl = server.GetTtl("feature:dark-mode");
    IReadOnlyList<string> keys = server.Keys("feature:*");
    bool existed = server.Delete("user:42");
    server.FlushAll();

There are also `Exists`, `HashGet` and `RemoveTtl`. Reading a key that holds
another type throws `InvalidOperationException` with the `WRONGTYPE` message.
A change made through an accessor counts as a change for `WATCH`.


Command log and unknown commands
--------------------------------

    await using var server = await MiniRespServer.StartAsync(new MiniRespOptions { RecordCommands = true });
    // ... run the code under test ...
    var sets = server.CommandLog.Where(entry => entry.Name == "SET");
    server.ClearCommandLog();

Each `CommandLogEntry` holds the connection id, the selected database, the
upper-case command name, the arguments as bytes and the time from the
`TimeProvider`. Recording is off by default and costs nothing when off.

A command MiniResp does not implement gets the error Redis gives for an
unknown command, and is added to `server.UnknownCommands`. A test can assert
that list is empty to know the code under test stayed within what MiniResp
supports.


Supported commands
------------------

RESP2 only. `HELLO 3` is refused with `NOPROTO`, and clients fall back to
RESP2; StackExchange.Redis does.

Connection:
  `PING`, `ECHO`, `SELECT` (16 databases), `QUIT`, `HELLO`,
  `CLIENT ID`/`GETNAME`/`SETNAME`/`SETINFO`

Server:
  `INFO` (`server`, `replication`), `TIME`,
  `CONFIG GET` (`databases`, `replica-read-only`),
  `CLUSTER INFO`/`MYID`/`NODES`/`SHARDS`/`SLOTS` (cluster disabled)

Keys and TTL:
  `DEL`, `UNLINK`, `EXISTS`, `TYPE`, `RENAME`, `RENAMENX`, `KEYS`,
  `SCAN` (`MATCH`, `COUNT`, `TYPE`), `RANDOMKEY`, `DBSIZE`, `FLUSHDB`,
  `FLUSHALL`, `EXPIRE`, `PEXPIRE`, `EXPIREAT`, `PEXPIREAT` (with `NX`, `XX`,
  `GT`, `LT`), `EXPIRETIME`, `PEXPIRETIME`, `TTL`, `PTTL`, `PERSIST`

Strings and counters:
  `GET`, `SET` (`EX`, `PX`, `EXAT`, `PXAT`, `NX`, `XX`, `KEEPTTL`, `GET`),
  `SETNX`, `SETEX`, `PSETEX`, `GETSET`, `GETDEL`, `GETEX`, `MGET`, `MSET`,
  `MSETNX`, `APPEND`, `STRLEN`, `GETRANGE`, `SETRANGE`, `INCR`, `INCRBY`,
  `INCRBYFLOAT`, `DECR`, `DECRBY`

Hashes:
  `HSET`, `HSETNX`, `HMSET`, `HGET`, `HMGET`, `HGETALL`, `HDEL`, `HEXISTS`,
  `HLEN`, `HKEYS`, `HVALS`, `HSTRLEN`, `HINCRBY`, `HINCRBYFLOAT`, `HSCAN`

Transactions:
  `MULTI`, `EXEC`, `DISCARD`, `WATCH`, `UNWATCH`

Pub/Sub:
  `SUBSCRIBE`, `UNSUBSCRIBE`. Subscriptions are acknowledged but nothing is
  ever delivered: `PUBLISH` is not supported.

Keys, values and fields are binary-safe.


Known differences from Redis
----------------------------

Each of these was found by the conformance suite:

  * `INFO` reports a small fixed set of fields, and `HELLO` lists no modules.
  * `SCAN` cursors are MiniResp's own. A full iteration keeps the guarantees
    of the SCAN contract (https://redis.io/docs/latest/commands/scan/), but
    the cursor values differ. `HSCAN` returns the whole hash in one reply with
    cursor 0, as Redis does for small hashes.
  * `INCRBYFLOAT` and `HINCRBYFLOAT` reproduce the x86-64 80-bit `long double`
    results of Redis, digit for digit.
  * There is no background expiry, so a watched key that expires always
    aborts `EXEC`.


Not supported
-------------

Lua scripting, blocking commands, `PUBLISH` and message delivery, lists, sets,
sorted sets, streams, hash field expiry (`HEXPIRE` and family), RESP3,
cluster, replication, persistence, ACL beyond `HELLO ... AUTH default`,
`CONFIG SET`, `MONITOR`, `DEBUG`, fault injection.


Performance
-----------

Measured with BenchmarkDotNet 0.15.8 (project `benchmarks/MiniResp.Benchmarks`)
on an Intel Core i5-13420H laptop, Windows 11, .NET SDK 11.0.100. The
benchmark targets `net10.0`; no .NET 10 runtime was installed, so it ran on
the .NET 11.0.0 runtime (`DOTNET_ROLL_FORWARD=Major`) with the in-process
toolchain.

    Start a server, connect, PING, dispose             Mean      Allocated
    ------------------------------------------  -----------  -------------
    MiniResp, TCP                                  718.8 μs       13.93 KB
    MiniResp, in-memory stream                     275.8 μs       12.97 KB
    Garnet 2.2.14 in process, TCP               29,754.1 μs  176,038.65 KB

    SET then GET on an open connection                 Mean      Allocated
    ------------------------------------------  -----------  -------------
    MiniResp, TCP                                  90.24 μs          631 B
    MiniResp, in-memory stream                      5.95 μs          882 B

The startup benchmark used `--inProcess --memory --invocationCount 64
--unrollFactor 1 --warmupCount 3 --iterationCount 20`, because a default run
leaves thousands of closed loopback sockets in `TIME_WAIT` and exhausts the
ephemeral ports. The command benchmark used `--inProcess --memory`.

The full reports, with error and standard deviation, are in
[`benchmarks/results`](benchmarks/results).


How fidelity is checked
-----------------------

`tests/MiniResp.Conformance` sends every case as raw RESP to MiniResp and to
`redis:8.12.0-alpine` (started through Testcontainers) and compares the
replies byte for byte. Replies whose order Redis does not define are compared
as sets. A second layer runs the same StackExchange.Redis smoke test against
both servers.

Behavior was learned from the public command documentation and from running
the Redis server. No Redis source code was used.


Building and testing
--------------------

    dotnet build
    dotnet test --project tests/MiniResp.Tests
    dotnet test --project tests/MiniResp.Conformance

The conformance tests start `redis:8.12.0-alpine` in a container, so they
need Docker. The unit tests do not.

To run the benchmarks:

    dotnet run -c Release --project benchmarks/MiniResp.Benchmarks -- --filter '*' --inProcess --memory


Reporting bugs
--------------

If MiniResp replies differently from Redis 8.12.0, that is a bug. Open an
issue with the command you sent, the reply you got from MiniResp and the reply
Redis gives. A failing conformance case is the most useful form of report.


License
-------

MIT; see [LICENSE](LICENSE).

Redis is a registered trademark of Redis Ltd. Any rights therein are reserved
to Redis Ltd. Any use by MiniResp is for referential purposes only and does
not indicate any sponsorship, endorsement or affiliation between Redis and
MiniResp.
