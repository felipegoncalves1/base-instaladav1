using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.EstadoDiario;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.EstadoDiario;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Leituras e gravações do estado diário e da carga inicial (bloco B15 — ABI-15). Todas as consultas filtram pela empresa informada, sem o filtro global
/// da empresa (o Worker roda sem empresa ativa) e com o da exclusão lógica.
/// </summary>
public sealed class EstadoDiarioRepository(BaseInstaladaDbContext context) : IEstadoDiarioRepository
{
    private static readonly string[] Finais = [CicloStatus.Encerrado, CicloStatus.Cancelado];

    private IQueryable<BaseInstaladaCiclo> Ciclos(int empresaId) =>
        context.BaseInstaladaCiclos.IgnoreQueryFilters([TechubDbContext.BusinessUnitFilter]).AsNoTracking().Where(c => c.BusinessUnitId == empresaId);

    private IQueryable<EstadoDiarioExecucao> Execucoes(int empresaId) =>
        context.EstadoDiarioExecucoes.IgnoreQueryFilters([TechubDbContext.BusinessUnitFilter]).Where(e => e.BusinessUnitId == empresaId);

    public Task<string?> FindEmpresaStatusAsync(int empresaId, CancellationToken cancellationToken = default) =>
        context.BusinessUnits.IgnoreQueryFilters().AsNoTracking().Where(b => b.Id == empresaId && b.DeletedAt == null).Select(b => b.Status)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<string?> FindCodigoEmpresaAsync(int empresaId, CancellationToken cancellationToken = default) =>
        context.BusinessUnits.IgnoreQueryFilters().AsNoTracking().Where(b => b.Id == empresaId).Select(b => b.Code).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<int>> ListEmpresasAtivasAsync(CancellationToken cancellationToken = default) =>
        await context.BusinessUnits.IgnoreQueryFilters().AsNoTracking().Where(b => b.DeletedAt == null && b.Status == EmpresaStatus.Ativa)
            .OrderBy(b => b.Id).Select(b => b.Id).ToListAsync(cancellationToken);

    public Task<EstadoDiarioExecucao?> FindEmAndamentoAsync(int empresaId, CancellationToken cancellationToken = default) =>
        Execucoes(empresaId).FirstOrDefaultAsync(e => e.Situacao == EstadoDiarioSituacao.EmAndamento, cancellationToken);

    public Task<DateTime?> FindBaseAsync(int empresaId, CancellationToken cancellationToken = default) =>
        Execucoes(empresaId).AsNoTracking().Where(e => e.Situacao == EstadoDiarioSituacao.Concluida).OrderByDescending(e => e.IniciadaEm)
            .ThenByDescending(e => e.Id).Select(e => (DateTime?)e.IniciadaEm).FirstOrDefaultAsync(cancellationToken);

    public Task<bool> ExisteDiariaNoDiaAsync(int empresaId, DateTime dia, CancellationToken cancellationToken = default)
    {
        var inicio = dia.Date;
        var fim = inicio.AddDays(1);
        return Execucoes(empresaId).AsNoTracking()
            .AnyAsync(e => e.Tipo == EstadoDiarioTipo.Diaria && e.IniciadaEm >= inicio && e.IniciadaEm < fim, cancellationToken);
    }

    public async Task<IReadOnlyList<int>> ListCiclosNaoFinaisAsync(int empresaId, CancellationToken cancellationToken = default) =>
        await Ciclos(empresaId).Where(c => !Finais.Contains(c.Status)).OrderBy(c => c.Id).Select(c => c.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<int>> ListCiclosAlteradosDesdeAsync(int empresaId, DateTime desde, CancellationToken cancellationToken = default) =>
        await Ciclos(empresaId).Where(c => c.UpdatedAt >= desde).OrderBy(c => c.Id).Select(c => c.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> ListCiclosDosLotesComFalhaAsync(int empresaId, DateTime? depoisDe, CancellationToken cancellationToken = default) =>
        await (from l in context.EstadoDiarioLotes.IgnoreQueryFilters([TechubDbContext.BusinessUnitFilter]).AsNoTracking()
               join e in Execucoes(empresaId).AsNoTracking() on l.ExecucaoId equals e.Id
               where l.BusinessUnitId == empresaId && l.SituacaoEntrega == EstadoDiarioEntrega.FalhaEntrega && (depoisDe == null || e.IniciadaEm > depoisDe)
               select l.CicloIdsJson).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<int>> ListCiclosFinaisDesdeAsync(int empresaId, DateTime desde, CancellationToken cancellationToken = default)
    {
        var dia = desde.Date;
        return await Ciclos(empresaId)
            .Where(c => Finais.Contains(c.Status)
                        && ((c.DataEncerramento != null && c.DataEncerramento >= dia) || (c.DataCancelamento != null && c.DataCancelamento >= dia)
                            || (c.DataDevolucao != null && c.DataDevolucao >= dia)))
            .OrderBy(c => c.Id).Select(c => c.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BaseInstaladaCiclo>> ListCiclosAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        var lista = ids.ToList();
        return await context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().Where(c => lista.Contains(c.Id) && c.DeletedAt == null)
            .OrderBy(c => c.Id).ToListAsync(cancellationToken);
    }

    public Task<EstadoDiarioExecucao?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        context.EstadoDiarioExecucoes.IgnoreQueryFilters([TechubDbContext.BusinessUnitFilter]).FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<int> ContarLotesComFalhaAsync(int execucaoId, CancellationToken cancellationToken = default) =>
        context.EstadoDiarioLotes.IgnoreQueryFilters([TechubDbContext.BusinessUnitFilter]).AsNoTracking()
            .CountAsync(l => l.ExecucaoId == execucaoId && l.SituacaoEntrega == EstadoDiarioEntrega.FalhaEntrega, cancellationToken);

    public async Task<(IReadOnlyList<EstadoDiarioExecucaoLinha> Itens, int Total)> ListExecucoesAsync(int empresaId, int skip, int take,
        CancellationToken cancellationToken = default)
    {
        var query = Execucoes(empresaId).AsNoTracking();
        var total = await query.CountAsync(cancellationToken);
        var itens = await (from e in query
                           join u in context.Users.IgnoreQueryFilters() on e.UsuarioId equals (int?)u.Id into us
                           from u in us.DefaultIfEmpty()
                           orderby e.IniciadaEm descending, e.Id descending
                           select new { E = e, Usuario = u == null ? null : u.Name })
            .Skip(skip).Take(take).ToListAsync(cancellationToken);
        return (itens.Select(i => new EstadoDiarioExecucaoLinha(i.E, i.Usuario)).ToList(), total);
    }

    public async Task<EstadoDiarioExecucaoLinha?> FindUltimaAsync(int empresaId, CancellationToken cancellationToken = default) =>
        (await ListExecucoesAsync(empresaId, 0, 1, cancellationToken)).Itens.FirstOrDefault();

    public void Add(EstadoDiarioExecucao execucao) => context.EstadoDiarioExecucoes.Add(execucao);

    public void Add(EstadoDiarioLote lote) => context.EstadoDiarioLotes.Add(lote);

    public void DiscardChanges() => context.ChangeTracker.Clear();
}
