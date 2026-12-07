using System.Text;
using MiniResp.Conformance.Cases;
using MiniResp.Testing;

namespace MiniResp.Conformance;

public sealed class RawConformanceTests(ReferenceServer reference)
{
    private static readonly Dictionary<string, ConformanceCase> CasesByName =
        ConnectionCases.All
            .Concat(StringCases.All)
            .Concat(KeyCases.All)
            .Concat(HashCases.All)
            .Concat(TransactionCases.All)
            .ToDictionary(conformanceCase => conformanceCase.Name);

    public static TheoryData<string> CaseNames => [.. CasesByName.Keys];

    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task Case_replies_like_the_reference_server(string caseName)
    {
        var conformanceCase = CasesByName[caseName];
        await using var server = await MiniRespServer.StartAsync();
        await using var miniRespConnection = await RespConnection.ConnectAsync(server.EndPoint);
        await using var otherMiniRespConnection = await RespConnection.ConnectAsync(server.EndPoint);
        await using var referenceConnection = await reference.FlushAndConnectAsync();
        await using var otherReferenceConnection = await RespConnection.ConnectAsync(reference.EndPoint);

        var mismatches = new List<string>();
        foreach (var step in conformanceCase.Steps)
        {
            var (toReference, toMiniResp) = step.OnOtherConnection
                ? (otherReferenceConnection, otherMiniRespConnection)
                : (referenceConnection, miniRespConnection);
            for (var replyIndex = 0; replyIndex < step.ReplyCount; replyIndex++)
            {
                var expected = replyIndex == 0 ? await toReference.SendAsync(step.Arguments) : await toReference.ReadReplyAsync();
                var actual = replyIndex == 0 ? await toMiniResp.SendAsync(step.Arguments) : await toMiniResp.ReadReplyAsync();
                if (!ReplyComparer.AreEquivalent(expected, actual, step.Comparison))
                {
                    mismatches.Add($"{step.Text}\n    reference: {ToPrintableExcerpt(expected)}\n    miniresp:  {ToPrintableExcerpt(actual)}");
                }
            }
        }

        Assert.True(mismatches.Count == 0, $"Case '{caseName}' differs:\n  " + string.Join("\n  ", mismatches));
    }

    private static string ToPrintableExcerpt(string replyIndex)
    {
        var text = new StringBuilder();
        foreach (var character in replyIndex)
        {
            text.Append(character switch
            {
                '\r' => "\\r",
                '\n' => "\\n",
                < ' ' or > '~' => $"\\x{(int)character:x2}",
                _ => character.ToString(),
            });
        }

        return text.Length > 600 ? text.ToString(0, 600) + "..." : text.ToString();
    }
}
