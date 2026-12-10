using System.Text;

namespace MiniResp.Tests;

public sealed class AccessorTests : FakeClockServerTest
{
    [Fact]
    public async Task Value_set_through_an_accessor_is_seen_by_commands()
    {
        Server.StringSet("k", "v");

        Assert.Equal("$1\r\nv\r\n", await SendAsync("GET k"));
    }

    [Fact]
    public async Task Value_set_by_a_command_is_seen_by_accessors()
    {
        await SendAsync("SET k v");

        Assert.Equal("v", Server.StringGet("k"));
        Assert.True(Server.Exists("k"));
    }

    [Fact]
    public void Binary_set_and_get_keep_bytes_exact()
    {
        byte[] key = [0, 255];
        byte[] value = [13, 10, 128];

        Server.StringSet(key, value);

        Assert.Equal(value, Server.StringGet(key));
        Assert.Null(Server.StringGet([0]));
    }

    [Fact]
    public void Text_is_stored_as_utf8()
    {
        Server.StringSet("key ✓", "café");

        Assert.Equal(Encoding.UTF8.GetBytes("café"), Server.StringGet(Encoding.UTF8.GetBytes("key ✓")));
    }

    [Fact]
    public void Missing_key_reads_as_null_and_does_not_exist()
    {
        Assert.Null(Server.StringGet("missing"));
        Assert.False(Server.Exists("missing"));
        Assert.Null(Server.GetTtl("missing"));
    }

    [Fact]
    public async Task Accessors_use_database_zero_by_default_and_the_given_database_otherwise()
    {
        Server.StringSet("k", "three", database: 3);

        Assert.Null(Server.StringGet("k"));
        Assert.Equal("three", Server.StringGet("k", database: 3));
        await SendAsync("SELECT 3");
        Assert.Equal("$5\r\nthree\r\n", await SendAsync("GET k"));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(16)]
    public void Database_index_outside_zero_to_fifteen_is_rejected(int database)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Server.StringSet("k", "v", database));
    }

    [Fact]
    public void Delete_removes_a_key_and_reports_whether_it_existed()
    {
        Server.StringSet("k", "v");

        Assert.True(Server.Delete("k"));
        Assert.False(Server.Delete("k"));
        Assert.False(Server.Exists("k"));
    }

    [Fact]
    public async Task Set_ttl_is_seen_by_commands_and_get_ttl_reads_it()
    {
        Server.StringSet("k", "v");

        Assert.True(Server.SetTtl("k", TimeSpan.FromSeconds(10)));

        Assert.Equal(TimeSpan.FromSeconds(10), Server.GetTtl("k"));
        Assert.Equal(":10000\r\n", await SendAsync("PTTL k"));
    }

    [Fact]
    public void Remove_ttl_keeps_the_key_without_expiry()
    {
        Server.StringSet("k", "v");
        Server.SetTtl("k", TimeSpan.FromSeconds(10));

        Assert.True(Server.RemoveTtl("k"));

        Assert.Null(Server.GetTtl("k"));
        Assert.True(Server.Exists("k"));
    }

    [Fact]
    public void Remove_ttl_of_a_missing_key_returns_false()
    {
        Assert.False(Server.RemoveTtl("missing"));
    }

    [Fact]
    public void Set_ttl_of_zero_deletes_the_key()
    {
        Server.StringSet("k", "v");

        Assert.True(Server.SetTtl("k", TimeSpan.Zero));

        Assert.False(Server.Exists("k"));
    }

    [Fact]
    public void Set_ttl_of_a_missing_key_returns_false()
    {
        Assert.False(Server.SetTtl("missing", TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Accessor_reads_honor_expiry_like_commands()
    {
        Server.StringSet("k", "v");
        Server.SetTtl("k", TimeSpan.FromSeconds(1));

        Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("v", Server.StringGet("k"));
        Assert.Equal(TimeSpan.Zero, Server.GetTtl("k"));

        Clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Null(Server.StringGet("k"));
        Assert.False(Server.Exists("k"));
        Assert.Empty(Server.Keys());
    }

    [Fact]
    public async Task Expiry_set_by_a_command_makes_the_key_disappear_for_accessors()
    {
        await SendAsync("SET session token EX 30");

        Clock.Advance(TimeSpan.FromSeconds(30) + TimeSpan.FromMilliseconds(1));

        Assert.Null(Server.StringGet("session"));
    }

    [Fact]
    public void Plain_set_through_an_accessor_clears_the_expiry_like_the_set_command()
    {
        Server.StringSet("k", "v");
        Server.SetTtl("k", TimeSpan.FromSeconds(10));

        Server.StringSet("k", "w");

        Assert.Null(Server.GetTtl("k"));
    }

    [Fact]
    public void Keys_lists_matching_keys()
    {
        Server.StringSet("user:1", "a");
        Server.StringSet("user:2", "b");
        Server.StringSet("order:1", "c");

        Assert.Equal(["user:1", "user:2"], Server.Keys("user:*").Order());
        Assert.Equal(3, Server.Keys().Count);
    }

    [Fact]
    public void Binary_keys_overload_lists_raw_keys()
    {
        Server.StringSet([1, 2], [0]);

        Assert.Equal([[1, 2]], Server.Keys("*"u8.ToArray()));
    }

    [Fact]
    public void Flush_all_empties_every_database()
    {
        Server.StringSet("a", "1");
        Server.StringSet("b", "2", database: 5);

        Server.FlushAll();

        Assert.Empty(Server.Keys());
        Assert.Empty(Server.Keys(database: 5));
    }

    [Fact]
    public async Task Hash_accessors_read_and_write_fields()
    {
        Server.HashSet("h", "f1", "v1");
        Server.HashSet("h", "f2", "v2");

        Assert.Equal("v1", Server.HashGet("h", "f1"));
        Assert.Null(Server.HashGet("h", "missing"));
        Assert.Null(Server.HashGet("missing", "f1"));
        Assert.Equal(new Dictionary<string, string> { ["f1"] = "v1", ["f2"] = "v2" }, Server.HashGetAll("h"));
        Assert.Equal("+hash\r\n", await SendAsync("TYPE h"));
    }

    [Fact]
    public void Hash_get_all_of_a_missing_key_is_empty()
    {
        Assert.Empty(Server.HashGetAll("missing"));
    }

    [Fact]
    public void Binary_hash_accessors_keep_bytes_exact()
    {
        Server.HashSet([1], [2], [3]);

        Assert.Equal([3], Server.HashGet([1], [2]));
        Assert.Equal([3], Server.HashGetAll([1])[[2]]);
    }

    [Fact]
    public void Accessor_on_a_key_of_another_type_throws_wrongtype()
    {
        Server.HashSet("h", "f", "v");
        Server.StringSet("s", "v");

        var stringRead = Assert.Throws<InvalidOperationException>(() => Server.StringGet("h"));
        Assert.StartsWith("WRONGTYPE", stringRead.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => Server.HashGet("s", "f"));
        Assert.Throws<InvalidOperationException>(() => Server.HashSet("s", "f", "v"));
    }

    [Fact]
    public void Set_replaces_a_value_of_another_type()
    {
        Server.HashSet("k", "f", "v");

        Server.StringSet("k", "s");

        Assert.Equal("s", Server.StringGet("k"));
    }

    [Fact]
    public void Changing_arrays_after_set_or_get_does_not_change_the_stored_value()
    {
        byte[] key = [7];
        byte[] value = [1, 2];
        byte[] expected = [1, 2];

        Server.StringSet(key, value);
        value[0] = 9;
        var read = Server.StringGet(key);
        Assert.NotNull(read);
        read[1] = 9;

        Assert.Equal(expected, Server.StringGet(key));
    }

    [Fact]
    public void Changing_arrays_after_hash_set_or_reads_does_not_change_the_stored_hash()
    {
        byte[] key = [7];
        byte[] field = [1];
        byte[] value = [2];

        Server.HashSet(key, field, value);
        field[0] = 5;
        value[0] = 9;
        var read = Server.HashGet(key, [1]);
        Assert.NotNull(read);
        read[0] = 8;
        Server.HashGetAll(key)[[1]][0] = 6;

        Assert.Equal([2], Server.HashGet(key, [1]));
        Assert.Null(Server.HashGet(key, [5]));
    }

    [Fact]
    public void Set_ttl_below_one_millisecond_rounds_up_instead_of_deleting()
    {
        Server.StringSet("k", "v");

        Assert.True(Server.SetTtl("k", TimeSpan.FromTicks(1)));
        Assert.Equal(TimeSpan.FromMilliseconds(1), Server.GetTtl("k"));
    }

    [Fact]
    public async Task Get_ttl_beyond_what_a_timespan_holds_is_the_largest_timespan()
    {
        Server.StringSet("k", "v");
        await SendAsync("PEXPIREAT k 9223372036854775807");

        Assert.Equal(TimeSpan.MaxValue, Server.GetTtl("k"));
    }
}
