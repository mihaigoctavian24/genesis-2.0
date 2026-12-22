using System.Text.Json.Serialization;

namespace Genesis.Contracts.Exchange;

/// <summary>An import job: the state of an uploaded file and, once it is read, the report of the preview or the commit.</summary>
/// <param name="Id">Identifier of the job.</param>
/// <param name="Kind">One of <c>rooms</c>, <c>teachers</c>, <c>curricula</c>, <c>courses</c>, <c>groups</c>, <c>users</c>.</param>
/// <param name="Status">One of <c>uploaded</c>, <c>validating</c>, <c>validated</c>, <c>invalid</c>, <c>committing</c>, <c>committed</c>, <c>failed</c>, <c>expired</c>.</param>
/// <param name="Filename">The name of the uploaded file.</param>
/// <param name="Rows">Data rows in the file; null until the file is read.</param>
/// <param name="Valid">Rows without an error.</param>
/// <param name="Errors">Rows with an error.</param>
/// <param name="Warnings">Warnings found (rows and file).</param>
/// <param name="Unchanged">Rows that match the registry exactly and need no write.</param>
/// <param name="CreatedAt">When the file was uploaded.</param>
/// <param name="FinishedAt">When the preview or the commit finished.</param>
/// <param name="ExpiresAt">When the job and its file are discarded.</param>
/// <param name="FacultyId">The faculty the import is for, for the kinds a faculty owns.</param>
/// <param name="SemesterId">The semester the import is for, when it has one.</param>
/// <param name="AcceptedWarnings">True once a commit accepted the warnings of the preview.</param>
/// <param name="Report">The row-level report; null until the file is read.</param>
public sealed record ImportJobDto(
    Guid Id,
    string Kind,
    string Status,
    string? Filename,
    int? Rows,
    int? Valid,
    int? Errors,
    int? Warnings,
    int? Unchanged,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt,
    DateTimeOffset ExpiresAt,
    Guid? FacultyId,
    Guid? SemesterId,
    bool AcceptedWarnings,
    ImportReportDto? Report);

/// <summary>The report of a preview or a commit (P09 fragment P09.7).</summary>
/// <param name="Rows">Data rows in the file.</param>
/// <param name="Valid">Rows without an error.</param>
/// <param name="Errors">Rows with an error.</param>
/// <param name="Warnings">Warnings found.</param>
/// <param name="Unchanged">Rows that match the registry exactly.</param>
/// <param name="Issues">The problems, ordered by row; at most 1 000.</param>
/// <param name="Truncated">True when there were more than 1 000 problems.</param>
/// <param name="Changes">For each created or updated row, what changes, column by column.</param>
/// <param name="Mapping">The registry entity each row corresponds to.</param>
/// <param name="Fingerprint">A digest of the classification of every row; a commit whose digest differs is refused as stale.</param>
/// <param name="Failure">Why the job failed, when it did.</param>
public sealed record ImportReportDto(
    int Rows,
    int Valid,
    int Errors,
    int Warnings,
    int Unchanged,
    IReadOnlyList<ImportIssueDto> Issues,
    bool Truncated,
    IReadOnlyList<ImportChangeDto> Changes,
    ImportMappingDto Mapping,
    string? Fingerprint,
    ImportFailureDto? Failure);

/// <summary>A problem at one row or cell of an imported file.</summary>
/// <param name="Row">The row as numbered in the file; the header is row 1.</param>
/// <param name="Column">The template column key, or null when the problem concerns the whole row or file.</param>
/// <param name="Severity"><c>error</c> or <c>warning</c>.</param>
/// <param name="Code">The stable problem code.</param>
/// <param name="Message">An English description; clients compose their own text from the code.</param>
/// <param name="Suggestion">A likely correction, when one is known.</param>
/// <param name="Value">The offending value, when there is one.</param>
public sealed record ImportIssueDto(int Row, string? Column, string Severity, string Code, string Message, string? Suggestion, string? Value);

/// <summary>What one row changes in the registry.</summary>
/// <param name="Row">The row as numbered in the file.</param>
/// <param name="Class"><c>created</c> or <c>updated</c>.</param>
/// <param name="Key">The natural key of the entity.</param>
/// <param name="Columns">The columns that change, with the old and the new value.</param>
public sealed record ImportChangeDto(int Row, string Class, string Key, IReadOnlyList<ImportColumnChangeDto> Columns);

/// <summary>One column of an updated or created row.</summary>
/// <param name="Column">The template column key.</param>
/// <param name="Old">The value in the registry before; null for a new entity or an empty value.</param>
/// <param name="New">The value after the import; null when empty.</param>
public sealed record ImportColumnChangeDto(string Column, string? Old, string? New);

/// <summary>The correspondence between file rows and registry entities.</summary>
/// <param name="Created">Rows that create an entity, with its identifier.</param>
/// <param name="Updated">Rows that change an entity.</param>
/// <param name="Unchanged">Rows that match an entity exactly.</param>
/// <param name="Skipped">Rows that were not applied because they have an error.</param>
public sealed record ImportMappingDto(
    IReadOnlyList<ImportMappedRowDto> Created,
    IReadOnlyList<ImportMappedRowDto> Updated,
    IReadOnlyList<ImportMappedRowDto> Unchanged,
    IReadOnlyList<ImportMappedRowDto> Skipped);

/// <summary>A file row and the entity it corresponds to.</summary>
/// <param name="Row">The row as numbered in the file.</param>
/// <param name="EntityId">The entity identifier; null for a skipped row.</param>
public sealed record ImportMappedRowDto(int Row, Guid? EntityId);

/// <summary>Why an import job failed.</summary>
/// <param name="Code">The stable problem code.</param>
/// <param name="Message">An English description.</param>
/// <param name="Row">The file row being applied when the import failed, when the failure happened on a row.</param>
public sealed record ImportFailureDto(string Code, string Message, int? Row = null);

/// <summary>Body of <c>POST /imports/{id}/commit</c>; every member is optional.</summary>
/// <param name="AcceptWarnings">True to apply an import whose preview has warnings.</param>
/// <param name="CreateMissingBuildings">True to create the buildings a rooms file names that do not exist; absent keeps the choice made at the upload.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ImportCommitRequest(bool AcceptWarnings = false, bool? CreateMissingBuildings = null);
