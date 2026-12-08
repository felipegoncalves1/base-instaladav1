using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Clientes e vínculos. A empresa e a exclusão lógica vêm dos filtros globais. Nas junções com projetos/contratos o Node não filtrava
/// <c>deleted_at</c> do lado juntado; aqui também não (filtro de exclusão lógica ignorado só nessas tabelas, o da empresa continua). As unicidades e a
/// trava do Código de Terceiros (bloco B06 — CLI-01/CLI-02) consideram também os clientes e ciclos excluídos logicamente. Desde o bloco B07 (CLI-04),
/// "vínculo" é o Vínculo de Cliente (<c>vinculos_clientes</c>): os filtros de Projeto/Contrato da lista, os vínculos do detalhe e a trava do código.
/// As ligações antigas (<c>cliente_projetos</c>/<c>cliente_contratos</c>) ficam preservadas, sem uso pela aplicação (bloco B08 — CLI-07: as rotas
/// antigas saíram).
/// </summary>
public sealed class ClienteRepository(BaseInstaladaDbContext context) : IClienteRepository
{
    private static readonly string[] SoftDelete = [TechubDbContext.SoftDeleteFilter];

    public async Task<(IReadOnlyList<ClienteListItemDto> Items, int Total)> ListAsync(ClienteListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var query = context.Clientes.AsNoTracking();
        if (filter.RedeInvalida) query = query.Where(_ => false);
        if (filter.Status is { } status) query = query.Where(c => c.Status == status);
        if (filter.Cnpj is { } cnpj)
        {
            var pattern = $"%{cnpj}%";
            query = query.Where(c => EF.Functions.Like(c.Cnpj, pattern));
        }
        if (filter.CodigoTerceiros is { } codigo)
        {
            var pattern = $"%{codigo}%";
            query = query.Where(c => c.CodigoTerceiros != null && EF.Functions.Like(c.CodigoTerceiros, pattern));
        }
        if (filter.Ufs is { Count: > 0 } ufs) query = query.Where(c => c.Uf != null && ufs.Contains(c.Uf));
        // "Sem Código de Terceiros" (bloco B08 — CLI-07): a loja com o código pendente.
        if (filter.SemCodigoTerceiros) query = query.Where(c => c.CodigoTerceiros == null || c.CodigoTerceiros.Trim() == "");
        // Rede (CLI-03): o código do cliente (os 6 dígitos antes da barra) ou a raiz do CNPJ (os 8 primeiros caracteres sem máscara).
        if (filter.RedeCodigo is { } rede)
        {
            var prefixo = $"{rede}/";
            query = query.Where(c => c.CodigoTerceiros != null && c.CodigoTerceiros.StartsWith(prefixo));
        }
        if (filter.RedeCnpjRaiz is { } raiz) query = query.Where(c => c.Cnpj.StartsWith(raiz));
        // Projeto e Contrato (CLI-03): os clientes com Vínculo de Cliente Ativo (CLI-04) no Projeto; no Contrato, o vínculo com ele ou o vínculo sem
        // Contrato do Projeto dele (que vale para qualquer Contrato do Projeto).
        if (filter.ProjetoId is { } projetoId)
            query = query.Where(c => context.VinculosClientes.Any(v => v.ClienteId == c.Id && v.ProjetoId == projetoId && v.Status == VinculoClienteStatus.Ativo));
        if (filter.ContratoId is { } contratoId)
        {
            var contratoProjetoId = filter.ContratoProjetoId;
            query = query.Where(c => context.VinculosClientes.Any(v => v.ClienteId == c.Id && v.Status == VinculoClienteStatus.Ativo
                && (v.ContratoId == contratoId || (v.ContratoId == null && v.ProjetoId == contratoProjetoId))));
        }
        if (filter.Palavras.Count > 0) query = await BuscaAsync(query, filter.Palavras, cancellationToken);

        var total = await query.CountAsync(cancellationToken);
        IOrderedQueryable<Cliente> ordered = (filter.Sort, filter.Descending) switch
        {
            ("nome_fantasia", false) => query.OrderBy(c => c.NomeFantasia),
            ("nome_fantasia", true) => query.OrderByDescending(c => c.NomeFantasia),
            ("cnpj", false) => query.OrderBy(c => c.Cnpj),
            ("cnpj", true) => query.OrderByDescending(c => c.Cnpj),
            ("codigo_terceiros", false) => query.OrderBy(c => c.CodigoTerceiros),
            ("codigo_terceiros", true) => query.OrderByDescending(c => c.CodigoTerceiros),
            ("cidade", false) => query.OrderBy(c => c.Cidade),
            ("cidade", true) => query.OrderByDescending(c => c.Cidade),
            ("uf", false) => query.OrderBy(c => c.Uf),
            ("uf", true) => query.OrderByDescending(c => c.Uf),
            ("status", false) => query.OrderBy(c => c.Status),
            ("status", true) => query.OrderByDescending(c => c.Status),
            ("origem", false) => query.OrderBy(c => c.Origem),
            ("origem", true) => query.OrderByDescending(c => c.Origem),
            ("created_at", false) => query.OrderBy(c => c.CreatedAt),
            ("created_at", true) => query.OrderByDescending(c => c.CreatedAt),
            (_, true) => query.OrderByDescending(c => c.RazaoSocial),
            _ => query.OrderBy(c => c.RazaoSocial),
        };
        var items = await ordered.ThenBy(c => c.Id).Skip(filter.Offset).Take(filter.Limit)
            .Select(c => new ClienteListItemDto(c.Id, c.BusinessUnitId, c.RazaoSocial, c.NomeFantasia, c.Cnpj, c.Endereco, c.Numero, c.Complemento,
                c.Bairro, c.Cidade, c.Uf, c.Cep, c.CodigoTerceiros, c.Status, c.Origem, c.CreatedAt, c.UpdatedAt))
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    /// <summary>
    /// Busca única (CLI-03): cada palavra precisa aparecer na Razão Social, no Nome Fantasia, no Código de Terceiros, na Cidade ou no CNPJ (com ou sem
    /// máscara). No SQL Server, <c>LIKE</c> com a collation <c>Latin1_General_100_CI_AI</c> (sem acento e sem caixa); sem banco relacional (InMemory dos
    /// testes), a mesma comparação pela chave sem acento e sem caixa.
    /// </summary>
    private async Task<IQueryable<Cliente>> BuscaAsync(IQueryable<Cliente> query, IReadOnlyList<ClienteBuscaPalavra> palavras,
        CancellationToken cancellationToken)
    {
        if (context.Database.IsRelational())
        {
            foreach (var palavra in palavras)
            {
                var pattern = $"%{EscapeLike(palavra.Texto)}%";
                if (palavra.Cnpj is { } cnpj)
                {
                    var cnpjPattern = $"%{EscapeLike(cnpj)}%";
                    query = query.Where(c => EF.Functions.Like(c.RazaoSocial, pattern)
                                             || (c.NomeFantasia != null && EF.Functions.Like(c.NomeFantasia, pattern))
                                             || (c.CodigoTerceiros != null && EF.Functions.Like(c.CodigoTerceiros, pattern))
                                             || (c.Cidade != null && EF.Functions.Like(c.Cidade, pattern))
                                             || EF.Functions.Like(c.Cnpj, cnpjPattern));
                }
                else
                {
                    query = query.Where(c => EF.Functions.Like(c.RazaoSocial, pattern)
                                             || (c.NomeFantasia != null && EF.Functions.Like(c.NomeFantasia, pattern))
                                             || (c.CodigoTerceiros != null && EF.Functions.Like(c.CodigoTerceiros, pattern))
                                             || (c.Cidade != null && EF.Functions.Like(c.Cidade, pattern)));
                }
            }
            return query;
        }

        var rows = await query.Select(c => new { c.Id, c.RazaoSocial, c.NomeFantasia, c.CodigoTerceiros, c.Cidade, c.Cnpj }).ToListAsync(cancellationToken);
        var ids = rows.Where(r => palavras.All(p =>
            {
                var chave = Cliente.ChaveTexto(p.Texto);
                return Cliente.ChaveTexto(r.RazaoSocial).Contains(chave, StringComparison.Ordinal)
                       || Cliente.ChaveTexto(r.NomeFantasia).Contains(chave, StringComparison.Ordinal)
                       || Cliente.ChaveTexto(r.CodigoTerceiros).Contains(chave, StringComparison.Ordinal)
                       || Cliente.ChaveTexto(r.Cidade).Contains(chave, StringComparison.Ordinal)
                       || (p.Cnpj is not null && r.Cnpj.Contains(p.Cnpj, StringComparison.Ordinal));
            }))
            .Select(r => r.Id).ToList();
        return query.Where(c => ids.Contains(c.Id));
    }

    /// <summary>Os curingas do <c>LIKE</c> do SQL Server digitados na busca valem como texto.</summary>
    private static string EscapeLike(string value) => value.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");

    public Task<Cliente?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        context.Clientes.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<ClienteCodigoOwner?> FindCodigoTerceirosOwnerAsync(IReadOnlyCollection<string> codigos, int? exceptId,
        CancellationToken cancellationToken = default)
    {
        var lista = codigos.ToList();
        return context.Clientes.IgnoreQueryFilters(SoftDelete).AsNoTracking()
            .Where(c => c.CodigoTerceiros != null && lista.Contains(c.CodigoTerceiros) && (exceptId == null || c.Id != exceptId))
            .OrderBy(c => c.Id)
            .Select(c => new ClienteCodigoOwner(c.Id, c.RazaoSocial, c.NomeFantasia))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ClienteEnderecoRow>> ListEnderecosDoCnpjAsync(string cnpj, int? exceptId, CancellationToken cancellationToken = default) =>
        await context.Clientes.IgnoreQueryFilters(SoftDelete).AsNoTracking()
            .Where(c => c.Cnpj == cnpj && c.Numero != null && (exceptId == null || c.Id != exceptId))
            .Select(c => new ClienteEnderecoRow(c.Id, c.Endereco, c.Numero, c.Complemento, c.Cep))
            .ToListAsync(cancellationToken);

    public Task<bool> HasVinculoAsync(int clienteId, CancellationToken cancellationToken = default) =>
        context.VinculosClientes.AnyAsync(v => v.ClienteId == clienteId, cancellationToken);

    public Task<bool> HasCicloAsync(int clienteId, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.IgnoreQueryFilters(SoftDelete).AnyAsync(c => c.ClienteId == clienteId, cancellationToken);

    public async Task<IReadOnlyList<ClienteVinculoDto>> ListVinculosAsync(int clienteId, IReadOnlyCollection<int>? restrictToProjetoIds,
        CancellationToken cancellationToken = default)
    {
        var query = from v in context.VinculosClientes.AsNoTracking()
                    join p in context.Projetos.IgnoreQueryFilters(SoftDelete) on v.ProjetoId equals p.Id
                    join ct in context.Contratos.IgnoreQueryFilters(SoftDelete) on v.ContratoId equals (int?)ct.Id into contratos
                    from ct in contratos.DefaultIfEmpty()
                    where v.ClienteId == clienteId
                    select new { v, p.CodigoProjeto, p.NomeProjeto, NumeroContrato = ct == null ? null : ct.NumeroContrato };
        if (restrictToProjetoIds is not null) query = query.Where(x => restrictToProjetoIds.Contains(x.v.ProjetoId));
        var rows = await query.OrderBy(x => x.v.VigenciaInicial).ThenBy(x => x.v.CreatedAt).ThenBy(x => x.v.Id).ToListAsync(cancellationToken);
        return rows.Select(x => new ClienteVinculoDto(x.v.Id, x.v.ProjetoId, x.CodigoProjeto, x.NomeProjeto, x.v.ContratoId, x.NumeroContrato,
                VinculoDatas.Texto(x.v.VigenciaInicial), VinculoDatas.Texto(x.v.VigenciaFinal), x.v.Status, x.v.EncerradoAntesDoInicio))
            .ToList();
    }

    public async Task<(int Total, IReadOnlyList<ClienteCicloDto> Items)> ListCiclosAsync(int clienteId, IReadOnlyCollection<int>? restrictToProjetoIds,
        int limit, CancellationToken cancellationToken = default)
    {
        var query = context.BaseInstaladaCiclos.AsNoTracking().Where(c => c.ClienteId == clienteId);
        if (restrictToProjetoIds is not null) query = query.Where(c => c.ProjetoId != null && restrictToProjetoIds.Contains(c.ProjetoId.Value));
        var total = await query.CountAsync(cancellationToken);
        var items = await (from c in query
                           join a in context.Ativos.IgnoreQueryFilters(SoftDelete) on c.AtivoId equals a.Id into ativos
                           from a in ativos.DefaultIfEmpty()
                           join p in context.Projetos.IgnoreQueryFilters(SoftDelete) on c.ProjetoId equals (int?)p.Id into projetos
                           from p in projetos.DefaultIfEmpty()
                           orderby c.Id descending
                           select new ClienteCicloDto(c.Id, c.CicloCodigo, c.AtivoId, a == null ? null : a.NumeroSerie, a == null ? null : a.Descricao,
                               c.Status, c.ProjetoId, p == null ? null : p.CodigoProjeto))
            .Take(limit)
            .ToListAsync(cancellationToken);
        return (total, items);
    }

    public Task<ContratoRef?> FindContratoAsync(int contratoId, CancellationToken cancellationToken = default) =>
        context.Contratos.Where(c => c.Id == contratoId).Select(c => new ContratoRef(c.Id, c.ProjetoId, c.Status)).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<LookupItemDto<ClienteLookupMeta>>> LookupAsync(string? search, int limit,
        CancellationToken cancellationToken = default)
    {
        var query = context.Clientes.AsNoTracking().Where(c => c.Status == ClienteStatus.Ativo);
        if (search is not null)
        {
            var pattern = $"%{search}%";
            query = query.Where(c => EF.Functions.Like(c.RazaoSocial, pattern)
                                     || (c.NomeFantasia != null && EF.Functions.Like(c.NomeFantasia, pattern))
                                     || EF.Functions.Like(c.Cnpj, pattern)
                                     || (c.CodigoTerceiros != null && EF.Functions.Like(c.CodigoTerceiros, pattern)));
        }
        return await query.OrderBy(c => c.RazaoSocial).Take(limit)
            .Select(c => new LookupItemDto<ClienteLookupMeta>(c.Id, c.RazaoSocial, new ClienteLookupMeta(c.NomeFantasia, c.Cnpj, c.CodigoTerceiros)))
            .ToListAsync(cancellationToken);
    }

    public void Add(Cliente cliente) => context.Clientes.Add(cliente);

    public void AddAuditLog(AuditLog log) => context.AuditLogs.Add(log);
}
