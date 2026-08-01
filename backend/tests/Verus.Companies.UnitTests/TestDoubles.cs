using Microsoft.Extensions.Options;
using Verus.Companies.Application.Relevance;
using Verus.Companies.Domain.Abstractions;

namespace Verus.Companies.UnitTests;

/// <summary>A clock that does not move, so timestamps in assertions are exact.</summary>
public sealed class FixedClock : IClock
{
    public FixedClock(DateTimeOffset? now = null)
    {
        UtcNow = now ?? new DateTimeOffset(2026, 1, 15, 9, 30, 0, TimeSpan.Zero);
    }

    public DateTimeOffset UtcNow { get; set; }

    public void Advance(TimeSpan by) => UtcNow = UtcNow.Add(by);
}

/// <summary>Shorthand for building the options wrappers the production types expect.</summary>
public static class TestOptions
{
    public static IOptions<T> Wrap<T>(T value) where T : class => Options.Create(value);

    public static IOptions<RelevanceOptions> Relevance(
        double threshold = 0.55d,
        bool allowLocalHosts = false) =>
        Options.Create(new RelevanceOptions
        {
            Threshold = threshold,
            AllowLocalHosts = allowLocalHosts
        });
}
