namespace CoWorkingSpace.Api.Common;
public enum ErrorKind { Validation, NotFound, Conflict }

public class Result
{
    public ErrorKind? Kind { get; protected init; }
    public string? Error { get; protected init; }
    public bool Succeeded => Kind is null;

    public static Result Ok() => new();
    public static Result Fail(ErrorKind kind, string error) => new() { Kind = kind, Error = error };
}

public class Result<T> : Result
{
    public T? Value { get; private init; }

    public static Result<T> Ok(T value) => new() { Value = value };
    public new static Result<T> Fail(ErrorKind kind, string error) => new() { Kind = kind, Error = error };
}