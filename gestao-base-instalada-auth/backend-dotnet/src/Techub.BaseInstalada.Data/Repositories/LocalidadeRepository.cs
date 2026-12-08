using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Localidades;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Localidades;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Localidades (consultas do LocalidadesService do Node). BU e exclusão lógica vêm dos filtros globais; na junção com
/// clientes o Node não filtra <c>deleted_at</c> do cliente — aqui também não (e, como o <c>IgnoreQueryFilters</c> vale para a
/// consulta toda, a localidade e os vínculos conferem <c>deleted_at</c> à mão — ADR-017).
/// </summary>
public sealed class LocalidadeRepository(BaseInstaladaDbContext context) : ILocalidadeRepository
{
    private static readonly string[] SoftDelete = [TechubDbContext.SoftDeleteFilter];
    private static readonly string[] BusinessUnit = [TechubDbContext.BusinessUnitFilter];

    public async Task<(IReadOnlyList<LocalidadeListItemDto> Items, int Total)> ListAsync(LocalidadeListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var query = from l in context.Localidades.IgnoreQueryFilters(SoftDelete).AsNoTracking()
                    join c in context.Clientes on l.ClienteId equals c.Id
                    where l.DeletedAt == null
                    select new { l, ClienteNome = c.RazaoSocial, ClienteNomeFantasia = c.NomeFantasia, ClienteCodigoTerceiros = c.CodigoTerceiros };

        if (filter.RestrictToProjetoIds is { } projetoIds)
            query = query.Where(r => context.ClienteProjetos.Any(cp => cp.ClienteId == r.l.ClienteId && projetoIds.Contains(cp.ProjetoId)
                                                                       && cp.Ativo && cp.DeletedAt == null));
        if (filter.Status is { } status) query = query.Where(r => r.l.Status == status);
        if (filter.ClienteId is { } clienteId) query = query.Where(r => r.l.ClienteId == clienteId);
        if (filter.Cidade is { } cidade)
        {
            var pattern = $"%{cidade}%";
            query = query.Where(r => r.l.Cidade != null && EF.Functions.Like(r.l.Cidade, pattern));
        }
        if (filter.Estado is { } estado) query = query.Where(r => r.l.Estado == estado);
        if (filter.CodigoLocalidade is { } codigo)
        {
            var pattern = $"%{codigo}%";
            query = query.Where(r => r.l.CodigoLocalidade != null && EF.Functions.Like(r.l.CodigoLocalidade, pattern));
        }
        if (filter.Search is { } search)
        {
            // Busca única: nome, códigos (da localidade e de terceiros), cidade, bairro e o cliente (Razão Social, Nome Fantasia e Código de Terceiros).
            var pattern = $"%{search}%";
            query = query.Where(r => EF.Functions.Like(r.l.Nome, pattern)
                                     || (r.l.CodigoLocalidade != null && EF.Functions.Like(r.l.CodigoLocalidade, pattern))
                                     || (r.l.CodigoTerceiros != null && EF.Functions.Like(r.l.CodigoTerceiros, pattern))
                                     || (r.l.Cidade != null && EF.Functions.Like(r.l.Cidade, pattern))
                                     || (r.l.Bairro != null && EF.Functions.Like(r.l.Bairro, pattern))
                                     || EF.Functions.Like(r.ClienteNome, pattern)
                                     || (r.ClienteNomeFantasia != null && EF.Functions.Like(r.ClienteNomeFantasia, pattern))
                                     || (r.ClienteCodigoTerceiros != null && EF.Functions.Like(r.ClienteCodigoTerceiros, pattern)));
        }

        var total = await query.CountAsync(cancellationToken);
        var ordered = filter.Sort switch
        {
            "codigo_localidade" => query.OrderBy(r => r.l.CodigoLocalidade),
            "cidade" => query.OrderBy(r => r.l.Cidade),
            "estado" => query.OrderBy(r => r.l.Estado),
            "status" => query.OrderBy(r => r.l.Status),
            "created_at" => query.OrderBy(r => r.l.CreatedAt),
            "tipo_localidade" => query.OrderBy(r => r.l.TipoLocalidade),
            _ => query.OrderBy(r => r.l.Nome),
        };
        var items = await ordered.ThenBy(r => r.l.Id).Skip(filter.Offset).Take(filter.Limit)
            .Select(r => new LocalidadeListItemDto(r.l.Id, r.l.ClienteId, r.ClienteNome, r.l.CodigoLocalidade, r.l.Nome, r.l.TipoLocalidade,
                r.l.CnpjUnidade, r.l.Endereco, r.l.Numero, r.l.Complemento, r.l.Bairro, r.l.Cidade, r.l.Estado, r.l.Cep, r.l.ResponsavelNome,
                r.l.ResponsavelEmail, r.l.ResponsavelTelefone, r.l.Status, r.l.CreatedAt, r.l.UpdatedAt))
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<Localidade?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        context.Localidades.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public Task<string?> FindClienteNomeAsync(int clienteId, CancellationToken cancellationToken = default) =>
        context.Clientes.IgnoreQueryFilters(SoftDelete).AsNoTracking().Where(c => c.Id == clienteId)
            .Select(c => (string?)c.RazaoSocial).FirstOrDefaultAsync(cancellationToken);

    public Task<bool> ClienteExistsAsync(int clienteId, CancellationToken cancellationToken = default) =>
        context.Clientes.AnyAsync(c => c.Id == clienteId, cancellationToken);

    public Task<bool> ExistsCodigoAsync(int clienteId, string codigo, int? exceptId, CancellationToken cancellationToken = default) =>
        context.Localidades.AnyAsync(l => l.ClienteId == clienteId && l.CodigoLocalidade == codigo && (exceptId == null || l.Id != exceptId),
            cancellationToken);

    /// <summary>Sem filtro de BU (como o Node); a exclusão lógica do ciclo continua.</summary>
    public Task<bool> HasActiveCicloAsync(int localidadeId, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.IgnoreQueryFilters(BusinessUnit)
            .AnyAsync(c => c.LocalidadeId == localidadeId && c.Situacao == "ATIVO", cancellationToken);

    public async Task<IReadOnlyList<LookupItemDto<LocalidadeLookupMeta>>> LookupAsync(int clienteId, string? search,
        CancellationToken cancellationToken = default)
    {
        var query = context.Localidades.AsNoTracking().Where(l => l.ClienteId == clienteId && l.Status == LocalidadeStatus.Ativo);
        if (search is not null)
        {
            var pattern = $"%{search}%";
            query = query.Where(l => EF.Functions.Like(l.Nome, pattern)
                                     || (l.CodigoLocalidade != null && EF.Functions.Like(l.CodigoLocalidade, pattern))
                                     || (l.Cidade != null && EF.Functions.Like(l.Cidade, pattern)));
        }
        var rows = await query.OrderBy(l => l.Nome).ThenBy(l => l.Id).Take(100)
            .Select(l => new { l.Id, l.CodigoLocalidade, l.Nome, l.Cidade, l.Estado, l.TipoLocalidade })
            .ToListAsync(cancellationToken);
        return rows.Select(l => new LookupItemDto<LocalidadeLookupMeta>(l.Id,
            l.CodigoLocalidade is { Length: > 0 } codigo ? $"{codigo} — {l.Nome}" : l.Nome,
            new LocalidadeLookupMeta(l.Cidade, l.Estado, l.TipoLocalidade))).ToList();
    }

    public void Add(Localidade localidade) => context.Localidades.Add(localidade);
}
