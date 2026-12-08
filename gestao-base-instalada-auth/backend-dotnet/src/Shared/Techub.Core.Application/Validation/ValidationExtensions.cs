using FluentValidation;
using FluentValidation.Results;
using Techub.Core.Application.Results;

namespace Techub.Core.Application.Validation;

/// <summary>Ponte FluentValidation → <see cref="Error"/> no formato do contrato (<c>details: [{ field, message }]</c>).</summary>
public static class ValidationExtensions
{
    /// <summary>
    /// Erro de validação a partir das falhas: a mensagem principal é a da primeira falha (como o <c>fieldError</c> do Node)
    /// e cada falha vira um detalhe <c>{ field, message }</c>. O campo é o <c>PropertyName</c> (use
    /// <c>OverridePropertyName("razao_social")</c> para o nome do contrato).
    /// </summary>
    public static Error ToError(this ValidationResult result)
    {
        if (result.IsValid) throw new InvalidOperationException("Validação sem falhas não gera erro.");
        var first = result.Errors[0];
        var type = first.CustomState is ErrorType custom ? custom : ErrorType.Validation;
        return new Error(type, first.ErrorMessage,
            Details: result.Errors
                .Where(e => !string.IsNullOrEmpty(e.PropertyName))
                .Select(e => ErrorDetail.Field(e.PropertyName, e.ErrorMessage))
                .ToList());
    }

    /// <summary>Valida e devolve o erro (ou nulo se válido).</summary>
    public static async Task<Error?> ValidateToErrorAsync<T>(this IValidator<T> validator, T instance,
        CancellationToken cancellationToken = default)
    {
        var result = await validator.ValidateAsync(instance, cancellationToken);
        return result.IsValid ? null : result.ToError();
    }
}
