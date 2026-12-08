using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Domain.Eventos;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Consultas de <c>domain_events</c> (<c>listEvents</c>, <c>getEventById</c>, <c>findEventsByAggregate</c> do Node). A tabela não tem
/// filtro global de BU (trilha com BU opcional): a BU é conferida aqui, como no Node. Ordem por ocorrência (mais recente primeiro) e
/// id, para a paginação ser estável. O "like" do tipo não escapa curingas, como o Node.
/// </summary>
public sealed class DomainEventQueryRepository(BaseInstaladaDbContext context) : IDomainEventQueryRepository
{
    private const int AggregateLimit = 500;

    public async Task<(int Total, IReadOnlyList<DomainEventListItemDto> Data)> ListAsync(DomainEventFilter f, CancellationToken cancellationToken = default)
    {
        var query = context.DomainEvents.AsNoTracking().Where(e => e.BusinessUnitId == f.BusinessUnitId);
        if (f.RestrictToProjetoIds is { } allowed)
        {
            var ids = allowed.ToList();
            query = query.Where(e => e.ProjetoId == null || ids.Contains(e.ProjetoId.Value)); // whereIn(...).orWhereNull(...)
        }
        if (f.EventType is { } eventType) query = query.Where(e => EF.Functions.Like(e.EventType, "%" + eventType + "%"));
        if (f.AggregateType is { } aggregateType) query = query.Where(e => e.AggregateType == aggregateType);
        query = ById(query, f.AggregateId, e => e.AggregateId);
        query = ById(query, f.ClienteId, e => e.ClienteId);
        query = ById(query, f.ProjetoId, e => e.ProjetoId);
        query = ById(query, f.ContratoId, e => e.ContratoId);
        query = ById(query, f.AtivoId, e => e.AtivoId);
        query = ById(query, f.CicloId, e => e.CicloId);
        query = ById(query, f.LocalidadeId, e => e.LocalidadeId);
        query = ById(query, f.ActorUserId, e => e.ActorUserId);
        if (f.Source is { } source) query = query.Where(e => e.Source == source);
        if (f.Status is { } status) query = query.Where(e => e.Status == status);
        if (f.OccurredAtFrom is { } from) query = query.Where(e => e.OccurredAt >= from);
        if (f.OccurredAtTo is { } to) query = query.Where(e => e.OccurredAt <= to);

        var total = await query.CountAsync(cancellationToken);
        var data = await query.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id).Skip(f.Offset).Take(f.Limit)
            .Select(e => new DomainEventListItemDto(e.Id, e.EventId, e.EventType, e.SchemaVersion, e.AggregateType, e.AggregateId, e.BusinessUnitId,
                e.ClienteId, e.ProjetoId, e.ContratoId, e.AtivoId, e.CicloId, e.LocalidadeId, e.ActorUserId, e.ActorType, e.Source, e.OccurredAt,
                e.Status))
            .ToListAsync(cancellationToken);
        return (total, data);
    }

    public Task<DomainEvent?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        context.DomainEvents.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<IReadOnlyList<DomainEvent>> ListByAggregateAsync(string aggregateType, int aggregateId, int businessUnitId,
        IReadOnlyCollection<int>? restrictToProjetoIds, CancellationToken cancellationToken = default)
    {
        var query = context.DomainEvents.AsNoTracking()
            .Where(e => e.AggregateType == aggregateType && e.AggregateId == aggregateId && e.BusinessUnitId == businessUnitId);
        if (restrictToProjetoIds is { } allowed)
        {
            var ids = allowed.ToList();
            query = query.Where(e => e.ProjetoId == null || ids.Contains(e.ProjetoId.Value)); // whereIn(...).orWhereNull(...)
        }
        return await query.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id).Take(AggregateLimit).ToListAsync(cancellationToken);
    }

    /// <summary>Filtro por id: inteiro = igual; número que não é inteiro = nada casa.</summary>
    private static IQueryable<DomainEvent> ById(IQueryable<DomainEvent> query, NumberFilter? filter,
        System.Linq.Expressions.Expression<Func<DomainEvent, int?>> column)
    {
        if (filter is null) return query;
        if (filter.Value is not { } value) return query.Where(_ => false);
        var parameter = column.Parameters[0];
        var body = System.Linq.Expressions.Expression.Equal(column.Body,
            System.Linq.Expressions.Expression.Constant(value, typeof(int?)));
        return query.Where(System.Linq.Expressions.Expression.Lambda<Func<DomainEvent, bool>>(body, parameter));
    }
}
