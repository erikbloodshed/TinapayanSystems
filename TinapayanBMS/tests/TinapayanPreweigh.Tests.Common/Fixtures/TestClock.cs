namespace TinapayanPreweigh.Tests.Common.Fixtures;

/// <summary>
/// A clock a test sets and moves by hand (<see cref="Advance"/>), as TinapayanRMS's, for the times a recording or a status
/// change stamps to be ones the test can name exactly. Its local time is <see cref="Now"/> as given: the zone is UTC, so
/// nothing shifts it.
/// </summary>
public sealed class TestClock(DateTime start) : TimeProvider
{
    /// <summary>The local time a stamp made now takes.</summary>
    public DateTime Now { get; private set; } = start;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Now, DateTimeKind.Unspecified), TimeSpan.Zero);

    public void Advance(TimeSpan by) => Now += by;
}
