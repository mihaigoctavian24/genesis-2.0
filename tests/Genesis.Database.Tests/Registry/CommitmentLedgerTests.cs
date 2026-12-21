using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Audit.Application;
using Genesis.Api.Modules.Audit.Public;
using Genesis.Api.Modules.Bookings.Application;
using Genesis.Api.Modules.Bookings.Public;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Genesis.Database.Tests.Registry;

/// <summary>
/// The commitment ledger of module Bookings (D-21, N-04, SRS-NFR-SAF-05): the semester lock comes first, the batch goes in
/// through one unnest statement, and every refusal of the registry becomes a typed conflict.
/// </summary>
public sealed class CommitmentLedgerTests(PostgresFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly AuditWriter Writer = new();

    private static CommitmentLedger LedgerOver(NpgsqlDataSource dataSource) =>
        new(new UnitOfWork(dataSource, [new AuditInterceptorFactory(Writer)]));

    private static NpgsqlDataSource ApiSource(ScratchClone clone) => NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));

    private static CommitmentDraft Draft(Scenario sc, string kind, Guid resource, int hour, string status = "confirmed", string source = "event", Guid? sourceId = null, Guid? faculty = null, DateTime? from = null)
    {
        var start = from ?? SqlHelpers.At(20, hour, 0);
        return new CommitmentDraft(kind, resource, start, start.AddMinutes(80), status, source, sourceId ?? sc.EventBooking, sc.OpenSemester, faculty ?? sc.F1, "Ledger test",
            ExpiresAt: status == "held" ? DateTimeOffset.UtcNow.AddDays(1) : null);
    }

    private static async Task<List<object?[]>> RowsAsync(ScratchClone clone, string sql, params object?[] args)
    {
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);
        return await s.RowsAsync(sql, args);
    }

    [Fact]
    public async Task Ledger_a_batch_of_three_resources_is_written_in_one_statement()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_a_batch_of_three_resources_is_written_in_one_statement));
        var sc = clone.Data;
        Guid group;
        await using (var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator))
        {
            await s.LockAsync(sc.OpenSemester);
            group = await sc.NewLeafGroupAsync(s);
            await s.CommitAsync();
        }

        await using var dataSource = ApiSource(clone);
        await using (var tx = await LedgerOver(dataSource).BeginAsync(sc.OpenSemester, TestRlsContextProvider.ForFaculties(sc.User1, sc.F1), Ct))
        {
            var written = await tx.InsertBatchAsync(
                [Draft(sc, "room", sc.Room1, 8), Draft(sc, "teacher", sc.Teacher1, 8), Draft(sc, "group", group, 8)], Ct);
            written.Should().Be(3);
            await tx.CommitAsync(Ct);
        }

        var rows = await RowsAsync(clone, "SELECT resource_kind, created_by FROM commitment WHERE semester_id = $1 AND title = 'Ledger test' ORDER BY resource_kind", sc.OpenSemester);
        rows.Select(r => (string)r[0]!).Should().Equal("group", "room", "teacher");
        rows.Should().OnlyContain(r => (Guid)r[1]! == sc.User1);
    }

    [Fact]
    public async Task Ledger_an_overlapping_batch_is_a_typed_overlap_conflict()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_an_overlapping_batch_is_a_typed_overlap_conflict));
        var sc = clone.Data;
        await using var dataSource = ApiSource(clone);
        var context = TestRlsContextProvider.ForFaculties(sc.User1, sc.F1);
        var ledger = LedgerOver(dataSource);

        await using (var first = await ledger.BeginAsync(sc.OpenSemester, context, Ct))
        {
            await first.InsertBatchAsync([Draft(sc, "room", sc.Room1, 9)], Ct);
            await first.CommitAsync(Ct);
        }

        await using var second = await ledger.BeginAsync(sc.OpenSemester, context, Ct);
        var error = await Assert.ThrowsAsync<CommitmentConflictException>(() => second.InsertBatchAsync([Draft(sc, "room", sc.Room1, 9, from: SqlHelpers.At(20, 9, 30))], Ct));
        error.Code.Should().Be(ErrorCodes.CommitmentOverlap);
        error.ConstraintName.Should().Be("commitment_no_overlap");
        error.SqlState.Should().Be("23P01");
        error.IsRetryable.Should().BeFalse();
    }

    [Fact]
    public async Task Ledger_after_a_caught_refusal_the_transaction_cannot_commit_and_nothing_persists()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_after_a_caught_refusal_the_transaction_cannot_commit_and_nothing_persists));
        var sc = clone.Data;
        await using var dataSource = ApiSource(clone);
        var context = TestRlsContextProvider.ForFaculties(sc.User1, sc.F1);
        var ledger = LedgerOver(dataSource);

        await using (var first = await ledger.BeginAsync(sc.OpenSemester, context, Ct))
        {
            await first.InsertBatchAsync([Draft(sc, "room", sc.Room1, 9)], Ct);
            await first.CommitAsync(Ct);
        }

        await using (var tx = await ledger.BeginAsync(sc.OpenSemester, context, Ct))
        {
            await tx.InsertBatchAsync([Draft(sc, "teacher", sc.Teacher1, 9) with { Title = "Lost write" }], Ct);
            var conflict = await Assert.ThrowsAsync<CommitmentConflictException>(() => tx.InsertBatchAsync([Draft(sc, "room", sc.Room1, 9)], Ct));
            conflict.Code.Should().Be(ErrorCodes.CommitmentOverlap);

            await Assert.ThrowsAsync<InvalidOperationException>(() => tx.FindOverlapsAsync([Draft(sc, "room", sc.Room2, 9)], Ct));
            await Assert.ThrowsAsync<InvalidOperationException>(() => tx.CommitAsync(Ct));
            await Assert.ThrowsAsync<InvalidOperationException>(() => tx.Scope.CommitAsync(Ct));
        }

        (await RowsAsync(clone, "SELECT 1 FROM commitment WHERE title = 'Lost write'")).Should().BeEmpty();
    }

    [Fact]
    public async Task Ledger_another_faculty_is_refused_as_forbidden_not_as_an_overlap()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_another_faculty_is_refused_as_forbidden_not_as_an_overlap));
        var sc = clone.Data;
        await using var dataSource = ApiSource(clone);

        await using var tx = await LedgerOver(dataSource).BeginAsync(sc.OpenSemester, TestRlsContextProvider.ForFaculties(sc.User2, sc.F2), Ct);
        var error = await Assert.ThrowsAsync<CommitmentConflictException>(() => tx.InsertBatchAsync([Draft(sc, "room", sc.Room1, 10, faculty: sc.F1)], Ct));
        error.Code.Should().Be(ErrorCodes.CommitmentForbidden);
        error.SqlState.Should().Be("42501");
    }

    [Fact]
    public async Task Ledger_a_draft_of_another_semester_is_refused_before_any_sql()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_a_draft_of_another_semester_is_refused_before_any_sql));
        var sc = clone.Data;
        await using var dataSource = ApiSource(clone);

        await using var tx = await LedgerOver(dataSource).BeginAsync(sc.OpenSemester, TestRlsContextProvider.ForFaculties(sc.User1, sc.F1), Ct);
        var foreign = Draft(sc, "room", sc.Room1, 10) with { SemesterId = sc.ArchivedSemester };
        await Assert.ThrowsAsync<ArgumentException>(() => tx.InsertBatchAsync([foreign], Ct));
    }

    [Fact]
    public async Task Ledger_malformed_drafts_are_refused_before_any_sql()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_malformed_drafts_are_refused_before_any_sql));
        var sc = clone.Data;
        await using var dataSource = ApiSource(clone);
        var valid = Draft(sc, "room", sc.Room1, 15);
        CommitmentDraft[] malformed =
        [
            valid with { End = valid.Start },
            valid with { End = valid.Start.AddMinutes(-10) },
            valid with { SourceKind = "booking" },
            valid with { ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) },
            valid with { SourceKind = "proposal" },
            valid with { OverrideId = Guid.CreateVersion7() },
            valid with { ResourceKind = "building" },
        ];

        await using var tx = await LedgerOver(dataSource).BeginAsync(sc.OpenSemester, TestRlsContextProvider.ForFaculties(sc.User1, sc.F1), Ct);
        foreach (var draft in malformed)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => tx.InsertBatchAsync([draft], Ct));
        }

        await Assert.ThrowsAsync<ArgumentException>(() => tx.FindOverlapsAsync([valid with { End = valid.Start.AddMinutes(-10) }], Ct));

        // Nothing reached the server, so the transaction is still healthy.
        (await tx.InsertBatchAsync([valid], Ct)).Should().Be(1);
        await tx.CommitAsync(Ct);
    }

    [Fact]
    public async Task Ledger_a_check_or_foreign_key_refusal_of_the_registry_is_a_typed_invalid_conflict()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_a_check_or_foreign_key_refusal_of_the_registry_is_a_typed_invalid_conflict));
        var sc = clone.Data;
        await using var dataSource = ApiSource(clone);
        var ledger = LedgerOver(dataSource);
        var context = TestRlsContextProvider.ForFaculties(sc.User1, sc.F1);

        await using (var tx = await ledger.BeginAsync(sc.OpenSemester, context, Ct))
        {
            var error = await Assert.ThrowsAsync<CommitmentConflictException>(() => tx.InsertBatchAsync([Draft(sc, "group", sc.YearGroup, 15)], Ct));
            error.Code.Should().Be(ErrorCodes.CommitmentInvalid);
            error.SqlState.Should().Be("23514");
            error.ConstraintName.Should().Be("commitment_leaf_group");
        }

        await using (var tx = await ledger.BeginAsync(sc.OpenSemester, context, Ct))
        {
            var error = await Assert.ThrowsAsync<CommitmentConflictException>(() => tx.InsertBatchAsync([Draft(sc, "room", Guid.CreateVersion7(), 15)], Ct));
            error.Code.Should().Be(ErrorCodes.CommitmentInvalid);
            error.SqlState.Should().Be("23503");
            error.ConstraintName.Should().StartWith("commitment_");
        }
    }

    [Fact]
    public async Task Ledger_the_lock_is_taken_first_and_serializes_the_same_semester_only()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_the_lock_is_taken_first_and_serializes_the_same_semester_only));
        var sc = clone.Data;
        var other = Guid.CreateVersion7();
        await using (var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync(
                "INSERT INTO semester (id, academic_year_id, number, start_date, end_date, status) " +
                "SELECT $1, academic_year_id, 1, '2026-10-01', '2027-02-15', 'teaching' FROM semester WHERE id = $2",
                other, sc.OpenSemester);
            await s.CommitAsync();
        }

        await using var dataSource = ApiSource(clone);
        var ledger = LedgerOver(dataSource);
        var context = TestRlsContextProvider.ForFaculties(sc.User1, sc.F1);

        await using var first = await ledger.BeginAsync(sc.OpenSemester, context, Ct);
        var blocked = ledger.BeginAsync(sc.OpenSemester, context, Ct);
        await using var elsewhere = await ledger.BeginAsync(other, context, Ct);

        await Task.Delay(500, Ct);
        blocked.IsCompleted.Should().BeFalse("the second transaction on the same semester waits for the lock");

        await first.CommitAsync(Ct);
        await using var second = await blocked.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        second.Should().NotBeNull();
    }

    [Fact]
    public async Task Ledger_a_lock_wait_past_the_lock_timeout_is_a_retryable_semester_busy_conflict()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_a_lock_wait_past_the_lock_timeout_is_a_retryable_semester_busy_conflict));
        var sc = clone.Data;
        await using var dataSource = ApiSource(clone);
        var options = Options.Create(new PersistenceOptions { LockTimeout = TimeSpan.FromMilliseconds(300) });
        var ledger = new CommitmentLedger(new UnitOfWork(dataSource, [], options));
        var context = TestRlsContextProvider.ForFaculties(sc.User1, sc.F1);

        await using var holder = await ledger.BeginAsync(sc.OpenSemester, context, Ct);
        var started = DateTimeOffset.UtcNow;
        var error = await Assert.ThrowsAsync<CommitmentConflictException>(() => ledger.BeginAsync(sc.OpenSemester, context, Ct));

        error.Code.Should().Be(ErrorCodes.CommitmentSemesterBusy);
        error.SqlState.Should().Be("55P03");
        error.IsRetryable.Should().BeTrue();
        (DateTimeOffset.UtcNow - started).Should().BeLessThan(TimeSpan.FromSeconds(5), "the wait is bounded by the lock timeout");

        // The holder is unaffected and the waiter's connection went back to the pool.
        await holder.InsertBatchAsync([Draft(sc, "room", sc.Room1, 14)], Ct);
        await holder.CommitAsync(Ct);
        await using var next = await ledger.BeginAsync(sc.OpenSemester, context, Ct);
        next.Should().NotBeNull();
    }

    [Fact]
    public async Task Ledger_confirm_cancel_and_find_overlaps()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_confirm_cancel_and_find_overlaps));
        var sc = clone.Data;
        await using var dataSource = ApiSource(clone);
        var context = TestRlsContextProvider.ForFaculties(sc.User1, sc.F1);
        var ledger = LedgerOver(dataSource);

        await using (var tx = await ledger.BeginAsync(sc.OpenSemester, context, Ct))
        {
            await tx.InsertBatchAsync([Draft(sc, "room", sc.Room1, 8, "held"), Draft(sc, "teacher", sc.Teacher1, 8, "held")], Ct);
            (await tx.ConfirmHeldAsync("event", sc.EventBooking, Ct)).Should().Be(2);
            (await tx.ConfirmHeldAsync("event", sc.EventBooking, Ct)).Should().Be(0);
            await tx.CommitAsync(Ct);
        }

        var confirmed = await RowsAsync(clone, "SELECT status, expires_at FROM commitment WHERE source_id = $1", sc.EventBooking);
        confirmed.Should().HaveCount(2).And.OnlyContain(r => (string)r[0]! == "confirmed" && r[1] == null);

        await using (var tx = await ledger.BeginAsync(sc.OpenSemester, context, Ct))
        {
            var overlaps = await tx.FindOverlapsAsync([Draft(sc, "room", sc.Room1, 8, from: SqlHelpers.At(20, 8, 30)), Draft(sc, "room", sc.Room2, 8)], Ct);
            overlaps.Should().ContainSingle().Which.ResourceId.Should().Be(sc.Room1);
            (await tx.FindOverlapsAsync([Draft(sc, "room", sc.Room1, 12)], Ct)).Should().BeEmpty();

            (await tx.CancelBySourceAsync("event", sc.EventBooking, Ct)).Should().Be(2);
            (await tx.FindOverlapsAsync([Draft(sc, "room", sc.Room1, 8)], Ct)).Should().BeEmpty();
            await tx.CommitAsync(Ct);
        }

        var cancelled = await RowsAsync(clone, "SELECT status, cancelled_at FROM commitment WHERE source_id = $1", sc.EventBooking);
        cancelled.Should().OnlyContain(r => (string)r[0]! == "cancelled" && r[1] != null);
    }

    [Fact]
    public async Task Ledger_find_overlaps_reports_a_row_under_an_override_that_the_commit_would_refuse()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_find_overlaps_reports_a_row_under_an_override_that_the_commit_would_refuse));
        var sc = clone.Data;
        Guid group, covered, overrideId;
        await using (var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator))
        {
            await s.LockAsync(sc.OpenSemester);
            group = await sc.NewLeafGroupAsync(s);
            var seriesA = await sc.NewSeriesAsync(s);
            var seriesB = await sc.NewSeriesAsync(s);
            var occurrenceA = await sc.NewOccurrenceAsync(s, seriesA, 3, SqlHelpers.At(10, 10, 0), SqlHelpers.At(10, 11, 20), sc.Room1);
            var occurrenceB = await sc.NewOccurrenceAsync(s, seriesB, 3, SqlHelpers.At(10, 10, 30), SqlHelpers.At(10, 11, 50), sc.Room2);
            overrideId = await sc.NewGroupOverrideAsync(s, seriesA, seriesB, 1L << 2, group, "approved");
            await sc.InsertCommitmentAsync(s, "group", group, SqlHelpers.At(10, 10, 0), SqlHelpers.At(10, 11, 20), occurrence: occurrenceA);
            covered = await sc.InsertCommitmentAsync(s, "group", group, SqlHelpers.At(10, 10, 30), SqlHelpers.At(10, 11, 50), occurrence: occurrenceB, overrideId: overrideId);
            await s.CommitAsync();
        }

        // Overlaps only the overridden row, so the exclusion constraint lets it in; the deferred coverage check does not.
        var probe = Draft(sc, "group", group, 11, source: "exam", sourceId: sc.ExamBooking, from: SqlHelpers.At(10, 11, 30));
        await using var dataSource = ApiSource(clone);
        await using var tx = await LedgerOver(dataSource).BeginAsync(sc.OpenSemester, TestRlsContextProvider.ForFaculties(sc.User1, sc.F1), Ct);

        var overlap = (await tx.FindOverlapsAsync([probe], Ct)).Should().ContainSingle().Subject;
        overlap.CommitmentId.Should().Be(covered);
        overlap.OverrideId.Should().Be(overrideId);

        await tx.InsertBatchAsync([probe], Ct);
        var error = await Assert.ThrowsAsync<CommitmentConflictException>(() => tx.CommitAsync(Ct));
        error.Code.Should().Be(ErrorCodes.CommitmentOverrideCoverage);
    }

    [Fact]
    public async Task Ledger_an_expired_hold_is_not_confirmed()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_an_expired_hold_is_not_confirmed));
        var sc = clone.Data;
        await using var dataSource = ApiSource(clone);
        var context = TestRlsContextProvider.ForFaculties(sc.User1, sc.F1);
        var ledger = LedgerOver(dataSource);

        await using (var tx = await ledger.BeginAsync(sc.OpenSemester, context, Ct))
        {
            await tx.InsertBatchAsync([Draft(sc, "room", sc.Room2, 16, "held") with { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-5) }], Ct);
            await tx.CommitAsync(Ct);
        }

        await using (var tx = await ledger.BeginAsync(sc.OpenSemester, context, Ct))
        {
            (await tx.ConfirmHeldAsync("event", sc.EventBooking, Ct)).Should().Be(0);
            await tx.CommitAsync(Ct);
        }

        var rows = await RowsAsync(clone, "SELECT status FROM commitment WHERE source_id = $1", sc.EventBooking);
        rows.Should().ContainSingle().Which[0].Should().Be("held");
    }

    [Fact]
    public async Task Ledger_cancel_and_confirm_leave_the_rows_of_another_semester_alone()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_cancel_and_confirm_leave_the_rows_of_another_semester_alone));
        var sc = clone.Data;
        var other = Guid.CreateVersion7();
        var otherBooking = Guid.CreateVersion7();
        await using (var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync(
                "INSERT INTO semester (id, academic_year_id, number, start_date, end_date, status) " +
                "SELECT $1, academic_year_id, 1, '2026-10-01', '2027-02-15', 'teaching' FROM semester WHERE id = $2",
                other, sc.OpenSemester);
            // The commitment's source must belong to the same semester (commitment_source_consistent), so the other
            // semester gets its own booking; without the ledger's semester filter, confirm/cancel would reach this row
            // and the database would refuse the write with GN001 (the lock of the other semester is not held).
            await s.ExecAsync(
                "INSERT INTO booking (id, semester_id, room_id, kind, title, pattern_kind, starts_at, ends_at, status, requested_by, requesting_faculty_id) " +
                "VALUES ($1, $2, $3, 'event', 'Other event', 'single', '2027-03-17T08:00:00Z', '2027-03-17T09:20:00Z', 'confirmed', $4, $5)",
                otherBooking, other, sc.Room2, sc.User1, sc.F1);
            await s.LockAsync(other);
            await sc.InsertCommitmentAsync(s, "room", sc.Room2, SqlHelpers.At(17, 8, 0), SqlHelpers.At(17, 9, 20), "held", booking: otherBooking, semester: other);
            await s.CommitAsync();
        }

        await using var dataSource = ApiSource(clone);
        await using (var tx = await LedgerOver(dataSource).BeginAsync(sc.OpenSemester, TestRlsContextProvider.ForFaculties(sc.User1, sc.F1), Ct))
        {
            (await tx.ConfirmHeldAsync("event", otherBooking, Ct)).Should().Be(0);
            (await tx.CancelBySourceAsync("event", otherBooking, Ct)).Should().Be(0);
            await tx.CommitAsync(Ct);
        }

        var rows = await RowsAsync(clone, "SELECT status FROM commitment WHERE semester_id = $1", other);
        rows.Should().ContainSingle().Which[0].Should().Be("held");
    }

    [Fact]
    public async Task Ledger_an_uncovered_group_overlap_is_refused_at_commit_as_override_coverage()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_an_uncovered_group_overlap_is_refused_at_commit_as_override_coverage));
        var sc = clone.Data;
        Guid group, occurrenceA, occurrenceB, overrideId;
        await using (var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator))
        {
            await s.LockAsync(sc.OpenSemester);
            group = await sc.NewLeafGroupAsync(s);
            var seriesA = await sc.NewSeriesAsync(s);
            var seriesB = await sc.NewSeriesAsync(s);
            occurrenceA = await sc.NewOccurrenceAsync(s, seriesA, 3, SqlHelpers.At(10, 10, 0), SqlHelpers.At(10, 11, 20), sc.Room1);
            occurrenceB = await sc.NewOccurrenceAsync(s, seriesB, 3, SqlHelpers.At(10, 10, 30), SqlHelpers.At(10, 11, 50), sc.Room2);
            overrideId = await sc.NewGroupOverrideAsync(s, seriesA, seriesB, 1L << 2, group, "requested");
            await s.CommitAsync();
        }

        await using var dataSource = ApiSource(clone);
        await using var tx = await LedgerOver(dataSource).BeginAsync(sc.OpenSemester, TestRlsContextProvider.ForFaculties(sc.User1, sc.F1), Ct);
        await tx.InsertBatchAsync(
            [
                Draft(sc, "group", group, 10, source: "occurrence", sourceId: occurrenceA, from: SqlHelpers.At(10, 10, 0)),
                Draft(sc, "group", group, 10, source: "occurrence", sourceId: occurrenceB, from: SqlHelpers.At(10, 10, 30)) with { OverrideId = overrideId },
            ],
            Ct);

        var error = await Assert.ThrowsAsync<CommitmentConflictException>(() => tx.CommitAsync(Ct));
        error.Code.Should().Be(ErrorCodes.CommitmentOverrideCoverage);
        error.ConstraintName.Should().Be("commitment_override_coverage");
    }

    [Fact]
    public async Task Ledger_a_write_outside_a_ledger_transaction_is_a_typed_semester_lock_error()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_a_write_outside_a_ledger_transaction_is_a_typed_semester_lock_error));
        var sc = clone.Data;
        await using var dataSource = ApiSource(clone);

        var plain = await new UnitOfWork(dataSource, []).BeginAsync(TestRlsContextProvider.ForFaculties(sc.User1, sc.F1), ct: Ct);
        await using var tx = new LedgerTransaction(plain, sc.OpenSemester);
        var error = await Assert.ThrowsAsync<CommitmentConflictException>(() => tx.InsertBatchAsync([Draft(sc, "room", sc.Room1, 11)], Ct));
        error.Code.Should().Be(ErrorCodes.CommitmentSemesterLockMissing);
        error.SqlState.Should().Be("GN001");
    }

    [Fact]
    public async Task Ledger_an_audit_event_commits_in_the_same_transaction()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(Ledger_an_audit_event_commits_in_the_same_transaction));
        var sc = clone.Data;
        await using var dataSource = ApiSource(clone);
        var ledger = LedgerOver(dataSource);
        var context = TestRlsContextProvider.ForFaculties(sc.User1, sc.F1);

        await using (var rolledBack = await ledger.BeginAsync(sc.OpenSemester, context, Ct))
        {
            await rolledBack.InsertBatchAsync([Draft(sc, "room", sc.Room1, 13)], Ct);
            await Writer.WriteAsync(rolledBack.Scope, new AuditEntry("publish", "timetable_version", sc.Version1, sc.F1), Ct);
        }

        (await RowsAsync(clone, "SELECT 1 FROM commitment WHERE title = 'Ledger test'")).Should().BeEmpty();
        (await RowsAsync(clone, "SELECT 1 FROM audit_event WHERE action = 'publish'")).Should().BeEmpty();

        await using (var committed = await ledger.BeginAsync(sc.OpenSemester, context, Ct))
        {
            await committed.InsertBatchAsync([Draft(sc, "room", sc.Room1, 13)], Ct);
            await Writer.WriteAsync(committed.Scope, new AuditEntry("publish", "timetable_version", sc.Version1, sc.F1), Ct);
            await committed.CommitAsync(Ct);
        }

        (await RowsAsync(clone, "SELECT 1 FROM commitment WHERE title = 'Ledger test'")).Should().HaveCount(1);
        var audit = (await RowsAsync(clone, "SELECT semester_id FROM audit_event WHERE action = 'publish'")).Should().ContainSingle().Subject;
        audit[0].Should().Be(sc.OpenSemester, "an event written in a ledger scope belongs to the ledger's semester");
    }
}
