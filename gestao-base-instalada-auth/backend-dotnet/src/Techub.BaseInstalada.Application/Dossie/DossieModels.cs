using System.Text.Json;
using System.Text.Json.Serialization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Dossie;

/// <summary>Mensagens do DossieController/DossieService do Node.</summary>
public static class DossieMessages
{
    public const string AtivoIdInvalido = "ID de ativo inválido.";
    public const string ContratoIdInvalido = "ID de contrato inválido.";
    public const string AtivoNaoEncontrado = "Ativo não encontrado ou não pertence à BU ativa.";
    public const string ContratoNaoEncontrado = "Contrato não encontrado ou não pertence à BU ativa.";
    public const string ContratoAcessoNegado = "Acesso não autorizado a este contrato.";
    public const string AtivoErro = "Erro ao gerar dossiê do ativo.";
    public const string ContratoErro = "Erro ao gerar dossiê do contrato.";
}

// ── Linhas do banco (as colunas dos selects do Node, na mesma ordem) ──────────────────────────────────────────────────────

/// <summary>Ativo do dossiê: colunas do ativo + nomes e códigos de fabricante, tecnologia, modelo e tipo.</summary>
public sealed record DossieAtivoDto(
    int Id,
    string Descricao,
    string? NumeroSerie,
    string? Patrimonio,
    string Status,
    string? CodigoTerceiros,
    int BusinessUnitId,
    DateTime CreatedAt,
    string? FabricanteNome,
    string? FabricanteCodigoTerceiros,
    string? TecnologiaNome,
    string? TecnologiaCodigoTerceiros,
    string? ModeloNome,
    string? ModeloPartNumber,
    string? ModeloCodigoTerceiros,
    string? TipoAtivoNome,
    string? TipoAtivoCodigoTerceiros);

/// <summary>Ciclo do dossiê do ativo (tinyint 0/1 e DECIMAL como texto, como o mysql2 entrega) + <c>total_anexos</c>.</summary>
public sealed record DossieAtivoCicloDto(
    int Id,
    string CicloCodigo,
    string Status,
    string Situacao,
    DateTime DataInicio,
    DateTime? DataFim,
    int Monitoramento,
    string? MotivoMonitoramento,
    string? StatusOperacional,
    [property: JsonConverter(typeof(DecimalTextJsonConverter))] decimal? ValorAmortizacao,
    [property: JsonConverter(typeof(DecimalTextJsonConverter))] decimal? SaldoResidual,
    int? ParcelaTotal,
    int? ParcelaAtual,
    string? NfSaida,
    string? NfSaidaSerie,
    int? FilialSaidaId,
    DateTime? DataNfSaida,
    string? ChaveAcessoNfSaida,
    string? ObservacaoFiscal,
    string? FilialSaidaCodigo,
    string? FilialSaidaNome,
    int? ClienteId,
    string? ClienteNome,
    int? ProjetoId,
    string? CodigoProjeto,
    string? NomeProjeto,
    int? ContratoId,
    string? NumeroContrato,
    string? ClienteCodigoTerceiros,
    string? ClienteNomeFantasia,
    string? ClienteCidade,
    string? ClienteUf,
    DateTime CicloCreatedAt,
    int TotalAnexos = 0);

/// <summary>Contrato do dossiê (+ código e nome do projeto).</summary>
public sealed record DossieContratoDto(
    int Id,
    string NumeroContrato,
    string Tipo,
    string Status,
    string? Descricao,
    DateTime? DataInicio,
    DateTime? DataFim,
    int ProjetoId,
    string CodigoProjeto,
    string NomeProjeto,
    int BusinessUnitId,
    DateTime CreatedAt)
{
    /// <summary>Bloco B11 (ABI-13): o Contrato pai, quando o dossiê é de um Aditivo.</summary>
    public int? ContratoPaiId { get; init; }

    public string? NumeroContratoPai { get; init; }
}

/// <summary>Aditivo ligado ao Contrato no dossiê (bloco B11, ABI-13).</summary>
public sealed record DossieAditivoDto(int Id, string NumeroContrato, string Status, string? Descricao, DateTime? DataInicio, DateTime? DataFim);

/// <summary>Ciclo do dossiê do contrato + <c>total_anexos</c>.</summary>
public sealed record DossieContratoCicloDto(
    int Id,
    string CicloCodigo,
    string Status,
    string Situacao,
    DateTime DataInicio,
    DateTime? DataFim,
    int AtivoId,
    string? AtivoDescricao,
    string? NumeroSerie,
    string? Patrimonio,
    int? ClienteId,
    string? ClienteNome,
    int? ProjetoId,
    string? CodigoProjeto,
    string? NomeProjeto,
    string? ClienteCodigoTerceiros,
    string? ClienteNomeFantasia,
    string? NfSaida,
    string? NfSaidaSerie,
    int? FilialSaidaId,
    DateTime? DataNfSaida,
    string? ChaveAcessoNfSaida,
    string? FilialSaidaCodigo,
    string? FilialSaidaNome,
    int TotalAnexos = 0);

/// <summary>Evento de domínio do dossiê (últimos 50).</summary>
public sealed record DossieEventoDto(
    int Id,
    string EventId,
    string EventType,
    string AggregateType,
    int? AggregateId,
    int? ActorUserId,
    string ActorType,
    string Source,
    DateTime OccurredAt,
    string Status);

/// <summary>Registro da trilha do dossiê (últimos 20); <c>old_values</c>/<c>new_values</c> como objeto JSON (o mysql2 converte a coluna JSON).</summary>
public sealed record DossieAuditoriaDto(
    int Id,
    int? ActorUserId,
    string Action,
    string Entity,
    int? RecordId,
    string Result,
    DateTime? CreatedAt,
    JsonElement? OldValues,
    JsonElement? NewValues);

/// <summary>Contagens dos ciclos do contrato (todos, sem o escopo por projeto, como o Node).</summary>
public sealed record DossieContratoStats(int TotalCiclos, int CiclosAtivos, int EmImplantacao, int EmDevolucao, int Devolvidos, int Clientes, int Lojas);

// ── Respostas ─────────────────────────────────────────────────────────────────────────────────────────────────────────────

public sealed record DossieAtivoSummaryDto(
    [property: JsonPropertyName("totalCiclos")] int TotalCiclos,
    [property: JsonPropertyName("ciclosAtivos")] int CiclosAtivos,
    [property: JsonPropertyName("hasCicloAtual")] bool HasCicloAtual,
    [property: JsonPropertyName("clienteAtual")] string? ClienteAtual,
    [property: JsonPropertyName("projetoAtual")] string? ProjetoAtual,
    [property: JsonPropertyName("contratoAtual")] string? ContratoAtual,
    [property: JsonPropertyName("lojaAtual")] string? LojaAtual,
    [property: JsonPropertyName("ultimaMovimentacao")] DateTime? UltimaMovimentacao,
    [property: JsonPropertyName("statusOperacionalAtual")] string? StatusOperacionalAtual);

public sealed record DossieClienteRefDto(int Id, string? Nome);

public sealed record DossieProjetoRefDto(int Id, string? Codigo, string? Nome);

public sealed record DossieContratoRefDto(int Id, string? Numero);

/// <summary>Loja (Cliente) do dossiê do ativo (AJ-BI-01, no lugar da Localidade): Código de Terceiros, Nome Fantasia, cidade e UF.</summary>
public sealed record DossieLojaRefDto(int Id, string? CodigoTerceiros, string? NomeFantasia, string? Cidade, string? Uf);

public sealed record DossieRelacionamentosDto(
    IReadOnlyList<DossieClienteRefDto> Clientes,
    IReadOnlyList<DossieProjetoRefDto> Projetos,
    IReadOnlyList<DossieContratoRefDto> Contratos,
    IReadOnlyList<DossieLojaRefDto> Lojas);

/// <summary>Dossiê do ativo: <c>{ ativo, summary, cicloAtual, historicoCiclos, relacionamentos, eventos, auditoria }</c>.</summary>
public sealed record DossieAtivoResponse(
    DossieAtivoDto Ativo,
    DossieAtivoSummaryDto Summary,
    [property: JsonPropertyName("cicloAtual")] DossieAtivoCicloDto? CicloAtual,
    [property: JsonPropertyName("historicoCiclos")] IReadOnlyList<DossieAtivoCicloDto> HistoricoCiclos,
    DossieRelacionamentosDto Relacionamentos,
    IReadOnlyList<DossieEventoDto> Eventos,
    IReadOnlyList<DossieAuditoriaDto> Auditoria);

public sealed record DossieContratoSummaryDto(
    [property: JsonPropertyName("totalCiclos")] int TotalCiclos,
    [property: JsonPropertyName("ciclosAtivos")] int CiclosAtivos,
    [property: JsonPropertyName("emImplantacao")] int EmImplantacao,
    [property: JsonPropertyName("emDevolucao")] int EmDevolucao,
    [property: JsonPropertyName("devolvidos")] int Devolvidos,
    [property: JsonPropertyName("clientes")] int Clientes,
    [property: JsonPropertyName("lojas")] int Lojas,
    [property: JsonPropertyName("diasParaVencimento")] long? DiasParaVencimento);

/// <summary>Cliente ou loja do dossiê do contrato com a quantidade de ciclos (entre os 50 listados).</summary>
public sealed record DossieRefComContagemDto(int Id, string? Nome, [property: JsonPropertyName("ciclosCount")] int CiclosCount);

/// <summary>Dossiê do contrato: <c>{ contrato, summary, baseInstalada, clientes, lojas, aditivos, eventos, auditoria }</c> (AJ-BI-01: a loja no lugar da Localidade).</summary>
public sealed record DossieContratoResponse(
    DossieContratoDto Contrato,
    DossieContratoSummaryDto Summary,
    [property: JsonPropertyName("baseInstalada")] IReadOnlyList<DossieContratoCicloDto> BaseInstalada,
    IReadOnlyList<DossieRefComContagemDto> Clientes,
    IReadOnlyList<DossieRefComContagemDto> Lojas,
    IReadOnlyList<DossieAditivoDto> Aditivos,
    IReadOnlyList<DossieEventoDto> Eventos,
    IReadOnlyList<DossieAuditoriaDto> Auditoria);

/// <summary>Consultas do dossiê (DossieService do Node). <c>projetos</c> nulo = sem restrição; vazio = nada; senão <c>whereIn</c> (ciclo sem projeto fica de fora).</summary>
public interface IDossieRepository
{
    Task<DossieAtivoDto?> GetAtivoAsync(int businessUnitId, int ativoId, CancellationToken cancellationToken = default);

    /// <summary>Ciclos não excluídos do ativo na BU, por início (mais recente primeiro).</summary>
    Task<IReadOnlyList<DossieAtivoCicloDto>> ListCiclosDoAtivoAsync(int businessUnitId, int ativoId, IReadOnlyCollection<int>? projetos,
        CancellationToken cancellationToken = default);

    /// <summary><c>MAX(created_at)</c> dos ciclos não excluídos do ativo na BU (sem o escopo por projeto, como o Node).</summary>
    Task<DateTime?> UltimaMovimentacaoAsync(int businessUnitId, int ativoId, CancellationToken cancellationToken = default);

    /// <summary>Anexos não excluídos por ciclo (<c>countByEntity('CICLO', ids, bu)</c>).</summary>
    Task<IReadOnlyDictionary<int, int>> CountAnexosAsync(int businessUnitId, IReadOnlyCollection<int> cicloIds, CancellationToken cancellationToken = default);

    /// <summary>Últimos 50 eventos da BU com este ativo (<c>ativoId</c>) ou contrato (<c>contratoId</c>), por ocorrência.</summary>
    Task<IReadOnlyList<DossieEventoDto>> ListEventosAsync(int businessUnitId, int? ativoId, int? contratoId, CancellationToken cancellationToken = default);

    /// <summary>Últimos 20 registros da trilha da tabela/registro (sem filtro de BU, como o Node).</summary>
    Task<IReadOnlyList<DossieAuditoriaDto>> ListAuditoriaAsync(string entity, int recordId, CancellationToken cancellationToken = default);

    Task<DossieContratoDto?> GetContratoAsync(int businessUnitId, int contratoId, CancellationToken cancellationToken = default);

    /// <summary>Até 50 ciclos não excluídos do contrato na BU, por início (mais recente primeiro).</summary>
    Task<IReadOnlyList<DossieContratoCicloDto>> ListCiclosDoContratoAsync(int businessUnitId, int contratoId, IReadOnlyCollection<int>? projetos,
        CancellationToken cancellationToken = default);

    Task<DossieContratoStats> ContratoStatsAsync(int businessUnitId, int contratoId, CancellationToken cancellationToken = default);

    /// <summary>Bloco B11 (ABI-13): os Aditivos ligados ao Contrato (não cancelados), por número.</summary>
    Task<IReadOnlyList<DossieAditivoDto>> ListAditivosAsync(int businessUnitId, int contratoId, CancellationToken cancellationToken = default);
}
