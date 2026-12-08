namespace Techub.Core.Domain.Exceptions;

/// <summary>Violação de regra de negócio detectada no domínio.</summary>
public class DomainException : Exception
{
    public DomainException(string message) : base(message) { }

    public DomainException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>Valor inválido para um campo do formulário (a tela mostra a mensagem no campo <see cref="Field"/>).</summary>
public sealed class DomainValidationException(string field, string message) : DomainException(message)
{
    public string Field { get; } = field;
}

/// <summary>Gravação que viola o isolamento por Business Unit (registro de outra BU, ou sem BU ativa).</summary>
public sealed class BusinessUnitIsolationException(string entity, int? sessionBusinessUnitId, int? recordBusinessUnitId)
    : DomainException($"Violação de isolamento: gravação de {entity} da Business Unit {recordBusinessUnitId?.ToString() ?? "(nenhuma)"} " +
                      $"com a Business Unit ativa {sessionBusinessUnitId?.ToString() ?? "(nenhuma)"}.")
{
    public string Entity { get; } = entity;
    public int? SessionBusinessUnitId { get; } = sessionBusinessUnitId;
    public int? RecordBusinessUnitId { get; } = recordBusinessUnitId;
}
