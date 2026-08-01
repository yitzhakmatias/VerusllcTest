namespace Verus.Companies.Domain.Abstractions;

/// <summary>
/// Time as a dependency. Injecting the clock keeps entity creation deterministic
/// under test instead of reaching for <see cref="DateTimeOffset.UtcNow"/> directly.
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

/// <summary>Production implementation. Test doubles live in the test project.</summary>
public sealed class SystemClock : IClock
{
    public static readonly SystemClock Instance = new();

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
