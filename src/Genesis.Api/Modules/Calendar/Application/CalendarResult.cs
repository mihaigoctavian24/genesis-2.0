using Genesis.Api.Infrastructure.Http;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>A refused Calendar operation: the HTTP status, the stable domain code, a message and optional field errors.</summary>
/// <param name="Status">HTTP status of the problem response.</param>
/// <param name="Code">Stable machine-readable code from <c>ErrorCodes</c>.</param>
/// <param name="Detail">Human-readable explanation; never carries constraint or table names.</param>
/// <param name="Errors">Field-level messages keyed by field path, for <c>validation.failed</c>.</param>
/// <param name="CurrentETag">The current entity tag, sent with a refused precondition so the client can refetch.</param>
internal sealed record CalendarFailure(
    int Status,
    string Code,
    string Detail,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    string? CurrentETag = null);

/// <summary>The outcome of a Calendar operation: a value, or a <see cref="CalendarFailure"/> the endpoint turns into a problem response.</summary>
/// <typeparam name="T">The value of a successful outcome.</typeparam>
internal readonly record struct CalendarResult<T>
{
    private readonly T? _value;
    private readonly CalendarFailure? _failure;

    private CalendarResult(T? value, CalendarFailure? failure)
    {
        _value = value;
        _failure = failure;
    }

    /// <summary>True when the operation succeeded and <see cref="Value"/> is set.</summary>
    public bool IsSuccess => _failure is null;

    /// <summary>The failure of an unsuccessful outcome.</summary>
    /// <exception cref="InvalidOperationException">The outcome is a success.</exception>
    public CalendarFailure Failure => _failure ?? throw new InvalidOperationException("The result is a success.");

    /// <summary>The value of a successful outcome.</summary>
    /// <exception cref="InvalidOperationException">The outcome is a failure.</exception>
    public T Value => _failure is null ? _value! : throw new InvalidOperationException("The result is a failure.");

    public static CalendarResult<T> Success(T value) => new(value, null);

    public static CalendarResult<T> Failed(int status, string code, string detail, IReadOnlyDictionary<string, string[]>? errors = null) =>
        new(default, new CalendarFailure(status, code, detail, errors));

    public static CalendarResult<T> Failed(CalendarFailure failure) => new(default, failure);

    /// <summary>The same failure with another value type; for passing a refusal up through a different result type.</summary>
    public CalendarResult<TOther> FailureAs<TOther>() => CalendarResult<TOther>.Failed(Failure);

    /// <summary>The success response from <paramref name="onSuccess"/>, or the problem response of the failure.</summary>
    public IResult ToHttpResult(Func<T, IResult> onSuccess)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);
        return _failure is null
            ? onSuccess(_value!)
            : ProblemResults.Problem(_failure.Status, _failure.Code, _failure.Detail, _failure.Errors);
    }

    /// <summary>Like <see cref="ToHttpResult(Func{T, IResult})"/>, and a refused precondition also carries the current <c>ETag</c> on <paramref name="response"/>.</summary>
    public IResult ToHttpResult(Func<T, IResult> onSuccess, HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (_failure?.CurrentETag is { } tag)
        {
            ConcurrencyHeaders.SetETag(response, tag);
        }

        return ToHttpResult(onSuccess);
    }
}
