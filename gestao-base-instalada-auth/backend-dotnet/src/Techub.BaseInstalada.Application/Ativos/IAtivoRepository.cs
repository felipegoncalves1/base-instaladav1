using Techub.BaseInstalada.Application.Ativos.Importacao;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Ativos;

namespace Techub.BaseInstalada.Application.Ativos;

/// <summary>
/// Persistência dos ativos. Toda consulta já vem restrita à BU ativa e sem os excluídos logicamente (filtros globais), como
/// as cláusulas <c>business_unit_id</c>/<c>deleted_at</c> do Node — exceto onde indicado.
/// </summary>
public interface IAtivoRepository
{
    /// <summary>
    /// Listagem com os nomes dos cadastros (junções sem filtrar excluídos, como o Node) e a loja do ciclo ATIVO mais
    /// recente (<c>loja_atual</c>, AJ-BI-01).
    /// </summary>
    Task<(IReadOnlyList<AtivoListItemDto> Items, int Total)> ListAsync(AtivoListFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Detalhe: as mesmas colunas da listagem + <c>version</c>; nulo se não existir na BU.</summary>
    Task<AtivoDetailDto?> GetDetailAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Ativo rastreado (para alterar/baixar), ou nulo.</summary>
    Task<Ativo?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Modelo da BU, ATIVO e não excluído (resolveModelo do Node), ou nulo.</summary>
    Task<AtivoModeloRef?> FindModeloAtivoAsync(int modeloId, CancellationToken cancellationToken = default);

    /// <summary>Já existe ativo com este número de série na BU (exceto <paramref name="exceptId"/>)?</summary>
    Task<bool> ExistsNumeroSerieAsync(string numeroSerie, int? exceptId, CancellationToken cancellationToken = default);

    /// <summary>Já existe ativo com este patrimônio na BU (exceto <paramref name="exceptId"/>)?</summary>
    Task<bool> ExistsPatrimonioAsync(string patrimonio, int? exceptId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Bloco B10 (ABI-12): o ativo da empresa (não excluído, outro que <paramref name="exceptId"/>) com este número de série na forma normalizada
    /// (<see cref="Ativo.NormalizarNumeroSerie"/>), em qualquer situação — o id dele, ou nulo.
    /// </summary>
    Task<int?> FindNumeroSerieDonoAsync(string numeroSerieNormalizado, int? exceptId, CancellationToken cancellationToken = default);

    /// <summary>Bloco B10 (ABI-12): os ciclos não encerrados do ativo (não excluídos, situação diferente de Encerrado e Cancelado), pelo código.</summary>
    Task<IReadOnlyList<AtivoCicloAbertoRow>> ListCiclosNaoEncerradosAsync(int ativoId, CancellationToken cancellationToken = default);

    /// <summary>O ativo tem ciclo com situação ATIVO (não excluído)? (o Node não filtra a BU aqui.)</summary>
    Task<bool> HasActiveCicloAsync(int ativoId, CancellationToken cancellationToken = default);

    /// <summary>Autocomplete: ativos da BU na situação pedida, com fabricante e modelo não excluídos, por descrição.</summary>
    Task<IReadOnlyList<LookupItemDto<AtivoLookupMeta>>> LookupAsync(AtivoLookupFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Importação: modelos não excluídos da BU (qualquer situação), por id.</summary>
    Task<IReadOnlyList<ImportModelo>> ListModelosForImportAsync(CancellationToken cancellationToken = default);

    /// <summary>Importação: ativos da BU com algum destes números de série, patrimônios ou códigos de terceiros, por id.</summary>
    Task<IReadOnlyList<ImportAtivoExistente>> FindForImportAsync(IReadOnlyCollection<string> series, IReadOnlyCollection<string> patrimonios,
        IReadOnlyCollection<string> codigos, CancellationToken cancellationToken = default);

    /// <summary>Descarta as alterações pendentes (a importação segue para a linha seguinte depois de uma falha de gravação).</summary>
    void DiscardChanges();

    void Add(Ativo ativo);
}
