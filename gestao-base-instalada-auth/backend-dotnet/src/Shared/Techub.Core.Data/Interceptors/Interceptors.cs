using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Techub.Core.Application.Abstractions;
using Techub.Core.Domain.Entities;
using Techub.Core.Domain.Exceptions;

namespace Techub.Core.Data.Interceptors;

/// <summary>Base dos interceptors de gravação: o mesmo tratamento nas versões síncrona e assíncrona.</summary>
public abstract class SavingChangesInterceptorBase : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } context) BeforeSave(context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context) BeforeSave(context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    protected abstract void BeforeSave(DbContext context);
}

/// <summary>
/// Preenche <see cref="IAudited.CreatedAt"/>/<see cref="IAudited.UpdatedAt"/> com o relógio da aplicação: na inclusão, as
/// duas (se não informadas); na alteração, <c>UpdatedAt</c>. Equivale ao <c>DEFAULT CURRENT_TIMESTAMP</c> do MySQL e
/// supre o <c>ON UPDATE</c> que o SQL Server não tem.
/// </summary>
public sealed class TimestampsInterceptor(IClock clock) : SavingChangesInterceptorBase
{
    protected override void BeforeSave(DbContext context)
    {
        context.ChangeTracker.DetectChanges();
        var now = clock.Now;
        foreach (var entry in context.ChangeTracker.Entries<IAudited>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedAt == default) entry.Entity.CreatedAt = now;
                if (entry.Entity.UpdatedAt == default) entry.Entity.UpdatedAt = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }
    }
}

/// <summary>
/// Concorrência otimista: toda <see cref="IVersioned"/> alterada grava com a versão lida + 1. O valor original continua o
/// lido, então o UPDATE só afeta a linha se ninguém gravou antes (token de concorrência); senão o EF lança
/// <see cref="DbUpdateConcurrencyException"/>, traduzida pela unidade de trabalho em ConcurrencyConflictException (409).
/// </summary>
public sealed class VersionInterceptor : SavingChangesInterceptorBase
{
    protected override void BeforeSave(DbContext context)
    {
        context.ChangeTracker.DetectChanges();
        foreach (var entry in context.ChangeTracker.Entries<IVersioned>().Where(e => e.State == EntityState.Modified))
        {
            var version = entry.Property(nameof(IVersioned.Version));
            if (version.IsModified && !Equals(version.CurrentValue, version.OriginalValue)) continue; // já incrementada pelo caso de uso
            version.CurrentValue = (int)version.OriginalValue! + 1;
        }
    }
}

/// <summary>
/// Gravação por Business Unit (equivalente ao TenantTrigger do techub-oe). Numa requisição de usuário, toda inclusão,
/// alteração ou exclusão de <see cref="IBusinessUnitScoped"/>: registro novo sem BU recebe a BU ativa; registro de outra
/// BU (ou sem BU ativa) é violação de isolamento (<see cref="BusinessUnitIsolationException"/>), salvo a BU liberada pela operação
/// (<see cref="ICurrentBusinessUnit.IsWriteGranted"/>). Processos de sistema gravam com a BU de cada registro.
/// </summary>
public sealed class BusinessUnitScopeInterceptor(ICurrentBusinessUnit currentBusinessUnit) : SavingChangesInterceptorBase
{
    protected override void BeforeSave(DbContext context)
    {
        if (currentBusinessUnit.IsSystemProcess) return;
        context.ChangeTracker.DetectChanges();
        var session = currentBusinessUnit.Id;
        foreach (var entry in context.ChangeTracker.Entries<IBusinessUnitScoped>()
                     .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            var record = entry.Entity.BusinessUnitId;
            if (entry.State == EntityState.Added && record == 0)
            {
                if (session is { } active)
                {
                    entry.Entity.BusinessUnitId = active;
                    continue;
                }
                throw new BusinessUnitIsolationException(entry.Metadata.ClrType.Name, session, null);
            }

            // Outra BU só com a gravação liberada pela operação que conferiu o destino (ex.: a réplica do catálogo).
            if (session != record && !currentBusinessUnit.IsWriteGranted(record))
                throw new BusinessUnitIsolationException(entry.Metadata.ClrType.Name, session, record);
        }
    }
}

/// <summary>Uma alteração gravada: entidade, chave, operação e os valores (antes/depois) das propriedades afetadas.</summary>
public sealed record EntityChange(
    string Entity,
    string? Table,
    IReadOnlyDictionary<string, object?> Key,
    EntityState Operation,
    IReadOnlyDictionary<string, object?> OldValues,
    IReadOnlyDictionary<string, object?> NewValues);

/// <summary>Destino das alterações gravadas (trilha genérica). Sem destino registrado, o interceptor não coleta nada.</summary>
public interface IEntityChangeSink
{
    Task WriteAsync(IReadOnlyList<EntityChange> changes, CancellationToken cancellationToken);
}

/// <summary>
/// Auditoria genérica de alterações: antes de gravar, coleta inclusões, alterações e exclusões (propriedades afetadas,
/// valores antigos e novos); depois de gravar com sucesso, entrega a cada <see cref="IEntityChangeSink"/>. A Base
/// Instalada mantém a trilha explícita do Node (ações nomeadas em <c>audit_logs</c>) e não registra destino nesta fase.
/// </summary>
public sealed class EntityChangeAuditInterceptor(IEnumerable<IEntityChangeSink> sinks) : SaveChangesInterceptor
{
    private readonly IEntityChangeSink[] _sinks = sinks.ToArray();
    private readonly List<(EntityEntry Entry, EntityState State, Dictionary<string, object?> Old, Dictionary<string, object?> New)> _pending = [];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Collect(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
        CancellationToken cancellationToken = default)
    {
        await DispatchAsync(cancellationToken);
        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        DispatchAsync(CancellationToken.None).GetAwaiter().GetResult();
        return base.SavedChanges(eventData, result);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        _pending.Clear();
        base.SaveChangesFailed(eventData);
    }

    private void Collect(DbContext? context)
    {
        _pending.Clear();
        if (context is null || _sinks.Length == 0) return;
        context.ChangeTracker.DetectChanges();
        foreach (var entry in context.ChangeTracker.Entries()
                     .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            var old = new Dictionary<string, object?>();
            var @new = new Dictionary<string, object?>();
            foreach (var property in entry.Properties)
            {
                var column = property.Metadata.Name;
                if (entry.State == EntityState.Added) @new[column] = property.CurrentValue;
                else if (entry.State == EntityState.Deleted) old[column] = property.OriginalValue;
                else if (property.IsModified && !Equals(property.OriginalValue, property.CurrentValue))
                {
                    old[column] = property.OriginalValue;
                    @new[column] = property.CurrentValue;
                }
            }
            _pending.Add((entry, entry.State, old, @new));
        }
    }

    private async Task DispatchAsync(CancellationToken cancellationToken)
    {
        if (_pending.Count == 0) return;
        // Depois de gravar, as chaves geradas pelo banco (IDENTITY) já estão nas entidades.
        var changes = _pending.Select(p => new EntityChange(
                p.Entry.Metadata.ClrType.Name,
                p.Entry.Metadata.GetTableName(),
                p.Entry.Metadata.FindPrimaryKey()?.Properties.ToDictionary(k => k.Name, k => p.Entry.Property(k.Name).CurrentValue)
                ?? new Dictionary<string, object?>(),
                p.State, p.Old, p.New))
            .ToList();
        _pending.Clear();
        foreach (var sink in _sinks) await sink.WriteAsync(changes, cancellationToken);
    }
}
