using System.Net;
using Genesis.Contracts.Bookings;
using Genesis.Contracts.Errors;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Spaces;

namespace Genesis.Database.Tests.Bookings;

/// <summary>
/// ADR-0014 on the bookings of the general secretariat: a write waits for the semester's lock before it reads or writes anything,
/// and two bookings of the same interval started together leave exactly one.
/// </summary>
public sealed class ADR_0014_BookingLockTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const int LockNamespace = 1195724371;

    private SpacesTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Scenario Sc => _data.Scenario!;

    public async ValueTask InitializeAsync() =>
        _data = await SpacesTestData.CreateAsync(fixture, nameof(ADR_0014_BookingLockTests), withScenario: true);

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private BookingCreate Single(Guid? room = null) =>
        new(Sc.OpenSemester, room ?? Sc.Room1, "event", "single", new TimeOnly(10, 0), new TimeOnly(12, 0), "Concurent", Date: new DateOnly(2027, 4, 6));

    private Task<HttpResponseMessage> PostAsync(BookingCreate body) =>
        _data.AsSg().PostAsJsonAsync("/api/v1/bookings", body, Ct);

    private async Task<long> WaitingForLockAsync()
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<long>(
            "SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND classid = $1::oid AND objsubid = 2 AND NOT granted",
            LockNamespace);
    }

    [Fact]
    public async Task ADR_0014_a_booking_waits_for_the_semester_lock_before_it_checks_or_writes_anything()
    {
        Task<HttpResponseMessage> waiting;
        await using (var holder = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await holder.LockAsync(Sc.OpenSemester);

            waiting = PostAsync(Single());

            // The request is parked on the lock: it shows up as a lock that is not granted, and nothing of it is visible yet.
            var deadline = DateTime.UtcNow.AddSeconds(8);
            while (await WaitingForLockAsync() == 0 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(50, Ct);
            }

            (await WaitingForLockAsync()).Should().BeGreaterThan(0, because: "the semester lock is the first statement of the write");
            waiting.IsCompleted.Should().BeFalse();
            await using var probe = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
            (await probe.ScalarAsync<long>("SELECT count(*) FROM booking WHERE title = 'Concurent'")).Should().Be(0);

            await holder.CommitAsync();
        }

        using var response = await waiting;
        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task ADR_0014_two_bookings_of_the_same_interval_started_together_leave_exactly_one()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => PostAsync(Single())));

        try
        {
            responses.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
            var refused = responses.Where(r => r.StatusCode != HttpStatusCode.Created).ToArray();
            refused.Should().HaveCount(5).And.OnlyContain(r => r.StatusCode == HttpStatusCode.Conflict);
            foreach (var response in refused)
            {
                (await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct))!.Code.Should().Be("bookings.booking.slot_taken");
            }
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<long>("SELECT count(*) FROM booking WHERE title = 'Concurent'")).Should().Be(1);
        (await s.ScalarAsync<long>("SELECT count(*) FROM commitment WHERE room_id = $1 AND status = 'confirmed' AND title = 'Concurent'", Sc.Room1)).Should().Be(1);
    }
}
