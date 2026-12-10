using System.Globalization;
using System.Text;

namespace MiniResp.Conformance;

public sealed record ConformanceStep(
    byte[][] Arguments,
    string Text,
    ReplyComparison Comparison,
    string? Deviation,
    int ReplyCount = 1,
    bool OnOtherConnection = false)
{
    public static ConformanceStep Parse(
        string text,
        ReplyComparison comparison = ReplyComparison.Exact,
        string? deviation = null,
        int replyCount = 1) =>
        new([.. text.Split(' ').Select(ParseWord)], text, comparison, deviation, replyCount);

    private static byte[] ParseWord(string word)
    {
        if (word == "''")
            return [];

        var bytes = new List<byte>();
        for (var index = 0; index < word.Length; index++)
        {
            if (word[index] != '\\' || index + 1 == word.Length)
            {
                bytes.AddRange(Encoding.UTF8.GetBytes(word[index].ToString()));
                continue;
            }

            var escaped = word[++index];
            if (escaped == 'x')
            {
                bytes.Add(byte.Parse(word.AsSpan(index + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                index += 2;
                continue;
            }

            bytes.Add(escaped switch
            {
                's' => (byte)' ',
                'r' => (byte)'\r',
                'n' => (byte)'\n',
                '0' => 0,
                _ => (byte)escaped,
            });
        }

        return [.. bytes];
    }
}
