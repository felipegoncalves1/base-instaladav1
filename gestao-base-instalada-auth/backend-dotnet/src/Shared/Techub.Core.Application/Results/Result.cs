using System.Diagnostics.CodeAnalysis;

namespace Techub.Core.Application.Results;

/// <summary>Resultado de um caso de uso sem valor: sucesso ou <see cref="Error"/>.</summary>
public class Result
{
    protected Result(Error? error) => Error = error;

    public Error? Error { get; }

    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    [MemberNotNullWhen(true, nameof(Error))]
    public bool IsFailure => Error is not null;

    public static Result Success() => new(null);

    public static Result Failure(Error error) => new(error ?? throw new ArgumentNullException(nameof(error)));

    public static Result<T> Success<T>(T value) => Result<T>.Success(value);

    public static implicit operator Result(Error error) => Failure(error);
}

/// <summary>Resultado de um caso de uso com valor: <see cref="Value"/> no sucesso, <see cref="Result.Error"/> na falha.</summary>
public sealed class Result<T> : Result
{
    private readonly T? _value;

    private Result(T? value, Error? error) : base(error) => _value = value;

    /// <summary>Valor do sucesso; lança se o resultado for uma falha.</summary>
    public T Value => IsSuccess ? _value! : throw new InvalidOperationException($"Resultado com erro: {Error!.Message}");

    public static Result<T> Success(T value) => new(value, null);

    public static new Result<T> Failure(Error error) => new(default, error ?? throw new ArgumentNullException(nameof(error)));

    public static implicit operator Result<T>(T value) => Success(value);

    public static implicit operator Result<T>(Error error) => Failure(error);
}
