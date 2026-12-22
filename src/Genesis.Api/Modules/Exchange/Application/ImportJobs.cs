using System.Security.Cryptography;
using System.Text.Json;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Idempotency;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Infrastructure.RateLimiting;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Api.Modules.Exchange.Domain;
using Genesis.Api.Modules.Exchange.Persistence;
using Genesis.Api.Modules.Exchange.Readers;
using Genesis.Api.Modules.Exchange.Templates;
using Genesis.Contracts.Exchange;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Genesis.Api.Modules.Exchange.Application;

/// <summary>An upload as the endpoint read it.</summary>
/// <param name="Filename">The name of the uploaded file.</param>
/// <param name="Content">The bytes of the file.</param>
/// <param name="Separator">The CSV separator fixed in the form, as text.</param>
/// <param name="FacultyId">The faculty the import is for.</param>
/// <param name="SemesterId">The semester the import is for.</param>
/// <param name="CreateMissingBuildings">Whether rooms in an unknown building create it.</param>
internal sealed record ImportUpload(string Filename, byte[] Content, string? Separator, Guid? FacultyId, Guid? SemesterId, bool CreateMissingBuildings);

/// <summary>A job as the endpoints read it: every column but the uploaded file.</summary>
internal sealed record JobView(
    Guid Id,
    string Kind,
    string Status,
    string? Filename,
    Guid? FacultyId,
    Guid? SemesterId,
    string ParametersJson,
    string? ReportJson,
    Guid RequestedBy,
    DateTimeOffset? FinishedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset CreatedAt);

/// <summary>
/// The import jobs behind the endpoints. Until the job runner exists (D-35) the validation and the commit run in the request, so
/// the 202 already carries the final state.
/// </summary>
/// <remarks>
/// <para>An upload previews the rows in a scope that is never committed, then writes the job, in its final state, in the same
/// transaction as its idempotency row; a request that fails or is cancelled before that leaves no job behind.</para>
/// <para>A commit claims the job inside the transaction that applies the rows (<c>validated</c>/<c>invalid</c> to <c>committing</c>):
/// the row lock it takes lasts until that transaction ends, so a concurrent commit waits and then finds the job committed, or
/// claimable again when the first one rolled back. Every later state write names the state it expects.</para>
/// <para>The uploaded file is personal data (D-48). It is dropped when the job is committed, fails or is found expired, and every
/// upload also drops a batch of files and idempotency rows that have expired; the scheduled purge comes with the job runner.</para>
/// </remarks>
internal sealed class ImportJobs(
    IUnitOfWork unitOfWork,
    ICallerContext caller,
    ISemesterService semesters,
    ImportPipeline pipeline,
    ImportHandlers handlers,
    IIdempotencyStore idempotency,
    ImportRateLimiter limiter,
    TimeProvider clock,
    ILogger<ImportJobs> logger)
{
    /// <summary>The largest file an import accepts.</summary>
    public const int MaxFileBytes = 10 * 1024 * 1024;

    /// <summary>The time a job and its file are kept.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    /// <summary>The most expired jobs and idempotency rows one upload purges.</summary>
    internal const int PurgeBatch = 100;

    /// <summary>The seconds a client waits before retrying an import stopped by a transient database failure.</summary>
    private const int RetryAfterSeconds = 5;

    private static readonly string[] Committable = [JobStatus.Validated, JobStatus.Invalid];

    private static readonly JsonSerializerOptions StoredJson = new(JsonSerializerDefaults.Web);

    /// <summary>The template workbook of <paramref name="kind"/>, or the refusal.</summary>
    public async Task<(byte[]? Template, IResult? Refusal)> TemplateAsync(string kind, CancellationToken ct)
    {
        if (TemplateDefinitions.Find(kind) is not { } definition)
        {
            return (null, UndisclosedResource.NotFound());
        }

        if (await RefuseRolesAsync(kind, null, ct) is { } refusal)
        {
            return (null, refusal);
        }

        return (TemplateWriter.Write(definition), null);
    }

    /// <summary>Reads, previews and stores an uploaded file; answers 202 with the job in its final state.</summary>
    public async Task<IResult> UploadAsync(HttpContext http, string kind, ImportUpload upload, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(upload);

        if (TemplateDefinitions.Find(kind) is not { } definition)
        {
            return UndisclosedResource.NotFound();
        }

        var handler = handlers.Find(kind);
        if (handler is null)
        {
            return ProblemResults.Problem(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ExchangeImportKindUnavailable, $"The kind '{kind}' cannot be imported yet.");
        }

        var access = ImportAccess.For(kind);
        if (await RefuseRolesAsync(kind, upload.FacultyId, ct) is { } refusal)
        {
            return refusal;
        }

        if (access.FacultyScoped && upload.FacultyId is null)
        {
            return ProblemResults.Problem(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.ValidationFailed,
                "The faculty is required for this kind of import.",
                new Dictionary<string, string[]> { ["facultyId"] = ["The faculty is required."] });
        }

        if (access.SemesterRequired && upload.SemesterId is null)
        {
            return ProblemResults.Problem(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.ValidationFailed,
                "The semester, which gives the academic year, is required for this kind of import.",
                new Dictionary<string, string[]> { ["semesterId"] = ["The semester is required."] });
        }

        if (upload.SemesterId is { } semesterId && await semesters.FindAsync(semesterId, ct) is null)
        {
            return ProblemResults.Problem(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.ValidationFailed,
                "The semester does not exist.",
                new Dictionary<string, string[]> { ["semesterId"] = ["The semester does not exist."] });
        }

        if (upload.Content.Length > MaxFileBytes)
        {
            return ProblemResults.Problem(StatusCodes.Status413PayloadTooLarge, ErrorCodes.PayloadTooLarge, "The file is larger than 10 MB.");
        }

        var fingerprint = SHA256.HashData(upload.Content);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["kind"] = kind,
            ["separator"] = upload.Separator ?? string.Empty,
            ["facultyId"] = upload.FacultyId?.ToString() ?? string.Empty,
            ["semesterId"] = upload.SemesterId?.ToString() ?? string.Empty,
            ["createMissingBuildings"] = upload.CreateMissingBuildings ? "true" : "false",
            ["filename"] = upload.Filename,
        };
        if (await IdempotencyFilter.ApplyMultipartAsync(http, fingerprint, fields, ct) is { } replay)
        {
            return replay;
        }

        // Only an upload that runs a preview spends the hourly budget, and only once a replay is ruled out (P09.3).
        if (limiter.TryAcquire(http) is { } limited)
        {
            return limited;
        }

        var table = Read(upload, definition);
        if (table.FileError is { } fileError)
        {
            return FileProblem(fileError);
        }

        if (table.Rows.Count == 0)
        {
            return ProblemResults.Problem(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ExchangeImportInvalid, "The file has no data rows.");
        }

        var context = await caller.GetRlsContextAsync(ct);
        await PurgeExpiredAsync(context, ct);
        var now = clock.GetUtcNow();
        var parameters = new ImportParameters(upload.Separator, upload.CreateMissingBuildings, AcceptedWarnings: false);
        var job = new ExchangeJob(kind, caller.UserId, upload.Filename, upload.Content, now + Retention)
        {
            FacultyId = access.FacultyScoped ? upload.FacultyId : null,
            SemesterId = upload.SemesterId,
            ParametersJson = JsonSerializer.Serialize(parameters, StoredJson),
            Status = JobStatus.Validating,
        };

        ImportReportDto report;
        try
        {
            await using var run = await pipeline.RunAsync(
                context, handler, table, new ImportContext(job.FacultyId, job.SemesterId, upload.CreateMissingBuildings), ct);
            report = run.Report;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (IsTransient(exception))
            {
                LogTransient(logger, job.Id, RowOf(exception), exception);
                return Unavailable(http);
            }

            LogFailed(logger, job.Id, RowOf(exception), exception);
            job.DiscardFile();
            return await StoreNewAsync(context, job, JobStatus.Failed, parameters, Failed(ErrorCodes.ExchangeImportFailed, "The import could not be completed.", RowOf(exception)), http, ct);
        }

        return await StoreNewAsync(context, job, report.Errors > 0 ? JobStatus.Invalid : JobStatus.Validated, parameters, report, http, ct);
    }

    /// <summary>The job, for its initiator.</summary>
    public async Task<IResult> GetAsync(Guid id, CancellationToken ct)
    {
        var job = await ReadAsync(id, ct);
        if (await RefuseAsync(job, ct) is { } refusal)
        {
            return refusal;
        }

        return TypedResults.Ok(ToDto(job!, job!.Status, job.FinishedAt, ParametersOf(job), ReportOf(job)));
    }

    /// <summary>Applies the previewed rows of a job in one transaction after checking, against the current data, that nothing changed.</summary>
    public async Task<IResult> CommitAsync(HttpContext http, Guid id, ImportCommitRequest? request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);

        var found = await ReadAsync(id, ct);
        if (await RefuseAsync(found, ct) is { } refusal)
        {
            return refusal;
        }

        var job = found!;
        request ??= new ImportCommitRequest();
        if (job.Status is not (JobStatus.Validated or JobStatus.Invalid))
        {
            return await ConflictOrReplayAsync(http, $"The import is {job.Status} and cannot be committed.", ct);
        }

        var handler = handlers.Find(job.Kind);
        if (handler is null)
        {
            return ProblemResults.Problem(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ExchangeImportKindUnavailable, $"The kind '{job.Kind}' cannot be imported yet.");
        }

        if (await RefuseRolesAsync(job.Kind, job.FacultyId, ct) is { } forbidden)
        {
            return forbidden;
        }

        // Whether any row is valid is decided by the commit run below, which sees the choices of the commit (a building the commit
        // confirms turns an error of the preview into a valid row).
        var previewed = ReportOf(job);
        if (previewed is null)
        {
            return ProblemResults.Problem(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ExchangeImportInvalid, "The import has no report.");
        }

        var parameters = ParametersOf(job) with
        {
            AcceptedWarnings = request.AcceptWarnings,
        };
        if (request.CreateMissingBuildings is { } createMissing)
        {
            parameters = parameters with { CreateMissingBuildings = createMissing };
        }

        if (await ReadFileAsync(id, ct) is not { } file)
        {
            return await ConflictOrReplayAsync(http, "The import no longer has its file and cannot be committed.", ct);
        }

        var table = Read(new ImportUpload(job.Filename ?? string.Empty, file, parameters.Separator, job.FacultyId, job.SemesterId, parameters.CreateMissingBuildings), TemplateDefinitions.Get(job.Kind));
        if (table.FileError is { } fileError)
        {
            return FileProblem(fileError);
        }

        var context = await caller.GetRlsContextAsync(ct);
        var importContext = new ImportContext(job.FacultyId, job.SemesterId, parameters.CreateMissingBuildings);
        var scope = await unitOfWork.BeginAsync(context, ct);
        try
        {
            if (!await ClaimAsync(scope, id, ct))
            {
                await scope.DisposeAsync();
                return await ConflictOrReplayAsync(http, "The import is being committed or was committed.", ct);
            }

            ImportReportDto report;
            try
            {
                report = await ImportPipeline.ApplyAsync(scope, handler, table, importContext, ct);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Rolling back undoes the rows and the claim: the job is validated or invalid again.
                await scope.DisposeAsync();
                if (IsTransient(exception))
                {
                    LogTransient(logger, job.Id, RowOf(exception), exception);
                    return Unavailable(http);
                }

                return await FailAsync(context, job, parameters, http, exception, ct);
            }

            // Nothing would be written: the job stays as it was, whatever else changed.
            if (report.Valid == 0)
            {
                return ProblemResults.Problem(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ExchangeImportInvalid, "The import has no valid row.");
            }

            if (report.Fingerprint != previewed.Fingerprint)
            {
                await scope.DisposeAsync();
                await using var failedScope = await unitOfWork.BeginAsync(context, ct);
                if (await SaveStateAsync(failedScope, job.Id, Committable, JobStatus.Failed, parameters, Failed(ErrorCodes.ExchangeImportStale, "The data changed since the preview."), clock.GetUtcNow(), ct))
                {
                    await failedScope.CommitAsync(ct);
                }

                return ProblemResults.Problem(StatusCodes.Status409Conflict, ErrorCodes.ExchangeImportStale, "The data changed since the preview; upload the file again.");
            }

            if (report.Warnings > 0 && !request.AcceptWarnings)
            {
                return ProblemResults.Problem(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ExchangeImportWarningsNotAccepted, "The preview has warnings; accept them to apply the import.");
            }

            var finished = clock.GetUtcNow();
            var dto = ToDto(job, JobStatus.Committed, finished, parameters, report);
            if (!await SaveStateAsync(scope, job.Id, [JobStatus.Committing], JobStatus.Committed, parameters, report, finished, ct))
            {
                throw new InvalidOperationException("The claimed import job is no longer being committed.");
            }

            await CompleteIdempotencyAsync(http, scope, dto, ct);
            await scope.CommitAsync(ct);
            return Accepted(dto);
        }
        finally
        {
            await scope.DisposeAsync();
        }
    }

    private static ImportTable Read(ImportUpload upload, TemplateDefinition definition)
    {
        var xlsx = upload.Filename.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase);
        var csv = upload.Filename.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);
        if (!xlsx && !csv)
        {
            return ImportTable.Failed(ImportTable.InvalidFormat("The file must be an .xlsx workbook or a .csv text file."));
        }

        var zip = upload.Content.Length >= 4 && upload.Content[0] == 'P' && upload.Content[1] == 'K';
        if (xlsx != zip)
        {
            return ImportTable.Failed(ImportTable.InvalidFormat("The content of the file does not match its extension."));
        }

        using var stream = new MemoryStream(upload.Content, writable: false);
        return xlsx ? XlsxReader.Read(stream, definition) : CsvReader.Read(stream, definition, SeparatorOf(upload.Separator));
    }

    private static char? SeparatorOf(string? text) => text switch
    {
        null or "" => null,
        "tab" or "\\t" => '\t',
        { Length: 1 } => text[0],
        _ => '\0',
    };

    private static ProblemHttpResult FileProblem(ImportFileError error)
    {
        var where = error.Row is { } row ? $" (row {row}{(error.Column is { } column ? $", column {column}" : string.Empty)})" : string.Empty;
        return ProblemResults.Problem(StatusCodes.Status422UnprocessableEntity, error.Code, error.Message + where);
    }

    private async Task<IResult?> RefuseRolesAsync(string kind, Guid? facultyId, CancellationToken ct)
    {
        var access = ImportAccess.For(kind);
        if (!await caller.IsInAnyRoleAsync(access.Roles, ct))
        {
            return ProblemResults.Problem(StatusCodes.Status403Forbidden, ErrorCodes.Forbidden, "The role of the caller may not import this kind of file.");
        }

        if (access.FacultyScoped && facultyId is { } faculty)
        {
            foreach (var role in access.Roles)
            {
                if (await caller.HasRoleAsync(role, faculty, ct))
                {
                    return null;
                }
            }

            return ProblemResults.Problem(StatusCodes.Status403Forbidden, ErrorCodes.Forbidden, "The caller does not hold the role in this faculty.");
        }

        return null;
    }

    // The job of another user is as good as absent; an expired one is gone for its initiator, and its file is dropped now.
    private async Task<IResult?> RefuseAsync(JobView? job, CancellationToken ct)
    {
        if (job is null || job.RequestedBy != caller.UserId)
        {
            return UndisclosedResource.NotFound();
        }

        if (job.ExpiresAt > clock.GetUtcNow())
        {
            return null;
        }

        await ExpireAsync(job.Id, ct);
        return ProblemResults.Problem(StatusCodes.Status410Gone, ErrorCodes.ExchangeJobExpired, "The import expired and its file was discarded.");
    }

    private async Task ExpireAsync(Guid id, CancellationToken ct)
    {
        await using var scope = await unitOfWork.BeginAsync(await caller.GetRlsContextAsync(ct), ct);
        await using var db = scope.CreateDbContext<ExchangeDbContext>();
        await db.Database.ExecuteSqlAsync(
            $"""
            UPDATE genesis.exchange_job
               SET input_file = NULL,
                   status = CASE WHEN status IN ('uploaded', 'validating', 'validated', 'invalid') THEN 'expired' ELSE status END
             WHERE id = {id} AND (input_file IS NOT NULL OR status IN ('uploaded', 'validating', 'validated', 'invalid'))
            """,
            ct);
        await scope.CommitAsync(ct);
    }

    /// <summary>
    /// Drops a batch of expired import files (the job becomes <c>expired</c> unless it already ended) and of expired idempotency
    /// rows, until the scheduled purge of phase 9 exists. Best effort: a failure is logged and the upload goes on.
    /// </summary>
    private async Task PurgeExpiredAsync(RlsContext context, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        try
        {
            await using var scope = await unitOfWork.BeginAsync(context, ct);
            await using var db = scope.CreateDbContext<ExchangeDbContext>();
            await db.Database.ExecuteSqlAsync(
                $"""
                UPDATE genesis.exchange_job
                   SET input_file = NULL,
                       status = CASE WHEN status IN ('uploaded', 'validating', 'validated', 'invalid') THEN 'expired' ELSE status END
                 WHERE id IN (
                       SELECT id FROM genesis.exchange_job
                        WHERE expires_at <= {now}
                          AND (input_file IS NOT NULL OR status IN ('uploaded', 'validating', 'validated', 'invalid'))
                        ORDER BY expires_at
                        LIMIT {PurgeBatch}
                          FOR UPDATE SKIP LOCKED)
                """,
                ct);
            await db.Database.ExecuteSqlAsync(
                $"""
                DELETE FROM genesis.idempotency_request
                 WHERE (user_id, key) IN (
                       SELECT user_id, key FROM genesis.idempotency_request
                        WHERE expires_at <= now()
                        ORDER BY expires_at
                        LIMIT {PurgeBatch}
                          FOR UPDATE SKIP LOCKED)
                """,
                ct);
            await scope.CommitAsync(ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogPurgeFailed(logger, exception.GetType().Name, null);
        }
    }

    private async Task<JobView?> ReadAsync(Guid id, CancellationToken ct)
    {
        await using var scope = await unitOfWork.BeginAsync(await caller.GetRlsContextAsync(ct), ct);
        await using var db = scope.CreateDbContext<ExchangeDbContext>();
        return await db.Jobs.AsNoTracking()
            .Where(j => j.Id == id)
            .Select(j => new JobView(
                j.Id,
                j.Kind,
                j.Status,
                j.InputFilename,
                j.FacultyId,
                j.SemesterId,
                j.ParametersJson,
                j.ReportJson,
                j.RequestedBy,
                j.FinishedAt,
                j.ExpiresAt,
                EF.Property<DateTimeOffset>(j, "CreatedAt")))
            .FirstOrDefaultAsync(ct);
    }

    private async Task<byte[]?> ReadFileAsync(Guid id, CancellationToken ct)
    {
        await using var scope = await unitOfWork.BeginAsync(await caller.GetRlsContextAsync(ct), ct);
        await using var db = scope.CreateDbContext<ExchangeDbContext>();
        return await db.Jobs.AsNoTracking().Where(j => j.Id == id).Select(j => j.InputFile).FirstOrDefaultAsync(ct);
    }

    // Writes a new job in its final state in the same transaction as the idempotency row, so a failed or cancelled request leaves
    // no job and a concurrent retry with the same key rolls its own job back when it replays the first one.
    private async Task<IResult> StoreNewAsync(
        RlsContext context, ExchangeJob job, string status, ImportParameters parameters, ImportReportDto report, HttpContext http, CancellationToken ct)
    {
        job.Status = status;
        job.ReportJson = JsonSerializer.Serialize(report, StoredJson);
        job.RowCount = report.Rows;
        job.ErrorCount = report.Errors;
        job.FinishedAt = clock.GetUtcNow();

        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<ExchangeDbContext>();
        db.Jobs.Add(job);
        await db.SaveChangesAsync(ct);
        var createdAt = db.Entry(job).Property<DateTimeOffset>("CreatedAt").CurrentValue;
        var dto = ToDto(ViewOf(job, createdAt), status, job.FinishedAt, parameters, report);
        await CompleteIdempotencyAsync(http, scope, dto, ct);
        await scope.CommitAsync(ct);
        return Accepted(dto);
    }

    // validated/invalid -> committing in the commit's own transaction; the row lock lasts until that transaction ends. A lock wait
    // past lock_timeout means another commit holds the job.
    private static async Task<bool> ClaimAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        await using var db = scope.CreateDbContext<ExchangeDbContext>();
        try
        {
            return await db.Jobs
                .Where(j => j.Id == id && (j.Status == JobStatus.Validated || j.Status == JobStatus.Invalid))
                .ExecuteUpdateAsync(set => set.SetProperty(j => j.Status, JobStatus.Committing), ct) == 1;
        }
        catch (Exception exception) when (exception is not OperationCanceledException && PostgresErrors.IsRetryable(exception))
        {
            return false;
        }
    }

    // Moves a job that is in one of the expected states to its final state and drops its file: a committed or failed job can no
    // longer be committed. False when the job is no longer in an expected state (another request moved it).
    private static async Task<bool> SaveStateAsync(
        IUnitOfWorkScope scope, Guid id, string[] expected, string status, ImportParameters parameters, ImportReportDto report, DateTimeOffset finished, CancellationToken ct)
    {
        var reportJson = JsonSerializer.Serialize(report, StoredJson);
        var parametersJson = JsonSerializer.Serialize(parameters, StoredJson);
        await using var db = scope.CreateDbContext<ExchangeDbContext>();
        var changed = await db.Jobs.Where(j => j.Id == id && expected.Contains(j.Status)).ExecuteUpdateAsync(
            set => set
                .SetProperty(j => j.Status, status)
                .SetProperty(j => j.ParametersJson, parametersJson)
                .SetProperty(j => j.ReportJson, reportJson)
                .SetProperty(j => j.RowCount, report.Rows)
                .SetProperty(j => j.ErrorCount, report.Errors)
                .SetProperty(j => j.FinishedAt, finished)
                .SetProperty(j => j.InputFile, (byte[]?)null),
            ct);
        return changed == 1;
    }

    private async Task<IResult> FailAsync(
        RlsContext context, JobView job, ImportParameters parameters, HttpContext http, Exception exception, CancellationToken ct)
    {
        var row = RowOf(exception);
        LogFailed(logger, job.Id, row, exception);
        var report = Failed(ErrorCodes.ExchangeImportFailed, "The import could not be completed.", row);
        var finished = clock.GetUtcNow();
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        if (!await SaveStateAsync(scope, job.Id, Committable, JobStatus.Failed, parameters, report, finished, ct))
        {
            return await ConflictOrReplayAsync(http, "The import is being committed or was committed.", ct);
        }

        var dto = ToDto(job, JobStatus.Failed, finished, parameters, report);
        await CompleteIdempotencyAsync(http, scope, dto, ct);
        await scope.CommitAsync(ct);
        return Accepted(dto);
    }

    // A deadlock, a serialization failure, a lock wait past its timeout or a lost connection: the same request may succeed later,
    // so the job is left as it was and the client is told to retry.
    private static bool IsTransient(Exception exception)
    {
        if (PostgresErrors.IsRetryable(exception))
        {
            return true;
        }

        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is NpgsqlException { IsTransient: true } or TimeoutException)
            {
                return true;
            }
        }

        return false;
    }

    // Every way a commit finds the job already taken (its state, its dropped file, a lost claim) may be a concurrent request with
    // the same Idempotency-Key that committed it since the filter looked: that request's answer is this one's.
    private static async Task<IResult> ConflictOrReplayAsync(HttpContext http, string detail, CancellationToken ct) =>
        await IdempotencyFilter.TryReplayAsync(http, ct)
            ?? ProblemResults.Problem(StatusCodes.Status409Conflict, ErrorCodes.ExchangeJobInvalidState, detail);

    private static int? RowOf(Exception exception) => (exception as ImportRowException)?.Row;

    private static ProblemHttpResult Unavailable(HttpContext http)
    {
        http.Response.Headers.RetryAfter = RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return ProblemResults.Problem(
            StatusCodes.Status503ServiceUnavailable,
            ErrorCodes.ExchangeImportFailed,
            "The import was stopped by a transient database failure; nothing was written and the request may be retried.");
    }

    private async Task CompleteIdempotencyAsync(HttpContext http, IUnitOfWorkScope scope, ImportJobDto dto, CancellationToken ct)
    {
        if (IdempotencyContext.From(http) is { RequestHash: not null } key)
        {
            await idempotency.CompleteAsync(scope, key, StatusCodes.Status202Accepted, dto, Location(dto.Id), ct);
        }
    }

    private static Accepted<ImportJobDto> Accepted(ImportJobDto dto) => TypedResults.Accepted(Location(dto.Id), dto);

    private static string Location(Guid id) => $"/api/v1/imports/{id}";

    private static ImportReportDto Failed(string code, string message, int? row = null) =>
        new(0, 0, 0, 0, 0, [], false, [], new ImportMappingDto([], [], [], []), null, new ImportFailureDto(code, message, row));

    private static JobView ViewOf(ExchangeJob job, DateTimeOffset createdAt) =>
        new(job.Id, job.Kind, job.Status, job.InputFilename, job.FacultyId, job.SemesterId, job.ParametersJson, job.ReportJson, job.RequestedBy, job.FinishedAt, job.ExpiresAt, createdAt);

    private static ImportParameters ParametersOf(JobView job) =>
        JsonSerializer.Deserialize<ImportParameters>(job.ParametersJson, StoredJson) ?? new ImportParameters(null, false, false);

    private static ImportReportDto? ReportOf(JobView job) =>
        job.ReportJson is null ? null : JsonSerializer.Deserialize<ImportReportDto>(job.ReportJson, StoredJson);

    private static ImportJobDto ToDto(JobView job, string status, DateTimeOffset? finishedAt, ImportParameters parameters, ImportReportDto? report) =>
        new(
            job.Id,
            job.Kind,
            status,
            job.Filename,
            report?.Rows,
            report?.Valid,
            report?.Errors,
            report?.Warnings,
            report?.Unchanged,
            job.CreatedAt,
            finishedAt,
            job.ExpiresAt,
            job.FacultyId,
            job.SemesterId,
            parameters.AcceptedWarnings,
            report);

    // The exception itself is logged, as for any unhandled failure: its type, its SQLSTATE and its stack are what an operator needs.
    private static readonly Action<ILogger, Guid, int?, Exception?> LogFailed =
        LoggerMessage.Define<Guid, int?>(LogLevel.Error, new EventId(1, nameof(LogFailed)), "The import job {JobId} failed at row {Row}.");

    private static readonly Action<ILogger, Guid, int?, Exception?> LogTransient =
        LoggerMessage.Define<Guid, int?>(LogLevel.Warning, new EventId(2, nameof(LogTransient)), "The import job {JobId} was stopped at row {Row} by a transient failure; it is unchanged.");

    private static readonly Action<ILogger, string, Exception?> LogPurgeFailed =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(3, nameof(LogPurgeFailed)), "The purge of expired imports failed ({ExceptionType}); it is tried again at the next upload.");
}
