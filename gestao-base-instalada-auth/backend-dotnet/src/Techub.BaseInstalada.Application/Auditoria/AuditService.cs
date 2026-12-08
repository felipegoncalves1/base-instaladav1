using Techub.BaseInstalada.Application.Abstractions;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Application.Auditoria;

/// <summary>
/// Valores de <c>old_values</c>/<c>new_values</c> da trilha na ordem em que forem acrescentados (o objeto literal do Node).
/// Chave ausente aqui = chave <c>undefined</c> no Node (o <c>JSON.stringify</c> a omite); <c>null</c> é gravado.
/// </summary>
public sealed class AuditValues : Dictionary<string, object?>
{
    public AuditValues() : base(StringComparer.Ordinal) { }

    public AuditValues(IEnumerable<KeyValuePair<string, object?>> values) : this()
    {
        foreach (var (key, value) in values) this[key] = value;
    }
}

/// <summary>
/// <c>AuditService.log</c> do Node para os casos de uso: grava na trilha <c>audit_logs</c> com o usuário da requisição como
/// autor e a BU ativa (a BU informada prevalece; sem nenhuma, vale a da requisição, como o <c>requestContext</c> do Node).
/// A trilha (<see cref="IAuditTrail"/>) mascara os dados sensíveis (sensitiveData.ts), normaliza o IP, pega user agent e ids
/// da requisição, grava fora da transação do caso de uso e nunca derruba a requisição.
/// </summary>
public sealed class AuditService(IAuditTrail trail, ICurrentUser currentUser, ICurrentBusinessUnit currentBusinessUnit)
{
    /// <summary>Registro de sucesso (<c>result: 'SUCCESS'</c>) da ação sobre o registro <paramref name="recordId"/> de <paramref name="entity"/>.</summary>
    public Task SuccessAsync(string action, string entity, int? recordId, object? oldValues = null, object? newValues = null,
        CancellationToken cancellationToken = default) =>
        LogAsync(action, entity, AuditResult.Success, recordId, oldValues, newValues, cancellationToken);

    /// <summary>Registro com o resultado informado (<see cref="AuditResult"/>).</summary>
    public Task LogAsync(string action, string entity, string result, int? recordId, object? oldValues = null, object? newValues = null,
        CancellationToken cancellationToken = default) =>
        trail.LogAsync(new AuditEntry(action, entity, result)
        {
            ActorUserId = currentUser.Id,
            BusinessUnitId = currentBusinessUnit.Id,
            RecordId = recordId,
            OldValues = oldValues,
            NewValues = newValues,
        }, cancellationToken);
}
