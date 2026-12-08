using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Ativos;
using Techub.BaseInstalada.Application.Ativos.Importacao;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Ativos (consultas do AtivosService, ImportAtivosService e LookupController do Node). BU e exclusão lógica vêm dos filtros
/// globais. Na listagem o Node não filtra excluídos nas junções com fabricante, tecnologia, modelo e tipo nem na loja do
/// ciclo — aqui também não; como o <c>IgnoreQueryFilters</c> vale para a consulta toda, o ativo e o ciclo conferem
/// <c>deleted_at</c> à mão (ADR-017).
/// </summary>
public sealed class AtivoRepository(BaseInstaladaDbContext context) : IAtivoRepository
{
    private static readonly string[] SoftDelete = [TechubDbContext.SoftDeleteFilter];
    private static readonly string[] BusinessUnit = [TechubDbContext.BusinessUnitFilter];

    /// <summary>Linha intermediária (inicializador de membros: o EF compõe filtros e ordenação depois desta projeção).</summary>
    private sealed class Row
    {
        public Ativo A { get; init; } = null!;
        public Fabricante? Fab { get; init; }
        public Tecnologia? Tec { get; init; }
        public ModeloAtivo? Mod { get; init; }
        public TipoAtivo? Ta { get; init; }
    }

    private IQueryable<Row> Joined() =>
        from a in context.Ativos.IgnoreQueryFilters(SoftDelete).AsNoTracking()
        where a.DeletedAt == null
        join fab in context.Fabricantes on a.FabricanteId equals (int?)fab.Id into fabs
        from fab in fabs.DefaultIfEmpty()
        join tec in context.Tecnologias on a.TecnologiaId equals (int?)tec.Id into tecs
        from tec in tecs.DefaultIfEmpty()
        join mod in context.ModelosAtivo on a.ModeloId equals (int?)mod.Id into mods
        from mod in mods.DefaultIfEmpty()
        join ta in context.TiposAtivo on a.TipoAtivoId equals (int?)ta.Id into tas
        from ta in tas.DefaultIfEmpty()
        select new Row { A = a, Fab = fab, Tec = tec, Mod = mod, Ta = ta };

    private IQueryable<AtivoListItemDto> Project(IQueryable<Row> rows) =>
        rows.Select(r => new AtivoListItemDto(
            r.A.Id, r.A.BusinessUnitId, r.A.CodigoTerceiros, r.A.Descricao, r.A.NumeroSerie, r.A.NumeroSerieLogico, r.A.Patrimonio,
            r.A.FabricanteId, r.A.TecnologiaId, r.A.ModeloId, r.A.TipoAtivoId, r.A.Status, r.A.CreatedAt, r.A.UpdatedAt,
            r.Fab == null ? null : r.Fab.Nome, r.Fab == null ? null : r.Fab.CodigoTerceiros,
            r.Tec == null ? null : r.Tec.Nome, r.Tec == null ? null : r.Tec.CodigoTerceiros,
            r.Mod == null ? null : r.Mod.Nome, r.Mod == null ? null : r.Mod.PartNumber, r.Mod == null ? null : r.Mod.CodigoTerceiros,
            r.Ta == null ? null : r.Ta.Nome, r.Ta == null ? null : r.Ta.CodigoTerceiros,
            // loja_atual (AJ-BI-01): a loja (Cliente) do ciclo ATIVO mais recente do ativo (data de início, depois id), na mesma BU —
            // "Código de Terceiros — Nome Fantasia" (sem um deles, o outro; sem os dois, a Razão Social).
            (from bic in context.BaseInstaladaCiclos
             join cli in context.Clientes on bic.ClienteId equals (int?)cli.Id
             where bic.AtivoId == r.A.Id && bic.Situacao == "ATIVO" && bic.DeletedAt == null
             orderby bic.DataInicio descending, bic.Id descending
             select cli.CodigoTerceiros != null && cli.NomeFantasia != null ? cli.CodigoTerceiros + " — " + cli.NomeFantasia
                 : cli.CodigoTerceiros ?? cli.NomeFantasia ?? cli.RazaoSocial).FirstOrDefault()));

    public async Task<(IReadOnlyList<AtivoListItemDto> Items, int Total)> ListAsync(AtivoListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var query = Joined();
        if (filter.Status is { } status) query = query.Where(r => r.A.Status == status);
        if (filter.FabricanteId is { } fabricanteId) query = query.Where(r => r.A.FabricanteId == fabricanteId);
        if (filter.TecnologiaId is { } tecnologiaId) query = query.Where(r => r.A.TecnologiaId == tecnologiaId);
        if (filter.ModeloId is { } modeloId) query = query.Where(r => r.A.ModeloId == modeloId);
        if (filter.TipoAtivoId is { } tipoAtivoId) query = query.Where(r => r.A.TipoAtivoId == tipoAtivoId);
        if (filter.NumeroSerie is { } numeroSerie)
        {
            var pattern = $"%{numeroSerie}%";
            query = query.Where(r => r.A.NumeroSerie != null && EF.Functions.Like(r.A.NumeroSerie, pattern));
        }
        if (filter.Patrimonio is { } patrimonio)
        {
            var pattern = $"%{patrimonio}%";
            query = query.Where(r => r.A.Patrimonio != null && EF.Functions.Like(r.A.Patrimonio, pattern));
        }
        if (filter.CodigoTerceiros is { } codigo)
        {
            var pattern = $"%{codigo}%";
            query = query.Where(r => r.A.CodigoTerceiros != null && EF.Functions.Like(r.A.CodigoTerceiros, pattern));
        }
        if (filter.Search is { } search)
        {
            // Busca única do cabeçalho de filtros: os identificadores do ativo e os nomes dos cadastros já juntados (modelo, fabricante,
            // tecnologia e tipo de ativo).
            var pattern = $"%{search}%";
            query = query.Where(r => EF.Functions.Like(r.A.Descricao, pattern)
                                     || (r.A.NumeroSerie != null && EF.Functions.Like(r.A.NumeroSerie, pattern))
                                     || (r.A.NumeroSerieLogico != null && EF.Functions.Like(r.A.NumeroSerieLogico, pattern))
                                     || (r.A.Patrimonio != null && EF.Functions.Like(r.A.Patrimonio, pattern))
                                     || (r.A.CodigoTerceiros != null && EF.Functions.Like(r.A.CodigoTerceiros, pattern))
                                     || (r.Mod != null && r.Mod.PartNumber != null && EF.Functions.Like(r.Mod.PartNumber, pattern))
                                     || (r.Mod != null && r.Mod.CodigoTerceiros != null && EF.Functions.Like(r.Mod.CodigoTerceiros, pattern))
                                     || (r.Mod != null && EF.Functions.Like(r.Mod.Nome, pattern))
                                     || (r.Fab != null && EF.Functions.Like(r.Fab.Nome, pattern))
                                     || (r.Tec != null && EF.Functions.Like(r.Tec.Nome, pattern))
                                     || (r.Ta != null && EF.Functions.Like(r.Ta.Nome, pattern)));
        }

        var total = await query.CountAsync(cancellationToken);
        var ordered = filter.Sort switch
        {
            "status" => query.OrderBy(r => r.A.Status),
            "created_at" => query.OrderBy(r => r.A.CreatedAt),
            "numero_serie" => query.OrderBy(r => r.A.NumeroSerie),
            "patrimonio" => query.OrderBy(r => r.A.Patrimonio),
            "codigo_terceiros" => query.OrderBy(r => r.A.CodigoTerceiros),
            _ => query.OrderBy(r => r.A.Descricao),
        };
        var items = await Project(ordered.ThenBy(r => r.A.Id).Skip(filter.Offset).Take(filter.Limit)).ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<AtivoDetailDto?> GetDetailAsync(int id, CancellationToken cancellationToken = default)
    {
        var item = await Project(Joined().Where(r => r.A.Id == id)).FirstOrDefaultAsync(cancellationToken);
        if (item is null) return null;
        var version = await context.Ativos.AsNoTracking().Where(a => a.Id == id).Select(a => a.Version).FirstOrDefaultAsync(cancellationToken);
        return AtivoDetailDto.From(item, version);
    }

    public Task<Ativo?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        context.Ativos.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<AtivoModeloRef?> FindModeloAtivoAsync(int modeloId, CancellationToken cancellationToken = default) =>
        context.ModelosAtivo.Where(m => m.Id == modeloId && m.Status == CadastroStatus.Ativo)
            .Select(m => new AtivoModeloRef(m.Id, m.FabricanteId, m.TecnologiaId, m.TipoAtivoId))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> ExistsNumeroSerieAsync(string numeroSerie, int? exceptId, CancellationToken cancellationToken = default) =>
        context.Ativos.AnyAsync(a => a.NumeroSerie == numeroSerie && (exceptId == null || a.Id != exceptId), cancellationToken);

    public Task<bool> ExistsPatrimonioAsync(string patrimonio, int? exceptId, CancellationToken cancellationToken = default) =>
        context.Ativos.AnyAsync(a => a.Patrimonio == patrimonio && (exceptId == null || a.Id != exceptId), cancellationToken);

    /// <summary>
    /// Bloco B10 (ABI-12): o dono do número de série na forma normalizada — os candidatos pela série sem espaços em maiúsculas (traduzido no SQL Server; a
    /// collation `_CI_AI` já ignora a caixa) e a forma normalizada conferida em memória (o antigo ainda não convertido pode ter espaços repetidos).
    /// </summary>
    public async Task<int?> FindNumeroSerieDonoAsync(string numeroSerieNormalizado, int? exceptId, CancellationToken cancellationToken = default)
    {
        var semEspacos = numeroSerieNormalizado.Replace(" ", string.Empty, StringComparison.Ordinal);
        var candidatos = await context.Ativos.AsNoTracking()
            .Where(a => a.NumeroSerie != null && a.NumeroSerie.Replace(" ", "").ToUpper() == semEspacos && (exceptId == null || a.Id != exceptId))
            .OrderBy(a => a.Id).Select(a => new { a.Id, a.NumeroSerie }).ToListAsync(cancellationToken);
        return candidatos.FirstOrDefault(a => Ativo.NormalizarNumeroSerie(a.NumeroSerie) == numeroSerieNormalizado)?.Id;
    }

    /// <summary>Bloco B10 (ABI-12): sem filtro de BU (como o <see cref="HasActiveCicloAsync"/>); a exclusão lógica do ciclo continua.</summary>
    public async Task<IReadOnlyList<AtivoCicloAbertoRow>> ListCiclosNaoEncerradosAsync(int ativoId, CancellationToken cancellationToken = default) =>
        await context.BaseInstaladaCiclos.IgnoreQueryFilters(BusinessUnit).AsNoTracking()
            .Where(c => c.AtivoId == ativoId && c.Status != "ENCERRADO" && c.Status != "CANCELADO")
            .OrderBy(c => c.CicloCodigo).ThenBy(c => c.Id)
            .Select(c => new AtivoCicloAbertoRow(c.Id, c.CicloCodigo, c.Status)).ToListAsync(cancellationToken);

    /// <summary>Sem filtro de BU (como o Node); a exclusão lógica do ciclo continua.</summary>
    public Task<bool> HasActiveCicloAsync(int ativoId, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.IgnoreQueryFilters(BusinessUnit).AnyAsync(c => c.AtivoId == ativoId && c.Situacao == "ATIVO", cancellationToken);

    /// <summary>Fabricante e modelo não excluídos (o <c>AND x.deleted_at IS NULL</c> da junção do Node: filtros globais).</summary>
    public async Task<IReadOnlyList<LookupItemDto<AtivoLookupMeta>>> LookupAsync(AtivoLookupFilter filter, CancellationToken cancellationToken = default)
    {
        var query = from a in context.Ativos.AsNoTracking()
                    where a.Status == filter.Status
                    join f in context.Fabricantes on a.FabricanteId equals (int?)f.Id into fs
                    from f in fs.DefaultIfEmpty()
                    join m in context.ModelosAtivo on a.ModeloId equals (int?)m.Id into ms
                    from m in ms.DefaultIfEmpty()
                    select new
                    {
                        a.Id, a.Descricao, a.NumeroSerie, a.NumeroSerieLogico, a.Patrimonio, a.CodigoTerceiros,
                        Fabricante = f == null ? null : f.Nome,
                        Modelo = m == null ? null : m.Nome,
                        PartNumber = m == null ? null : m.PartNumber,
                    };
        if (filter.Search is { } search)
        {
            var pattern = $"%{search}%";
            query = query.Where(r => EF.Functions.Like(r.Descricao, pattern)
                                     || (r.NumeroSerie != null && EF.Functions.Like(r.NumeroSerie, pattern))
                                     || (r.NumeroSerieLogico != null && EF.Functions.Like(r.NumeroSerieLogico, pattern))
                                     || (r.Patrimonio != null && EF.Functions.Like(r.Patrimonio, pattern))
                                     || (r.CodigoTerceiros != null && EF.Functions.Like(r.CodigoTerceiros, pattern))
                                     || (r.PartNumber != null && EF.Functions.Like(r.PartNumber, pattern)));
        }
        var rows = await query.OrderBy(r => r.Descricao).ThenBy(r => r.Id).Take(filter.Limit).ToListAsync(cancellationToken);
        return rows.Select(r => new LookupItemDto<AtivoLookupMeta>(r.Id,
            string.IsNullOrEmpty(r.NumeroSerie) ? r.Descricao : $"{r.Descricao} — SN: {r.NumeroSerie}",
            new AtivoLookupMeta(r.NumeroSerie, r.NumeroSerieLogico, r.Patrimonio, r.CodigoTerceiros, r.Fabricante, r.Modelo, r.PartNumber)))
            .ToList();
    }

    public async Task<IReadOnlyList<ImportModelo>> ListModelosForImportAsync(CancellationToken cancellationToken = default) =>
        await context.ModelosAtivo.AsNoTracking().OrderBy(m => m.Id)
            .Select(m => new ImportModelo(m.Id, m.Nome, m.CodigoTerceiros, m.Status)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ImportAtivoExistente>> FindForImportAsync(IReadOnlyCollection<string> series,
        IReadOnlyCollection<string> patrimonios, IReadOnlyCollection<string> codigos, CancellationToken cancellationToken = default) =>
        await context.Ativos.AsNoTracking()
            .Where(a => (a.NumeroSerie != null && series.Contains(a.NumeroSerie))
                        || (a.Patrimonio != null && patrimonios.Contains(a.Patrimonio))
                        || (a.CodigoTerceiros != null && codigos.Contains(a.CodigoTerceiros)))
            .OrderBy(a => a.Id)
            .Select(a => new ImportAtivoExistente(a.Id, a.Descricao, a.ModeloId, a.NumeroSerie, a.NumeroSerieLogico, a.Patrimonio,
                a.CodigoTerceiros, a.Status))
            .ToListAsync(cancellationToken);

    public void DiscardChanges() => context.ChangeTracker.Clear();

    public void Add(Ativo ativo) => context.Ativos.Add(ativo);
}
