using System.Globalization;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Techub.Core.Application.Abstractions;

namespace Techub.Core.Data;

/// <summary>Repositório genérico sobre um <see cref="DbContext"/> (os filtros globais valem em toda consulta).</summary>
public class Repository<TEntity, TContext>(TContext context) : IRepository<TEntity>
    where TEntity : class
    where TContext : DbContext
{
    protected TContext Context { get; } = context;

    protected DbSet<TEntity> Set => Context.Set<TEntity>();

    /// <summary>
    /// Busca pela chave simples por consulta (o <c>DbSet.FindAsync</c> devolveria uma entidade já rastreada sem passar pelos
    /// filtros globais de BU e de exclusão lógica).
    /// </summary>
    public virtual Task<TEntity?> FindAsync(object id, CancellationToken cancellationToken = default)
    {
        var entityType = Context.Model.FindEntityType(typeof(TEntity))
                         ?? throw new InvalidOperationException($"{typeof(TEntity).Name} não está mapeada.");
        var key = entityType.FindPrimaryKey() ?? throw new InvalidOperationException($"{typeof(TEntity).Name} sem chave.");
        if (key.Properties.Count != 1) throw new NotSupportedException("FindAsync só para chave simples.");

        var property = key.Properties[0];
        var typedId = Convert.ChangeType(id, property.ClrType, CultureInfo.InvariantCulture);
        var parameter = Expression.Parameter(typeof(TEntity), "e");
        var column = Expression.Call(typeof(EF), nameof(EF.Property), [property.ClrType], parameter, Expression.Constant(property.Name));
        var holder = new KeyHolder(typedId);
        var value = Expression.Convert(Expression.Property(Expression.Constant(holder), nameof(KeyHolder.Value)), property.ClrType);
        var predicate = Expression.Lambda<Func<TEntity, bool>>(Expression.Equal(column, value), parameter);
        return Set.FirstOrDefaultAsync(predicate, cancellationToken);
    }

    public virtual void Add(TEntity entity) => Set.Add(entity);

    public virtual void Remove(TEntity entity) => Set.Remove(entity);

    // Membro de instância: o EF parametriza o valor (plano de execução reaproveitado).
    private sealed record KeyHolder(object Value);
}
