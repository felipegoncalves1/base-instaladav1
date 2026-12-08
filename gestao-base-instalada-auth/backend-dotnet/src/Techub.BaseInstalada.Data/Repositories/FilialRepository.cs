using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Filiais;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Filiais;
using Techub.BaseInstalada.Domain.Configuracoes;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>Filiais da empresa ativa (bloco B02 — FIL-01). Empresa e exclusão lógica vêm dos filtros globais.</summary>
public sealed class FilialRepository(BaseInstaladaDbContext context) : IFilialRepository
{
    public async Task<(IReadOnlyList<FilialDto> Items, int Total)> ListAsync(FilialListFilter filter, CancellationToken cancellationToken = default)
    {
        var query = context.Filiais.AsNoTracking();
        if (filter.Status is { } status) query = query.Where(f => f.Status == status);
        if (filter.Cidade is { } cidade)
        {
            var pattern = $"%{cidade}%";
            query = query.Where(f => f.Cidade != null && EF.Functions.Like(f.Cidade, pattern));
        }
        if (filter.Estado is { } estado) query = query.Where(f => f.Estado == estado);
        if (filter.Search is { } search)
        {
            var pattern = $"%{search}%";
            // CNPJ gravado sem máscara: busca também com o texto normalizado (com ou sem máscara).
            var cnpjPattern = filter.CnpjSearch is { } cnpj ? $"%{cnpj}%" : null;
            query = query.Where(f => EF.Functions.Like(f.Codigo, pattern)
                                     || EF.Functions.Like(f.Nome, pattern)
                                     || (f.CodigoTerceiros != null && EF.Functions.Like(f.CodigoTerceiros, pattern))
                                     || (f.Cnpj != null && EF.Functions.Like(f.Cnpj, pattern))
                                     || (f.Cidade != null && EF.Functions.Like(f.Cidade, pattern))
                                     || (cnpjPattern != null && f.Cnpj != null && EF.Functions.Like(f.Cnpj, cnpjPattern)));
        }

        var total = await query.CountAsync(cancellationToken);
        var ordered = filter.Sort switch
        {
            "codigo" => query.OrderBy(f => f.Codigo),
            "cidade" => query.OrderBy(f => f.Cidade),
            "estado" => query.OrderBy(f => f.Estado),
            "status" => query.OrderBy(f => f.Status),
            "created_at" => query.OrderBy(f => f.CreatedAt),
            _ => query.OrderBy(f => f.Nome),
        };
        var rows = await ordered.ThenBy(f => f.Id).Skip(filter.Offset).Take(filter.Limit).ToListAsync(cancellationToken);
        return (rows.Select(FilialDto.From).ToList(), total);
    }

    public Task<Filial?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        context.Filiais.FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

    /// <summary>
    /// Sem diferenciar maiúsculas: <c>UPPER(codigo) = UPPER(@codigo)</c> — no SQL Server a collation <c>_CI_AI</c> já compara sem caixa e sem
    /// acento (como o índice único); o <c>ToUpper</c> deixa o mesmo resultado no InMemory dos testes.
    /// </summary>
    public Task<bool> ExistsCodigoAsync(string codigo, int? exceptId, CancellationToken cancellationToken = default)
    {
        var upper = codigo.ToUpperInvariant();
        return context.Filiais.AnyAsync(f => f.Codigo.ToUpper() == upper && (exceptId == null || f.Id != exceptId), cancellationToken);
    }

    public async Task<(int Total, IReadOnlyList<FilialUsoCicloRow> Items)> ListCiclosNaoEncerradosAsync(int filialId, int limit,
        CancellationToken cancellationToken = default)
    {
        var query = context.BaseInstaladaCiclos.AsNoTracking()
            .Where(c => (c.FilialSaidaId == filialId || c.NfDevolucaoFilialEntradaId == filialId)
                        && c.Status != CicloStatus.Encerrado && c.Status != CicloStatus.Cancelado);
        var total = await query.CountAsync(cancellationToken);
        if (total == 0) return (0, []);
        var items = await query.OrderBy(c => c.CicloCodigo).ThenBy(c => c.Id).Take(limit)
            .Select(c => new FilialUsoCicloRow(c.Id, c.CicloCodigo, c.Status, c.FilialSaidaId == filialId, c.NfDevolucaoFilialEntradaId == filialId))
            .ToListAsync(cancellationToken);
        return (total, items);
    }

    public async Task<IReadOnlyList<LookupItemDto<FilialLookupMeta>>> LookupAsync(string? search, int limit,
        CancellationToken cancellationToken = default)
    {
        var query = context.Filiais.AsNoTracking().Where(f => f.Status == FilialStatus.Ativo);
        if (search is not null)
        {
            var pattern = $"%{search}%";
            query = query.Where(f => EF.Functions.Like(f.Codigo, pattern)
                                     || EF.Functions.Like(f.Nome, pattern)
                                     || (f.CodigoTerceiros != null && EF.Functions.Like(f.CodigoTerceiros, pattern))
                                     || (f.Cnpj != null && EF.Functions.Like(f.Cnpj, pattern))
                                     || (f.Cidade != null && EF.Functions.Like(f.Cidade, pattern)));
        }
        var rows = await query.OrderBy(f => f.Codigo).ThenBy(f => f.Id).Take(limit)
            .Select(f => new { f.Id, f.Codigo, f.Nome, f.CodigoTerceiros, f.Cidade, f.Estado })
            .ToListAsync(cancellationToken);
        return rows.Select(f => new LookupItemDto<FilialLookupMeta>(f.Id, $"{f.Codigo} - {f.Nome}",
            new FilialLookupMeta(f.Codigo, f.Nome, f.CodigoTerceiros, f.Cidade, f.Estado))).ToList();
    }

    public void Add(Filial filial) => context.Filiais.Add(filial);

    public void AddAuditLog(AuditLog log) => context.AuditLogs.Add(log);
}

/// <summary>
/// Conversão das filiais atuais (FIL-01), de todas as empresas: leituras sem os filtros globais (empresa e exclusão lógica). A gravação é um
/// processo de sistema — o escopo da requisição (só do administrador global) passa a processo de sistema para cada filial gravar com a própria
/// empresa (a conferência de gravação por empresa recusaria filial de outra empresa).
/// </summary>
public sealed class FilialConversaoRepository(BaseInstaladaDbContext context, BusinessUnitContext businessUnit) : IFilialConversaoRepository
{
    public async Task<IReadOnlyList<FilialConversaoRow>> ListAsync(CancellationToken cancellationToken = default) =>
        await (from f in context.Filiais.IgnoreQueryFilters().AsNoTracking()
               join b in context.BusinessUnits.IgnoreQueryFilters() on f.BusinessUnitId equals b.Id into bs
               from b in bs.DefaultIfEmpty()
               orderby f.BusinessUnitId, f.Id
               select new FilialConversaoRow(f.Id, f.BusinessUnitId, b == null ? null : b.Code, f.Codigo, f.Nome, f.Status, f.DeletedAt != null,
                   context.BaseInstaladaCiclos.IgnoreQueryFilters().Any(c => c.FilialSaidaId == f.Id || c.NfDevolucaoFilialEntradaId == f.Id)))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Filial>> ListParaConverterAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        businessUnit.RunAsSystemProcess();
        if (ids.Count == 0) return [];
        var lista = ids.ToList();
        return await context.Filiais.IgnoreQueryFilters().Where(f => lista.Contains(f.Id)).OrderBy(f => f.Id).ToListAsync(cancellationToken);
    }

    public Task<string?> FindMarcaAsync(CancellationToken cancellationToken = default) =>
        context.SystemConfigs.Where(c => c.ConfigKey == FilialConversaoService.MarcaConfigKey).OrderBy(c => c.Id)
            .Select(c => c.ConfigValue).FirstOrDefaultAsync(cancellationToken);

    public void AddMarca(string value) =>
        context.SystemConfigs.Add(new SystemConfig { ConfigKey = FilialConversaoService.MarcaConfigKey, ConfigValue = value });

    public void AddAuditLog(AuditLog log) => context.AuditLogs.Add(log);
}
