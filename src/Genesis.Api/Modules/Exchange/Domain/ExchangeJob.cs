namespace Genesis.Api.Modules.Exchange.Domain;

/// <summary>The values of <c>exchange_job.status</c> an import goes through.</summary>
internal static class JobStatus
{
    public const string Uploaded = "uploaded";

    public const string Validating = "validating";

    public const string Validated = "validated";

    public const string Invalid = "invalid";

    public const string Committing = "committing";

    public const string Committed = "committed";

    public const string Failed = "failed";

    public const string Expired = "expired";
}

/// <summary>
/// An import job: the uploaded file, its parameters and the report of the preview or the commit. The row is an operational
/// record, not registry data, so it is not written to the audit trail. The file is personal data: it is kept only while the job can
/// still be committed, and discarded when the job is committed, fails or expires.
/// </summary>
internal sealed class ExchangeJob
{
    private ExchangeJob()
    {
    }

    public ExchangeJob(string kind, Guid requestedBy, string filename, byte[] file, DateTimeOffset expiresAt)
    {
        Id = Guid.CreateVersion7();
        Direction = "import";
        Kind = kind;
        Status = JobStatus.Uploaded;
        RequestedBy = requestedBy;
        InputFilename = filename;
        InputFile = file;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }

    public string Direction { get; private set; } = "import";

    public string Kind { get; private set; } = string.Empty;

    public string Status { get; set; } = JobStatus.Uploaded;

    public Guid? FacultyId { get; set; }

    public Guid? SemesterId { get; set; }

    /// <summary>The upload parameters as JSON (<see cref="ImportParameters"/>).</summary>
    public string ParametersJson { get; set; } = "{}";

    public string? InputFilename { get; private set; }

    public byte[]? InputFile { get; private set; }

    /// <summary>Drops the uploaded file, for a job that can no longer be committed.</summary>
    public void DiscardFile() => InputFile = null;

    /// <summary>The report as JSON (<c>ImportReportDto</c>).</summary>
    public string? ReportJson { get; set; }

    public int? RowCount { get; set; }

    public int? ErrorCount { get; set; }

    public Guid RequestedBy { get; private set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; private set; }
}

/// <summary>The choices made at the upload that the commit reuses.</summary>
/// <param name="Separator">The CSV separator fixed in the form, or null for detection.</param>
/// <param name="CreateMissingBuildings">Whether rooms in an unknown building create it.</param>
/// <param name="AcceptedWarnings">Whether a commit accepted the warnings.</param>
internal sealed record ImportParameters(string? Separator, bool CreateMissingBuildings, bool AcceptedWarnings);
