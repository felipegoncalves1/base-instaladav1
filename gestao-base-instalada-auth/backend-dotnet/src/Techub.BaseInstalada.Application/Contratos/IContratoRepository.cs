using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Contratos;

namespace Techub.BaseInstalada.Application.Contratos;

/// <summary>
/// Persistência dos contratos. Toda consulta já vem restrita à BU ativa e sem os excluídos logicamente (filtros globais),
/// como as cláusulas <c>business_unit_id</c>/<c>deleted_at</c> do Node; a junção com projetos não filtra <c>deleted_at</c>.
/// </summary>
public interface IContratoRepository
{
    Task<(IReadOnlyList<ContratoListItemDto> Items, int Total)> ListAsync(ContratoListFilter filter, CancellationToken cancellationToken = default);

    Task<ContratoDetailDto?> GetDetailAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Contrato rastreado (para alterar), ou nulo.</summary>
    Task<Contrato?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Projeto da BU e não excluído (nulo = id NaN ou inexistente).</summary>
    Task<ContratoProjetoRef?> FindProjetoAsync(int? projetoId, CancellationToken cancellationToken = default);

    /// <summary>Já existe contrato com este número no projeto (exceto <paramref name="exceptId"/>)?</summary>
    Task<bool> ExistsNumeroAsync(int projetoId, string numero, int? exceptId, CancellationToken cancellationToken = default);

    /// <summary>O contrato tem ciclo com situação ATIVO na base instalada?</summary>
    Task<bool> HasActiveCicloAsync(int contratoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Autocomplete: contratos ATIVO da BU (projeto opcional; cliente só quando não há projeto), busca em número e no código/
    /// nome do projeto, por número. <paramref name="restrictToProjetoIds"/>: os Projetos do contexto (bloco B09, AJ-CTR-02); nulo = sem restrição.
    /// </summary>
    Task<IReadOnlyList<LookupItemDto<ContratoLookupMeta>>> LookupAsync(string? search, int limit, int? projetoId, int? clienteId,
        IReadOnlyCollection<int>? restrictToProjetoIds, CancellationToken cancellationToken = default, string? tipo = null, int? contratoPaiId = null);

    /// <summary>Bloco B11 (ABI-13): o Contrato da BU (não excluído — o Cancelado é excluído logicamente) escolhido como Contrato pai; nulo se não existir.</summary>
    Task<ContratoPaiRef?> FindContratoPaiAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Bloco B11 (ABI-13): o que trava o tipo e o Contrato pai — os ciclos do registro (no Contrato ou no campo Aditivo, qualquer situação), os Vínculos
    /// de Cliente com ele (qualquer situação) e os Aditivos ligados (não cancelados).
    /// </summary>
    Task<ContratoLigacoes> ListLigacoesAsync(int contratoId, CancellationToken cancellationToken = default);

    /// <summary>Bloco B11 (ABI-13): as opções de Contrato pai — Contratos do tipo Contrato do Projeto e da BU, não Cancelados, por número.</summary>
    Task<IReadOnlyList<ContratoPaiOpcaoDto>> ListOpcoesContratoPaiAsync(int projetoId, int? excetoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Bloco B11 (ABI-13): os ciclos que ainda apontam para o Aditivo como Contrato (dado anterior à história), rastreados — inclusive os excluídos
    /// logicamente (a conversão os leva ao Contrato pai, como a migration).
    /// </summary>
    Task<IReadOnlyList<Domain.Ciclos.BaseInstaladaCiclo>> ListCiclosNoAditivoAsync(int aditivoId, CancellationToken cancellationToken = default);

    void Add(Contrato contrato);
}
