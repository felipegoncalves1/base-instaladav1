using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Vínculo de Cliente (bloco B07 — CLI-04, CLI-05 e CLI-06). A empresa vem do filtro global; as junções com clientes, projetos e contratos ignoram a
/// exclusão lógica do lado juntado (o vínculo continua mostrando o registro mesmo excluído), mas não a empresa. A busca do cliente usa <c>LIKE</c>
/// com a collation <c>_CI_AI</c> no SQL Server e a chave sem acento/caixa no InMemory dos testes (como a lista de Clientes, CLI-03).
/// </summary>
public sealed class VinculoClienteRepository(BaseInstaladaDbContext context) : IVinculoClienteRepository
{
    private static readonly string[] SoftDelete = [TechubDbContext.SoftDeleteFilter];

    private IQueryable<VinculoClienteRow> Rows() =>
        from v in context.VinculosClientes.AsNoTracking()
        join c in context.Clientes.IgnoreQueryFilters(SoftDelete) on v.ClienteId equals c.Id
        join p in context.Projetos.IgnoreQueryFilters(SoftDelete) on v.ProjetoId equals p.Id
        join ct in context.Contratos.IgnoreQueryFilters(SoftDelete) on v.ContratoId equals (int?)ct.Id into contratos
        from ct in contratos.DefaultIfEmpty()
        select new VinculoClienteRow
        {
            Id = v.Id,
            BusinessUnitId = v.BusinessUnitId,
            ClienteId = v.ClienteId,
            ClienteRazaoSocial = c.RazaoSocial,
            ClienteNomeFantasia = c.NomeFantasia,
            ClienteCodigoTerceiros = c.CodigoTerceiros,
            ClienteEndereco = c.Endereco,
            ClienteNumero = c.Numero,
            ClienteComplemento = c.Complemento,
            ClienteBairro = c.Bairro,
            ClienteCidade = c.Cidade,
            ClienteUf = c.Uf,
            ClienteStatus = c.Status,
            ProjetoId = v.ProjetoId,
            CodigoProjeto = p.CodigoProjeto,
            NomeProjeto = p.NomeProjeto,
            ProjetoStatus = p.Status,
            ContratoId = v.ContratoId,
            NumeroContrato = ct == null ? null : ct.NumeroContrato,
            VigenciaInicial = v.VigenciaInicial,
            VigenciaFinal = v.VigenciaFinal,
            Status = v.Status,
            EncerradoAntesDoInicio = v.EncerradoAntesDoInicio,
            Justificativa = v.Justificativa,
            CreatedAt = v.CreatedAt,
            UpdatedAt = v.UpdatedAt,
            Version = v.Version,
        };

    public async Task<(IReadOnlyList<VinculoClienteRow> Items, int Total)> ListAsync(VinculoClienteListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var query = Rows();
        if (filter.RestrictToProjetoIds is { } permitidos) query = query.Where(r => permitidos.Contains(r.ProjetoId));
        if (filter.ClienteId is { } clienteId) query = query.Where(r => r.ClienteId == clienteId);
        if (filter.ProjetoId is { } projetoId) query = query.Where(r => r.ProjetoId == projetoId);
        if (filter.ContratoId is { } contratoId) query = query.Where(r => r.ContratoId == contratoId);
        if (filter.Status is { } status) query = query.Where(r => r.Status == status);
        // Vigência que cruza o período: começa até o fim do período e termina (ou é indeterminada) depois do início dele.
        if (filter.PeriodoFim is { } fim) query = query.Where(r => r.VigenciaInicial <= fim);
        if (filter.PeriodoInicio is { } inicio) query = query.Where(r => r.VigenciaFinal == null || r.VigenciaFinal >= inicio);
        if (filter.Palavras.Count > 0)
        {
            var clientes = await ClientesDaBuscaAsync(filter.Palavras, somenteAtivos: false, cancellationToken);
            query = query.Where(r => clientes.Contains(r.ClienteId));
        }
        foreach (var palavra in filter.Busca) query = await BuscaUnicaAsync(query, palavra, cancellationToken);

        var total = await query.CountAsync(cancellationToken);
        IOrderedQueryable<VinculoClienteRow> ordered = (filter.Sort, filter.Descending) switch
        {
            ("vigencia_final", false) => query.OrderBy(r => r.VigenciaFinal),
            ("vigencia_final", true) => query.OrderByDescending(r => r.VigenciaFinal),
            ("status", false) => query.OrderBy(r => r.Status),
            ("status", true) => query.OrderByDescending(r => r.Status),
            ("cliente", false) => query.OrderBy(r => r.ClienteRazaoSocial),
            ("cliente", true) => query.OrderByDescending(r => r.ClienteRazaoSocial),
            ("projeto", false) => query.OrderBy(r => r.CodigoProjeto),
            ("projeto", true) => query.OrderByDescending(r => r.CodigoProjeto),
            ("contrato", false) => query.OrderBy(r => r.NumeroContrato),
            ("contrato", true) => query.OrderByDescending(r => r.NumeroContrato),
            ("created_at", false) => query.OrderBy(r => r.CreatedAt),
            ("created_at", true) => query.OrderByDescending(r => r.CreatedAt),
            (_, true) => query.OrderByDescending(r => r.VigenciaInicial),
            _ => query.OrderBy(r => r.VigenciaInicial),
        };
        var items = await ordered.ThenBy(r => r.Id).Skip(filter.Offset).Take(filter.Limit).ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<VinculoClienteRow?> GetRowAsync(int id, CancellationToken cancellationToken = default) =>
        Rows().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<VinculoCliente?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        context.VinculosClientes.FirstOrDefaultAsync(v => v.Id == id, cancellationToken);

    public async Task<IReadOnlyList<VinculoCliente>> ListDaLojaAsync(int clienteId, int? projetoId, bool somenteAtivos,
        CancellationToken cancellationToken = default)
    {
        var query = context.VinculosClientes.Where(v => v.ClienteId == clienteId);
        if (projetoId is { } projeto) query = query.Where(v => v.ProjetoId == projeto);
        if (somenteAtivos) query = query.Where(v => v.Status == VinculoClienteStatus.Ativo);
        return await query.OrderBy(v => v.VigenciaInicial).ThenBy(v => v.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<VinculoCliente>> ListAtivosDoProjetoAsync(int projetoId, CancellationToken cancellationToken = default) =>
        await context.VinculosClientes.Where(v => v.ProjetoId == projetoId && v.Status == VinculoClienteStatus.Ativo)
            .OrderBy(v => v.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<VinculoCliente>> ListAtivosDoContratoAsync(int contratoId, CancellationToken cancellationToken = default) =>
        await context.VinculosClientes.Where(v => v.ContratoId == contratoId && v.Status == VinculoClienteStatus.Ativo)
            .OrderBy(v => v.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CicloDaLojaRow>> ListCiclosNaoEncerradosAsync(int clienteId, int? projetoId,
        CancellationToken cancellationToken = default)
    {
        var query = context.BaseInstaladaCiclos.AsNoTracking()
            .Where(c => c.ClienteId == clienteId && c.Status != CicloStatus.Encerrado && c.Status != CicloStatus.Cancelado);
        if (projetoId is { } projeto) query = query.Where(c => c.ProjetoId == projeto);
        return await query.OrderBy(c => c.CicloCodigo).ThenBy(c => c.Id)
            .Select(c => new CicloDaLojaRow(c.Id, c.CicloCodigo, c.ProjetoId, c.ContratoId, c.Status))
            .ToListAsync(cancellationToken);
    }

    public Task<VinculoClienteClienteRef?> FindClienteAsync(int clienteId, CancellationToken cancellationToken = default) =>
        context.Clientes.AsNoTracking().Where(c => c.Id == clienteId)
            .Select(c => new VinculoClienteClienteRef(c.Id, c.RazaoSocial, c.NomeFantasia, c.Status))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<VinculoClienteProjetoRef?> FindProjetoAsync(int projetoId, CancellationToken cancellationToken = default) =>
        context.Projetos.AsNoTracking().Where(p => p.Id == projetoId)
            .Select(p => new VinculoClienteProjetoRef(p.Id, p.CodigoProjeto, p.Status))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<VinculoClienteContratoRef?> FindContratoAsync(int contratoId, CancellationToken cancellationToken = default) =>
        context.Contratos.AsNoTracking().Where(c => c.Id == contratoId)
            .Select(c => new VinculoClienteContratoRef(c.Id, c.ProjetoId, c.NumeroContrato, c.Tipo, c.Status)
            {
                // Bloco B11 (ABI-13): o número do Contrato de origem do Aditivo, para a mensagem da recusa.
                NumeroContratoPai = context.Contratos.IgnoreQueryFilters().Where(p => p.Id == c.ContratoPaiId).Select(p => p.NumeroContrato).FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<VinculoClienteOpcaoClienteDto>> ListOpcoesClientesAsync(IReadOnlyList<VinculoClienteBuscaPalavra> palavras,
        bool somenteAtivos, int? id, int limit, CancellationToken cancellationToken = default)
    {
        var query = context.Clientes.AsNoTracking();
        if (somenteAtivos) query = query.Where(c => c.Status == ClienteStatus.Ativo);
        if (id is { } clienteId) query = query.Where(c => c.Id == clienteId);
        if (palavras.Count > 0)
        {
            var ids = await ClientesDaBuscaAsync(palavras, somenteAtivos, cancellationToken);
            query = query.Where(c => ids.Contains(c.Id));
        }
        var rows = await query.OrderBy(c => c.RazaoSocial).ThenBy(c => c.Id).Take(limit)
            .Select(c => new { c.Id, c.RazaoSocial, c.NomeFantasia, c.Cnpj, c.CodigoTerceiros, c.Endereco, c.Numero, c.Complemento, c.Bairro, c.Cidade,
                c.Uf, c.Status })
            .ToListAsync(cancellationToken);
        return rows.Select(c =>
            {
                var endereco = LojaEndereco.Formatar(c.Endereco, c.Numero, c.Complemento, c.Bairro, c.Cidade, c.Uf);
                var nome = string.IsNullOrWhiteSpace(c.NomeFantasia) ? c.RazaoSocial : $"{c.RazaoSocial} ({c.NomeFantasia})";
                return new VinculoClienteOpcaoClienteDto(c.Id, $"{nome} — {endereco}", c.RazaoSocial, c.NomeFantasia, c.Cnpj, c.CodigoTerceiros, endereco,
                    c.Status);
            })
            .ToList();
    }

    public async Task<IReadOnlyList<VinculoClienteOpcaoProjetoDto>> ListOpcoesProjetosAsync(string? search, IReadOnlyCollection<int>? restrictToProjetoIds,
        int limit, bool todos = false, CancellationToken cancellationToken = default)
    {
        var query = context.Projetos.AsNoTracking();
        if (!todos) query = query.Where(p => p.Status == ProjetoStatus.Ativo);
        if (restrictToProjetoIds is not null) query = query.Where(p => restrictToProjetoIds.Contains(p.Id));
        if (search is not null)
        {
            var pattern = $"%{EscapeLike(search)}%";
            query = context.Database.IsRelational()
                ? query.Where(p => EF.Functions.Like(p.CodigoProjeto, pattern) || EF.Functions.Like(p.NomeProjeto, pattern))
                : query.Where(p => p.CodigoProjeto.ToUpper().Contains(search.ToUpper()) || p.NomeProjeto.ToUpper().Contains(search.ToUpper()));
        }
        return await query.OrderBy(p => p.CodigoProjeto).ThenBy(p => p.Id).Take(limit)
            .Select(p => new VinculoClienteOpcaoProjetoDto(p.Id, p.CodigoProjeto + " — " + p.NomeProjeto, p.CodigoProjeto, p.NomeProjeto))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<VinculoClienteOpcaoContratoDto>> ListOpcoesContratosAsync(int projetoId, bool todos = false,
        CancellationToken cancellationToken = default) =>
        await context.Contratos.AsNoTracking()
            .Where(c => c.ProjetoId == projetoId && c.Tipo == ContratoTipo.Contrato && (todos || c.Status == ContratoStatus.Ativo))
            .OrderBy(c => c.NumeroContrato).ThenBy(c => c.Id)
            .Select(c => new VinculoClienteOpcaoContratoDto(c.Id, c.NumeroContrato, c.NumeroContrato))
            .ToListAsync(cancellationToken);

    public async Task<VinculoClienteCobertura> CoberturaAsync(int clienteId, int businessUnitId, CancellationToken cancellationToken = default)
    {
        var cobertura = await context.VinculosClientesCobertura.FirstOrDefaultAsync(c => c.ClienteId == clienteId, cancellationToken);
        if (cobertura is not null) return cobertura;
        cobertura = new VinculoClienteCobertura { ClienteId = clienteId, BusinessUnitId = businessUnitId };
        context.VinculosClientesCobertura.Add(cobertura);
        return cobertura;
    }

    public Task TocarCoberturaAsync(VinculoClienteCobertura cobertura, CancellationToken cancellationToken = default)
    {
        // A linha nova vai como inclusão (a corrida com outra inclusão da mesma loja esbarra na chave); a existente, como alteração: o interceptor de
        // versão grava a versão lida + 1, conferindo a lida (token de concorrência).
        var entry = context.Entry(cobertura);
        if (entry.State != EntityState.Added) entry.Property(c => c.UpdatedAt).IsModified = true;
        return Task.CompletedTask;
    }

    public void DescartarRastreados() => context.ChangeTracker.Clear();

    public void Add(VinculoCliente vinculo) => context.VinculosClientes.Add(vinculo);

    public void AddAuditLog(AuditLog log) => context.AuditLogs.Add(log);

    public void AddEvent(DomainEvent domainEvent) => context.DomainEvents.Add(domainEvent);

    /// <summary>
    /// Ids dos clientes da busca (todas as palavras em Razão Social, Nome Fantasia, Código de Terceiros, logradouro, cidade ou CNPJ — com ou sem
    /// máscara). No SQL Server, uma subconsulta com <c>LIKE</c> pela collation; sem banco relacional (InMemory dos testes), os ids calculados em memória
    /// pela chave sem acento/caixa.
    /// </summary>
    private async Task<IQueryable<int>> ClientesDaBuscaAsync(IReadOnlyList<VinculoClienteBuscaPalavra> palavras, bool somenteAtivos,
        CancellationToken cancellationToken)
    {
        var query = context.Clientes.IgnoreQueryFilters(SoftDelete).AsNoTracking();
        if (somenteAtivos) query = query.Where(c => c.Status == ClienteStatus.Ativo);
        if (context.Database.IsRelational())
        {
            foreach (var palavra in palavras)
            {
                var pattern = $"%{EscapeLike(palavra.Texto)}%";
                var cnpjPattern = palavra.Cnpj is { } cnpj ? $"%{EscapeLike(cnpj)}%" : null;
                query = query.Where(c => EF.Functions.Like(c.RazaoSocial, pattern)
                                         || (c.NomeFantasia != null && EF.Functions.Like(c.NomeFantasia, pattern))
                                         || (c.CodigoTerceiros != null && EF.Functions.Like(c.CodigoTerceiros, pattern))
                                         || EF.Functions.Like(c.Endereco, pattern)
                                         || (c.Cidade != null && EF.Functions.Like(c.Cidade, pattern))
                                         || (cnpjPattern != null && EF.Functions.Like(c.Cnpj, cnpjPattern)));
            }
            return query.Select(c => c.Id);
        }

        var rows = await query.Select(c => new { c.Id, c.RazaoSocial, c.NomeFantasia, c.CodigoTerceiros, c.Endereco, c.Cidade, c.Cnpj })
            .ToListAsync(cancellationToken);
        var ids = rows.Where(r => palavras.All(p =>
            {
                var chave = Cliente.ChaveTexto(p.Texto);
                return Cliente.ChaveTexto(r.RazaoSocial).Contains(chave, StringComparison.Ordinal)
                       || Cliente.ChaveTexto(r.NomeFantasia).Contains(chave, StringComparison.Ordinal)
                       || Cliente.ChaveTexto(r.CodigoTerceiros).Contains(chave, StringComparison.Ordinal)
                       || Cliente.ChaveTexto(r.Endereco).Contains(chave, StringComparison.Ordinal)
                       || Cliente.ChaveTexto(r.Cidade).Contains(chave, StringComparison.Ordinal)
                       || (p.Cnpj is not null && r.Cnpj.Contains(p.Cnpj, StringComparison.Ordinal));
            }))
            .Select(r => r.Id)
            .ToList();
        return context.Clientes.IgnoreQueryFilters(SoftDelete).Where(c => ids.Contains(c.Id)).Select(c => c.Id);
    }

    /// <summary>
    /// Uma palavra da busca única (<c>busca</c>): o vínculo casa pelo cliente (os mesmos campos do filtro <c>cliente</c>), pelo Projeto (código ou nome)
    /// ou pelo Contrato (número). No SQL Server, <c>LIKE</c> pela collation; sem banco relacional (InMemory dos testes), os ids calculados em memória
    /// pela chave sem acento/caixa.
    /// </summary>
    private async Task<IQueryable<VinculoClienteRow>> BuscaUnicaAsync(IQueryable<VinculoClienteRow> query, VinculoClienteBuscaPalavra palavra,
        CancellationToken cancellationToken)
    {
        var clientes = await ClientesDaBuscaAsync([palavra], somenteAtivos: false, cancellationToken);
        if (context.Database.IsRelational())
        {
            var pattern = $"%{EscapeLike(palavra.Texto)}%";
            return query.Where(r => clientes.Contains(r.ClienteId)
                                    || EF.Functions.Like(r.CodigoProjeto, pattern)
                                    || EF.Functions.Like(r.NomeProjeto, pattern)
                                    || (r.NumeroContrato != null && EF.Functions.Like(r.NumeroContrato, pattern)));
        }

        var chave = Cliente.ChaveTexto(palavra.Texto);
        var projetos = (await context.Projetos.IgnoreQueryFilters(SoftDelete).AsNoTracking()
                .Select(p => new { p.Id, p.CodigoProjeto, p.NomeProjeto }).ToListAsync(cancellationToken))
            .Where(p => Cliente.ChaveTexto(p.CodigoProjeto).Contains(chave, StringComparison.Ordinal)
                        || Cliente.ChaveTexto(p.NomeProjeto).Contains(chave, StringComparison.Ordinal))
            .Select(p => p.Id).ToList();
        var contratos = (await context.Contratos.IgnoreQueryFilters(SoftDelete).AsNoTracking()
                .Select(c => new { c.Id, c.NumeroContrato }).ToListAsync(cancellationToken))
            .Where(c => Cliente.ChaveTexto(c.NumeroContrato).Contains(chave, StringComparison.Ordinal))
            .Select(c => c.Id).ToList();
        return query.Where(r => clientes.Contains(r.ClienteId) || projetos.Contains(r.ProjetoId)
                                || (r.ContratoId != null && contratos.Contains(r.ContratoId.Value)));
    }

    /// <summary>Os curingas do <c>LIKE</c> do SQL Server digitados na busca valem como texto.</summary>
    private static string EscapeLike(string value) => value.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
}
