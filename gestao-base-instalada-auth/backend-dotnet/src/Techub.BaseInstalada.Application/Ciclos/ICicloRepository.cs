using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Ciclos;

namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>
/// Persistência dos ciclos da Base Instalada (consultas do BaseInstaladaService, TransicaoController, CicloLoteService e
/// LookupController do Node). As consultas de leitura recebem a BU explícita e reproduzem as junções do Node (com ou sem
/// <c>deleted_at</c> do lado juntado, como lá); as de gravação usam os filtros globais (BU ativa, sem excluídos), salvo
/// onde indicado.
/// </summary>
public interface ICicloRepository
{
    // ── Leitura ──────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>listCiclos: página e total.</summary>
    Task<(IReadOnlyList<CicloListItemDto> Items, int Total)> ListAsync(CicloListFilter filter, CancellationToken cancellationToken = default);

    /// <summary>getCicloById sem o histórico e a versão; nulo se não existir na BU (ou excluído).</summary>
    Task<CicloDetailDto?> GetDetailAsync(int id, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Versão atual do ciclo (attachVersion).</summary>
    Task<int> GetVersionAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Campos do ciclo para histórico, timeline e status (BU, não excluído); nulo se não existir.</summary>
    Task<CicloResumoRow?> FindResumoAsync(int id, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Trilha do ciclo (todas as ações e resultados), mais recente primeiro (ou mais antiga, <paramref name="ascending"/>).</summary>
    Task<IReadOnlyList<CicloAuditRow>> ListAuditAsync(int cicloId, bool ascending, int offset, int limit, CancellationToken cancellationToken = default);

    /// <summary>Quantidade de registros da trilha do ciclo.</summary>
    Task<int> CountAuditAsync(int cicloId, CancellationToken cancellationToken = default);

    /// <summary>Trilha de sucesso das ações da timeline, em ordem cronológica (data, depois id).</summary>
    Task<IReadOnlyList<CicloAuditRow>> ListTimelineAuditAsync(int cicloId, IReadOnlyCollection<string> actions, CancellationToken cancellationToken = default);

    /// <summary>ciclos-por-ativo: página de ids de ativo (ordem crescente) que têm ciclos no filtro, e o total de ativos distintos.</summary>
    Task<(IReadOnlyList<int> AtivoIds, int Total)> PageAtivoIdsAsync(CicloListFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Ativos do grupo (sem filtro de BU nem de excluídos, como o Node) com tipo, fabricante e modelo não excluídos.</summary>
    Task<IReadOnlyList<AtivoDoGrupoRow>> ListAtivosDoGrupoAsync(IReadOnlyCollection<int> ativoIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Todos os ciclos (BU, não excluídos) desses ativos, por ativo e data de início decrescente; com <paramref name="somenteDoProjetoId"/> (o Projeto
    /// ativo, AJ-BI-02), só os ciclos desse Projeto.
    /// </summary>
    Task<IReadOnlyList<CicloDoAtivoDto>> ListCiclosDosAtivosAsync(IReadOnlyCollection<int> ativoIds, int businessUnitId, int? somenteDoProjetoId = null,
        CancellationToken cancellationToken = default);

    /// <summary>projetos-ativos: projetos da BU (restrição opcional) com as contagens dos ciclos não encerrados, por nome.</summary>
    Task<IReadOnlyList<ProjetoComAtivosRow>> ListProjetosComAtivosAsync(int businessUnitId, IReadOnlyCollection<int>? restrictToProjetoIds,
        CancellationToken cancellationToken = default);

    /// <summary>Lojas com Vínculo de Cliente Ativo (na BU) nesses projetos (AJ-BI-01: as ligações antigas saíram).</summary>
    Task<IReadOnlyList<ProjetoClienteRow>> ListProjetoClientesAsync(IReadOnlyCollection<int> projetoIds, int businessUnitId,
        CancellationToken cancellationToken = default);

    /// <summary>Projeto da BU, não excluído; nulo se não existir.</summary>
    Task<ProjetoResumoRow?> FindProjetoAsync(int projetoId, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Contagens dos ciclos não excluídos do projeto e quantidades de lojas com Vínculo de Cliente Ativo e de contratos.</summary>
    Task<(ProjetoCicloStats Stats, int Clientes, int Contratos)> GetProjetoOverviewCountsAsync(int projetoId, CancellationToken cancellationToken = default);

    /// <summary>Histórico de status do ciclo na BU (ciclo_status_history), em ordem de alteração, com o autor "nome (login)".</summary>
    Task<IReadOnlyList<CicloStatusHistoryRow>> ListStatusHistoryAsync(int cicloId, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lojas do formulário do ciclo (AJ-BI-01): Clientes Ativos da BU com Vínculo de Cliente vigente na data no Projeto (sem Contrato ou com o Contrato
    /// do filtro), busca por Código de Terceiros, Nome Fantasia ou cidade, pelo Nome Fantasia; com <see cref="LojaCicloFilter.Id"/>, só esse cliente.
    /// </summary>
    Task<IReadOnlyList<LookupItemDto<LojaCicloMeta>>> ListLojasParaCicloAsync(LojaCicloFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Autocomplete de ciclos substituíveis (BU ativa, situação ATIVO, fora dos status encerrados).</summary>
    Task<IReadOnlyList<LookupItemDto<CicloSubstituivelMeta>>> LookupSubstituiveisAsync(CicloSubstituivelFilter filter,
        CancellationToken cancellationToken = default);

    // ── Gravação ─────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Ciclo rastreado da BU ativa (não excluído), ou nulo.</summary>
    Task<BaseInstaladaCiclo?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// O ciclo vigente (bloco B11, ABI-07 — Pendente, Em implantação ou Ativo, não excluído) do ativo, em qualquer BU (o Node não filtrava a BU aqui),
    /// fora o <paramref name="exceto"/>: id e código; nulo = nenhum.
    /// </summary>
    Task<(int Id, string Codigo)?> FindCicloVigenteDoAtivoAsync(int ativoId, int? exceto = null, CancellationToken cancellationToken = default);

    /// <summary>O número de série e a descrição do Ativo (sem filtros): a passagem a Ativo exige o número de série (ABI-10) e a mensagem do ciclo vigente o cita.</summary>
    Task<(string? NumeroSerie, string Descricao)?> FindAtivoDoCicloAsync(int ativoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Os dados do painel "Conferência para o OE" de um ciclo da BU (bloco B11, ABI-10/ABI-13): ciclo, Ativo, loja, Projeto, Contrato, Aditivo, se a
    /// loja tem hoje Vínculo de Cliente vigente e os outros ciclos vigentes do Ativo. Nulo se não existir (ou excluído).
    /// </summary>
    Task<CicloConferenciaDados?> FindConferenciaAsync(int cicloId, int businessUnitId, DateTime hoje, CancellationToken cancellationToken = default);

    /// <summary>
    /// Bloco B15 (ABI-15): os dados do painel "Conferência para o OE" de todos os ciclos não finais da BU (os que podem ter pendência — o ciclo final não
    /// tem), as mesmas leituras de <see cref="FindConferenciaAsync"/> em consultas de conjunto (a verificação da carga inicial).
    /// </summary>
    Task<IReadOnlyList<CicloConferenciaDados>> ListConferenciaNaoFinaisAsync(int businessUnitId, DateTime hoje, CancellationToken cancellationToken = default);

    /// <summary>Cliente da BU ativa (não excluído): situação; nulo se não existir.</summary>
    Task<string?> FindClienteStatusAsync(int clienteId, CancellationToken cancellationToken = default);

    /// <summary>Projeto da BU ativa (não excluído): código e situação; nulo se não existir.</summary>
    Task<(string Codigo, string Status)?> FindProjetoStatusAsync(int projetoId, CancellationToken cancellationToken = default);

    /// <summary>Projeto do ciclo (BU ativa, não excluído); nulo se o ciclo não existir ou não tiver projeto.</summary>
    Task<int?> FindProjetoDoCicloAsync(int cicloId, CancellationToken cancellationToken = default);

    /// <summary>Contrato da BU ativa (não excluído): situação, projeto, número, tipo e Contrato pai (ABI-13); nulo se não existir.</summary>
    Task<ContratoDoCicloRow?> FindContratoAsync(int contratoId, CancellationToken cancellationToken = default);

    /// <summary>A loja (Cliente da BU ativa) do ciclo: situação, nomes e Código de Terceiros (AJ-BI-01); nulo se não existir.</summary>
    Task<LojaDoCicloRow?> FindLojaAsync(int clienteId, CancellationToken cancellationToken = default);

    /// <summary>Situação do ciclo substituto (BU ativa, não excluído); nulo se não existir.</summary>
    Task<string?> FindSituacaoAsync(int cicloId, CancellationToken cancellationToken = default);

    /// <summary>
    /// A última alteração gravada do ciclo (bloco B10, ABI-14 — mensagem do ciclo alterado): o autor e a hora da trilha de sucesso mais recente do ciclo
    /// ou, sem trilha, a hora da última gravação (<c>updated_at</c>) sem autor.
    /// </summary>
    Task<(string? Usuario, DateTime? Em)> FindUltimaAlteracaoAsync(int cicloId, CancellationToken cancellationToken = default);

    // ── Movimentações (bloco B12) ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Status do ciclo (BU ativa, não excluído); nulo se não existir.</summary>
    Task<string?> FindStatusAsync(int cicloId, CancellationToken cancellationToken = default);

    /// <summary>O destino da Troca de Endereço (ABI-08): o ciclo não Cancelado que nasceu da origem com o motivo Troca de Endereço (BU ativa).</summary>
    Task<CicloRefRow?> FindDestinoDaTrocaAsync(int origemId, CancellationToken cancellationToken = default);

    /// <summary>"Operação posterior" no ciclo (ABI-08, Q-060 b): outro ciclo não Cancelado o referencia como origem ou como substituído.</summary>
    Task<bool> TemOperacaoPosteriorAsync(int cicloId, CancellationToken cancellationToken = default);

    /// <summary>O substituto da troca técnica (ABI-17): o ciclo novo não Cancelado que aponta para este em <c>ciclo_substituto_id</c> (BU ativa).</summary>
    Task<CicloRefRow?> FindSubstitutoAsync(int substituidoId, CancellationToken cancellationToken = default);

    /// <summary>O último ciclo do Ativo (BU ativa, não excluído, sem os Cancelados), para a devolução com ciclo novo (ABI-08); nulo = nenhum.</summary>
    Task<CicloRefRow?> FindUltimoCicloDoAtivoAsync(int ativoId, CancellationToken cancellationToken = default);

    /// <summary>Os ciclos que nasceram deste (origem), em ordem.</summary>
    Task<IReadOnlyList<CicloDerivadoDto>> ListDerivadosAsync(int cicloId, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>A situação do Ativo (sem filtros), para a desistência da troca técnica (ABI-17: o Ativo Baixado impede).</summary>
    Task<string?> FindAtivoStatusAsync(int ativoId, CancellationToken cancellationToken = default);

    /// <summary>Ciclos da BU (não excluídos) do lote: id, código, status, situação, projeto e descrição do ativo.</summary>
    Task<IReadOnlyList<CicloLoteRow>> ListForLoteAsync(IReadOnlyCollection<int> ids, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Descarta as alterações pendentes (o lote segue para o ciclo seguinte depois de uma falha de gravação).</summary>
    void DiscardChanges();

    void Add(BaseInstaladaCiclo ciclo);

    void AddStatusHistory(CicloStatusHistory history);
}

/// <summary>Linha do histórico de status (as colunas do <c>select</c> do getStatusHistory do Node).</summary>
public sealed record CicloStatusHistoryRow(int Id, string? StatusAnterior, string StatusNovo, string? Motivo, string? Justificativa, DateTime ChangedAt,
    string ChangedByName, string? MetadataJson);

/// <summary>Filtro das lojas do formulário do ciclo (AJ-BI-01).</summary>
public sealed record LojaCicloFilter(int BusinessUnitId, int? ProjetoId, int? ContratoId, DateTime Data, string? Search, int Limit, int? Id);

/// <summary><c>meta</c> da opção de loja do ciclo: Código de Terceiros, Nome Fantasia, Razão Social, cidade e UF.</summary>
public sealed record LojaCicloMeta(string? CodigoTerceiros, string? NomeFantasia, string RazaoSocial, string? Cidade, string? Uf, string Status);

/// <summary>A loja (Cliente) do ciclo para as conferências da AJ-BI-01.</summary>
public sealed record LojaDoCicloRow(int Id, string Status, string RazaoSocial, string? NomeFantasia, string? CodigoTerceiros);

/// <summary>O Contrato (ou Aditivo) citado no ciclo: situação, Projeto, número, tipo e Contrato pai (bloco B11, ABI-13).</summary>
public sealed record ContratoDoCicloRow(string Status, int ProjetoId, string NumeroContrato, string Tipo, int? ContratoPaiId);

/// <summary>Referência a um ciclo (bloco B12): id, código e status.</summary>
public sealed record CicloRefRow(int Id, string CicloCodigo, string Status);

/// <summary>Ciclo do encerramento em lote.</summary>
public sealed record CicloLoteRow(int Id, string CicloCodigo, string Status, string Situacao, int? ProjetoId, string? AtivoDescricao);
