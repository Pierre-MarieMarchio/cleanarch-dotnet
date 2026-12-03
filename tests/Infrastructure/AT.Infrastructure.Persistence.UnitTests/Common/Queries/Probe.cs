namespace AppTemplate.Infrastructure.Persistence.UnitTests.Common.Queries;

internal sealed record Probe(Guid Id, string Name, DateTimeOffset At, int Rank)
{
    public static Probe Numbered(int number, string name, DateTimeOffset at = default) =>
        new(new Guid(number, 0, 0, new byte[8]), name, at, Rank: 0);
}
