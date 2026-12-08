using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Contratos;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Contratos (consultas do ContratosService e do LookupController do Node). BU e exclusão lógica vêm dos filtros globais;
/// na junção com projetos o Node não filtrava <c>deleted_at</c> do projeto — aqui também não.
/// </summary>
public sealed class ContratoRepository(BaseInstaladaDbContext context) : IContratoRepository
{
    private static readonly string[] SoftDelete = [TechubDbContext.SoftDeleteFilter];

    /// <summary>Linha intermediária (inicializador de membros, para o EF compor filtros e ordenação).</summary>
    private sealed class ContratoRow
    {
        public Contrato C { get; init; } = null!;
        public string? ProjetoCodigo { get; init; }
        public string? ProjetoNome { get; init; }
        /// <summary>Bloco B11 (ABI-13): o número do Contrato pai (o Cancelado também, para o Aditivo mostrar o pai que tem).</summary>
        public string? NumeroContratoPai { get; init; }
    }

    /// <summary>contratos ⋈ projetos (junção interna, como no Node; o projeto pode estar excluído).</summary>
    /// <remarks><c>IgnoreQueryFilters</c> vale para a consulta inteira no EF Core: o <c>deleted_at</c> do contrato é conferido à mão.</remarks>
    private IQueryable<ContratoRow> ComProjeto() =>
        from c in context.Contratos.AsNoTracking()
        where c.DeletedAt == null
        join p in context.Projetos.IgnoreQueryFilters(SoftDelete) on c.ProjetoId equals p.Id
        join pai in context.Contratos.IgnoreQueryFilters(SoftDelete) on c.ContratoPaiId equals (int?)pai.Id into pais
        from pai in pais.DefaultIfEmpty()
        select new ContratoRow { C = c, ProjetoCodigo = p.CodigoProjeto, ProjetoNome = p.NomeProjeto, NumeroContratoPai = pai == null ? null : pai.NumeroContrato };

    public async Task<(IReadOnlyList<ContratoListItemDto> Items, int Total)> ListAsync(ContratoListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var query = ComProjeto();
        if (filter.RestrictToProjetoIds is { } allowed) query = query.Where(r => allowed.Contains(r.C.ProjetoId));
        if (filter.Status is { } status) query = query.Where(r => r.C.Status == status);
        if (filter.Tipo is { } tipo) query = query.Where(r => r.C.Tipo == tipo);
        if (filter.ProjetoId is { } projetoId) query = query.Where(r => r.C.ProjetoId == projetoId);
        if (filter.NumeroContrato is { } numero)
        {
            var pattern = $"%{numero}%";
            query = query.Where(r => EF.Functions.Like(r.C.NumeroContrato, pattern));
        }
        if (filter.DataInicio is { } inicio) query = query.Where(r => r.C.DataInicio >= inicio);
        if (filter.DataFim is { } fim) query = query.Where(r => r.C.DataFim <= fim);
        if (filter.SemContratoPai) query = query.Where(r => r.C.Tipo == ContratoTipo.Aditivo && r.C.ContratoPaiId == null);
        if (filter.Search is { } search)
        {
            // Busca única: número, descrição, Projeto (código e nome) e o número do Contrato pai do Aditivo.
            var pattern = $"%{search}%";
            query = query.Where(r => EF.Functions.Like(r.C.NumeroContrato, pattern)
                                     || (r.C.Descricao != null && EF.Functions.Like(r.C.Descricao, pattern))
                                     || (r.ProjetoNome != null && EF.Functions.Like(r.ProjetoNome, pattern))
                                     || (r.ProjetoCodigo != null && EF.Functions.Like(r.ProjetoCodigo, pattern))
                                     || (r.NumeroContratoPai != null && EF.Functions.Like(r.NumeroContratoPai, pattern)));
        }

        var total = await query.CountAsync(cancellationToken);
        var ordered = filter.Sort switch
        {
            "tipo" => query.OrderBy(r => r.C.Tipo),
            "status" => query.OrderBy(r => r.C.Status),
            "data_inicio" => query.OrderBy(r => r.C.DataInicio),
            "data_fim" => query.OrderBy(r => r.C.DataFim),
            "created_at" => query.OrderBy(r => r.C.CreatedAt),
            "projeto_id" => query.OrderBy(r => r.C.ProjetoId),
            _ => query.OrderBy(r => r.C.NumeroContrato),
        };
        var items = await ordered.ThenBy(r => r.C.Id).Skip(filter.Offset).Take(filter.Limit)
            .Select(r => new ContratoListItemDto(r.C.Id, r.C.BusinessUnitId, r.C.ProjetoId, r.C.NumeroContrato, r.C.Tipo, r.C.Descricao,
                r.C.DataInicio, r.C.DataFim, r.C.Status, r.C.CreatedAt, r.C.UpdatedAt, r.ProjetoCodigo, r.ProjetoNome)
            {
                ContratoPaiId = r.C.ContratoPaiId,
                NumeroContratoPai = r.NumeroContratoPai,
                Aviso = r.C.Tipo == ContratoTipo.Aditivo && r.C.ContratoPaiId == null ? ContratoMessages.AvisoContratoPai : null,
            })
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<ContratoDetailDto?> GetDetailAsync(int id, CancellationToken cancellationToken = default) =>
        ComProjeto().Where(r => r.C.Id == id)
            .Select(r => new ContratoDetailDto(r.C.Id, r.C.BusinessUnitId, r.C.ProjetoId, r.C.NumeroContrato, r.C.Tipo, r.C.Descricao,
                r.C.DataInicio, r.C.DataFim, r.C.Status, r.C.CreatedAt, r.C.UpdatedAt, r.ProjetoCodigo, r.ProjetoNome, r.C.Version)
            {
                ContratoPaiId = r.C.ContratoPaiId,
                NumeroContratoPai = r.NumeroContratoPai,
                Aviso = r.C.Tipo == ContratoTipo.Aditivo && r.C.ContratoPaiId == null ? ContratoMessages.AvisoContratoPai : null,
            })
            .FirstOrDefaultAsync(cancellationToken);

    public Task<Contrato?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        context.Contratos.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<ContratoProjetoRef?> FindProjetoAsync(int? projetoId, CancellationToken cancellationToken = default) =>
        projetoId is { } id
            ? await context.Projetos.Where(p => p.Id == id).Select(p => new ContratoProjetoRef(p.Id, p.Status, p.CodigoProjeto)).FirstOrDefaultAsync(cancellationToken)
            : null;

    /// <summary>
    /// Bloco B10 (ABI-12): único no Projeto sem diferença entre maiúsculas e minúsculas — no SQL Server a collation `_CI_AI` já compara assim (e o índice
    /// único `ux_contratos_bu_projeto_numero_active` fecha a corrida); o <c>ToUpper</c> iguala o InMemory dos testes.
    /// </summary>
    public Task<bool> ExistsNumeroAsync(int projetoId, string numero, int? exceptId, CancellationToken cancellationToken = default)
    {
        var chave = numero.ToUpperInvariant();
        return context.Contratos.AnyAsync(c => c.ProjetoId == projetoId && c.NumeroContrato.ToUpper() == chave && (exceptId == null || c.Id != exceptId),
            cancellationToken);
    }

    public Task<bool> HasActiveCicloAsync(int contratoId, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.AnyAsync(c => c.ContratoId == contratoId && c.Situacao == "ATIVO", cancellationToken);

    public async Task<IReadOnlyList<LookupItemDto<ContratoLookupMeta>>> LookupAsync(string? search, int limit, int? projetoId, int? clienteId,
        IReadOnlyCollection<int>? restrictToProjetoIds, CancellationToken cancellationToken = default, string? tipo = null, int? contratoPaiId = null)
    {
        // Junção externa com projetos, sem olhar deleted_at (o Node não filtra).
        var query = from c in context.Contratos.AsNoTracking()
                    where c.Status == ContratoStatus.Ativo && c.DeletedAt == null // IgnoreQueryFilters vale para a consulta toda
                    join p in context.Projetos.IgnoreQueryFilters(SoftDelete) on c.ProjetoId equals p.Id into ps
                    from p in ps.DefaultIfEmpty()
                    select new { c, CodigoProjeto = p == null ? null : p.CodigoProjeto, NomeProjeto = p == null ? null : p.NomeProjeto };
        if (projetoId is { } projeto) query = query.Where(r => r.c.ProjetoId == projeto);
        // Bloco B11 (ABI-13): o Contrato do ciclo só do tipo Contrato; o Aditivo do ciclo só os do Contrato escolhido.
        if (tipo is not null) query = query.Where(r => r.c.Tipo == tipo);
        if (contratoPaiId is { } pai) query = query.Where(r => r.c.ContratoPaiId == pai);
        if (restrictToProjetoIds is { } allowed)
        {
            var ids = allowed.ToList();
            query = query.Where(r => ids.Contains(r.c.ProjetoId));
        }
        // Subconsulta do Node em cliente_contratos (BU e deleted_at; não olha `ativo`).
        if (clienteId is { } cliente) query = query.Where(r => context.ClienteContratos.Any(cc => cc.ContratoId == r.c.Id && cc.ClienteId == cliente));
        if (search is not null)
        {
            var pattern = $"%{search}%";
            query = query.Where(r => EF.Functions.Like(r.c.NumeroContrato, pattern)
                                     || (r.CodigoProjeto != null && EF.Functions.Like(r.CodigoProjeto, pattern))
                                     || (r.NomeProjeto != null && EF.Functions.Like(r.NomeProjeto, pattern)));
        }
        var rows = await query.OrderBy(r => r.c.NumeroContrato).ThenBy(r => r.c.Id).Take(limit).ToListAsync(cancellationToken);
        return rows.Select(r => new LookupItemDto<ContratoLookupMeta>(r.c.Id, $"{r.c.NumeroContrato} ({r.c.Tipo})",
            new ContratoLookupMeta(r.c.Tipo, r.CodigoProjeto, r.NomeProjeto) { ContratoPaiId = r.c.ContratoPaiId })).ToList();
    }

    public Task<ContratoPaiRef?> FindContratoPaiAsync(int id, CancellationToken cancellationToken = default) =>
        context.Contratos.Where(c => c.Id == id)
            .Select(c => new ContratoPaiRef(c.Id, c.ProjetoId, c.Tipo, c.Status, c.NumeroContrato)).FirstOrDefaultAsync(cancellationToken);

    public async Task<ContratoLigacoes> ListLigacoesAsync(int contratoId, CancellationToken cancellationToken = default)
    {
        var ciclos = await context.BaseInstaladaCiclos.IgnoreQueryFilters(SoftDelete).AsNoTracking()
            .Where(c => c.ContratoId == contratoId || c.AditivoId == contratoId)
            .OrderBy(c => c.CicloCodigo).Select(c => c.CicloCodigo).ToListAsync(cancellationToken);
        var vinculos = await context.VinculosClientes.AsNoTracking().CountAsync(v => v.ContratoId == contratoId, cancellationToken);
        var aditivos = await context.Contratos.AsNoTracking().Where(c => c.ContratoPaiId == contratoId)
            .OrderBy(c => c.NumeroContrato).Select(c => c.NumeroContrato).ToListAsync(cancellationToken);
        return new ContratoLigacoes(ciclos, vinculos, aditivos);
    }

    public async Task<IReadOnlyList<ContratoPaiOpcaoDto>> ListOpcoesContratoPaiAsync(int projetoId, int? excetoId, CancellationToken cancellationToken = default) =>
        await context.Contratos.AsNoTracking()
            .Where(c => c.ProjetoId == projetoId && c.Tipo == ContratoTipo.Contrato && c.Status != ContratoStatus.Cancelado && (excetoId == null || c.Id != excetoId))
            .OrderBy(c => c.NumeroContrato).ThenBy(c => c.Id)
            .Select(c => new ContratoPaiOpcaoDto(c.Id, c.NumeroContrato, c.Status, c.Descricao))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Domain.Ciclos.BaseInstaladaCiclo>> ListCiclosNoAditivoAsync(int aditivoId, CancellationToken cancellationToken = default) =>
        await context.BaseInstaladaCiclos.IgnoreQueryFilters(SoftDelete).Where(c => c.ContratoId == aditivoId).OrderBy(c => c.Id).ToListAsync(cancellationToken);

    public void Add(Contrato contrato) => context.Contratos.Add(contrato);
}
