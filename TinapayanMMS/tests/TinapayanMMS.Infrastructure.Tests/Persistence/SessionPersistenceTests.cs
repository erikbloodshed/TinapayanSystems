using AwesomeAssertions;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Infrastructure.Repositories;
using TinapayanMMS.Infrastructure.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;

namespace TinapayanMMS.Infrastructure.Tests.Persistence;

/// <summary>SessionRepository: a sign-in runs until its time is up, it's ended, or its user is made inactive.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SessionPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 12, 9, 8, 0, 0);

    private async Task<(SessionRepository Sessions, long Id, byte[] Hash)> StartAsync(User user, DateTime endsAt)
    {
        var sessions = new SessionRepository(CreateDbContextFactory());
        var hash = Enumerable.Range(0, UserSession.TokenHashLength).Select(i => (byte)(i + user.Id)).ToArray();
        var id = await sessions.AddAsync(new UserSession { TokenHash = hash, UserId = user.Id, PcName = "PC", StartedAt = Now, LastSeenAt = Now, EndsAt = endsAt }, Cancellation);
        return (sessions, id, hash);
    }

    [Test]
    public async Task A_running_session_is_found_by_its_tokens_hash_with_its_user_and_rights()
    {
        var ben = await SeedUserAsync("ben", rights: [Right(Domain.Enums.AccessArea.Items)]);
        var (sessions, id, hash) = await StartAsync(ben, Now.AddHours(1));

        var found = await sessions.FindRunningAsync(hash, Now, Cancellation);

        found!.Id.Should().Be(id);
        found.User!.UserName.Should().Be("ben");
        found.User.Rights.Should().ContainSingle();
    }

    [Test]
    public async Task A_session_past_its_end_or_ended_or_of_an_inactive_user_isnt_running()
    {
        var ben = await SeedUserAsync("ben");
        var gone = await SeedUserAsync("gone", isActive: false);
        var (sessions, _, expired) = await StartAsync(ben, Now.AddMinutes(-1));
        var (_, endedId, ended) = await StartAsync(await SeedUserAsync("cy"), Now.AddHours(1));
        var (_, _, inactive) = await StartAsync(gone, Now.AddHours(1));
        await sessions.EndAsync(endedId, Now, Cancellation);

        (await sessions.FindRunningAsync(expired, Now, Cancellation)).Should().BeNull();
        (await sessions.FindRunningAsync(ended, Now, Cancellation)).Should().BeNull();
        (await sessions.FindRunningAsync(inactive, Now, Cancellation)).Should().BeNull();
    }

    [Test]
    public async Task Touching_a_session_moves_its_last_seen_time_on()
    {
        var (sessions, id, hash) = await StartAsync(await SeedUserAsync("ben"), Now.AddHours(1));

        await sessions.TouchAsync(id, Now.AddMinutes(5), Cancellation);

        (await sessions.FindRunningAsync(hash, Now.AddMinutes(5), Cancellation))!.LastSeenAt.Should().Be(Now.AddMinutes(5));
    }
}
