using Genesis.Api.Infrastructure.Http;

namespace Genesis.Api.Modules.Bookings.Application;

/// <summary>A refused booking operation: the HTTP status, the stable domain code, a message and optional field errors and named values.</summary>
/// <param name="Status">HTTP status of the problem response.</param>
/// <param name="Code">Stable machine-readable code from <c>ErrorCodes</c>.</param>
/// <param name="Detail">Human-readable explanation; never carries constraint or table names.</param>
/// <param name="Errors">Field-level messages keyed by field path.</param>
/// <param name="Params">Named values the interface puts into the message: the room code and the interval.</param>
internal sealed record BookingFailure(
    int Status,
    string Code,
    string Detail,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    IReadOnlyDictionary<string, string>? Params = null);

/// <summary>The outcome of a booking operation: a value, or a <see cref="BookingFailure"/> the endpoint turns into a problem response.</summary>
/// <typeparam name="T">The value of a successful outcome.</typeparam>
internal readonly record struct BookingResult<T>
{
    private readonly T? _value;
    private readonly BookingFailure? _failure;

    internal BookingResult(T? value, BookingFailure? failure)
    {
        _value = value;
        _failure = failure;
    }

    /// <summary>True when the operation succeeded and <see cref="Value"/> is set.</summary>
    public bool IsSuccess => _failure is null;

    /// <summary>The failure of an unsuccessful outcome.</summary>
    public BookingFailure Failure => _failure ?? throw new InvalidOperationException("The result is a success.");

    /// <summary>The value of a successful outcome.</summary>
    public T Value => _failure is null ? _value! : throw new InvalidOperationException("The result is a failure.");

    /// <summary>The success response from <paramref name="onSuccess"/>, or the problem response of the failure.</summary>
    public IResult ToHttpResult(Func<T, IResult> onSuccess)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);
        return _failure is null
            ? onSuccess(_value!)
            : ProblemResults.Problem(_failure.Status, _failure.Code, _failure.Detail, _failure.Errors, _failure.Params);
    }
}

/// <summary>Creates <see cref="BookingResult{T}"/> values.</summary>
internal static class BookingResult
{
    public static BookingResult<T> Success<T>(T value) => new(value, null);

    public static BookingResult<T> Failed<T>(int status, string code, string detail, IReadOnlyDictionary<string, string[]>? errors = null, IReadOnlyDictionary<string, string>? parameters = null) =>
        new(default, new BookingFailure(status, code, detail, errors, parameters));

    public static BookingResult<T> Failed<T>(BookingFailure failure) => new(default, failure);
}
