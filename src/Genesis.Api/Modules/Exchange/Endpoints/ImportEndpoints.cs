using System.Globalization;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Idempotency;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Exchange.Application;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Exchange;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Genesis.Api.Modules.Exchange.Endpoints;

/// <summary>The form of <c>POST /imports/{kind}</c>; read by the endpoint itself, so an oversized body is a 413, and described to OpenAPI here.</summary>
/// <param name="File">The workbook (.xlsx) or text table (.csv).</param>
/// <param name="Separator">The CSV separator, <c>;</c>, <c>,</c> or <c>tab</c>; detected when absent.</param>
/// <param name="SemesterId">The semester the import is for, when the kind has one.</param>
/// <param name="FacultyId">The faculty the import is for; required for the kinds a faculty owns.</param>
/// <param name="CreateMissingBuildings">True to create the buildings a rooms file names that do not exist.</param>
internal sealed record ImportUploadForm(
    IFormFile File,
    string? Separator = null,
    Guid? SemesterId = null,
    Guid? FacultyId = null,
    bool? CreateMissingBuildings = null);

/// <summary>Routes of the Exchange module under <c>/api/v1</c>: templates, uploads, job state and commit.</summary>
public static class ImportEndpoints
{
    internal const string Tag = "Exchange";

    internal const string WorkbookContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>The largest body an upload accepts: the file and the room for the form around it.</summary>
    internal const long MaxUploadBytes = ImportJobs.MaxFileBytes + 64 * 1024;

    /// <summary>The largest body a commit accepts.</summary>
    internal const long MaxCommitBytes = 4 * 1024;

    public static RouteGroupBuilder MapImportEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/imports/templates/{kind}",
                async (string kind, [FromServices] ImportJobs jobs, CancellationToken ct) =>
                {
                    var (template, refusal) = await jobs.TemplateAsync(kind, ct);
                    return refusal ?? TypedResults.File(template!, WorkbookContentType, $"genesis-{kind}.xlsx");
                })
            .WithName("getImportTemplate")
            .WithTags(Tag)
            .WithSummary("Downloads the Excel template of an import kind: a data sheet with a bilingual header and validation lists, and an instruction sheet.")
            .RequireAuthorization(Policies.ImportsUse)
            .Produces(StatusCodes.Status200OK, contentType: WorkbookContentType)
            .ProducesProblems(
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound);

        v1.MapPost(
                "/imports/{kind}",
                async (string kind, HttpContext http, [FromServices] ImportJobs jobs, CancellationToken ct) =>
                {
                    var read = await ReadUploadAsync(http.Request, ct);
                    return read.Refusal ?? await jobs.UploadAsync(http, kind, read.Upload!, ct);
                })
            .WithName("uploadImport")
            .WithTags(Tag)
            .WithSummary("Uploads a file and previews the import: reads it, applies every row in a transaction that is rolled back and reports what would change. Answers 202 with the job in its final state; nothing is written to the registry until the commit. Each preview spends one of the caller's hourly import permits; a replay of an Idempotency-Key does not.")
            .RequireAuthorization(Policies.ImportsUse)
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(MaxUploadBytes))
            .WithMetadata(new RequestFormLimitsAttribute { MultipartBodyLengthLimit = MaxUploadBytes })
            .WithIdempotency()
            .Accepts<ImportUploadForm>("multipart/form-data")
            .Produces<ImportJobDto>(StatusCodes.Status202Accepted)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status413PayloadTooLarge,
                StatusCodes.Status422UnprocessableEntity,
                StatusCodes.Status429TooManyRequests,
                StatusCodes.Status503ServiceUnavailable);

        v1.MapGet(
                "/imports/{id:guid}",
                async (Guid id, [FromServices] ImportJobs jobs, CancellationToken ct) => await jobs.GetAsync(id, ct))
            .WithName("getImport")
            .WithTags(Tag)
            .WithSummary("Returns the state and the report of an import job; only the user who uploaded the file sees it.")
            .RequireAuthorization(Policies.ImportsUse)
            .Produces<ImportJobDto>(StatusCodes.Status200OK)
            .ProducesProblems(
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status410Gone);

        v1.MapPost(
                "/imports/{id:guid}/commit",
                async (
                    Guid id,
                    HttpContext http,
                    [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ImportCommitRequest? body,
                    [FromServices] ImportJobs jobs,
                    CancellationToken ct) => await jobs.CommitAsync(http, id, body, ct))
            .WithName("commitImport")
            .WithTags(Tag)
            .WithSummary("Applies a previewed import in one transaction: valid rows are applied, rows with errors are skipped and reported, and a change of the data since the preview stops it with 409.")
            .RequireAuthorization(Policies.ImportsUse)
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(MaxCommitBytes))
            .WithIdempotency()
            .Produces<ImportJobDto>(StatusCodes.Status202Accepted)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status410Gone,
                StatusCodes.Status422UnprocessableEntity,
                StatusCodes.Status429TooManyRequests,
                StatusCodes.Status503ServiceUnavailable);

        return v1;
    }

    private static RouteHandlerBuilder ProducesProblems(this RouteHandlerBuilder builder, params int[] statuses)
    {
        foreach (var status in statuses)
        {
            builder.Produces<GenesisProblem>(status, "application/problem+json");
        }

        return builder;
    }

    // Reads the multipart form itself: the framework's form binding turns an oversized body into a 400, and the limit must be a 413.
    // An oversized body is recognised by its length (declared, or counted while reading), never by the text of an exception.
    private static async Task<(ImportUpload? Upload, IResult? Refusal)> ReadUploadAsync(HttpRequest request, CancellationToken ct)
    {
        if (!request.HasFormContentType)
        {
            return (null, Malformed("The request must be multipart/form-data."));
        }

        if (request.ContentLength > MaxUploadBytes)
        {
            return (null, TooLarge());
        }

        var counted = new CountingReadStream(request.Body);
        request.Body = counted;
        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(ct);
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return (null, TooLarge());
        }
        catch (InvalidDataException) when (counted.BytesRead > MaxUploadBytes)
        {
            return (null, TooLarge());
        }
        catch (InvalidDataException)
        {
            return (null, Malformed("The multipart body is not valid."));
        }

        var file = form.Files.GetFile("file");
        if (file is null)
        {
            return (null, Malformed("The form must carry the file in the 'file' part."));
        }

        if (file.Length > ImportJobs.MaxFileBytes)
        {
            return (null, ProblemResults.Problem(StatusCodes.Status413PayloadTooLarge, ErrorCodes.PayloadTooLarge, "The file is larger than 10 MB."));
        }

        if (!TryGuid(form, "semesterId", out var semesterId) || !TryGuid(form, "facultyId", out var facultyId))
        {
            return (null, Malformed("The semesterId and facultyId must be identifiers."));
        }

        var create = false;
        if (form["createMissingBuildings"].ToString() is { Length: > 0 } flag && !bool.TryParse(flag, out create))
        {
            return (null, Malformed("The createMissingBuildings must be true or false."));
        }

        using var content = new MemoryStream((int)file.Length);
        await using (var stream = file.OpenReadStream())
        {
            await stream.CopyToAsync(content, ct);
        }

        var separator = form["separator"].ToString();
        return (new ImportUpload(Path.GetFileName(file.FileName), content.ToArray(), separator.Length == 0 ? null : separator, facultyId, semesterId, create), null);
    }

    private static bool TryGuid(IFormCollection form, string name, out Guid? value)
    {
        value = null;
        var text = form[name].ToString();
        if (text.Length == 0)
        {
            return true;
        }

        if (Guid.TryParse(text, CultureInfo.InvariantCulture, out var parsed))
        {
            value = parsed;
            return true;
        }

        return false;
    }

    private static ProblemHttpResult Malformed(string detail) => ProblemResults.Problem(StatusCodes.Status400BadRequest, ErrorCodes.MalformedRequest, detail);

    private static ProblemHttpResult TooLarge() => ProblemResults.Problem(StatusCodes.Status413PayloadTooLarge, ErrorCodes.PayloadTooLarge, "The request body is too large.");

    /// <summary>Counts the bytes read from the request body, so a multipart limit can be told from a malformed body.</summary>
    private sealed class CountingReadStream(Stream inner) : Stream
    {
        public long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

        public override int Read(Span<byte> buffer) => Count(inner.Read(buffer));

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            Count(await inner.ReadAsync(buffer.AsMemory(offset, count), cancellationToken));

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Count(await inner.ReadAsync(buffer, cancellationToken));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private int Count(int read)
        {
            BytesRead += read;
            return read;
        }
    }
}
