using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Cadastros;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Catálogo das empresas de destino na réplica (CAT-03/CAT-04): a leitura do catálogo de outras empresas (só nome, Código de Terceiros e situação dos
/// cadastros simples; Part Number, Código do Produto e situação dos modelos) e a gravação nelas, liberada só para a empresa já conferida pela operação
/// (<see cref="LiberarGravacao"/>). Os excluídos logicamente com uso contam como Inativos (até a conversão da CAT-05, eles voltam como Inativos).
/// </summary>
[ReplicaDoCatalogo("CAT-03/CAT-04: leitura do catálogo das empresas de destino (lista de destinos, prévia, \"Empresas com este cadastro\") e a gravação nelas")]
public sealed class CatalogoReplicaRepository(BaseInstaladaDbContext context, BusinessUnitContext businessUnit) : ICatalogoReplicaRepository
{
    public async Task<IReadOnlyList<CatalogoRegistroRow>> ListCadastrosAsync(CadastroTipo tipo, IReadOnlyCollection<int> empresas,
        CancellationToken cancellationToken = default)
    {
        if (empresas.Count == 0) return [];
        var ids = empresas.ToList();
        return tipo.Table switch
        {
            "fabricantes" => await (from f in context.Fabricantes.IgnoreQueryFilters().AsNoTracking()
                                    where ids.Contains(f.BusinessUnitId)
                                          && (f.DeletedAt == null
                                              || context.ModelosAtivo.IgnoreQueryFilters().Any(m => m.FabricanteId == f.Id)
                                              || context.Ativos.IgnoreQueryFilters().Any(a => a.FabricanteId == f.Id)
                                              || context.EscopoContratadoItens.IgnoreQueryFilters().Any(i => i.FabricanteId == f.Id))
                                    select new CatalogoRegistroRow(f.Id, f.BusinessUnitId, f.Nome, f.CodigoTerceiros,
                                        f.DeletedAt == null ? f.Status : CadastroStatus.Inativo)).ToListAsync(cancellationToken),
            "tecnologias" => await (from t in context.Tecnologias.IgnoreQueryFilters().AsNoTracking()
                                    where ids.Contains(t.BusinessUnitId)
                                          && (t.DeletedAt == null
                                              || context.ModelosAtivo.IgnoreQueryFilters().Any(m => m.TecnologiaId == t.Id)
                                              || context.Ativos.IgnoreQueryFilters().Any(a => a.TecnologiaId == t.Id)
                                              || context.EscopoContratadoItens.IgnoreQueryFilters().Any(i => i.TecnologiaId == t.Id))
                                    select new CatalogoRegistroRow(t.Id, t.BusinessUnitId, t.Nome, t.CodigoTerceiros,
                                        t.DeletedAt == null ? t.Status : CadastroStatus.Inativo)).ToListAsync(cancellationToken),
            _ => await (from t in context.TiposAtivo.IgnoreQueryFilters().AsNoTracking()
                        where ids.Contains(t.BusinessUnitId)
                              && (t.DeletedAt == null
                                  || context.ModelosAtivo.IgnoreQueryFilters().Any(m => m.TipoAtivoId == t.Id)
                                  || context.Ativos.IgnoreQueryFilters().Any(a => a.TipoAtivoId == t.Id)
                                              || context.EscopoContratadoItens.IgnoreQueryFilters().Any(i => i.TipoAtivoId == t.Id))
                        select new CatalogoRegistroRow(t.Id, t.BusinessUnitId, t.Nome, t.CodigoTerceiros,
                            t.DeletedAt == null ? t.Status : CadastroStatus.Inativo)).ToListAsync(cancellationToken),
        };
    }

    public async Task<IReadOnlyList<ModeloChaveRow>> ListModelosAsync(IReadOnlyCollection<int> empresas, CancellationToken cancellationToken = default)
    {
        if (empresas.Count == 0) return [];
        var ids = empresas.ToList();
        return await (from m in context.ModelosAtivo.IgnoreQueryFilters().AsNoTracking()
                      where ids.Contains(m.BusinessUnitId)
                            && (m.DeletedAt == null || context.Ativos.IgnoreQueryFilters().Any(a => a.ModeloId == m.Id)
                                || context.EscopoContratadoItens.IgnoreQueryFilters().Any(i => i.ModeloAtivoId == m.Id))
                      select new ModeloChaveRow(m.Id, m.BusinessUnitId, m.PartNumber, m.CodigoTerceiros,
                          m.DeletedAt == null ? m.Status : CadastroStatus.Inativo))
            .ToListAsync(cancellationToken);
    }

    public IDisposable LiberarGravacao(int empresaDestino) => businessUnit.GrantWrite(empresaDestino);

    public void Add(ICadastroSimples cadastro) => context.Add((object)cadastro);

    public void Add(ModeloAtivo modelo) => context.ModelosAtivo.Add(modelo);

    public void AddAuditLog(AuditLog log) => context.AuditLogs.Add(log);

    public void DescartarPendentes()
    {
        foreach (var entry in context.ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList())
            entry.State = EntityState.Detached;
    }
}
