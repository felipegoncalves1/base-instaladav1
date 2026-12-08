using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Security;

namespace Techub.BaseInstalada.Application.Auditoria;

/// <summary><c>AuditService.normalizeIp</c> do Node: sem IP, IPv6 de loopback ou "localhost" → 127.0.0.1; tira o prefixo <c>::ffff:</c>.</summary>
public static class AuditIp
{
    public static string Normalize(string? ip)
    {
        if (string.IsNullOrEmpty(ip)) return "127.0.0.1";
        var clean = ip.Trim();
        if (clean.StartsWith("::ffff:", StringComparison.Ordinal)) clean = clean[7..];
        return clean.ToLowerInvariant() is "::1" or "1" or "localhost" or "na" or "" ? "127.0.0.1" : clean;
    }
}

/// <summary>
/// Registro da trilha gravado dentro da transação do caso de uso — o <c>AuditService.logWith(trx, …)</c> que o Node passou a usar em 30/11 no
/// lugar do <c>db('audit_logs').insert</c> direto (UserService, UserAccessService e a aprovação com acesso completo): a MESMA linha do
/// <c>AuditService.log</c> (<c>buildRow</c>) — valores com a máscara de dados sensíveis, BU da requisição, <c>request_id</c>/<c>correlation_id</c>,
/// IP normalizado e user agent —, desfeita junto se a transação falhar. O registro volta para o repositório do módulo acrescentar ao contexto.
/// </summary>
public sealed class DirectAuditLog(ICurrentUser currentUser, ICurrentBusinessUnit currentBusinessUnit, IRequestContext request, IClock clock)
{
    public AuditLog Create(string action, string entity, int? recordId, int targetUserId, AuditValues? oldValues = null,
        AuditValues? newValues = null) => new()
    {
        ActorUserId = currentUser.Id is 0 ? null : currentUser.Id,
        TargetUserId = targetUserId is 0 ? null : targetUserId,
        BusinessUnitId = currentBusinessUnit.Id,
        Action = action,
        Entity = entity,
        RecordId = recordId is 0 ? null : recordId,
        Result = AuditResult.Success,
        IpAddress = Truncate(AuditIp.Normalize(request.IpAddress), 45),
        UserAgent = string.IsNullOrEmpty(request.UserAgent) ? null : Truncate(request.UserAgent, 255),
        RequestId = request.RequestId is null ? null : Truncate(request.RequestId, 200),
        CorrelationId = request.CorrelationId is null ? null : Truncate(request.CorrelationId, 200),
        OldValues = SensitiveDataMasker.MaskToJson(oldValues),
        NewValues = SensitiveDataMasker.MaskToJson(newValues),
        CreatedAt = clock.Now,
    };

    /// <summary>
    /// A mesma linha a partir de um <see cref="AuditEntry"/> com autor, alvo, IP e user agent informados (o <c>logWith(trx, data)</c> com os campos
    /// do <c>data</c>): o que não vier sai da requisição, como o <c>buildRow</c> do Node (BU, IP, user agent). Usado onde o autor não é o usuário
    /// da requisição (ex.: a sincronização do login AD, em que a requisição é anônima).
    /// </summary>
    public AuditLog FromEntry(AuditEntry entry) => new()
    {
        ActorUserId = entry.ActorUserId is 0 ? null : entry.ActorUserId,
        TargetUserId = entry.TargetUserId is 0 ? null : entry.TargetUserId,
        BusinessUnitId = entry.BusinessUnitId ?? currentBusinessUnit.Id,
        Action = Truncate(entry.Action, 100),
        Entity = Truncate(entry.Entity, 50),
        RecordId = entry.RecordId is 0 ? null : entry.RecordId,
        Result = entry.Result,
        IpAddress = Truncate(AuditIp.Normalize(string.IsNullOrEmpty(entry.IpAddress) ? request.IpAddress : entry.IpAddress), 45),
        UserAgent = (entry.UserAgent ?? request.UserAgent) is { Length: > 0 } userAgent ? Truncate(userAgent, 255) : null,
        RequestId = request.RequestId is null ? null : Truncate(request.RequestId, 200),
        CorrelationId = request.CorrelationId is null ? null : Truncate(request.CorrelationId, 200),
        OldValues = SensitiveDataMasker.MaskToJson(entry.OldValues),
        NewValues = SensitiveDataMasker.MaskToJson(entry.NewValues),
        CreatedAt = clock.Now,
    };

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
