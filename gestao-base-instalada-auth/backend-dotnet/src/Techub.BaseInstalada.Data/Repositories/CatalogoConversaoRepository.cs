using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Cadastros;
using Techub.BaseInstalada.Data.Migrations;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Configuracoes;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Catálogo de todas as empresas para a conversão da CAT-05 (relatório e execução acionados só pelo administrador global): o mesmo processo de
/// sistema da migração <c>B05_CatalogoEquipamentos</c>, inclusive os excluídos logicamente, com o uso de cada cadastro. A execução grava cadastros
/// de todas as empresas: o escopo da requisição passa a processo de sistema.
/// </summary>
public sealed class CatalogoConversaoRepository(BaseInstaladaDbContext context, BusinessUnitContext businessUnit) : ICatalogoConversaoRepository
{
    public async Task<(IReadOnlyList<CatalogoSimplesRow> Simples, IReadOnlyList<CatalogoModeloRow> Modelos)> ListAsync(
        CancellationToken cancellationToken = default)
    {
        var empresas = context.BusinessUnits.IgnoreQueryFilters();
        var modelosTodos = context.ModelosAtivo.IgnoreQueryFilters();
        var ativos = context.Ativos.IgnoreQueryFilters();
        var itens = context.EscopoContratadoItens.IgnoreQueryFilters();
        var simples = new List<CatalogoSimplesRow>();
        simples.AddRange(await (from f in context.Fabricantes.IgnoreQueryFilters().AsNoTracking()
                                join b in empresas on f.BusinessUnitId equals b.Id into bs
                                from b in bs.DefaultIfEmpty()
                                select new CatalogoSimplesRow("fabricantes", f.Id, f.BusinessUnitId, b == null ? null : b.Code, f.Nome, f.Status,
                                    f.DeletedAt != null,
                                    modelosTodos.Any(m => m.FabricanteId == f.Id) || ativos.Any(a => a.FabricanteId == f.Id)
                                    || itens.Any(i => i.FabricanteId == f.Id)))
            .ToListAsync(cancellationToken));
        simples.AddRange(await (from t in context.Tecnologias.IgnoreQueryFilters().AsNoTracking()
                                join b in empresas on t.BusinessUnitId equals b.Id into bs
                                from b in bs.DefaultIfEmpty()
                                select new CatalogoSimplesRow("tecnologias", t.Id, t.BusinessUnitId, b == null ? null : b.Code, t.Nome, t.Status,
                                    t.DeletedAt != null,
                                    modelosTodos.Any(m => m.TecnologiaId == t.Id) || ativos.Any(a => a.TecnologiaId == t.Id)
                                    || itens.Any(i => i.TecnologiaId == t.Id)))
            .ToListAsync(cancellationToken));
        simples.AddRange(await (from t in context.TiposAtivo.IgnoreQueryFilters().AsNoTracking()
                                join b in empresas on t.BusinessUnitId equals b.Id into bs
                                from b in bs.DefaultIfEmpty()
                                select new CatalogoSimplesRow("tipos_ativo", t.Id, t.BusinessUnitId, b == null ? null : b.Code, t.Nome, t.Status,
                                    t.DeletedAt != null,
                                    modelosTodos.Any(m => m.TipoAtivoId == t.Id) || ativos.Any(a => a.TipoAtivoId == t.Id)
                                    || itens.Any(i => i.TipoAtivoId == t.Id)))
            .ToListAsync(cancellationToken));
        var modelos = await (from m in context.ModelosAtivo.IgnoreQueryFilters().AsNoTracking()
                             join b in empresas on m.BusinessUnitId equals b.Id into bs
                             from b in bs.DefaultIfEmpty()
                             select new CatalogoModeloRow(m.Id, m.BusinessUnitId, b == null ? null : b.Code, m.Nome, m.PartNumber, m.CodigoTerceiros,
                                 m.Status, m.DeletedAt != null, ativos.Any(a => a.ModeloId == m.Id) || itens.Any(i => i.ModeloAtivoId == m.Id)))
            .ToListAsync(cancellationToken);
        return (simples, modelos);
    }

    public async Task<IReadOnlyList<ICadastroSimples>> ListSimplesParaConverterAsync(CadastroTipo tipo, IReadOnlyCollection<int> ids,
        CancellationToken cancellationToken = default)
    {
        businessUnit.RunAsSystemProcess();
        if (ids.Count == 0) return [];
        var lista = ids.ToList();
        return tipo.Table switch
        {
            "fabricantes" => await context.Fabricantes.IgnoreQueryFilters().Where(f => lista.Contains(f.Id)).OrderBy(f => f.Id)
                .ToListAsync(cancellationToken),
            "tecnologias" => await context.Tecnologias.IgnoreQueryFilters().Where(t => lista.Contains(t.Id)).OrderBy(t => t.Id)
                .ToListAsync(cancellationToken),
            _ => await context.TiposAtivo.IgnoreQueryFilters().Where(t => lista.Contains(t.Id)).OrderBy(t => t.Id).ToListAsync(cancellationToken),
        };
    }

    public async Task<IReadOnlyList<ModeloAtivo>> ListModelosParaConverterAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        businessUnit.RunAsSystemProcess();
        if (ids.Count == 0) return [];
        var lista = ids.ToList();
        return await context.ModelosAtivo.IgnoreQueryFilters().Where(m => lista.Contains(m.Id)).OrderBy(m => m.Id).ToListAsync(cancellationToken);
    }

    public Task<string?> FindMarcaAsync(CancellationToken cancellationToken = default) =>
        context.SystemConfigs.Where(c => c.ConfigKey == CatalogoConversaoService.MarcaConfigKey).OrderBy(c => c.Id)
            .Select(c => c.ConfigValue).FirstOrDefaultAsync(cancellationToken);

    public void AddMarca(string value) =>
        context.SystemConfigs.Add(new SystemConfig { ConfigKey = CatalogoConversaoService.MarcaConfigKey, ConfigValue = value });

    public void AddAuditLog(AuditLog log) => context.AuditLogs.Add(log);

    public async Task AplicarRegrasNoBancoAsync(CancellationToken cancellationToken = default)
    {
        if (!context.Database.IsRelational()) return;
        await context.Database.ExecuteSqlRawAsync(B05_CatalogoEquipamentos.RegrasNoBancoSql, cancellationToken);
    }
}
