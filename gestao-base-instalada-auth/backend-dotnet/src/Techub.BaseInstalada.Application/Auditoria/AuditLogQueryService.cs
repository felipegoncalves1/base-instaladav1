using System.Text.Json;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Comum;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Usuarios;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;
using Techub.Core.Application.Security;

namespace Techub.BaseInstalada.Application.Auditoria;

/// <summary>Mensagens do AuditController do Node.</summary>
public static class AuditLogMessages
{
    public const string Listados = "Logs de auditoria carregados com sucesso.";
    public const string ListarErro = "Erro ao carregar logs de auditoria.";
}

/// <summary>
/// Item de GET /api/audit-logs: as colunas do <c>select</c> (na ordem), com o IP normalizado, <c>old_values</c>/<c>new_values</c> como
/// objeto JSON mascarado e, no fim, <c>actor_name</c> ("Sistema" sem autor) e <c>target_name</c> ("" sem alvo) — a ordem do
/// <c>{ ...log, ip_address, actor_name, target_name, old_values, new_values }</c>.
/// </summary>
public sealed record AuditLogItemDto(
    int Id,
    int? ActorUserId,
    int? TargetUserId,
    string Action,
    string Entity,
    int? RecordId,
    string Result,
    string IpAddress,
    string? UserAgent,
    string? RequestId,
    string? CorrelationId,
    JsonNode? OldValues,
    JsonNode? NewValues,
    DateTime? CreatedAt,
    string ActorName,
    string TargetName);

/// <summary>
/// Página: <c>{ data, total, page, limit }</c>. <c>page</c>/<c>limit</c> são os do <c>resolvePagination</c> do Node de 30/11 (inválido ou ≤ 0 =
/// 1 e 20; limite até 100).
/// </summary>
public sealed record AuditLogPageDto(IReadOnlyList<AuditLogItemDto> Data, int Total, long Page, int Limit);

/// <summary>Query de GET /api/audit-logs, como veio.</summary>
public sealed record AuditLogQuery(string? UserId = null, string? Action = null, string? DateFrom = null, string? DateTo = null,
    string? Page = null, string? Limit = null);

/// <summary>
/// Filtros resolvidos. <see cref="FilterByActor"/> com <see cref="ActorUserId"/> nulo = filtro que nunca casa. <see cref="Skip"/> nulo =
/// página além do fim (só o total); <see cref="Take"/> nulo = sem limite.
/// </summary>
public sealed record AuditLogFilter(bool FilterByActor, long? ActorUserId, string? Action, DateTime? From, DateTime? To, int? Skip, int? Take);

/// <summary>Consulta de <c>audit_logs</c> (sem filtro de BU, como o Node) e nomes dos usuários (inclusive excluídos).</summary>
public interface IAuditLogQueryRepository
{
    /// <summary>Total e página, do mais recente para o mais antigo (desempate pelo id).</summary>
    Task<(int Total, IReadOnlyList<AuditLog> Data)> ListAsync(AuditLogFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Nome de cada usuário (inclusive excluído) pelo id.</summary>
    Task<IReadOnlyDictionary<int, string>> UserNamesAsync(IReadOnlyCollection<int> userIds, CancellationToken cancellationToken = default);
}

/// <summary>
/// Consulta da trilha (AuditController.list do Node): todas as BUs, filtros <c>user_id</c> (autor; texto comparado como o MySQL compara
/// com coluna numérica), <c>action</c> (LIKE sem escapar curingas), <c>date_from</c>/<c>date_to</c> (texto de data/hora como o MySQL
/// converte; inválido = filtro ignorado, como nos eventos de domínio), paginação do <c>resolvePagination</c> (padrão 1 e 20, teto 100; ordem
/// <c>created_at</c> e id, do mais recente), nomes do autor e do alvo e os valores mascarados de novo na leitura.
/// </summary>
public sealed class AuditLogQueryService(IAuditLogQueryRepository repository)
{
    public async Task<Result<AuditLogPageDto>> ListAsync(AuditLogQuery query, CancellationToken cancellationToken = default)
    {
        var (page, limit, offset) = UserAdminRules.ResolvePagination(query.Page, query.Limit, UserAdminRules.AuditListLimit);
        int? skip = offset <= int.MaxValue ? (int)offset : null;

        var filter = new AuditLogFilter(
            FilterByActor: !string.IsNullOrEmpty(query.UserId),
            ActorUserId: string.IsNullOrEmpty(query.UserId) ? null : MySqlCompat.ToIntegerKey(query.UserId),
            Action: string.IsNullOrEmpty(query.Action) ? null : query.Action,
            From: string.IsNullOrEmpty(query.DateFrom) ? null : DomainEventQueryService.ParseDateTime(query.DateFrom),
            To: string.IsNullOrEmpty(query.DateTo) ? null : DomainEventQueryService.ParseDateTime(query.DateTo),
            Skip: skip,
            Take: limit);
        var (total, rows) = await repository.ListAsync(filter, cancellationToken);

        var userIds = rows.SelectMany(r => new[] { r.ActorUserId, r.TargetUserId }).OfType<int>().Where(id => id != 0).Distinct().ToList();
        var names = userIds.Count == 0 ? new Dictionary<int, string>() : await repository.UserNamesAsync(userIds, cancellationToken);
        var data = rows.Select(r => new AuditLogItemDto(
                r.Id, r.ActorUserId, r.TargetUserId, r.Action, r.Entity, r.RecordId, r.Result, AuditIp.Normalize(r.IpAddress), r.UserAgent,
                r.RequestId, r.CorrelationId, Values(r.OldValues), Values(r.NewValues), r.CreatedAt,
                r.ActorUserId is { } actor && names.TryGetValue(actor, out var actorName) ? actorName : "Sistema",
                r.TargetUserId is { } target && names.TryGetValue(target, out var targetName) ? targetName : string.Empty))
            .ToList();
        return new AuditLogPageDto(data, total, page, limit);
    }

    /// <summary>
    /// Valor da coluna JSON como o Node o devolve: o mysql2 já entrega o JSON lido; valor "falso" (null, false, 0, "") vira <c>null</c>;
    /// texto JSON passa por um <c>JSON.parse</c> (falha = o próprio texto); depois o <c>sanitizePayload</c>. Conteúdo que não é JSON
    /// (só fora do banco, que tem CHECK ISJSON) fica como texto.
    /// </summary>
    public static JsonNode? Values(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(raw);
        }
        catch (JsonException)
        {
            return SensitiveDataMasker.Mask(JsonValue.Create(raw));
        }
        if (!IsTruthy(parsed)) return null;
        if (parsed is JsonValue value && value.GetValueKind() == JsonValueKind.String)
        {
            try
            {
                parsed = JsonNode.Parse(value.GetValue<string>());
            }
            catch (JsonException)
            {
                // fica o texto
            }
        }
        return SensitiveDataMasker.Mask(parsed);
    }

    private static bool IsTruthy(JsonNode? node) => node switch
    {
        null => false,
        JsonValue v => v.GetValueKind() switch
        {
            JsonValueKind.False => false,
            JsonValueKind.Number => v.GetValue<double>() != 0,
            JsonValueKind.String => v.GetValue<string>().Length > 0,
            _ => true,
        },
        _ => true,
    };
}
