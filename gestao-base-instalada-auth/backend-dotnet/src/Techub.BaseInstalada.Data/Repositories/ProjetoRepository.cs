using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Application.Projetos;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Data.Migrations;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Configuracoes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Projetos da empresa ativa (bloco B03 — Épico 2) e os vínculos com clientes. Empresa e exclusão lógica vêm dos filtros globais; nas junções com
/// clientes o Node não filtrava <c>deleted_at</c> do cliente — aqui também não.
/// </summary>
public sealed class ProjetoRepository(BaseInstaladaDbContext context) : IProjetoRepository
{
    private static readonly string[] SoftDelete = [TechubDbContext.SoftDeleteFilter];

    public async Task<(IReadOnlyList<ProjetoListItemDto> Items, int Total)> ListAsync(ProjetoListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var query = context.Projetos.AsNoTracking();
        if (filter.Abrangencia is { } abrangencia) query = query.Where(p => abrangencia.Contains(p.Id));
        if (filter.Status.Count > 0)
        {
            var status = filter.Status.ToList();
            query = query.Where(p => status.Contains(p.Status));
        }
        if (filter.Segmento is { } segmento) query = query.Where(p => p.Segmento == segmento);
        if (filter.CodigoProjeto is { } codigo)
        {
            var pattern = $"%{codigo}%";
            query = query.Where(p => EF.Functions.Like(p.CodigoProjeto, pattern));
        }
        // Vigência que cruza o período: começa até o fim do período e termina (ou não tem fim) depois do início dele.
        if (filter.PeriodoFim is { } ate) query = query.Where(p => p.DataInicio == null || p.DataInicio <= ate);
        if (filter.PeriodoInicio is { } de) query = query.Where(p => p.DataFim == null || p.DataFim >= de);
        if (filter.Search is { } search)
        {
            if (context.Database.IsRelational())
            {
                // Código, nome ou descrição, sem diferenciar acento e maiúsculas: a collation Latin1_General_100_CI_AI do banco.
                var pattern = $"%{search}%";
                query = query.Where(p => EF.Functions.Like(p.CodigoProjeto, pattern) || EF.Functions.Like(p.NomeProjeto, pattern)
                                         || (p.Descricao != null && EF.Functions.Like(p.Descricao, pattern)));
            }
            else
            {
                // Sem banco relacional (testes InMemory): a mesma comparação pela chave sem acento e sem caixa.
                var chave = Projeto.Chave(search);
                var ids = (await query.Select(p => new { p.Id, p.CodigoProjeto, p.NomeProjeto, p.Descricao }).ToListAsync(cancellationToken))
                    .Where(p => Projeto.Chave(p.CodigoProjeto).Contains(chave, StringComparison.Ordinal)
                                || Projeto.Chave(p.NomeProjeto).Contains(chave, StringComparison.Ordinal)
                                || Projeto.Chave(p.Descricao).Contains(chave, StringComparison.Ordinal))
                    .Select(p => p.Id).ToList();
                query = query.Where(p => ids.Contains(p.Id));
            }
        }

        var total = await query.CountAsync(cancellationToken);
        IOrderedQueryable<Projeto> ordered = (filter.Sort, filter.Descending) switch
        {
            ("codigo_projeto", false) => query.OrderBy(p => p.CodigoProjeto),
            ("codigo_projeto", true) => query.OrderByDescending(p => p.CodigoProjeto),
            ("status", false) => query.OrderBy(p => p.Status),
            ("status", true) => query.OrderByDescending(p => p.Status),
            ("data_inicio", false) => query.OrderBy(p => p.DataInicio),
            ("data_inicio", true) => query.OrderByDescending(p => p.DataInicio),
            ("data_fim", false) => query.OrderBy(p => p.DataFim),
            ("data_fim", true) => query.OrderByDescending(p => p.DataFim),
            ("created_at", false) => query.OrderBy(p => p.CreatedAt),
            ("created_at", true) => query.OrderByDescending(p => p.CreatedAt),
            ("segmento", false) => query.OrderBy(p => p.Segmento),
            ("segmento", true) => query.OrderByDescending(p => p.Segmento),
            ("origem", false) => query.OrderBy(p => p.Origem),
            ("origem", true) => query.OrderByDescending(p => p.Origem),
            (_, true) => query.OrderByDescending(p => p.NomeProjeto),
            _ => query.OrderBy(p => p.NomeProjeto),
        };
        var items = await ordered.ThenBy(p => p.Id).Skip(filter.Offset).Take(filter.Limit)
            .Select(p => new ProjetoListItemDto(p.Id, p.BusinessUnitId, p.CodigoProjeto, p.NomeProjeto, p.Descricao, p.Segmento,
                p.DataInicio, p.DataFim, p.Status, p.Origem, p.CreatedAt, p.UpdatedAt))
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<Projeto?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        context.Projetos.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    /// <summary>
    /// Sem diferenciar maiúsculas: <c>UPPER(codigo) = UPPER(@codigo)</c> — no SQL Server a collation <c>_CI_AI</c> já compara sem caixa e sem acento
    /// (como o índice único); o <c>ToUpper</c> deixa o mesmo resultado no InMemory dos testes.
    /// </summary>
    public Task<bool> ExistsCodigoAsync(string codigo, int? exceptId, CancellationToken cancellationToken = default)
    {
        var upper = codigo.Trim().ToUpperInvariant();
        return context.Projetos.AnyAsync(p => p.CodigoProjeto.ToUpper() == upper && (exceptId == null || p.Id != exceptId), cancellationToken);
    }

    public Task<bool> ExistsNomeAsync(string nome, int? exceptId, CancellationToken cancellationToken = default)
    {
        var upper = nome.Trim().ToUpperInvariant();
        return context.Projetos.AnyAsync(p => p.NomeProjeto.ToUpper() == upper && (exceptId == null || p.Id != exceptId), cancellationToken);
    }

    /// <summary>
    /// Contratos, Vínculos de Cliente, ciclos e itens de importação do projeto, inclusive os excluídos logicamente (a empresa continua). Vínculo de
    /// Cliente (PRJ-02/PRJ-04): o da tabela <c>vinculos_clientes</c>, em qualquer situação — desde a CLI-07 (bloco B08) as ligações antigas
    /// <c>cliente_projetos</c> ficam preservadas sem uso e saíram da contagem.
    /// </summary>
    public async Task<ProjetoRelacionamentosDto> CountRelacionamentosAsync(int projetoId, CancellationToken cancellationToken = default) => new(
        await context.Contratos.IgnoreQueryFilters(SoftDelete).CountAsync(c => c.ProjetoId == projetoId, cancellationToken),
        await context.VinculosClientes.CountAsync(v => v.ProjetoId == projetoId, cancellationToken),
        await context.BaseInstaladaCiclos.IgnoreQueryFilters(SoftDelete).CountAsync(c => c.ProjetoId == projetoId, cancellationToken),
        await context.EscopoContratadoItens.IgnoreQueryFilters(SoftDelete).CountAsync(i => i.ProjetoId == projetoId, cancellationToken));

    public async Task<(int Total, IReadOnlyList<ProjetoCicloAbertoRow> Items)> ListCiclosNaoEncerradosAsync(int projetoId, int limit,
        CancellationToken cancellationToken = default)
    {
        var query = context.BaseInstaladaCiclos.AsNoTracking()
            .Where(c => c.ProjetoId == projetoId && c.Status != CicloStatus.Encerrado && c.Status != CicloStatus.Cancelado);
        var total = await query.CountAsync(cancellationToken);
        if (total == 0) return (0, []);
        var items = await (from c in query
                           join a in context.Ativos.IgnoreQueryFilters(SoftDelete) on c.AtivoId equals a.Id into atv
                           from a in atv.DefaultIfEmpty()
                           orderby c.CicloCodigo, c.Id
                           select new ProjetoCicloAbertoRow(c.Id, c.CicloCodigo, c.AtivoId, a == null ? null : a.NumeroSerie, a == null ? null : a.Descricao,
                               c.Status))
            .Take(limit)
            .ToListAsync(cancellationToken);
        return (total, items);
    }

    public async Task<IReadOnlyList<ProjetoContratoAtivoRow>> ListContratosAtivosAsync(int projetoId, CancellationToken cancellationToken = default) =>
        await context.Contratos.AsNoTracking()
            .Where(c => c.ProjetoId == projetoId && c.Status == ContratoStatus.Ativo)
            .OrderBy(c => c.NumeroContrato).ThenBy(c => c.Id)
            .Select(c => new ProjetoContratoAtivoRow(c.Id, c.NumeroContrato))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ProjetoContratoDto>> ListContratosAsync(int projetoId, CancellationToken cancellationToken = default) =>
        await context.Contratos.AsNoTracking()
            .Where(c => c.ProjetoId == projetoId)
            .OrderBy(c => c.NumeroContrato).ThenBy(c => c.Id)
            .Select(c => new ProjetoContratoDto(c.Id, c.NumeroContrato, c.Tipo, c.Status, c.DataInicio, c.DataFim))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ProjetoLojaDto>> ListLojasAsync(int projetoId, CancellationToken cancellationToken = default)
    {
        var rows = await (from v in context.VinculosClientes.AsNoTracking()
                          join c in context.Clientes.IgnoreQueryFilters(SoftDelete) on v.ClienteId equals c.Id
                          join k in context.Contratos.IgnoreQueryFilters(SoftDelete) on v.ContratoId equals (int?)k.Id into ks
                          from k in ks.DefaultIfEmpty()
                          where v.ProjetoId == projetoId
                          orderby c.NomeFantasia ?? c.RazaoSocial, v.VigenciaInicial, v.Id
                          select new { v, c.CodigoTerceiros, c.NomeFantasia, c.RazaoSocial, c.Cnpj, NumeroContrato = k == null ? null : k.NumeroContrato })
            .ToListAsync(cancellationToken);
        return rows.Select(r => new ProjetoLojaDto(r.v.Id, r.v.ClienteId, r.CodigoTerceiros, r.NomeFantasia, r.RazaoSocial, r.Cnpj, r.v.ContratoId,
            r.NumeroContrato, VinculoDatas.Texto(r.v.VigenciaInicial), VinculoDatas.Texto(r.v.VigenciaFinal), r.v.Status, r.v.EncerradoAntesDoInicio,
            r.v.CreatedAt)).ToList();
    }

    /// <summary>As linhas PROJECT_RESTRICTED ativas do usuário, com o projeto da empresa ativa não excluído (qualquer situação).</summary>
    public async Task<IReadOnlyList<int>> ListAbrangenciaAsync(int userId, CancellationToken cancellationToken = default) =>
        await (from a in context.UserProjectAccesses.AsNoTracking()
               join p in context.Projetos on a.ProjetoId equals p.Id
               where a.UserId == userId && a.AccessType == AccessModes.ProjectRestricted && a.Ativo && a.BusinessUnitId == p.BusinessUnitId
               select p.Id)
            .Distinct()
            .OrderBy(id => id)
            .ToListAsync(cancellationToken);

    public Task<string?> FindMarcaAsync(string key, CancellationToken cancellationToken = default) =>
        context.SystemConfigs.Where(c => c.ConfigKey == key).OrderBy(c => c.Id).Select(c => c.ConfigValue).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<LookupItemDto<ProjetoLookupMeta>>> LookupAsync(string? search, int limit, int? clienteId,
        IReadOnlyCollection<int>? restrictToProjetoIds, CancellationToken cancellationToken = default)
    {
        var query = context.Projetos.AsNoTracking().Where(p => p.Status == ProjetoStatus.Ativo);
        if (restrictToProjetoIds is not null) query = query.Where(p => restrictToProjetoIds.Contains(p.Id));
        // Os Projetos com Vínculo de Cliente da loja, em qualquer situação (CLI-07/AJ-BI-01: as ligações antigas cliente_projetos saíram).
        if (clienteId is { } cliente) query = query.Where(p => context.VinculosClientes.Any(v => v.ProjetoId == p.Id && v.ClienteId == cliente));
        if (search is not null)
        {
            var pattern = $"%{search}%";
            query = query.Where(p => EF.Functions.Like(p.CodigoProjeto, pattern)
                                     || EF.Functions.Like(p.NomeProjeto, pattern)
                                     || (p.Descricao != null && EF.Functions.Like(p.Descricao, pattern)));
        }
        var rows = await query.OrderBy(p => p.CodigoProjeto).ThenBy(p => p.Id).Take(limit)
            .Select(p => new { p.Id, p.CodigoProjeto, p.NomeProjeto, p.Segmento })
            .ToListAsync(cancellationToken);
        return rows.Select(p => new LookupItemDto<ProjetoLookupMeta>(p.Id, $"{p.CodigoProjeto} — {p.NomeProjeto}",
            new ProjetoLookupMeta(p.CodigoProjeto, p.NomeProjeto, p.Segmento))).ToList();
    }

    public void Add(Projeto projeto) => context.Projetos.Add(projeto);

    public void AddAuditLog(AuditLog log) => context.AuditLogs.Add(log);
}

/// <summary>
/// Conversões dos projetos atuais (PRJ-01 e PRJ-03), de todas as empresas: leituras sem os filtros globais (empresa e exclusão lógica). A gravação é
/// um processo de sistema — o escopo da requisição (só do administrador global) passa a processo de sistema para cada projeto gravar com a própria
/// empresa. As regras no banco usam o mesmo SQL da migration <c>B03_Projetos</c>.
/// </summary>
public sealed class ProjetoConversaoRepository(BaseInstaladaDbContext context, BusinessUnitContext businessUnit) : IProjetoConversaoRepository
{
    public async Task<IReadOnlyList<ProjetoConversaoRow>> ListAsync(CancellationToken cancellationToken = default) =>
        await (from p in context.Projetos.IgnoreQueryFilters().AsNoTracking()
               join b in context.BusinessUnits.IgnoreQueryFilters() on p.BusinessUnitId equals b.Id into bs
               from b in bs.DefaultIfEmpty()
               orderby p.BusinessUnitId, p.Id
               select new ProjetoConversaoRow(p.Id, p.BusinessUnitId, b == null ? null : b.Code, p.CodigoProjeto, p.NomeProjeto, p.Segmento, p.Status,
                   p.DeletedAt != null, p.DataInicio != null))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Projeto>> ListParaConverterAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        businessUnit.RunAsSystemProcess();
        if (ids.Count == 0) return [];
        var lista = ids.ToList();
        return await context.Projetos.IgnoreQueryFilters().Where(p => lista.Contains(p.Id)).OrderBy(p => p.Id).ToListAsync(cancellationToken);
    }

    public Task<string?> FindMarcaAsync(string key, CancellationToken cancellationToken = default) =>
        context.SystemConfigs.Where(c => c.ConfigKey == key).OrderBy(c => c.Id).Select(c => c.ConfigValue).FirstOrDefaultAsync(cancellationToken);

    public void AddMarca(string key, string value) => context.SystemConfigs.Add(new SystemConfig { ConfigKey = key, ConfigValue = value });

    public void AddAuditLog(AuditLog log) => context.AuditLogs.Add(log);

    public async Task AplicarRegrasNoBancoAsync(CancellationToken cancellationToken = default)
    {
        if (!context.Database.IsRelational()) return;
        await context.Database.ExecuteSqlRawAsync(B03_Projetos.RegrasNoBancoSql, cancellationToken);
    }
}
