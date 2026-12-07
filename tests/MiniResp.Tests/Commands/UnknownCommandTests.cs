using System.Text;

namespace MiniResp.Tests.Commands;

public sealed class UnknownCommandTests : ServerTest
{
    [Theory]
    [InlineData("FOO", "-ERR unknown command 'FOO'\r\n")]
    [InlineData("foo a b", "-ERR unknown command 'foo', with args beginning with: 'a' 'b' \r\n")]
    public async Task Unknown_command_error_names_the_command_and_quotes_its_arguments(string command, string expectedReply)
    {
        Assert.Equal(expectedReply, await SendAsync(command));
    }

    [Fact]
    public async Task Empty_argument_is_quoted_as_empty()
    {
        Assert.Equal(
            "-ERR unknown command 'foo', with args beginning with: 'a' '' 'b c d' \r\n",
            await Client.SendAsync("foo", "a", "", "b c d"));
    }

    [Fact]
    public async Task Listed_arguments_stop_once_128_characters_are_reached()
    {
        string[] arguments = ["FOO", .. Enumerable.Range(0, 40).Select(index => ((char)('a' + (index % 26))).ToString())];

        var reply = await Client.SendAsync(arguments);

        var listed = string.Concat(arguments.Skip(1).Take(32).Select(argument => $"'{argument}' "));
        Assert.Equal($"-ERR unknown command 'FOO', with args beginning with: {listed}\r\n", reply);
    }

    [Fact]
    public async Task Long_argument_is_cut_to_what_fits_in_128_characters()
    {
        var reply = await Client.SendAsync("FOO", "a", new string('x', 200), "y");

        Assert.Equal($"-ERR unknown command 'FOO', with args beginning with: 'a' '{new string('x', 124)}' \r\n", reply);
    }

    [Fact]
    public async Task Long_command_name_is_cut_to_128_characters()
    {
        var reply = await Client.SendAsync(new string('F', 200));

        Assert.Equal($"-ERR unknown command '{new string('F', 128)}'\r\n", reply);
    }

    [Fact]
    public async Task Line_breaks_become_spaces_and_a_nul_byte_ends_the_argument()
    {
        var reply = await Client.SendAsync("FO\r\nO"u8.ToArray(), "a\r\nb"u8.ToArray(), [(byte)'c', 0, (byte)'d']);

        Assert.Equal("-ERR unknown command 'FO  O', with args beginning with: 'a  b' 'c' \r\n", reply);
    }

    [Fact]
    public async Task Unknown_commands_are_recorded_in_order_with_the_name_as_sent()
    {
        await SendAsync("FOO");
        await SendAsync("PING");
        await SendAsync("bar x");

        Assert.Equal(["FOO", "bar"], Server.UnknownCommands);
    }

    [Fact]
    public async Task Unknown_subcommand_of_a_known_command_is_recorded_with_its_container()
    {
        await SendAsync("CLIENT LIST");

        Assert.Equal(["CLIENT LIST"], Server.UnknownCommands);
    }

    [Fact]
    public async Task Unknown_command_name_is_recorded_as_utf8_text()
    {
        await Client.SendAsync(Encoding.UTF8.GetBytes("ÇA"));

        Assert.Equal(["ÇA"], Server.UnknownCommands);
    }
}
