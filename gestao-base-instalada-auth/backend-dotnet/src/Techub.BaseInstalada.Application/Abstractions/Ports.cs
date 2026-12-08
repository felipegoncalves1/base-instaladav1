namespace Techub.BaseInstalada.Application.Abstractions;

/// <summary>Resultado gravado na trilha (<c>audit_logs.result</c>).</summary>
public static class AuditResult
{
    public const string Success = "SUCCESS";
    public const string Error = "ERROR";
}

/// <summary>
/// Um registro da trilha de auditoria (<c>audit_logs</c>), como o <c>AuditService.log</c> do Node. <see cref="OldValues"/> e
/// <see cref="NewValues"/> são mascarados (dados sensíveis) e gravados como JSON com as chaves exatamente como informadas.
/// BU, IP, user agent e ids da requisição vêm do contexto quando não informados.
/// </summary>
public sealed record AuditEntry(string Action, string Entity, string Result)
{
    public int? ActorUserId { get; init; }
    public int? TargetUserId { get; init; }
    public int? BusinessUnitId { get; init; }
    public int? RecordId { get; init; }
    public string? IpAddress { get; init; }
    public string? UserAgent { get; init; }
    public object? OldValues { get; init; }
    public object? NewValues { get; init; }
}

/// <summary>
/// Trilha de auditoria explícita (ações nomeadas: <c>criacao_cliente</c>, <c>login_sucesso</c>...). A gravação é
/// independente da transação do caso de uso e nunca derruba a requisição (falha vai só para o log), como no Node.
/// </summary>
public interface IAuditTrail
{
    Task LogAsync(AuditEntry entry, CancellationToken cancellationToken = default);
}

/// <summary>Ambiente da aplicação para os eventos de domínio (production, homologation ou development).</summary>
public sealed class AppEnvironmentOptions
{
    public string Name { get; set; } = "development";
}
