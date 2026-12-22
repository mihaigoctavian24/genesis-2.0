using System.Net;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Spaces;

namespace Genesis.Database.Tests.Exchange;

/// <summary>
/// SRS-INT-COM-05 on the imports (D-43, D-57): an upload or a commit sent again with the same <c>Idempotency-Key</c> gets the stored
/// answer and writes nothing, the fingerprint of an upload is the content of the file and its form fields (not the multipart
/// boundary), and the same key on another file is refused. The imports are limited to ten uploads an hour.
/// </summary>
public sealed class SRS_INT_COM_05_ImportIdempotencyTests(PostgresFixture fixture) : IAsyncLifetime
{
    private SpacesTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await SpacesTestData.CreateAsync(fixture, nameof(SRS_INT_COM_05_ImportIdempotencyTests));
        await _data.CreateBuildingAsync("BX");
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static string NewKey() => "key-" + Guid.NewGuid().ToString("N");

    private static readonly string[] Lines = ["BX;101;;1;30;seminar;;;", "BX;102;;1;40;seminar;;;"];

    [Fact]
    public async Task SRS_INT_COM_05_an_upload_sent_again_with_the_same_key_replays_the_job_and_stores_nothing_more()
    {
        var key = NewKey();

        using var first = await ImportTestCalls.UploadRoomsAsync(_data.AsSg(), Lines, key);
        var job = await ImportTestCalls.JobAsync(first);
        first.Headers.Contains("Idempotent-Replayed").Should().BeFalse();

        using var second = await ImportTestCalls.UploadRoomsAsync(_data.AsSg(), Lines, key);
        var replay = await ImportTestCalls.JobAsync(second);

        second.Headers.GetValues("Idempotent-Replayed").Should().Equal("true");
        second.Headers.Location!.ToString().Should().Be($"/api/v1/imports/{job.Id}");
        replay.Id.Should().Be(job.Id);
        (await ImportTestCalls.CountAsync(_data, "exchange_job")).Should().Be(1);
    }

    [Fact]
    public async Task SRS_INT_COM_05_the_same_key_with_another_file_or_other_form_fields_is_422()
    {
        var key = NewKey();
        (await ImportTestCalls.UploadRoomsAsync(_data.AsSg(), Lines, key)).StatusCode.Should().Be(HttpStatusCode.Accepted);

        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.UploadRoomsAsync(_data.AsSg(), [Lines[0]], key), HttpStatusCode.UnprocessableEntity, "idempotency.key_reused", Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.UploadRoomsAsync(_data.AsSg(), Lines, key, ("createMissingBuildings", "true")), HttpStatusCode.UnprocessableEntity, "idempotency.key_reused", Ct);
        (await ImportTestCalls.CountAsync(_data, "exchange_job")).Should().Be(1);
    }

    [Fact]
    public async Task SRS_INT_COM_05_a_commit_sent_again_with_the_same_key_replays_and_a_commit_without_a_key_is_409()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), Lines);
        var key = NewKey();

        using var first = await ImportTestCalls.CommitWithKeyAsync(_data.AsSg(), job.Id, key);
        (await ImportTestCalls.JobAsync(first)).Status.Should().Be("committed");
        var audit = await ImportTestCalls.CountAsync(_data, "audit_event");

        using var second = await ImportTestCalls.CommitWithKeyAsync(_data.AsSg(), job.Id, key);
        (await ImportTestCalls.JobAsync(second)).Status.Should().Be("committed");
        second.Headers.GetValues("Idempotent-Replayed").Should().Equal("true");
        (await ImportTestCalls.CountAsync(_data, "audit_event")).Should().Be(audit);
        (await ImportTestCalls.CountAsync(_data, "room")).Should().Be(2);

        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.CommitAsync(_data.AsSg(), job.Id), HttpStatusCode.Conflict, "exchange.job.invalid_state", Ct);
    }

    [Fact]
    public async Task SRS_INT_COM_05_a_refused_commit_leaves_no_key_behind()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), ["NOPE;1;;1;30;seminar;;;"]);
        var key = NewKey();

        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.CommitWithKeyAsync(_data.AsSg(), job.Id, key), HttpStatusCode.UnprocessableEntity, "exchange.import.invalid", Ct);

        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<long>("SELECT count(*) FROM idempotency_request WHERE key = $1", key)).Should().Be(0);
    }

    [Fact]
    public async Task SRS_INT_COM_05_the_eleventh_upload_within_an_hour_is_429()
    {
        var client = _data.AsSg();
        for (var n = 0; n < 10; n++)
        {
            (await ImportTestCalls.UploadRoomsAsync(client, Lines)).StatusCode.Should().Be(HttpStatusCode.Accepted, because: $"upload {n + 1}");
        }

        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.UploadRoomsAsync(client, Lines), HttpStatusCode.TooManyRequests, "rate_limit.exceeded", Ct);
        (await ImportTestCalls.UploadRoomsAsync(_data.AsAdmin(), Lines)).StatusCode.Should().Be(HttpStatusCode.TooManyRequests, because: "the same account");
    }
}
