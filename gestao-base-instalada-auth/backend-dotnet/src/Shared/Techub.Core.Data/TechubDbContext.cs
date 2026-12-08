using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Techub.Core.Application.Abstractions;
using Techub.Core.Domain.Entities;

namespace Techub.Core.Data;

/// <summary>
/// Base dos DbContexts das aplicações Techub. Aplica os mapeamentos do assembly do contexto derivado (classes
/// <see cref="Map.EntityConfig{TEntity}"/>) e dois filtros globais nomeados:
/// <list type="bullet">
/// <item><see cref="BusinessUnitFilter"/>: toda <see cref="IBusinessUnitScoped"/> é filtrada pela BU ativa da requisição
/// (sem BU ativa, nada); processos de sistema não são filtrados. Equivalente ao filtro de Tenant do techub-oe.</item>
/// <item><see cref="SoftDeleteFilter"/>: toda <see cref="ISoftDelete"/> com <c>deleted_at</c> preenchido some das consultas.</item>
/// </list>
/// Para ignorar um filtro, use <c>IgnoreQueryFilters([TechubDbContext.SoftDeleteFilter])</c> e justifique no código.
/// </summary>
public abstract class TechubDbContext(DbContextOptions options, ICurrentBusinessUnit currentBusinessUnit) : DbContext(options)
{
    public const string BusinessUnitFilter = "BusinessUnit";
    public const string SoftDeleteFilter = "SoftDelete";

    // Lidos pelo filtro a cada consulta (o EF parametriza membros do contexto).
    private bool BusinessUnitFilterDisabled => currentBusinessUnit.IsSystemProcess;
    private int? CurrentBusinessUnitId => currentBusinessUnit.Id;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(GetType().Assembly);
        ConfigureModel(modelBuilder);
        ApplyGlobalFilters(modelBuilder);
    }

    /// <summary>Ponto de extensão para configurações que não cabem num <see cref="Map.EntityConfig{TEntity}"/>.</summary>
    protected virtual void ConfigureModel(ModelBuilder modelBuilder) { }

    private void ApplyGlobalFilters(ModelBuilder modelBuilder)
    {
        var roots = modelBuilder.Model.GetEntityTypes().Where(t => t.BaseType is null && !t.IsOwned()).Select(t => t.ClrType).ToList();

        var applyBu = typeof(TechubDbContext).GetMethod(nameof(ApplyBusinessUnitFilter), BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach (var type in roots.Where(t => typeof(IBusinessUnitScoped).IsAssignableFrom(t)))
            applyBu.MakeGenericMethod(type).Invoke(this, [modelBuilder]);

        var applyDeleted = typeof(TechubDbContext).GetMethod(nameof(ApplySoftDeleteFilter), BindingFlags.NonPublic | BindingFlags.Static)!;
        foreach (var type in roots.Where(t => typeof(ISoftDelete).IsAssignableFrom(t)))
            applyDeleted.MakeGenericMethod(type).Invoke(null, [modelBuilder]);
    }

    private void ApplyBusinessUnitFilter<TEntity>(ModelBuilder modelBuilder) where TEntity : class, IBusinessUnitScoped =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(BusinessUnitFilter,
            e => BusinessUnitFilterDisabled || e.BusinessUnitId == CurrentBusinessUnitId);

    private static void ApplySoftDeleteFilter<TEntity>(ModelBuilder modelBuilder) where TEntity : class, ISoftDelete =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(SoftDeleteFilter, e => e.DeletedAt == null);
}
