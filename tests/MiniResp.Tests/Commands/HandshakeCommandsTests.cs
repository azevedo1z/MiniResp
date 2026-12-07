namespace MiniResp.Tests.Commands;

public sealed class HandshakeCommandsTests : ServerTest
{
    private const string Hello2Reply =
        "*14\r\n$6\r\nserver\r\n$5\r\nredis\r\n$7\r\nversion\r\n$6\r\n8.12.0\r\n$5\r\nproto\r\n:2\r\n"
        + "$2\r\nid\r\n:1\r\n$4\r\nmode\r\n$10\r\nstandalone\r\n$4\r\nrole\r\n$6\r\nmaster\r\n$7\r\nmodules\r\n*0\r\n";

    [Theory]
    [InlineData("HELLO")]
    [InlineData("HELLO 2")]
    [InlineData("HELLO 2 SETNAME x")]
    [InlineData("hello 2 setname x SETNAME y")]
    [InlineData("HELLO 2 AUTH default anything")]
    public async Task Hello_with_protocol_2_replies_with_the_server_properties(string command)
    {
        Assert.Equal(Hello2Reply, await SendAsync(command));
    }

    [Theory]
    [InlineData("HELLO 3", "-NOPROTO unsupported protocol version\r\n")]
    [InlineData("HELLO 3 SETNAME x", "-NOPROTO unsupported protocol version\r\n")]
    [InlineData("HELLO 1", "-NOPROTO unsupported protocol version\r\n")]
    [InlineData("HELLO -1", "-NOPROTO unsupported protocol version\r\n")]
    [InlineData("HELLO x", "-ERR Protocol version is not an integer or out of range\r\n")]
    [InlineData("HELLO 02", "-ERR Protocol version is not an integer or out of range\r\n")]
    [InlineData("HELLO x BOGUS", "-ERR Protocol version is not an integer or out of range\r\n")]
    [InlineData("HELLO 3 BOGUS", "-ERR Syntax error in HELLO option 'BOGUS'\r\n")]
    [InlineData("HELLO 2 SETNAME", "-ERR Syntax error in HELLO option 'SETNAME'\r\n")]
    [InlineData("HELLO 2 setname a b", "-ERR Syntax error in HELLO option 'b'\r\n")]
    [InlineData("HELLO 2 auth default", "-ERR Syntax error in HELLO option 'auth'\r\n")]
    [InlineData("HELLO 2 AUTH someone secret", "-WRONGPASS invalid username-password pair or user is disabled.\r\n")]
    public async Task Hello_rejects_unsupported_versions_malformed_options_and_wrong_passwords(string command, string expectedReply)
    {
        Assert.Equal(expectedReply, await SendAsync(command));
    }

    [Fact]
    public async Task Hello_setname_names_the_connection()
    {
        await SendAsync("HELLO 2 SETNAME first SETNAME second");

        Assert.Equal("$6\r\nsecond\r\n", await SendAsync("CLIENT GETNAME"));
    }

    [Fact]
    public async Task Refused_hello_does_not_apply_its_options()
    {
        await SendAsync("HELLO 3 SETNAME x");

        Assert.Equal("$-1\r\n", await SendAsync("CLIENT GETNAME"));
    }

    [Theory]
    [InlineData("CLIENT SETNAME app", "+OK\r\n")]
    [InlineData("CLIENT SETNAME ~!", "+OK\r\n")]
    [InlineData("CLIENT SETINFO lib-name SE.Redis", "+OK\r\n")]
    [InlineData("CLIENT setinfo LIB-VER 3.5.0", "+OK\r\n")]
    [InlineData("CLIENT SETINFO bogus 1", "-ERR Unrecognized option 'bogus'\r\n")]
    [InlineData("CLIENT SETINFO lib-name", "-ERR wrong number of arguments for 'client|setinfo' command\r\n")]
    [InlineData("CLIENT SETNAME", "-ERR wrong number of arguments for 'client|setname' command\r\n")]
    [InlineData("CLIENT ID x", "-ERR wrong number of arguments for 'client|id' command\r\n")]
    [InlineData("CLIENT BOGUS", "-ERR unknown subcommand 'BOGUS'. Try CLIENT HELP.\r\n")]
    [InlineData("CLIENT", "-ERR wrong number of arguments for 'client' command\r\n")]
    [InlineData("CLIENT GETNAME", "$-1\r\n")]
    public async Task Client_subcommands_accept_valid_arguments_and_reject_invalid_ones(string command, string expectedReply)
    {
        Assert.Equal(expectedReply, await SendAsync(command));
    }

    [Fact]
    public async Task Client_setname_rejects_names_with_special_characters()
    {
        Assert.Equal(
            "-ERR Client names cannot contain spaces, newlines or special characters.\r\n",
            await Client.SendAsync("CLIENT", "SETNAME", "a\nb"));
        Assert.Equal(
            "-ERR Client names cannot contain spaces, newlines or special characters.\r\n",
            await Client.SendAsync("CLIENT", "SETNAME", "\x7f"));
    }

    [Fact]
    public async Task Client_setinfo_rejects_values_with_special_characters()
    {
        Assert.Equal(
            "-ERR LIB-NAME cannot contain spaces, newlines or special characters.\r\n",
            await Client.SendAsync("CLIENT", "SETINFO", "LIB-NAME", "a b"));
    }

    [Fact]
    public async Task Client_setname_with_empty_name_clears_the_name()
    {
        await SendAsync("CLIENT SETNAME app");

        await Client.SendAsync("CLIENT", "SETNAME", "");

        Assert.Equal("$-1\r\n", await SendAsync("CLIENT GETNAME"));
    }

    [Theory]
    [InlineData("CONFIG GET databases", "*2\r\n$9\r\ndatabases\r\n$2\r\n16\r\n")]
    [InlineData("CONFIG get DATABASES", "*2\r\n$9\r\nDATABASES\r\n$2\r\n16\r\n")]
    [InlineData("CONFIG GET replica-read-only", "*2\r\n$17\r\nreplica-read-only\r\n$3\r\nyes\r\n")]
    [InlineData("CONFIG GET slave-read-only", "*2\r\n$15\r\nslave-read-only\r\n$3\r\nyes\r\n")]
    [InlineData("CONFIG GET data*", "*2\r\n$9\r\ndatabases\r\n$2\r\n16\r\n")]
    [InlineData("CONFIG GET databases replica-read-only", "*4\r\n$9\r\ndatabases\r\n$2\r\n16\r\n$17\r\nreplica-read-only\r\n$3\r\nyes\r\n")]
    [InlineData("CONFIG GET nosuchparam", "*0\r\n")]
    [InlineData("CONFIG GET", "-ERR wrong number of arguments for 'config|get' command\r\n")]
    [InlineData("CONFIG BOGUS", "-ERR unknown subcommand 'BOGUS'. Try CONFIG HELP.\r\n")]
    public async Task Config_get_replies_with_the_fixed_configuration(string command, string expectedReply)
    {
        Assert.Equal(expectedReply, await SendAsync(command));
    }

    [Theory]
    [InlineData("CLUSTER SLOTS", "-ERR This instance has cluster support disabled\r\n")]
    [InlineData("CLUSTER NODES", "-ERR This instance has cluster support disabled\r\n")]
    [InlineData("CLUSTER INFO", "-ERR This instance has cluster support disabled\r\n")]
    [InlineData("CLUSTER SLOTS x", "-ERR wrong number of arguments for 'cluster|slots' command\r\n")]
    [InlineData("CLUSTER", "-ERR wrong number of arguments for 'cluster' command\r\n")]
    [InlineData("CLUSTER BOGUS", "-ERR unknown subcommand 'BOGUS'. Try CLUSTER HELP.\r\n")]
    [InlineData("SENTINEL MASTERS", "-ERR unknown command 'SENTINEL', with args beginning with: 'MASTERS' \r\n")]
    public async Task Cluster_commands_report_cluster_disabled_and_sentinel_is_unknown(string command, string expectedReply)
    {
        Assert.Equal(expectedReply, await SendAsync(command));
    }

    [Fact]
    public async Task Sentinel_is_not_recorded_as_unknown_because_the_reference_server_does_not_know_it_either()
    {
        await SendAsync("SENTINEL MASTERS");

        Assert.Empty(Server.UnknownCommands);
    }

    [Fact]
    public async Task Info_server_reports_the_reference_version_and_standalone_mode()
    {
        var reply = await SendAsync("INFO server");

        Assert.StartsWith("$", reply, StringComparison.Ordinal);
        Assert.Contains("\r\n# Server\r\nredis_version:8.12.0\r\nredis_mode:standalone\r\n", reply, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Info_replication_reports_a_primary()
    {
        Assert.Equal(
            "$48\r\n# Replication\r\nrole:master\r\nconnected_slaves:0\r\n\r\n",
            await SendAsync("INFO Replication"));
    }

    [Fact]
    public async Task Info_with_several_sections_separates_them_with_a_blank_line()
    {
        var reply = await SendAsync("INFO server replication");

        Assert.Contains("\r\n\r\n# Replication\r\n", reply, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("INFO bogus")]
    [InlineData("INFO a b")]
    public async Task Info_with_unknown_sections_is_empty(string command)
    {
        Assert.Equal("$0\r\n\r\n", await SendAsync(command));
    }

    [Theory]
    [InlineData("HELLO 4 BOGUS")]
    [InlineData("HELLO 1 AUTH someone secret")]
    [InlineData("HELLO 0 SETNAME")]
    public async Task Hello_refuses_an_undefined_protocol_version_before_reading_the_options(string command)
    {
        Assert.Equal("-NOPROTO unsupported protocol version\r\n", await SendAsync(command));
    }
}
