using static MiniResp.Conformance.Cases.CaseBuilder;

namespace MiniResp.Conformance.Cases;

internal static class TransactionCases
{
    public static IEnumerable<ConformanceCase> All =>
    [
        Case("multi exec", "MULTI", "SET k v", "INCR n", "GET k", "EXEC", "EXEC", "DISCARD"),
        Case("empty transaction", "MULTI", "EXEC"),
        Case("nested multi", "MULTI", "MULTI", "SET k v", "EXEC"),
        Case("queue errors abort", "MULTI", "SET k v", "FOO", "GET", "EXEC", "GET k"),
        Case("unknown subcommand aborts", "MULTI", "CLIENT BOGUS", "EXEC"),
        Case(
            "runtime errors do not stop exec",
            "SET s v",
            "MULTI",
            "HSET s f v",
            "SET k v",
            "INCR s",
            "EXEC",
            "GET k"),
        Case("discard", "MULTI", "SET k v", "DISCARD", "GET k", "DISCARD"),
        Case("watch inside multi", "MULTI", "WATCH k", "SET k v", "EXEC", "GET k"),
        Case("unwatch inside multi", "MULTI", "UNWATCH", "EXEC"),
        Case("select inside multi", "MULTI", "SELECT 1", "SET k one", "EXEC", "GET k", "SELECT 0", "GET k"),
        Case("quit inside multi", "MULTI", "QUIT"),
        Case(
            "transaction arity",
            "WATCH",
            "UNWATCH x",
            "MULTI x",
            "EXEC x",
            "DISCARD x",
            "MULTI",
            "SET k v",
            "EXEC x",
            "EXEC",
            "GET k"),
        Case("watch changed by another client", "WATCH k", OnOtherConnection("SET k x"), "MULTI", "SET k v", "EXEC", "GET k"),
        Case("watch missing key then created", "WATCH k", OnOtherConnection("SET k x"), "MULTI", "GET k", "EXEC"),
        Case("watch own write", "WATCH k", "SET k x", "MULTI", "GET k", "EXEC"),
        Case("watch unchanged", "SET k v", "WATCH k", OnOtherConnection("GET k"), "MULTI", "GET k", "EXEC"),
        Case("watch with writes that change nothing", "WATCH k", OnOtherConnection("DEL k"), OnOtherConnection("EXPIRE k 10"), OnOtherConnection("SET k v XX"), "MULTI", "PING", "EXEC"),
        Case("watch with expire gt and persist that change nothing", "SET k v", "WATCH k", OnOtherConnection("EXPIRE k 10 GT"), OnOtherConnection("PERSIST k"), "MULTI", "PING", "EXEC"),
        Case("unwatch forgets changes", "WATCH k", OnOtherConnection("SET k x"), "UNWATCH", "MULTI", "PING", "EXEC"),
        Case("exec ends the watch", "WATCH k", "MULTI", "PING", "EXEC", OnOtherConnection("SET k y"), "MULTI", "PING", "EXEC"),
        Case("flushall of a watched key", "SET k v", "WATCH k", OnOtherConnection("FLUSHALL"), "MULTI", "PING", "EXEC"),
        Case("flushall of a missing watched key", "WATCH k", OnOtherConnection("FLUSHALL"), "MULTI", "PING", "EXEC"),
        Case("watch with flushdb of another database", "SET k v", "WATCH k", OnOtherConnection("SELECT 1"), OnOtherConnection("FLUSHDB"), "MULTI", "PING", "EXEC"),
        Case("watch same key name in another database", "WATCH k", OnOtherConnection("SELECT 1"), OnOtherConnection("SET k v"), "MULTI", "PING", "EXEC"),
        Case("watch with a hash field write by another client", "HSET h f v", "WATCH h", OnOtherConnection("HSET h f v"), "MULTI", "PING", "EXEC"),
        Case("rename onto a watched key", "SET a 1", "WATCH b", OnOtherConnection("RENAME a b"), "MULTI", "PING", "EXEC"),
        Case("watch several keys", "WATCH a b c", OnOtherConnection("SET c 1"), "MULTI", "PING", "EXEC"),
        Case("subscribe inside multi", "MULTI", "CLIENT SETNAME x", "SUBSCRIBE c", "EXEC", "PING"),
        Case("commands after subscribe inside multi", "SET k v", "MULTI", "SUBSCRIBE c", "GET k", "EXEC"),
        Case("sentinel inside multi", "MULTI", "SENTINEL MASTERS", "SET k v", "EXEC", "GET k"),
        Case("watch with getex persist on a key without expiry", "SET k v", "WATCH k", OnOtherConnection("GETEX k PERSIST"), "MULTI", "PING", "EXEC"),
        Case("watch with getex persist on a key with expiry", "SET k v EX 100", "WATCH k", OnOtherConnection("GETEX k PERSIST"), "MULTI", "PING", "EXEC"),
    ];
}
