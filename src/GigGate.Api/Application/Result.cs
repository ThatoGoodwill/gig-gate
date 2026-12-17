namespace GigGate.Api.Application;

public enum FailureKind { None, Validation, Unauthorized, Forbidden, NotFound, Conflict }

/// <summary>What a business operation returns, so services stay free of HTTP concerns (NFR-017).</summary>
public sealed record Result<T>(T? Value, FailureKind Kind, string? Message)
{
    public bool Ok => Kind == FailureKind.None;

    public static Result<T> Success(T value) => new(value, FailureKind.None, null);
    public static Result<T> Fail(FailureKind kind, string message) => new(default, kind, message);
}
