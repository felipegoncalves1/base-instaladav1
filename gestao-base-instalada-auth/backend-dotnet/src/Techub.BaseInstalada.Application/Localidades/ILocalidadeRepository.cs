using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Localidades;

namespace Techub.BaseInstalada.Application.Localidades;

/// <summary>
/// Persistência das localidades. Toda consulta já vem restrita à BU ativa e sem as excluídas logicamente (filtros globais),
/// como as cláusulas <c>business_unit_id</c>/<c>deleted_at</c> do Node — exceto onde indicado.
/// </summary>
public interface ILocalidadeRepository
{
    /// <summary>Listagem com o nome do cliente (junção sem filtrar clientes excluídos, como o Node).</summary>
    Task<(IReadOnlyList<LocalidadeListItemDto> Items, int Total)> ListAsync(LocalidadeListFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Localidade rastreada (para alterar/excluir), ou nula.</summary>
    Task<Localidade?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Razão social do cliente da localidade (mesmo excluído; nula se o cliente não existir — o inner join do Node).</summary>
    Task<string?> FindClienteNomeAsync(int clienteId, CancellationToken cancellationToken = default);

    /// <summary>O cliente é da BU ativa e não está excluído?</summary>
    Task<bool> ClienteExistsAsync(int clienteId, CancellationToken cancellationToken = default);

    /// <summary>Já existe localidade com este código para o cliente na BU (exceto <paramref name="exceptId"/>)?</summary>
    Task<bool> ExistsCodigoAsync(int clienteId, string codigo, int? exceptId, CancellationToken cancellationToken = default);

    /// <summary>Há ciclo com situação ATIVO (não excluído) usando a localidade? (o Node não filtra a BU aqui.)</summary>
    Task<bool> HasActiveCicloAsync(int localidadeId, CancellationToken cancellationToken = default);

    /// <summary>Autocomplete: localidades ATIVO do cliente, busca em nome, código e cidade, por nome, até 100.</summary>
    Task<IReadOnlyList<LookupItemDto<LocalidadeLookupMeta>>> LookupAsync(int clienteId, string? search, CancellationToken cancellationToken = default);

    void Add(Localidade localidade);
}
