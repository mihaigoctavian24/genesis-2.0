using Genesis.Api.Infrastructure.Http;

namespace Genesis.Api.Modules.Academic.Public;

/// <summary>A refused Academic operation: the HTTP status, the stable domain code, a message and optional field errors.</summary>
/// <param name="Status">HTTP status of the problem response.</param>
/// <param name="Code">Stable machine-readable code from <c>ErrorCodes</c>.</param>
/// <param name="Detail">Human-readable explanation; never carries constraint or table names.</param>
/// <param name="Errors">Field-level messages keyed by field path.</param>
/// <param name="CurrentETag">The current entity tag, sent with a refused precondition so the client can refetch.</param>
public sealed record AcademicFailure(
    int Status,
    string Code,
    string Detail,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    string? CurrentETag = null);

/// <summary>The outcome of a Academic operation: a value, or a <see cref="AcademicFailure"/> the caller turns into a response or a row error.</summary>
/// <typeparam name="T">The value of a successful outcome.</typeparam>
public readonly record struct AcademicResult<T>
{
    private readonly T? _value;
    private readonly AcademicFailure? _failure;

    internal AcademicResult(T? value, AcademicFailure? failure)
    {
        _value = value;
        _failure = failure;
    }

    /// <summary>True when the operation succeeded and <see cref="Value"/> is set.</summary>
    public bool IsSuccess => _failure is null;

    /// <summary>The failure of an unsuccessful outcome.</summary>
    /// <exception cref="InvalidOperationException">The outcome is a success.</exception>
    public AcademicFailure Failure => _failure ?? throw new InvalidOperationException("The result is a success.");

    /// <summary>The value of a successful outcome.</summary>
    /// <exception cref="InvalidOperationException">The outcome is a failure.</exception>
    public T Value => _failure is null ? _value! : throw new InvalidOperationException("The result is a failure.");

    /// <summary>The same failure with another value type.</summary>
    public AcademicResult<TOther> FailureAs<TOther>() => AcademicResult.Failed<TOther>(Failure);

    /// <summary>The success response from <paramref name="onSuccess"/>, or the problem response of the failure; a refused precondition also carries the current <c>ETag</c> on <paramref name="response"/>.</summary>
    internal IResult ToHttpResult(Func<T, IResult> onSuccess, HttpResponse? response = null)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);
        if (_failure is null)
        {
            return onSuccess(_value!);
        }

        if (response is not null && _failure.CurrentETag is { } tag)
        {
            ConcurrencyHeaders.SetETag(response, tag);
        }

        return ProblemResults.Problem(_failure.Status, _failure.Code, _failure.Detail, _failure.Errors);
    }
}

/// <summary>Creates <see cref="AcademicResult{T}"/> values.</summary>
public static class AcademicResult
{
    public static AcademicResult<T> Success<T>(T value) => new(value, null);

    public static AcademicResult<T> Failed<T>(int status, string code, string detail, IReadOnlyDictionary<string, string[]>? errors = null) =>
        new(default, new AcademicFailure(status, code, detail, errors));

    public static AcademicResult<T> Failed<T>(AcademicFailure failure) => new(default, failure);
}
