using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Exchange.Application;
using Genesis.Api.Modules.Exchange.Application.Handlers;
using Genesis.Api.Modules.Exchange.Readers;
using Genesis.Contracts.Exchange;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Spaces;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace Genesis.Database.Tests.Exchange;

/// <summary>
/// SRS-EXC-01, SRS-EXC-02, SRS-DAT-06 and SRS-INT-COM-05 under concurrency, failure and expiry (phase 5 review, slice B): a job is
/// committed once however many commits race for it; a commit may confirm the buildings of a file none of whose rows was valid in the
/// preview; a failed or cancelled upload leaves no job; a failure names its row and a transient one leaves the job as it was; the
/// uploaded file, which holds personal data, is dropped when the job is committed, fails or expires; only previews spend the hourly
/// import budget. Every name and address is fictitious.
/// </summary>
public sealed class SRS_EXC_02_ImportCommitSafetyTests(PostgresFixture fixture) : IAsyncLifetime
{
    private SpacesTestData _data = null!;
    private readonly List<IDisposable> _owned = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await SpacesTestData.CreateAsync(fixture, nameof(SRS_EXC_02_ImportCommitSafetyTests));
        await _data.CreateBuildingAsync("BX");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var owned in _owned)
        {
            owned.Dispose();
        }

        await _data.DisposeAsync();
    }

    private static string Line(string building, string number) => $"{building};{number};;1;30;seminar;;;";

    private static string NewKey() => "key-" + Guid.NewGuid().ToString("N");

    private async Task<T> ScalarAsync<T>(string sql, params object[] parameters)
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<T>(sql, parameters);
    }

    private Task<bool> HasFileAsync(Guid job) => ScalarAsync<bool>("SELECT input_file IS NOT NULL FROM exchange_job WHERE id = $1", job);

    private Task<string> StatusAsync(Guid job) => ScalarAsync<string>("SELECT status FROM exchange_job WHERE id = $1", job);

    // A host whose rooms handler throws the given exception on file row 3, in the preview and in the commit alike.
    private HttpClient ClientWithFailingRow(Exception failure)
    {
        var host = _data.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRowHandler>();
            services.AddScoped<IRowHandler>(sp => new FailingRowHandler(ActivatorUtilities.CreateInstance<RoomRowHandler>(sp), 3, failure));
        }));
        _owned.Add(host);
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, _data.Actor.ToString());
        client.DefaultRequestHeaders.Add(TestAuthHandler.AalHeader, "aal2");
        client.DefaultRequestHeaders.Add(HeaderSnapshotReader.RolesHeader, "general_secretariat");
        _owned.Add(client);
        return client;
    }

    [Fact]
    public async Task SRS_EXC_02_commits_that_race_for_a_job_apply_it_once_and_leave_it_committed()
    {
        for (var round = 0; round < 3; round++)
        {
            var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", $"{round}01"), Line("BX", $"{round}02")]);

            var answers = await Task.WhenAll(ImportTestCalls.CommitAsync(_data.AsSg(), job.Id), ImportTestCalls.CommitAsync(_data.AsSg(), job.Id));

            answers.Select(a => a.StatusCode).Should().BeEquivalentTo([HttpStatusCode.Accepted, HttpStatusCode.Conflict], $"round {round}");
            await CalendarApiCalls.ExpectProblemAsync(answers.Single(a => a.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, "exchange.job.invalid_state", Ct);
            (await ImportTestCalls.JobAsync(await ImportTestCalls.GetAsync(_data.AsSg(), job.Id), HttpStatusCode.OK)).Status.Should().Be("committed");
        }

        (await ImportTestCalls.CountAsync(_data, "room")).Should().Be(6);
    }

    [Fact]
    public async Task SRS_INT_COM_05_commits_that_race_with_the_same_key_give_one_effect_and_one_replay()
    {
        // Several rounds, so the second request meets the first at every step: before the claim, at the claim, after the file is dropped.
        for (var round = 0; round < 5; round++)
        {
            var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", $"{round}00")]);
            var key = NewKey();

            var answers = await Task.WhenAll(
                ImportTestCalls.CommitWithKeyAsync(_data.AsSg(), job.Id, key), ImportTestCalls.CommitWithKeyAsync(_data.AsSg(), job.Id, key));

            answers.Should().OnlyContain(a => a.StatusCode == HttpStatusCode.Accepted, $"round {round}");
            answers.Count(a => a.Headers.Contains("Idempotent-Replayed")).Should().Be(1, $"round {round}");
        }

        (await ImportTestCalls.CountAsync(_data, "room")).Should().Be(5);
    }

    [Fact]
    public async Task SRS_EXC_02_the_commit_may_confirm_the_buildings_of_a_file_whose_every_row_was_an_error()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("NOPE", "1"), Line("NOPE", "2")]);
        (job.Status, job.Valid, job.Errors).Should().Be(("invalid", 0, 2));

        var committed = await ImportTestCalls.JobAsync(
            await ImportTestCalls.CommitAsync(_data.AsSg(), job.Id, new ImportCommitRequest(AcceptWarnings: true, CreateMissingBuildings: true)));

        committed.Status.Should().Be("committed");
        (await ImportTestCalls.CountAsync(_data, "room")).Should().Be(2);
    }

    [Fact]
    public async Task SRS_INT_COM_05_uploads_that_race_with_the_same_key_leave_one_job_and_no_orphan()
    {
        var key = NewKey();
        string[] lines = [Line("BX", "100")];

        var answers = await Task.WhenAll(ImportTestCalls.UploadRoomsAsync(_data.AsSg(), lines, key), ImportTestCalls.UploadRoomsAsync(_data.AsSg(), lines, key));

        answers.Should().OnlyContain(a => a.StatusCode == HttpStatusCode.Accepted);
        var ids = await Task.WhenAll(answers.Select(a => ImportTestCalls.JobAsync(a)));
        ids.Select(j => j.Id).Distinct().Should().ContainSingle();
        (await ImportTestCalls.CountAsync(_data, "exchange_job")).Should().Be(1);
        (await ScalarAsync<long>("SELECT count(*) FROM exchange_job WHERE status = 'validating'")).Should().Be(0);
    }

    [Fact]
    public async Task SRS_DAT_06_a_preview_that_fails_on_a_row_names_the_row_and_keeps_no_file()
    {
        var client = ClientWithFailingRow(new InvalidOperationException("a defect in a handler"));

        var job = await ImportTestCalls.JobAsync(await ImportTestCalls.UploadRoomsAsync(client, [Line("BX", "100"), Line("BX", "101")]));

        job.Status.Should().Be("failed");
        job.Report!.Failure!.Code.Should().Be("exchange.import.failed");
        job.Report.Failure.Row.Should().Be(3);
        (await HasFileAsync(job.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task SRS_DAT_06_a_transient_failure_of_the_commit_leaves_the_job_validated_so_it_can_be_retried()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "100"), Line("BX", "101")]);
        var failing = ClientWithFailingRow(new PostgresException("could not serialize access", "ERROR", "ERROR", PostgresErrors.SerializationFailure));

        var refused = await ImportTestCalls.CommitAsync(failing, job.Id);

        await CalendarApiCalls.ExpectProblemAsync(refused, HttpStatusCode.ServiceUnavailable, "exchange.import.failed", Ct);
        refused.Headers.RetryAfter.Should().NotBeNull();
        (await StatusAsync(job.Id)).Should().Be("validated");
        (await ImportTestCalls.CountAsync(_data, "room")).Should().Be(0);

        (await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.AsSg(), job.Id))).Status.Should().Be("committed");
        (await ImportTestCalls.CountAsync(_data, "room")).Should().Be(2);
    }

    [Fact]
    public async Task SRS_DAT_06_a_deterministic_failure_of_the_commit_fails_the_job_at_its_row()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "100"), Line("BX", "101")]);

        var failed = await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(ClientWithFailingRow(new InvalidOperationException("a defect")), job.Id));

        failed.Status.Should().Be("failed");
        failed.Report!.Failure!.Row.Should().Be(3);
        (await HasFileAsync(job.Id)).Should().BeFalse();
        (await ImportTestCalls.CountAsync(_data, "room")).Should().Be(0);
    }

    [Fact]
    public async Task SRS_EXC_02_the_file_is_dropped_when_the_job_is_committed_or_stale()
    {
        var committed = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "100")]);
        (await HasFileAsync(committed.Id)).Should().BeTrue("a job that can still be committed keeps its file");
        (await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.AsSg(), committed.Id))).Status.Should().Be("committed");
        (await HasFileAsync(committed.Id)).Should().BeFalse();

        var stale = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "200")]);
        await _data.CreateRoomAsync((await ScalarAsync<Guid>("SELECT id FROM building WHERE code = 'BX'")), "200", capacity: 99);
        await CalendarApiCalls.ExpectProblemAsync(await ImportTestCalls.CommitAsync(_data.AsSg(), stale.Id), HttpStatusCode.Conflict, "exchange.import.stale", Ct);
        (await StatusAsync(stale.Id)).Should().Be("failed");
        (await HasFileAsync(stale.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task SRS_EXC_02_an_expired_job_read_by_its_initiator_loses_its_file_and_the_410_says_so()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "100")]);
        _data.Factory.Clock.Advance(TimeSpan.FromDays(8));

        var gone = await CalendarApiCalls.ExpectProblemAsync(await ImportTestCalls.GetAsync(_data.AsSg(), job.Id), HttpStatusCode.Gone, "exchange.job.expired", Ct);

        gone.Detail.Should().Contain("discarded");
        (await HasFileAsync(job.Id)).Should().BeFalse();
        (await StatusAsync(job.Id)).Should().Be("expired");
    }

    [Fact]
    public async Task SRS_EXC_02_an_upload_purges_the_expired_files_and_idempotency_rows_of_everyone()
    {
        var other = ImportTestCalls.ClientOf(_data, await CalendarTestData.SeedActorAsync(_data.Database), "general_secretariat");
        var key = NewKey();
        var old = await ImportTestCalls.UploadedAsync(other, [Line("BX", "100")], key);
        _data.Factory.Clock.Advance(TimeSpan.FromDays(8));
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync("UPDATE idempotency_request SET expires_at = now() - interval '1 minute' WHERE key = $1", key);
            await s.CommitAsync();
        }

        await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "101")]);

        (await HasFileAsync(old.Id)).Should().BeFalse();
        (await StatusAsync(old.Id)).Should().Be("expired");
        (await ScalarAsync<long>("SELECT count(*) FROM idempotency_request WHERE key = $1", key)).Should().Be(0);
    }

    [Fact]
    public async Task SRS_INT_COM_05_only_previews_spend_the_hourly_budget_so_a_replay_and_a_commit_still_answer()
    {
        var client = _data.AsSg();
        var key = NewKey();
        string[] lines = [Line("BX", "100")];
        var first = await ImportTestCalls.UploadedAsync(client, lines, key);
        for (var n = 1; n < 10; n++)
        {
            (await ImportTestCalls.UploadRoomsAsync(client, lines)).StatusCode.Should().Be(HttpStatusCode.Accepted, because: $"upload {n + 1}");
        }

        await CalendarApiCalls.ExpectProblemAsync(await ImportTestCalls.UploadRoomsAsync(client, lines), HttpStatusCode.TooManyRequests, "rate_limit.exceeded", Ct);

        using var replay = await ImportTestCalls.UploadRoomsAsync(client, lines, key);
        (await ImportTestCalls.JobAsync(replay)).Id.Should().Be(first.Id);
        replay.Headers.GetValues("Idempotent-Replayed").Should().Equal("true");
        (await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(client, first.Id))).Status.Should().Be("committed");
    }

    [Fact]
    public async Task SRS_INT_COM_05_the_same_file_under_another_name_with_the_same_key_is_another_request()
    {
        var key = NewKey();
        var csv = ImportTestCalls.Utf8(ImportTestCalls.RoomsCsv([Line("BX", "100")]));
        (await ImportTestCalls.UploadAsync(_data.AsSg(), "rooms", "rooms.csv", csv, key)).StatusCode.Should().Be(HttpStatusCode.Accepted);

        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.UploadAsync(_data.AsSg(), "rooms", "rooms-2.csv", csv, key), HttpStatusCode.UnprocessableEntity, "idempotency.key_reused", Ct);
    }

    [Fact]
    public async Task SRS_INT_SW_09_a_multipart_body_with_an_oversized_part_header_is_400_not_413()
    {
        var body = "--b\r\nContent-Disposition: form-data; name=\"file\"; filename=\"rooms.csv\"\r\nX-Padding: " + new string('x', 20_000)
            + "\r\n\r\ndata\r\n--b--\r\n";
        using var content = new ByteArrayContent(Encoding.ASCII.GetBytes(body));
        content.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/form-data; boundary=b");

        var response = await _data.AsSg().PostAsync("/api/v1/imports/rooms", content, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.BadRequest, "request.malformed", Ct);
    }

    [Fact]
    public async Task SRS_INT_SW_09_an_oversized_body_without_a_declared_length_is_413()
    {
        var file = new byte[11 * 1024 * 1024];
        Array.Fill(file, (byte)'a');
        using var form = new MultipartFormDataContent();
        var part = new StreamContent(new MemoryStream(file));
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(part, "file", "rooms.csv");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/imports/rooms") { Content = new UnknownLengthContent(form) };

        var response = await _data.AsSg().SendAsync(request, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, "request.payload_too_large", Ct);
    }

    /// <summary>Sends the inner content without a <c>Content-Length</c>, as a chunked upload would.</summary>
    private sealed class UnknownLengthContent : HttpContent
    {
        private readonly HttpContent _inner;

        public UnknownLengthContent(HttpContent inner)
        {
            _inner = inner;
            Headers.ContentType = inner.Headers.ContentType;
        }

        protected override Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context) => _inner.CopyToAsync(stream);

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    /// <summary>The rooms handler, except that applying one row throws.</summary>
    private sealed class FailingRowHandler(IRowHandler inner, int failingRow, Exception failure) : IRowHandler
    {
        public string Kind => inner.Kind;

        public string NaturalKey(ImportRow row) => inner.NaturalKey(row);

        public IEnumerable<string> DependsOn(ImportRow row) => inner.DependsOn(row);

        public Task<RowOutcome> ApplyAsync(IUnitOfWorkScope scope, ImportRow row, ImportContext context, CancellationToken ct) =>
            row.RowNumber == failingRow ? throw failure : inner.ApplyAsync(scope, row, context, ct);
    }
}
