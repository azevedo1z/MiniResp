namespace MiniResp.Conformance;

public sealed record ConformanceCase(string Name, IReadOnlyList<ConformanceStep> Steps)
{
    public override string ToString() => Name;
}
