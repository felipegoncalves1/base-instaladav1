using System.Net;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.BaseInstalada.Domain.Configuracoes;
using Techub.BaseInstalada.Domain.Webhooks;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Rotas de webhook (WebhookSubscriptionService/WebhookDeliveryService do Node) na BU ativa: os filtros globais de BU e de exclusão lógica fazem o
/// <c>where({ business_unit_id })</c> e o <c>whereNull('deleted_at')</c>. Ordem do Node (<c>created_at</c> desc) com desempate pelo id.
/// </summary>
public sealed class WebhookRepository(BaseInstaladaDbContext context, IClock clock) : IWebhookRepository
{
    public async Task<(int Total, IReadOnlyList<WebhookSubscription> Rows)> ListSubscriptionsAsync(bool? isActive, string? eventType, int offset, int limit,
        CancellationToken cancellationToken = default)
    {
        var query = context.WebhookSubscriptions.AsNoTracking();
        if (isActive is { } active) query = query.Where(s => s.IsActive == active);
        if (!string.IsNullOrEmpty(eventType)) query = query.Where(s => EF.Functions.Like(s.EventType, $"%{eventType}%"));
        var total = await query.CountAsync(cancellationToken);
        var rows = limit <= 0 ? [] : await query.OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id).Skip(offset).Take(limit).ToListAsync(cancellationToken);
        return (total, rows);
    }

    public Task<WebhookSubscription?> FindSubscriptionAsync(int id, CancellationToken cancellationToken = default) =>
        context.WebhookSubscriptions.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public void AddSubscription(WebhookSubscription subscription) => context.WebhookSubscriptions.Add(subscription);

    public async Task<(int Total, IReadOnlyList<WebhookDeliveryListItemDto> Rows)> ListDeliveriesAsync(WebhookDeliveryListQuery filter, int offset, int limit,
        CancellationToken cancellationToken = default)
    {
        var query = context.WebhookDeliveries.AsNoTracking();
        if (!string.IsNullOrEmpty(filter.Status)) query = query.Where(d => d.Status == filter.Status);
        if (!string.IsNullOrEmpty(filter.EventType)) query = query.Where(d => EF.Functions.Like(d.EventType, $"%{filter.EventType}%"));
        if (filter.SubscriptionId is { } subscriptionId and not 0) query = query.Where(d => d.SubscriptionId == subscriptionId);
        if (!string.IsNullOrEmpty(filter.CorrelationId)) query = query.Where(d => d.CorrelationId == filter.CorrelationId);
        if (filter.CreatedAtFrom is { } from) query = query.Where(d => d.CreatedAt >= from);
        if (filter.CreatedAtTo is { } to) query = query.Where(d => d.CreatedAt <= to);
        if (filter.Search is { } search)
        {
            // Busca única: tipo e ID do evento (texto) ou o nome da assinatura da entrega (na BU ativa, não excluída).
            var pattern = $"%{search}%";
            query = query.Where(d => EF.Functions.Like(d.EventType, pattern) || EF.Functions.Like(d.EventId, pattern)
                                     || context.WebhookSubscriptions.Any(s => s.Id == d.SubscriptionId && EF.Functions.Like(s.Name, pattern)));
        }
        var total = await query.CountAsync(cancellationToken);
        if (limit <= 0) return (total, []);
        var rows = await query.OrderByDescending(d => d.CreatedAt).ThenByDescending(d => d.Id).Skip(offset).Take(limit)
            .Select(d => new WebhookDeliveryListItemDto(d.Id, d.SubscriptionId, d.BusinessUnitId, d.DomainEventId, d.EventId, d.EventType,
                d.PayloadSchemaVersion, d.Status, d.AttemptsCount, d.NextRetryAt, d.LastError, d.CorrelationId, d.IdempotencyKey, d.DispatchedAt,
                d.CreatedAt, d.UpdatedAt))
            .ToListAsync(cancellationToken);
        return (total, rows);
    }

    public Task<WebhookDelivery?> FindDeliveryAsync(int id, CancellationToken cancellationToken = default) =>
        context.WebhookDeliveries.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    /// <summary>Tentativas na ordem de gravação (id) — o Node de 30/11: depois de um reprocessamento a numeração recomeça em 1 e as novas ficam depois.</summary>
    public async Task<IReadOnlyList<WebhookDeliveryAttemptDto>> ListAttemptsAsync(int deliveryId, CancellationToken cancellationToken = default) =>
        (await context.WebhookDeliveryAttempts.AsNoTracking().Where(a => a.DeliveryId == deliveryId).OrderBy(a => a.Id)
            .ToListAsync(cancellationToken)).Select(WebhookDeliveryAttemptDto.From).ToList();

    public async Task<int> ChangeDeliveryStatusAsync(int id, IReadOnlyCollection<string> fromStatuses, string toStatus, bool resetForRetry,
        CancellationToken cancellationToken = default)
    {
        // Filtro global de BU: só a entrega da BU ativa.
        var query = context.WebhookDeliveries.Where(d => d.Id == id && fromStatuses.Contains(d.Status));
        var now = clock.Now;
        if (context.Database.IsRelational())
            return resetForRetry
                ? await query.ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, toStatus).SetProperty(d => d.AttemptsCount, 0)
                    .SetProperty(d => d.NextRetryAt, (DateTime?)null).SetProperty(d => d.LastError, (string?)null).SetProperty(d => d.UpdatedAt, now),
                    cancellationToken)
                : await query.ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, toStatus).SetProperty(d => d.UpdatedAt, now), cancellationToken);
        if (await query.FirstOrDefaultAsync(cancellationToken) is not { } delivery || !fromStatuses.Contains(delivery.Status)) return 0;
        delivery.Status = toStatus;
        if (resetForRetry)
        {
            delivery.AttemptsCount = 0;
            delivery.NextRetryAt = null;
            delivery.LastError = null;
        }
        await context.SaveChangesAsync(cancellationToken);
        return 1;
    }

    public async Task<IReadOnlyDictionary<string, int>> CountDeliveriesByStatusAsync(CancellationToken cancellationToken = default)
    {
        var rows = await context.WebhookDeliveries.AsNoTracking().GroupBy(d => d.Status).Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in rows.OrderBy(r => r.Status, StringComparer.Ordinal)) result[row.Status] = row.Count;
        return result;
    }
}

/// <summary>
/// Despachante (Worker, processo de sistema: sem filtro de BU). Cada operação grava na hora (o Node faz um comando por passo). A reserva usa
/// <c>ExecuteUpdate</c> condicional no SQL Server — <c>UPDATE webhook_deliveries SET status = 'IN_FLIGHT', updated_at = @now WHERE id = @id AND
/// (status = 'PENDING' OR (status = 'RETRY_SCHEDULED' AND next_retry_at &lt;= @now))</c>, o mesmo <c>markInFlight</c> do Node de 30/11: o UPDATE trava a
/// linha e o segundo despachante (.NET ou Node) reavalia a condição e afeta 0 linhas. A recuperação das presas em IN_FLIGHT também é um UPDATE
/// condicional (<c>recoverStuckInFlight</c>). No provider InMemory (testes), as mesmas condições nas entidades rastreadas.
/// </summary>
public sealed class WebhookDispatchStore(BaseInstaladaDbContext context) : IWebhookDispatchStore
{
    public async Task<IReadOnlyList<RecordedDomainEvent>> ListRecordedEventsAsync(int batchSize, CancellationToken cancellationToken = default) =>
        await context.DomainEvents.AsNoTracking()
            .Where(e => e.Status == "RECORDED" && e.ProcessedAt == null)
            .OrderBy(e => e.Id).Take(batchSize)
            .Select(e => new RecordedDomainEvent(e.Id, e.EventId, e.EventType, e.BusinessUnitId, e.PayloadJson, e.CorrelationId, e.SchemaVersion))
            .ToListAsync(cancellationToken);

    public async Task MarkEventIgnoredAsync(int id, string reason, DateTime processedAt, CancellationToken cancellationToken = default)
    {
        if (await context.DomainEvents.FirstOrDefaultAsync(e => e.Id == id, cancellationToken) is not { } domainEvent) return;
        domainEvent.Status = "IGNORED";
        domainEvent.ProcessedAt = processedAt;
        domainEvent.ErrorMessage = reason;
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkEventErrorAsync(int id, string reason, DateTime processedAt, CancellationToken cancellationToken = default)
    {
        if (await context.DomainEvents.FirstOrDefaultAsync(e => e.Id == id, cancellationToken) is not { } domainEvent) return;
        domainEvent.Status = "ERROR";
        domainEvent.ProcessedAt = processedAt;
        domainEvent.ErrorMessage = reason;
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkEventProcessedAsync(int id, DateTime processedAt, CancellationToken cancellationToken = default)
    {
        if (await context.DomainEvents.FirstOrDefaultAsync(e => e.Id == id, cancellationToken) is not { } domainEvent) return;
        domainEvent.ProcessedAt = processedAt;
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<WebhookSubscription>> ListActiveSubscriptionsAsync(string eventType, int businessUnitId,
        CancellationToken cancellationToken = default) =>
        await context.WebhookSubscriptions.AsNoTracking()
            .Where(s => s.EventType == eventType && s.BusinessUnitId == businessUnitId && s.IsActive)
            .OrderBy(s => s.Id).ToListAsync(cancellationToken);

    public async Task<(int Id, bool Created)> CreateDeliveryIdempotentAsync(WebhookDelivery delivery, CancellationToken cancellationToken = default)
    {
        var existing = await context.WebhookDeliveries.AsNoTracking().Where(d => d.IdempotencyKey == delivery.IdempotencyKey).Select(d => (int?)d.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing is { } id) return (id, false);
        context.WebhookDeliveries.Add(delivery);
        await context.SaveChangesAsync(cancellationToken);
        return (delivery.Id, true);
    }

    public async Task<IReadOnlyList<int>> ListDueDeliveryIdsAsync(DateTime now, int batchSize, CancellationToken cancellationToken = default) =>
        await context.WebhookDeliveries.AsNoTracking()
            .Where(d => d.Status == WebhookDeliveryStatus.Pending || (d.Status == WebhookDeliveryStatus.RetryScheduled && d.NextRetryAt <= now))
            .OrderBy(d => d.Id).Take(batchSize).Select(d => d.Id).ToListAsync(cancellationToken);

    public async Task<WebhookDelivery?> ClaimDeliveryAsync(int id, DateTime now, CancellationToken cancellationToken = default)
    {
        var due = context.WebhookDeliveries.Where(d => d.Id == id
            && (d.Status == WebhookDeliveryStatus.Pending || (d.Status == WebhookDeliveryStatus.RetryScheduled && d.NextRetryAt <= now)));
        if (context.Database.IsRelational())
        {
            // updated_at marca a reserva (a recuperação das presas em IN_FLIGHT compara com ele), como o markInFlight do Node.
            var claimed = await due.ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, WebhookDeliveryStatus.InFlight).SetProperty(d => d.UpdatedAt, now),
                cancellationToken);
            return claimed == 1 ? await context.WebhookDeliveries.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, cancellationToken) : null;
        }
        if (await due.FirstOrDefaultAsync(cancellationToken) is not { } delivery
            || !(delivery.Status == WebhookDeliveryStatus.Pending || (delivery.Status == WebhookDeliveryStatus.RetryScheduled && delivery.NextRetryAt <= now)))
            return null;
        delivery.Status = WebhookDeliveryStatus.InFlight;
        delivery.UpdatedAt = now;
        await context.SaveChangesAsync(cancellationToken);
        context.Entry(delivery).State = EntityState.Detached;
        return delivery;
    }

    public async Task<int> RecoverStuckInFlightAsync(DateTime cutoff, DateTime now, CancellationToken cancellationToken = default)
    {
        var stuck = context.WebhookDeliveries.Where(d => d.Status == WebhookDeliveryStatus.InFlight && d.UpdatedAt < cutoff);
        if (context.Database.IsRelational())
            return await stuck.ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, WebhookDeliveryStatus.RetryScheduled).SetProperty(d => d.NextRetryAt, now)
                .SetProperty(d => d.LastError, WebhookMessages.EnvioInterrompido).SetProperty(d => d.UpdatedAt, now), cancellationToken);
        var rows = await stuck.ToListAsync(cancellationToken);
        foreach (var delivery in rows)
        {
            delivery.Status = WebhookDeliveryStatus.RetryScheduled;
            delivery.NextRetryAt = now;
            delivery.LastError = WebhookMessages.EnvioInterrompido;
            delivery.UpdatedAt = now;
        }
        await context.SaveChangesAsync(cancellationToken);
        foreach (var delivery in rows) context.Entry(delivery).State = EntityState.Detached;
        return rows.Count;
    }

    public Task<WebhookSubscription?> FindSubscriptionForDispatchAsync(int id, CancellationToken cancellationToken = default) =>
        context.WebhookSubscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task AddAttemptAsync(WebhookDeliveryAttempt attempt, CancellationToken cancellationToken = default)
    {
        context.WebhookDeliveryAttempts.Add(attempt);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateDeliveryAsync(int id, Action<WebhookDelivery> change, CancellationToken cancellationToken = default)
    {
        if (await context.WebhookDeliveries.FirstOrDefaultAsync(d => d.Id == id, cancellationToken) is not { } delivery) return;
        change(delivery);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task TouchHeartbeatAsync(string value, CancellationToken cancellationToken = default)
    {
        var row = await context.SystemConfigs.FirstOrDefaultAsync(c => c.ConfigKey == WebhookWorkerSettings.HeartbeatKey, cancellationToken);
        if (row is null) context.SystemConfigs.Add(new SystemConfig { ConfigKey = WebhookWorkerSettings.HeartbeatKey, ConfigValue = value });
        else row.ConfigValue = value;
        await context.SaveChangesAsync(cancellationToken);
    }

    public void DiscardChanges() => context.ChangeTracker.Clear();

    /// <summary>Bloco B14 (ABI-04): a situação da resposta ao OE da solicitação cuja última resposta é o evento (o despachante é processo de sistema).</summary>
    public async Task AtualizarRespostaOeAsync(string eventId, bool entregue, CancellationToken cancellationToken = default)
    {
        var solicitacao = await context.SolicitacoesOe.IgnoreQueryFilters([Techub.Core.Data.TechubDbContext.BusinessUnitFilter])
            .FirstOrDefaultAsync(s => s.RespostaEventoId == eventId, cancellationToken);
        if (solicitacao is null
            || Techub.BaseInstalada.Domain.SolicitacoesOe.SolicitacaoOeResposta.DepoisDaEntrega(solicitacao.RespostaSituacao, entregue) is not { } nova)
            return;
        solicitacao.RespostaSituacao = nova;
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Bloco B15 (ABI-15): a entrega do lote do estado diário (o despachante é processo de sistema) e a contagem dos lotes com falha da execução.</summary>
    public async Task AtualizarLoteEstadoAsync(string eventId, bool entregue, CancellationToken cancellationToken = default)
    {
        var lote = await context.EstadoDiarioLotes.IgnoreQueryFilters([Techub.Core.Data.TechubDbContext.BusinessUnitFilter])
            .FirstOrDefaultAsync(l => l.EventId == eventId, cancellationToken);
        if (lote is null || Techub.BaseInstalada.Domain.EstadoDiario.EstadoDiarioEntrega.DepoisDaEntrega(lote.SituacaoEntrega, entregue) is not { } nova) return;
        lote.SituacaoEntrega = nova;
        await context.SaveChangesAsync(cancellationToken);
        var execucao = await context.EstadoDiarioExecucoes.IgnoreQueryFilters([Techub.Core.Data.TechubDbContext.BusinessUnitFilter])
            .FirstOrDefaultAsync(e => e.Id == lote.ExecucaoId, cancellationToken);
        if (execucao is null) return;
        execucao.LotesComFalha = await context.EstadoDiarioLotes.IgnoreQueryFilters([Techub.Core.Data.TechubDbContext.BusinessUnitFilter])
            .CountAsync(l => l.ExecucaoId == execucao.Id && l.SituacaoEntrega == Techub.BaseInstalada.Domain.EstadoDiario.EstadoDiarioEntrega.FalhaEntrega,
                cancellationToken);
        execucao.Situacao = Techub.BaseInstalada.Domain.EstadoDiario.EstadoDiarioSituacao.DepoisDasEntregas(execucao.Situacao, execucao.LotesComFalha);
        await context.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Resolução de nomes pelo DNS do sistema operacional (o <c>dns.lookup(..., { all: true })</c> do Node).</summary>
public sealed class DnsHostAddressResolver : IHostAddressResolver
{
    public async Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken = default) =>
        await Dns.GetHostAddressesAsync(host, cancellationToken);
}
