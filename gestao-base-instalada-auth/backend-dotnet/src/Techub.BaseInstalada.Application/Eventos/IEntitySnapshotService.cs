using System.Text.Json.Nodes;

namespace Techub.BaseInstalada.Application.Eventos;

/// <summary>
/// Retrato atual de uma entidade para o <c>data</c> dos eventos de domínio (EntitySnapshotService do Node): todos os campos,
/// com os nomes dos registros referenciados, nas chaves e na ordem do Node (<c>projetoId</c>, <c>projetoCodigo</c>…, sempre
/// terminando em <c>businessUnitId</c>, <c>businessUnitCodigo</c>, <c>businessUnitNome</c>). Como no Node, lê o registro e as
/// junções sem filtro de BU nem de excluídos. Datas saem no texto ISO UTC do <c>Date.toJSON()</c> (como o Node desde a correção
/// do mascaramento em 27/11; antes gravava <c>{}</c> — ver ADR-012). Nulo = registro inexistente (o <c>...null</c> do Node não acrescenta nada:
/// use <see cref="EventPayload.FromSnapshot"/>).
/// <para>Tipos que o mysql2 entrega de outro jeito saem como no Node (decisão do agente principal em nome do usuário, para
/// não quebrar consumidores de webhook — ADR-014): <c>tinyint(1)</c> como 0/1 (<c>monitoramento</c>, <c>trocaTecnica</c>) e
/// DECIMAL como texto com 2 casas (<c>valorAmortizacao</c>, <c>saldoResidual</c>: "1500.00").</para>
/// </summary>
public interface IEntitySnapshotService
{
    /// <summary>
    /// ativoId, ativoDescricao, ativoCodigoTerceiros, ativoNumeroSerie, ativoNumeroSerieLogico, ativoPatrimonio, ativoStatus,
    /// escopoContratadoItemId, integrationImportId, origemIntegracao, fabricanteId/Nome, tecnologiaId/Nome, modeloAtivoId/Nome/
    /// PartNumber/CodigoTerceiros, tipoAtivoId/Nome + BU (getAtivoSnapshot). Com <paramref name="includeCicloAtual"/>, acrescenta
    /// <c>cicloAtual</c>: o retrato do ciclo ATIVO mais recente do ativo (sem o ativo) ou null.
    /// </summary>
    Task<JsonObject?> AtivoAsync(int ativoId, bool includeCicloAtual = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// cicloId … origemIntegracao + BU (getCicloSnapshot: cliente, projeto, contrato, localidade e filial com os nomes, NF de
    /// saída e de devolução, datas, motivos). Com <paramref name="includeAtivo"/> (padrão), acrescenta <c>ativo</c> (o retrato do
    /// ativo, sem ciclo).
    /// </summary>
    Task<JsonObject?> CicloAsync(int cicloId, bool includeAtivo = true, CancellationToken cancellationToken = default);

    /// <summary>
    /// clienteId, clienteRazaoSocial, clienteNomeFantasia, clienteCnpj, o endereço em campos (clienteLogradouro, clienteNumero, clienteComplemento,
    /// clienteBairro, clienteCidade, clienteUf, clienteCep — bloco B06, CLI-01), clienteCodigoTerceiros, clienteStatus, clienteOrigem + BU.
    /// </summary>
    Task<JsonObject?> ClienteAsync(int clienteId, CancellationToken cancellationToken = default);

    /// <summary>projetoId, projetoCodigo, projetoNome, projetoDescricao, projetoSegmento, projetoDataInicio, projetoDataFim, projetoStatus + BU.</summary>
    Task<JsonObject?> ProjetoAsync(int projetoId, CancellationToken cancellationToken = default);

    /// <summary>contratoId, contratoNumero, contratoTipo, contratoDescricao, contratoDataInicio, contratoDataFim, contratoStatus, projetoId, projetoNome, projetoCodigo + BU.</summary>
    Task<JsonObject?> ContratoAsync(int contratoId, CancellationToken cancellationToken = default);

    /// <summary>localidadeId … localidadeStatus, clienteId, clienteNome + BU (getLocalidadeSnapshot).</summary>
    Task<JsonObject?> LocalidadeAsync(int localidadeId, CancellationToken cancellationToken = default);

    /// <summary>filialId, filialCodigo, filialNome, filialCodigoTerceiros, filialCnpj, filialInscricaoEstadual, filialCidade, filialEstado, filialStatus + BU.</summary>
    Task<JsonObject?> FilialAsync(int filialId, CancellationToken cancellationToken = default);

    /// <summary>fabricanteId, fabricanteNome, fabricanteCodigoTerceiros, fabricanteStatus + BU.</summary>
    Task<JsonObject?> FabricanteAsync(int fabricanteId, CancellationToken cancellationToken = default);

    /// <summary>tecnologiaId, tecnologiaNome, tecnologiaCodigoTerceiros, tecnologiaStatus + BU.</summary>
    Task<JsonObject?> TecnologiaAsync(int tecnologiaId, CancellationToken cancellationToken = default);

    /// <summary>tipoAtivoId, tipoAtivoNome, tipoAtivoCodigoTerceiros, tipoAtivoStatus + BU.</summary>
    Task<JsonObject?> TipoAtivoAsync(int tipoAtivoId, CancellationToken cancellationToken = default);

    /// <summary>modeloAtivoId … modeloAtivoStatus, fabricanteId/Nome, tecnologiaId/Nome, tipoAtivoId/Nome + BU.</summary>
    Task<JsonObject?> ModeloAtivoAsync(int modeloAtivoId, CancellationToken cancellationToken = default);
}
