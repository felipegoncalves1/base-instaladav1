using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Security;

namespace Techub.BaseInstalada.Data.Auditing;

/// <summary>
/// Trilha <c>audit_logs</c> (AuditService.log do Node): grava num contexto próprio, fora da transação do caso de uso, e
/// nunca derruba a requisição (falha vai só para o log). Valores antigos/novos mascarados; IP normalizado. Bloco B14: com a
/// <see cref="TrilhaAdiada"/> ligada (a transação externa da confirmação de Solicitação de Conciliação), o registro é montado na hora e gravado só no
/// fim da transação.
/// </summary>
public sealed class AuditTrail(IServiceScopeFactory scopes, IRequestContext request, ICurrentBusinessUnit currentBusinessUnit,
    IClock clock, ILogger<AuditTrail> logger, TrilhaAdiada? adiamento = null) : IAuditTrail
{
    public async Task LogAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        if (adiamento is { Adiando: true })
        {
            AuditLog? montado = null;
            try
            {
                montado = Montar(entry);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Falha ao montar a trilha de auditoria ({Action}/{Entity}).", entry.Action, entry.Entity);
            }
            if (montado is not null) adiamento.Adiar(entry.Result, _ => GravarAsync(montado, entry));
            return;
        }
        try
        {
            await GravarAsync(Montar(entry), entry);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falha ao gravar a trilha de auditoria ({Action}/{Entity}).", entry.Action, entry.Entity);
        }
    }

    private AuditLog Montar(AuditEntry entry) => new()
    {
        ActorUserId = entry.ActorUserId is 0 ? null : entry.ActorUserId,
        TargetUserId = entry.TargetUserId is 0 ? null : entry.TargetUserId,
        BusinessUnitId = entry.BusinessUnitId ?? currentBusinessUnit.Id,
        Action = Truncate(entry.Action, 100)!,
        Entity = Truncate(entry.Entity, 50)!,
        RecordId = entry.RecordId is 0 ? null : entry.RecordId,
        Result = entry.Result,
        IpAddress = Truncate(NormalizeIp(entry.IpAddress ?? request.IpAddress), 45),
        UserAgent = Truncate(entry.UserAgent ?? request.UserAgent, 255),
        RequestId = Truncate(request.RequestId, 200),
        CorrelationId = Truncate(request.CorrelationId, 200),
        OldValues = SensitiveDataMasker.MaskToJson(entry.OldValues),
        NewValues = SensitiveDataMasker.MaskToJson(entry.NewValues),
        CreatedAt = clock.Now,
    };

    private async Task GravarAsync(AuditLog row, AuditEntry entry)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
            context.AuditLogs.Add(row);
            await context.SaveChangesAsync(CancellationToken.None); // a trilha é gravada mesmo se o cliente desistir
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falha ao gravar a trilha de auditoria ({Action}/{Entity}).", entry.Action, entry.Entity);
        }
    }

    /// <summary>normalizeIp do Node: sem IP, IPv6 de loopback ou "localhost" → 127.0.0.1; tira o prefixo ::ffff: (<see cref="AuditIp"/>).</summary>
    public static string NormalizeIp(string? ip) => AuditIp.Normalize(ip);

    internal static string? Truncate(string? value, int max) => value is null || value.Length <= max ? value : value[..max];
}

/// <summary>Outbox <c>domain_events</c>: nomes do envelope pelo contexto da requisição; gravação num contexto próprio.</summary>
public sealed class DomainEventStore(BaseInstaladaDbContext context, IServiceScopeFactory scopes, ILogger<DomainEventStore> logger)
    : IDomainEventStore
{
    public async Task<(string? Code, string? Name)?> FindBusinessUnitAsync(int businessUnitId, CancellationToken cancellationToken = default)
    {
        var bu = await context.BusinessUnits.IgnoreQueryFilters().Where(b => b.Id == businessUnitId)
            .Select(b => new { b.Code, b.Name }).FirstOrDefaultAsync(cancellationToken);
        return bu is null ? null : (bu.Code, bu.Name);
    }

    public Task<string?> FindUserNameAsync(int userId, CancellationToken cancellationToken = default) =>
        context.Users.IgnoreQueryFilters().Where(u => u.Id == userId).Select(u => u.Name).FirstOrDefaultAsync(cancellationToken);

    public async Task AppendAsync(DomainEvent domainEvent, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var outbox = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
            outbox.DomainEvents.Add(domainEvent);
            await outbox.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falha ao gravar o evento de domínio {EventType}.", domainEvent.EventType);
        }
    }

    /// <summary>Bloco B10 (ABI-14): o evento entra no contexto do caso de uso e vai para o banco no <c>SaveChanges</c> da operação.</summary>
    public void Add(DomainEvent domainEvent) => context.DomainEvents.Add(domainEvent);
}
