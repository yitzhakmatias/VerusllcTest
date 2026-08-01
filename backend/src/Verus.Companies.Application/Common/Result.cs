namespace Verus.Companies.Application.Common;

/// <summary>
/// Classification of a failure, expressed in the vocabulary of the application
/// rather than of HTTP. The API layer maps these onto status codes; the
/// application layer stays transport-agnostic, which is what lets the same
/// services be driven from a console host or a message consumer later.
/// </summary>
public enum ErrorType
{
    Validation,
    NotFound,
    Conflict,
    Unauthorized
}

/// <summary>A single, user-facing failure. <paramref name="Property"/> is optional.</summary>
public sealed record Error(ErrorType Type, string Message, string? Property = null)
{
    public static Error Validation(string message, string? property = null) =>
        new(ErrorType.Validation, message, property);

    public static Error NotFound(string message) =>
        new(ErrorType.NotFound, message);

    public static Error Conflict(string message, string? property = null) =>
        new(ErrorType.Conflict, message, property);

    public static Error Unauthorized(string message) =>
        new(ErrorType.Unauthorized, message);
}

/// <summary>
/// Explicit success/failure return type. Preferred over exceptions for expected
/// outcomes such as "that name does not match that URL" — those are ordinary
/// business results, not exceptional conditions, and modelling them as return
/// values keeps them visible in the method signature.
/// </summary>
public class Result
{
    protected Result(bool isSuccess, IReadOnlyList<Error> errors)
    {
        IsSuccess = isSuccess;
        Errors = errors;
    }

    public bool IsSuccess { get; }

    public bool IsFailure => !IsSuccess;

    public IReadOnlyList<Error> Errors { get; }

    /// <summary>The dominant error type, used by the API layer to select a status code.</summary>
    public ErrorType? PrimaryErrorType => Errors.Count > 0 ? Errors[0].Type : null;

    public static Result Success() => new(true, []);

    public static Result Failure(params Error[] errors) => new(false, errors);

    public static Result Failure(IReadOnlyList<Error> errors) => new(false, errors);
}

/// <inheritdoc cref="Result"/>
public sealed class Result<TValue> : Result
{
    private readonly TValue? _value;

    private Result(bool isSuccess, TValue? value, IReadOnlyList<Error> errors)
        : base(isSuccess, errors)
    {
        _value = value;
    }

    /// <summary>Throws if accessed on a failed result — a programming error, not a user error.</summary>
    public TValue Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("Cannot read the value of a failed result.");

    public static Result<TValue> Success(TValue value) => new(true, value, []);

    public static new Result<TValue> Failure(params Error[] errors) => new(false, default, errors);

    public static new Result<TValue> Failure(IReadOnlyList<Error> errors) => new(false, default, errors);
}
