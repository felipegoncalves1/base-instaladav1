using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Historico;
using Techub.Core.Data;
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Leituras do histórico de alterações (HistoryService do Node). A existência do registro vale para qualquer tabela
/// mapeada (achada pelo nome no modelo do EF): um recurso novo não exige mudança aqui. Os textos das chaves estrangeiras
/// seguem o FOREIGN_KEYS do Node.
/// </summary>
public sealed class ChangeHistoryRepository(BaseInstaladaDbContext context) : IChangeHistoryRepository
{
    private static readonly MethodInfo ExistsMethod =
        typeof(ChangeHistoryRepository).GetMethod(nameof(ExistsAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    public Task<bool> RecordExistsAsync(string table, int recordId, CancellationToken cancellationToken = default)
    {
        var entityType = context.Model.GetEntityTypes().FirstOrDefault(e => e.GetTableName() == table && e.BaseType is null)
                         ?? throw new InvalidOperationException($"Tabela '{table}' não mapeada no modelo do EF.");
        return (Task<bool>)ExistsMethod.MakeGenericMethod(entityType.ClrType).Invoke(this, [recordId, cancellationToken])!;
    }

    /// <summary>
    /// O Node lê o registro sem filtrar <c>deleted_at</c> (o histórico de um registro excluído continua visível); o filtro
    /// de BU continua: registro de outra BU não existe.
    /// </summary>
    private Task<bool> ExistsAsync<TEntity>(int recordId, CancellationToken cancellationToken) where TEntity : class =>
        context.Set<TEntity>().IgnoreQueryFilters([TechubDbContext.SoftDeleteFilter])
            .AnyAsync(e => EF.Property<int>(e, nameof(Entity<int>.Id)) == recordId, cancellationToken);

    public async Task<IReadOnlyList<HistoryAuditRow>> ListAuditAsync(string table, int recordId, int limit,
        CancellationToken cancellationToken = default, IReadOnlyCollection<string>? actions = null) =>
        // users sem filtro: o left join do Node não olha deleted_at (quem saiu continua com o nome no histórico).
        await (from a in context.AuditLogs.AsNoTracking()
               where a.Entity == table && a.RecordId == recordId && a.Result == "SUCCESS" && (actions == null || actions.Contains(a.Action))
               join u in context.Users.IgnoreQueryFilters() on a.ActorUserId equals (int?)u.Id into actors
               from u in actors.DefaultIfEmpty()
               orderby a.CreatedAt descending, a.Id descending
               select new HistoryAuditRow(a.Id, a.Action, a.OldValues, a.NewValues, a.CreatedAt, a.ActorUserId, u == null ? null : u.Name))
            .Take(limit)
            .ToListAsync(cancellationToken);

    /// <summary>Como no Node: sem filtro de BU nem de excluídos (o id veio da trilha de um registro da BU ativa).</summary>
    public Task<IReadOnlyDictionary<int, string>> LoadLabelsAsync(string table, IReadOnlyCollection<int> ids,
        CancellationToken cancellationToken = default) => table switch
    {
        "clientes" => LabelsAsync(context.Clientes, ids, c => new LabelParts(c.Id, c.RazaoSocial, null), Single, cancellationToken),
        "projetos" => LabelsAsync(context.Projetos, ids, p => new LabelParts(p.Id, p.CodigoProjeto, p.NomeProjeto), Pair, cancellationToken),
        "contratos" => LabelsAsync(context.Contratos, ids, c => new LabelParts(c.Id, c.NumeroContrato, null), Single, cancellationToken),
        "modelos_ativo" => LabelsAsync(context.ModelosAtivo, ids, m => new LabelParts(m.Id, m.Nome, null), Single, cancellationToken),
        "localidades" => LabelsAsync(context.Localidades, ids, l => new LabelParts(l.Id, l.Nome, null), Single, cancellationToken),
        "filiais" => LabelsAsync(context.Filiais, ids, f => new LabelParts(f.Id, f.Codigo, f.Nome), Pair, cancellationToken),
        "ativos" => LabelsAsync(context.Ativos, ids, a => new LabelParts(a.Id, a.Descricao, null), Single, cancellationToken),
        "fabricantes" => LabelsAsync(context.Fabricantes, ids, f => new LabelParts(f.Id, f.Nome, null), Single, cancellationToken),
        "tipos_ativo" => LabelsAsync(context.TiposAtivo, ids, t => new LabelParts(t.Id, t.Nome, null), Single, cancellationToken),
        "tecnologias" => LabelsAsync(context.Tecnologias, ids, t => new LabelParts(t.Id, t.Nome, null), Single, cancellationToken),
        "base_instalada_ciclos" => LabelsAsync(context.BaseInstaladaCiclos, ids, c => new LabelParts(c.Id, c.CicloCodigo, null), Single, cancellationToken),
        _ => throw new InvalidOperationException($"Tabela '{table}' sem texto de chave estrangeira no histórico."),
    };

    private sealed record LabelParts(int Id, string? First, string? Second);

    private static string? Single(LabelParts parts) => parts.First;

    /// <summary><c>`${a} - ${b}`</c> do JavaScript (nulo vira "null").</summary>
    private static string Pair(LabelParts parts) => $"{parts.First ?? "null"} - {parts.Second ?? "null"}";

    private static async Task<IReadOnlyDictionary<int, string>> LabelsAsync<TEntity>(IQueryable<TEntity> source, IReadOnlyCollection<int> ids,
        Expression<Func<TEntity, LabelParts>> select, Func<LabelParts, string?> format, CancellationToken cancellationToken)
        where TEntity : Entity<int>
    {
        var list = ids.ToList();
        var rows = await source.IgnoreQueryFilters().AsNoTracking().Where(e => list.Contains(e.Id)).Select(select).ToListAsync(cancellationToken);
        var labels = new Dictionary<int, string>();
        foreach (var row in rows)
            if (format(row) is { } label) labels[row.Id] = label;
        return labels;
    }
}
