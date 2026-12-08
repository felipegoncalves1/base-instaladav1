using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Cadastros;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Catálogo de equipamentos da empresa ativa. Fabricantes, tecnologias e tipos de ativo usam as mesmas consultas genéricas
/// (<see cref="ICadastroSimples"/>), uma por tabela. Empresa e exclusão lógica vêm dos filtros globais; onde a regra precisa dos excluídos (o uso
/// e o relatório da CAT-05) só a exclusão lógica é ignorada — o filtro da empresa continua.
/// </summary>
public sealed class CadastroRepository(BaseInstaladaDbContext context) : ICadastroRepository
{
    private static readonly string[] SoftDelete = [TechubDbContext.SoftDeleteFilter];

    // ── Cadastros simples ────────────────────────────────────────────────────────────────────────────────────────────

    public Task<(IReadOnlyList<CadastroSimplesListItemDto> Items, int Total)> ListAsync(CadastroTipo tipo, CadastroListFilter filter,
        CancellationToken cancellationToken = default) => tipo.Table switch
    {
        "fabricantes" => ListSimpleAsync(context.Fabricantes, filter, cancellationToken),
        "tecnologias" => ListSimpleAsync(context.Tecnologias, filter, cancellationToken),
        _ => ListSimpleAsync(context.TiposAtivo, filter, cancellationToken),
    };

    public async Task<ICadastroSimples?> GetAsync(CadastroTipo tipo, int id, CancellationToken cancellationToken = default) => tipo.Table switch
    {
        "fabricantes" => await context.Fabricantes.FirstOrDefaultAsync(e => e.Id == id, cancellationToken),
        "tecnologias" => await context.Tecnologias.FirstOrDefaultAsync(e => e.Id == id, cancellationToken),
        _ => await context.TiposAtivo.FirstOrDefaultAsync(e => e.Id == id, cancellationToken),
    };

    public async Task<IReadOnlyList<CatalogoRegistroRow>> ListNomesAsync(CadastroTipo tipo, CancellationToken cancellationToken = default) =>
        tipo.Table switch
        {
            "fabricantes" => await (from f in context.Fabricantes.IgnoreQueryFilters(SoftDelete).AsNoTracking()
                                    where f.DeletedAt == null
                                          || context.ModelosAtivo.IgnoreQueryFilters(SoftDelete).Any(m => m.FabricanteId == f.Id)
                                          || context.Ativos.IgnoreQueryFilters(SoftDelete).Any(a => a.FabricanteId == f.Id)
                                          || context.EscopoContratadoItens.IgnoreQueryFilters(SoftDelete).Any(i => i.FabricanteId == f.Id)
                                    select new CatalogoRegistroRow(f.Id, f.BusinessUnitId, f.Nome, f.CodigoTerceiros,
                                        f.DeletedAt == null ? f.Status : CadastroStatus.Inativo)).ToListAsync(cancellationToken),
            "tecnologias" => await (from t in context.Tecnologias.IgnoreQueryFilters(SoftDelete).AsNoTracking()
                                    where t.DeletedAt == null
                                          || context.ModelosAtivo.IgnoreQueryFilters(SoftDelete).Any(m => m.TecnologiaId == t.Id)
                                          || context.Ativos.IgnoreQueryFilters(SoftDelete).Any(a => a.TecnologiaId == t.Id)
                                          || context.EscopoContratadoItens.IgnoreQueryFilters(SoftDelete).Any(i => i.TecnologiaId == t.Id)
                                    select new CatalogoRegistroRow(t.Id, t.BusinessUnitId, t.Nome, t.CodigoTerceiros,
                                        t.DeletedAt == null ? t.Status : CadastroStatus.Inativo)).ToListAsync(cancellationToken),
            _ => await (from t in context.TiposAtivo.IgnoreQueryFilters(SoftDelete).AsNoTracking()
                        where t.DeletedAt == null
                              || context.ModelosAtivo.IgnoreQueryFilters(SoftDelete).Any(m => m.TipoAtivoId == t.Id)
                              || context.Ativos.IgnoreQueryFilters(SoftDelete).Any(a => a.TipoAtivoId == t.Id)
                              || context.EscopoContratadoItens.IgnoreQueryFilters(SoftDelete).Any(i => i.TipoAtivoId == t.Id)
                        select new CatalogoRegistroRow(t.Id, t.BusinessUnitId, t.Nome, t.CodigoTerceiros,
                            t.DeletedAt == null ? t.Status : CadastroStatus.Inativo)).ToListAsync(cancellationToken),
        };

    public Task<bool> ExistsAtivoAsync(CadastroTipo tipo, int? id, CancellationToken cancellationToken = default)
    {
        if (id is not { } value) return Task.FromResult(false);
        return tipo.Table switch
        {
            "fabricantes" => context.Fabricantes.AnyAsync(e => e.Id == value && e.Status == CadastroStatus.Ativo, cancellationToken),
            "tecnologias" => context.Tecnologias.AnyAsync(e => e.Id == value && e.Status == CadastroStatus.Ativo, cancellationToken),
            _ => context.TiposAtivo.AnyAsync(e => e.Id == value && e.Status == CadastroStatus.Ativo, cancellationToken),
        };
    }

    public Task<IReadOnlyList<LookupItemDto<CadastroLookupMeta>>> LookupAsync(CadastroTipo tipo, string? search, int limit,
        CancellationToken cancellationToken = default) => tipo.Table switch
    {
        "fabricantes" => LookupSimpleAsync(context.Fabricantes, search, limit, cancellationToken),
        "tecnologias" => LookupSimpleAsync(context.Tecnologias, search, limit, cancellationToken),
        _ => LookupSimpleAsync(context.TiposAtivo, search, limit, cancellationToken),
    };

    public void Add(ICadastroSimples cadastro) => context.Add((object)cadastro);

    private static async Task<(IReadOnlyList<CadastroSimplesListItemDto> Items, int Total)> ListSimpleAsync<T>(IQueryable<T> source,
        CadastroListFilter filter, CancellationToken cancellationToken) where T : class, ICadastroSimples
    {
        var query = source.AsNoTracking();
        if (filter.Status is { } status) query = query.Where(e => e.Status == status);
        if (filter.Search is { } search)
        {
            var pattern = $"%{search}%";
            query = query.Where(e => EF.Functions.Like(e.Nome, pattern) || (e.CodigoTerceiros != null && EF.Functions.Like(e.CodigoTerceiros, pattern)));
        }
        var total = await query.CountAsync(cancellationToken);
        var ordered = filter.Sort switch
        {
            "status" => query.OrderBy(e => e.Status),
            "created_at" => query.OrderBy(e => e.CreatedAt),
            "codigo_terceiros" => query.OrderBy(e => e.CodigoTerceiros),
            _ => query.OrderBy(e => e.Nome),
        };
        var items = await ordered.ThenBy(e => e.Id).Skip(filter.Offset).Take(filter.Limit)
            .Select(e => new CadastroSimplesListItemDto(e.Id, e.BusinessUnitId, e.Nome, e.CodigoTerceiros, e.Status, e.CreatedAt, e.UpdatedAt))
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    private static async Task<IReadOnlyList<LookupItemDto<CadastroLookupMeta>>> LookupSimpleAsync<T>(IQueryable<T> source, string? search,
        int limit, CancellationToken cancellationToken) where T : class, ICadastroSimples
    {
        var query = source.AsNoTracking().Where(e => e.Status == CadastroStatus.Ativo);
        if (search is not null)
        {
            var pattern = $"%{search}%";
            query = query.Where(e => EF.Functions.Like(e.Nome, pattern) || (e.CodigoTerceiros != null && EF.Functions.Like(e.CodigoTerceiros, pattern)));
        }
        return await query.OrderBy(e => e.Nome).ThenBy(e => e.Id).Take(limit)
            .Select(e => new LookupItemDto<CadastroLookupMeta>(e.Id, e.Nome, new CadastroLookupMeta(e.CodigoTerceiros)))
            .ToListAsync(cancellationToken);
    }

    // ── Modelos de ativo ─────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Linha intermediária (inicializador de membros, para o EF compor filtros e ordenação sobre ela).</summary>
    private sealed class ModeloRow
    {
        public ModeloAtivo M { get; init; } = null!;
        public string? FabricanteNome { get; init; }
        public string? FabricanteCodigo { get; init; }
        public string? FabricanteStatus { get; init; }
        public string? TecnologiaNome { get; init; }
        public string? TecnologiaCodigo { get; init; }
        public string? TecnologiaStatus { get; init; }
        public string? TipoNome { get; init; }
        public string? TipoCodigo { get; init; }
        public string? TipoStatus { get; init; }
    }

    /// <summary>
    /// modelos_ativo ⋈ fabricantes (interna) ⟕ tecnologias ⋈ tipos_ativo (interna): as junções não olham <c>deleted_at</c> (modelo de fabricante
    /// excluído continua listado com o nome dele). A situação de cada relação vai junto (a tela marca "(inativo)").
    /// </summary>
    /// <remarks><c>IgnoreQueryFilters</c> vale para a consulta inteira no EF Core: o <c>deleted_at</c> do modelo é conferido à mão.</remarks>
    private IQueryable<ModeloRow> ModelosComRelacoes() =>
        from m in context.ModelosAtivo.AsNoTracking()
        where m.DeletedAt == null
        join f in context.Fabricantes.IgnoreQueryFilters(SoftDelete) on m.FabricanteId equals f.Id
        join t in context.Tecnologias.IgnoreQueryFilters(SoftDelete) on m.TecnologiaId equals (int?)t.Id into ts
        from t in ts.DefaultIfEmpty()
        join ta in context.TiposAtivo.IgnoreQueryFilters(SoftDelete) on m.TipoAtivoId equals ta.Id
        select new ModeloRow
        {
            M = m,
            FabricanteNome = f.Nome,
            FabricanteCodigo = f.CodigoTerceiros,
            FabricanteStatus = f.DeletedAt == null ? f.Status : CadastroStatus.Inativo,
            TecnologiaNome = t == null ? null : t.Nome,
            TecnologiaCodigo = t == null ? null : t.CodigoTerceiros,
            TecnologiaStatus = t == null ? null : t.DeletedAt == null ? t.Status : CadastroStatus.Inativo,
            TipoNome = ta.Nome,
            TipoCodigo = ta.CodigoTerceiros,
            TipoStatus = ta.DeletedAt == null ? ta.Status : CadastroStatus.Inativo,
        };

    private static IQueryable<ModeloAtivoDto> ToDto(IQueryable<ModeloRow> rows) =>
        rows.Select(r => new ModeloAtivoDto(r.M.Id, r.M.BusinessUnitId, r.M.FabricanteId, r.FabricanteNome, r.FabricanteCodigo, r.FabricanteStatus,
            r.M.TecnologiaId, r.TecnologiaNome, r.TecnologiaCodigo, r.TecnologiaStatus, r.M.TipoAtivoId, r.TipoNome, r.TipoCodigo, r.TipoStatus,
            r.M.Nome, r.M.PartNumber, r.M.CodigoTerceiros, r.M.Descricao, r.M.Status, r.M.CreatedAt, r.M.UpdatedAt));

    public async Task<(IReadOnlyList<ModeloAtivoDto> Items, int Total)> ListModelosAsync(ModeloAtivoListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var query = ModelosComRelacoes();
        if (filter.Status is { } status) query = query.Where(r => r.M.Status == status);
        if (filter.Search is { } search)
        {
            // Busca única: nome, Part Number, Código de Terceiros (código do produto), descrição e os nomes do fabricante, da tecnologia e do tipo.
            var pattern = $"%{search}%";
            query = query.Where(r => EF.Functions.Like(r.M.Nome, pattern)
                                     || (r.M.PartNumber != null && EF.Functions.Like(r.M.PartNumber, pattern))
                                     || (r.M.CodigoTerceiros != null && EF.Functions.Like(r.M.CodigoTerceiros, pattern))
                                     || (r.M.Descricao != null && EF.Functions.Like(r.M.Descricao, pattern))
                                     || (r.FabricanteNome != null && EF.Functions.Like(r.FabricanteNome, pattern))
                                     || (r.TecnologiaNome != null && EF.Functions.Like(r.TecnologiaNome, pattern))
                                     || (r.TipoNome != null && EF.Functions.Like(r.TipoNome, pattern)));
        }
        if (filter.FabricanteId is { } fabricanteId) query = query.Where(r => r.M.FabricanteId == fabricanteId);
        if (filter.TecnologiaId is { } tecnologiaId) query = query.Where(r => r.M.TecnologiaId == tecnologiaId);
        if (filter.TipoAtivoId is { } tipoAtivoId) query = query.Where(r => r.M.TipoAtivoId == tipoAtivoId);

        var total = await query.CountAsync(cancellationToken);
        var ordered = filter.Sort switch
        {
            "status" => query.OrderBy(r => r.M.Status),
            "created_at" => query.OrderBy(r => r.M.CreatedAt),
            "fabricante_id" => query.OrderBy(r => r.M.FabricanteId),
            "tecnologia_id" => query.OrderBy(r => r.M.TecnologiaId),
            "tipo_ativo_id" => query.OrderBy(r => r.M.TipoAtivoId),
            "part_number" => query.OrderBy(r => r.M.PartNumber),
            "codigo_produto" => query.OrderBy(r => r.M.CodigoTerceiros),
            _ => query.OrderBy(r => r.M.Nome),
        };
        var items = await ToDto(ordered.ThenBy(r => r.M.Id).Skip(filter.Offset).Take(filter.Limit)).ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<ModeloAtivoDto?> GetModeloDetailAsync(int id, CancellationToken cancellationToken = default) =>
        ToDto(ModelosComRelacoes().Where(r => r.M.Id == id)).FirstOrDefaultAsync(cancellationToken);

    public Task<ModeloAtivo?> GetModeloAsync(int id, CancellationToken cancellationToken = default) =>
        context.ModelosAtivo.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ModeloChaveRow>> ListChavesModelosAsync(CancellationToken cancellationToken = default) =>
        await (from m in context.ModelosAtivo.IgnoreQueryFilters(SoftDelete).AsNoTracking()
               where m.DeletedAt == null
                     || context.Ativos.IgnoreQueryFilters(SoftDelete).Any(a => a.ModeloId == m.Id)
                     || context.EscopoContratadoItens.IgnoreQueryFilters(SoftDelete).Any(i => i.ModeloAtivoId == m.Id)
               select new ModeloChaveRow(m.Id, m.BusinessUnitId, m.PartNumber, m.CodigoTerceiros,
                   m.DeletedAt == null ? m.Status : CadastroStatus.Inativo))
            .ToListAsync(cancellationToken);

    /// <summary>Qualquer Ativo do Modelo, em qualquer situação — inclusive o excluído logicamente (conservador, como o "uso" do B02/B03).</summary>
    public Task<bool> ModeloEmUsoAsync(int modeloId, CancellationToken cancellationToken = default) =>
        context.Ativos.IgnoreQueryFilters(SoftDelete).AnyAsync(a => a.ModeloId == modeloId, cancellationToken);

    /// <summary>
    /// Lookup: só os modelos Ativos; as junções com fabricante, tecnologia e tipo exigem <c>deleted_at IS NULL</c> (filtros globais mantidos);
    /// a busca olha nome, part number, código do produto e o nome do fabricante.
    /// </summary>
    public async Task<IReadOnlyList<LookupItemDto<ModeloAtivoLookupMeta>>> LookupModelosAsync(ModeloAtivoLookupFilter filter,
        CancellationToken cancellationToken = default)
    {
        var query = from m in context.ModelosAtivo.AsNoTracking()
                    where m.Status == CadastroStatus.Ativo
                    join f in context.Fabricantes on m.FabricanteId equals f.Id into fs
                    from f in fs.DefaultIfEmpty()
                    join t in context.Tecnologias on m.TecnologiaId equals (int?)t.Id into ts
                    from t in ts.DefaultIfEmpty()
                    join ta in context.TiposAtivo on m.TipoAtivoId equals ta.Id into tas
                    from ta in tas.DefaultIfEmpty()
                    select new
                    {
                        m,
                        Fabricante = f == null ? null : f.Nome,
                        FabricanteCodigo = f == null ? null : f.CodigoTerceiros,
                        Tecnologia = t == null ? null : t.Nome,
                        TecnologiaCodigo = t == null ? null : t.CodigoTerceiros,
                        TipoAtivo = ta == null ? null : ta.Nome,
                        TipoCodigo = ta == null ? null : ta.CodigoTerceiros,
                    };
        if (filter.FabricanteId is { } fabricanteId) query = query.Where(r => r.m.FabricanteId == fabricanteId);
        if (filter.TecnologiaId is { } tecnologiaId) query = query.Where(r => r.m.TecnologiaId == tecnologiaId);
        if (filter.TipoAtivoId is { } tipoAtivoId) query = query.Where(r => r.m.TipoAtivoId == tipoAtivoId);
        if (filter.Search is { } search)
        {
            var pattern = $"%{search}%";
            query = query.Where(r => EF.Functions.Like(r.m.Nome, pattern)
                                     || (r.m.PartNumber != null && EF.Functions.Like(r.m.PartNumber, pattern))
                                     || (r.m.CodigoTerceiros != null && EF.Functions.Like(r.m.CodigoTerceiros, pattern))
                                     || (r.Fabricante != null && EF.Functions.Like(r.Fabricante, pattern)));
        }
        var rows = await query.OrderBy(r => r.m.Nome).ThenBy(r => r.m.Id).Take(filter.Limit).ToListAsync(cancellationToken);
        return rows.Select(r => new LookupItemDto<ModeloAtivoLookupMeta>(
                r.m.Id,
                $"{r.m.Nome}{(string.IsNullOrEmpty(r.m.PartNumber) ? "" : $" [{r.m.PartNumber}]")}{(string.IsNullOrEmpty(r.Fabricante) ? "" : $" ({r.Fabricante})")}",
                new ModeloAtivoLookupMeta(r.Fabricante, r.m.FabricanteId, r.FabricanteCodigo, r.Tecnologia, r.m.TecnologiaId, r.TecnologiaCodigo,
                    r.TipoAtivo, r.m.TipoAtivoId, r.TipoCodigo, r.m.PartNumber, r.m.CodigoTerceiros)))
            .ToList();
    }

    public void Add(ModeloAtivo modelo) => context.ModelosAtivo.Add(modelo);

    // ── Relatório da conversão (CAT-05) da empresa ativa ─────────────────────────────────────────────────────────────

    public async Task<(IReadOnlyList<CatalogoSimplesRow> Simples, IReadOnlyList<CatalogoModeloRow> Modelos)> ListConversaoAsync(
        CancellationToken cancellationToken = default)
    {
        var empresas = context.BusinessUnits.IgnoreQueryFilters();
        var simples = new List<CatalogoSimplesRow>();
        simples.AddRange(await (from f in context.Fabricantes.IgnoreQueryFilters(SoftDelete).AsNoTracking()
                                join b in empresas on f.BusinessUnitId equals b.Id into bs
                                from b in bs.DefaultIfEmpty()
                                select new CatalogoSimplesRow("fabricantes", f.Id, f.BusinessUnitId, b == null ? null : b.Code, f.Nome, f.Status,
                                    f.DeletedAt != null,
                                    context.ModelosAtivo.IgnoreQueryFilters(SoftDelete).Any(m => m.FabricanteId == f.Id)
                                    || context.Ativos.IgnoreQueryFilters(SoftDelete).Any(a => a.FabricanteId == f.Id)
                                    || context.EscopoContratadoItens.IgnoreQueryFilters(SoftDelete).Any(i => i.FabricanteId == f.Id)))
            .ToListAsync(cancellationToken));
        simples.AddRange(await (from t in context.Tecnologias.IgnoreQueryFilters(SoftDelete).AsNoTracking()
                                join b in empresas on t.BusinessUnitId equals b.Id into bs
                                from b in bs.DefaultIfEmpty()
                                select new CatalogoSimplesRow("tecnologias", t.Id, t.BusinessUnitId, b == null ? null : b.Code, t.Nome, t.Status,
                                    t.DeletedAt != null,
                                    context.ModelosAtivo.IgnoreQueryFilters(SoftDelete).Any(m => m.TecnologiaId == t.Id)
                                    || context.Ativos.IgnoreQueryFilters(SoftDelete).Any(a => a.TecnologiaId == t.Id)
                                    || context.EscopoContratadoItens.IgnoreQueryFilters(SoftDelete).Any(i => i.TecnologiaId == t.Id)))
            .ToListAsync(cancellationToken));
        simples.AddRange(await (from t in context.TiposAtivo.IgnoreQueryFilters(SoftDelete).AsNoTracking()
                                join b in empresas on t.BusinessUnitId equals b.Id into bs
                                from b in bs.DefaultIfEmpty()
                                select new CatalogoSimplesRow("tipos_ativo", t.Id, t.BusinessUnitId, b == null ? null : b.Code, t.Nome, t.Status,
                                    t.DeletedAt != null,
                                    context.ModelosAtivo.IgnoreQueryFilters(SoftDelete).Any(m => m.TipoAtivoId == t.Id)
                                    || context.Ativos.IgnoreQueryFilters(SoftDelete).Any(a => a.TipoAtivoId == t.Id)
                                    || context.EscopoContratadoItens.IgnoreQueryFilters(SoftDelete).Any(i => i.TipoAtivoId == t.Id)))
            .ToListAsync(cancellationToken));
        var modelos = await (from m in context.ModelosAtivo.IgnoreQueryFilters(SoftDelete).AsNoTracking()
                             join b in empresas on m.BusinessUnitId equals b.Id into bs
                             from b in bs.DefaultIfEmpty()
                             select new CatalogoModeloRow(m.Id, m.BusinessUnitId, b == null ? null : b.Code, m.Nome, m.PartNumber, m.CodigoTerceiros,
                                 m.Status, m.DeletedAt != null,
                                 context.Ativos.IgnoreQueryFilters(SoftDelete).Any(a => a.ModeloId == m.Id)
                                 || context.EscopoContratadoItens.IgnoreQueryFilters(SoftDelete).Any(i => i.ModeloAtivoId == m.Id)))
            .ToListAsync(cancellationToken);
        return (simples, modelos);
    }

    public Task<string?> FindMarcaConversaoAsync(CancellationToken cancellationToken = default) =>
        context.SystemConfigs.Where(c => c.ConfigKey == CatalogoConversaoService.MarcaConfigKey).OrderBy(c => c.Id)
            .Select(c => c.ConfigValue).FirstOrDefaultAsync(cancellationToken);

    public void AddAuditLog(AuditLog log) => context.AuditLogs.Add(log);
}
