using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Bookings.Public;
using Npgsql;

namespace Genesis.Api.Modules.Bookings.Application;

internal sealed class LedgerTransaction(IUnitOfWorkScope scope, Guid semesterId) : ILedgerTransaction
{
    // One statement for the whole batch. The arrays are bound as parameters; nothing is concatenated into the text.
    // Bulk loading with the copy protocol is not used: row-level security refuses it.
    private const string InsertSql =
        """
        INSERT INTO genesis.commitment (id, resource_kind, room_id, teacher_id, group_id, during, status, source_kind,
                                        occurrence_id, booking_id, proposal_id, semester_id, faculty_id, title, override_id,
                                        expires_at, created_by)
        SELECT id, resource_kind, room_id, teacher_id, group_id, tstzrange(starts, ends, '[)'), status, source_kind,
               occurrence_id, booking_id, proposal_id, semester_id, faculty_id, title, override_id, expires_at, $18
          FROM unnest($1::uuid[], $2::text[], $3::uuid[], $4::uuid[], $5::uuid[], $6::timestamptz[], $7::timestamptz[], $8::text[],
                      $9::text[], $10::uuid[], $11::uuid[], $12::uuid[], $13::uuid[], $14::uuid[], $15::text[], $16::uuid[], $17::timestamptz[])
               AS d(id, resource_kind, room_id, teacher_id, group_id, starts, ends, status, source_kind,
                    occurrence_id, booking_id, proposal_id, semester_id, faculty_id, title, override_id, expires_at)
        """;

    // Both are scoped to the ledger's semester: rows of another semester are left alone instead of aborting the transaction
    // on its semester lock. A hold past its expiry is not confirmed, even before the expiry job has swept it.
    private const string ConfirmSql =
        """
        UPDATE genesis.commitment SET status = 'confirmed', expires_at = NULL
         WHERE source_kind = $1 AND source_id = $2 AND semester_id = $3 AND status = 'held'
           AND (expires_at IS NULL OR expires_at > now())
        """;

    private const string CancelSql =
        """
        UPDATE genesis.commitment SET status = 'cancelled', cancelled_at = now()
         WHERE source_kind = $1 AND source_id = $2 AND semester_id = $3 AND status <> 'cancelled'
        """;

    // Rows under a force-majeure override are active too: the deferred coverage trigger refuses at commit any overlap
    // with them that is not the approved pair, so the re-check reports them and lets the caller tell them apart.
    private const string OverlapSql =
        """
        SELECT c.id, c.resource_kind, c.resource_id, lower(c.during), upper(c.during), c.status, c.override_id
          FROM genesis.commitment c
          JOIN unnest($1::text[], $2::uuid[], $3::timestamptz[], $4::timestamptz[]) AS p(kind, resource_id, starts, ends)
            ON c.resource_kind = p.kind AND c.resource_id = p.resource_id AND c.during && tstzrange(p.starts, p.ends, '[)')
         WHERE c.status <> 'cancelled'
         ORDER BY c.id
        """;

    public IUnitOfWorkScope Scope => scope;

    public async Task<int> InsertBatchAsync(IReadOnlyList<CommitmentDraft> drafts, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        if (drafts.Count == 0)
        {
            return 0;
        }

        foreach (var draft in drafts)
        {
            Validate(draft);
        }

        return await RunAsync(
            InsertSql,
            [
                drafts.Select(d => d.Id ?? Guid.CreateVersion7()).ToArray(),
                drafts.Select(d => d.ResourceKind).ToArray(),
                drafts.Select(d => d.ResourceKind == "room" ? d.ResourceId : (Guid?)null).ToArray(),
                drafts.Select(d => d.ResourceKind == "teacher" ? d.ResourceId : (Guid?)null).ToArray(),
                drafts.Select(d => d.ResourceKind == "group" ? d.ResourceId : (Guid?)null).ToArray(),
                drafts.Select(d => d.Start.UtcDateTime).ToArray(),
                drafts.Select(d => d.End.UtcDateTime).ToArray(),
                drafts.Select(d => d.Status).ToArray(),
                drafts.Select(d => d.SourceKind).ToArray(),
                drafts.Select(d => d.SourceKind == "occurrence" ? d.SourceId : (Guid?)null).ToArray(),
                drafts.Select(d => d.SourceKind is not ("occurrence" or "proposal") ? d.SourceId : (Guid?)null).ToArray(),
                drafts.Select(d => d.SourceKind == "proposal" ? d.SourceId : (Guid?)null).ToArray(),
                drafts.Select(d => d.SemesterId).ToArray(),
                drafts.Select(d => d.FacultyId).ToArray(),
                drafts.Select(d => d.Title).ToArray(),
                drafts.Select(d => d.OverrideId).ToArray(),
                drafts.Select(d => d.ExpiresAt?.UtcDateTime).ToArray(),
                scope.Context.UserId,
            ],
            ct);
    }

    public Task<int> ConfirmHeldAsync(string sourceKind, Guid sourceId, CancellationToken ct = default) =>
        RunAsync(ConfirmSql, [sourceKind, sourceId, semesterId], ct);

    public Task<int> CancelBySourceAsync(string sourceKind, Guid sourceId, CancellationToken ct = default) =>
        RunAsync(CancelSql, [sourceKind, sourceId, semesterId], ct);

    public async Task<IReadOnlyList<CommitmentOverlap>> FindOverlapsAsync(IReadOnlyList<CommitmentDraft> probes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(probes);
        var overlaps = new List<CommitmentOverlap>();
        if (probes.Count == 0)
        {
            return overlaps;
        }

        foreach (var probe in probes)
        {
            ValidateProbe(probe);
        }

        ThrowIfFailed();
        try
        {
            await using var command = new NpgsqlCommand(OverlapSql, scope.Connection, scope.Transaction);
            command.Parameters.Add(new NpgsqlParameter { Value = probes.Select(p => p.ResourceKind).ToArray() });
            command.Parameters.Add(new NpgsqlParameter { Value = probes.Select(p => p.ResourceId).ToArray() });
            command.Parameters.Add(new NpgsqlParameter { Value = probes.Select(p => p.Start.UtcDateTime).ToArray() });
            command.Parameters.Add(new NpgsqlParameter { Value = probes.Select(p => p.End.UtcDateTime).ToArray() });
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                overlaps.Add(new CommitmentOverlap(
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetGuid(2),
                    new DateTimeOffset(reader.GetDateTime(3), TimeSpan.Zero),
                    new DateTimeOffset(reader.GetDateTime(4), TimeSpan.Zero),
                    reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetGuid(6)));
            }
        }
        catch (Exception exception)
        {
            scope.MarkFailed();
            if (LedgerErrors.Translate(exception) is { } conflict)
            {
                throw conflict;
            }

            throw;
        }

        return overlaps;
    }

    public async Task CommitAsync(CancellationToken ct = default)
    {
        ThrowIfFailed();
        try
        {
            await scope.CommitAsync(ct);
        }
        catch (Exception exception) when (LedgerErrors.Translate(exception) is { } conflict)
        {
            // The deferred override-coverage check fires here, not at the statement (F12).
            throw conflict;
        }
    }

    public ValueTask DisposeAsync() => scope.DisposeAsync();

    private static readonly string[] SourceKinds = ["occurrence", "event", "exam", "maintenance", "hold", "proposal"];

    // The registry's own checks, repeated here so a malformed draft is refused before any SQL runs.
    private void Validate(CommitmentDraft draft)
    {
        ValidateProbe(draft);
        if (draft.SemesterId != semesterId)
        {
            throw new ArgumentException($"A commitment of semester {draft.SemesterId} cannot be written in the ledger of semester {semesterId}.", nameof(draft));
        }

        if (draft.Status is not ("held" or "confirmed"))
        {
            throw new ArgumentException($"A commitment is written as held or confirmed, not '{draft.Status}'.", nameof(draft));
        }

        if (!SourceKinds.Contains(draft.SourceKind, StringComparer.Ordinal))
        {
            throw new ArgumentException($"Unknown source kind '{draft.SourceKind}'.", nameof(draft));
        }

        if (draft.Status == "confirmed" && draft.ExpiresAt is not null)
        {
            throw new ArgumentException("A confirmed commitment does not expire.", nameof(draft));
        }

        if (draft.SourceKind == "proposal" && draft.Status == "confirmed")
        {
            throw new ArgumentException("A proposal's place is only held; it is confirmed through its occurrence.", nameof(draft));
        }

        if (draft.OverrideId is not null && draft.ResourceKind != "group")
        {
            throw new ArgumentException("A force-majeure override covers only group commitments.", nameof(draft));
        }
    }

    private static void ValidateProbe(CommitmentDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.ResourceKind is not ("room" or "teacher" or "group"))
        {
            throw new ArgumentException($"Unknown resource kind '{draft.ResourceKind}'.", nameof(draft));
        }

        if (draft.Start >= draft.End)
        {
            throw new ArgumentException($"A commitment needs a non-empty interval; {draft.Start:O} is not before {draft.End:O}.", nameof(draft));
        }
    }

    private async Task<int> RunAsync(string sql, object?[] values, CancellationToken ct)
    {
        ThrowIfFailed();
        try
        {
            await using var command = new NpgsqlCommand(sql, scope.Connection, scope.Transaction);
            foreach (var value in values)
            {
                command.Parameters.Add(new NpgsqlParameter { Value = value ?? DBNull.Value });
            }

            return await command.ExecuteNonQueryAsync(ct);
        }
        catch (Exception exception)
        {
            scope.MarkFailed();
            if (LedgerErrors.Translate(exception) is { } conflict)
            {
                throw conflict;
            }

            throw;
        }
    }

    // A statement that fails aborts the PostgreSQL transaction, and COMMIT would then roll back silently, so every failure
    // marks the scope failed and no later call may report success for work that is gone.
    private void ThrowIfFailed()
    {
        if (scope.IsFailed)
        {
            throw new InvalidOperationException("The ledger transaction already failed; it can only be rolled back.");
        }
    }
}
