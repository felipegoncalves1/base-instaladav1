using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>Mensagens do BaseInstaladaService/Controller do Node.</summary>
public static class CicloMessages
{
    public const string NotFound = "Ciclo não encontrado.";

    /// <summary>
    /// Bloco B10 (ABI-14): o ciclo mudou depois de aberto na tela — "O ciclo foi alterado por {usuário} em {data e hora}. Recarregue antes de salvar."
    /// (sem autor conhecido, "outro usuário"; data e hora de São Paulo).
    /// </summary>
    public static string CicloAlterado(string? usuario, DateTime? em) =>
        $"O ciclo foi alterado por {(string.IsNullOrWhiteSpace(usuario) ? "outro usuário" : usuario)} em " +
        $"{(em is { } quando ? quando.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture) : "data não registrada")}. " +
        "Recarregue antes de salvar.";
    public const string AcessoNegado = "Acesso não autorizado a este ciclo.";

    // Visão do projeto
    public const string ProjetoIdInvalido = "ID do projeto inválido.";
    public const string ProjetoNaoEncontrado = "Projeto não encontrado ou não pertence à BU ativa.";
    public const string ProjetoAcessoNegado = "Acesso não autorizado a este projeto.";

    // Inclusão e alteração
    public const string AtivoObrigatorio = "Ativo é obrigatório.";
    public const string MotivoMonitoramentoObrigatorio = "Informe o motivo quando o monitoramento for “Não”.";
    public const string ChaveAcessoInvalida = "Chave de acesso NFe deve ter 44 dígitos.";

    /// <summary>Bloco B11 (ABI-07): a inclusão só aceita Pendente, Em implantação ou Ativo.</summary>
    public const string InclusaoStatusInvalido = "O ciclo é incluído em Pendente, Em implantação ou Ativo.";

    /// <summary>Bloco B11 (ABI-07, RN-BI-02 do OE): "O Ativo {série} já tem o ciclo vigente {código}." (sem número de série, a descrição do Ativo).</summary>
    public static string CicloVigente(string? ativo, string codigo) =>
        $"O Ativo {(string.IsNullOrWhiteSpace(ativo) ? "informado" : ativo)} já tem o ciclo vigente {codigo}.";

    public const string EncerradoNaoAltera = "Ciclo encerrado não pode ser alterado.";

    // Bloco B11 (ABI-13): o ciclo fica no Contrato de origem; o Aditivo vai no campo próprio.
    public const string ContratoDoCicloAditivo = "O Contrato do ciclo precisa ser do tipo Contrato: informe o Contrato de origem e o Aditivo no campo Aditivo.";
    public const string AditivoSemContrato = "Informe o Contrato do ciclo antes do Aditivo.";
    public const string AditivoNaoEncontrado = "Aditivo não encontrado ou não pertence à Business Unit ativa.";
    public const string AditivoDeOutroContrato = "O Aditivo informado não é do Contrato do ciclo.";

    /// <summary>Bloco B11 (ABI-10): a Data de Implantação é do ciclo que já passou a Ativo (antes, ela chega na passagem a Ativo).</summary>
    public const string DataImplantacaoAntesDoAtivo = "A Data de Implantação é informada na passagem a Ativo.";
    public const string DataImplantacaoInvalida = "Data de Implantação inválida.";
    public const string StatusPelaTransicao = "Alteração de status deve ser feita pela ação de transição do ciclo (POST /transicionar-status).";

    // Bloco B12 (ABI-09): a loja, o Projeto e o Contrato não mudam no próprio ciclo a partir de Ativo (Ativo, Em movimentação, Em processo de devolução e
    // Devolvido) — no lugar da recusa genérica "Não é permitido alterar cliente, projeto ou contrato após o ciclo estar ATIVO.".
    public const string LojaPelaTrocaDeEndereco = "Para mudar a loja, use a Troca de Endereço.";
    public const string VinculoPelaMudanca = "Para mudar o Projeto ou o Contrato, use Mudar Contrato ou Projeto.";

    // Bloco B12 (ABI-08): Troca de Endereço por ciclo novo, com conclusão, desistência e conversão em devolução.
    public const string TrocaEnderecoSoDoAtivo = "A Troca de Endereço é feita a partir do ciclo Ativo.";
    public const string LojaDestinoObrigatoria = "Informe a loja de destino.";
    public const string LojaDestinoIgualOrigem = "A loja de destino precisa ser diferente da loja de origem.";
    public const string DataSaidaRotulo = "Data de Saída da Localidade de Origem";
    public const string DataSaidaObrigatoria = "Data de Saída da Localidade de Origem é obrigatória.";
    public const string DataSaidaInvalida = "Data de Saída da Localidade de Origem inválida.";
    public const string StatusDoDestinoInvalido = "O ciclo de destino nasce Pendente ou Ativo.";
    public const string SemTrocaEmAndamento = "Não há Troca de Endereço em andamento neste ciclo.";
    public const string JustificativaDesistenciaObrigatoria = "Informe a justificativa da desistência.";
    public const int JustificativaMax = 500;
    public const string JustificativaLonga = "A justificativa deve ter no máximo 500 caracteres.";
    public const string MovimentacaoEfetivada =
        "A movimentação já foi efetivada. Para voltar à loja anterior, registre uma nova Troca de Endereço.";
    public const string DestinoNaoEfetivado =
        "O ciclo é o destino de uma Troca de Endereço ainda não efetivada. Conclua a Troca de Endereço ou use a desistência.";

    /// <summary>A conclusão (o encerramento da origem Em movimentação) exige o destino Ativo.</summary>
    public static string ConclusaoExigeDestinoAtivo(string destino) =>
        $"O ciclo de origem só é encerrado depois que o ciclo de destino {destino} estiver Ativo.";

    /// <summary>"Troca de Endereço: destino ativo — encerre o ciclo de origem" (o aviso da origem Em movimentação com o destino Ativo).</summary>
    public const string AvisoDestinoAtivo = "Troca de Endereço: destino ativo — encerre o ciclo de origem";

    // Bloco B12 (ABI-09): Mudar Contrato ou Projeto por ciclo novo.
    public const string MudancaSoDoAtivo = "Mudar Contrato ou Projeto é feito a partir do ciclo Ativo.";
    public const string MudancaContratoObrigatorio = "Informe o Contrato novo.";
    public const string MudancaSemDiferenca = "Informe outro Contrato ou outro Projeto.";
    public const string DataEfetivaRotulo = "data efetiva da mudança";
    public const string DataEfetivaObrigatoria = "A data efetiva da mudança é obrigatória.";
    public const string DataEfetivaInvalida = "Data efetiva da mudança inválida.";

    /// <summary>"O Contrato {número} está {status} e não aceita ciclo novo." (ABI-03, D-005 Q-021 a).</summary>
    public static string ContratoNaoAceitaCiclo(string numero, string status) => $"O Contrato {numero} está {status} e não aceita ciclo novo.";

    // Bloco B12 (ABI-17): a troca técnica numa só operação.
    public const string SubstituidoSoAtivo = "Só o ciclo Ativo pode ser substituído na troca técnica.";
    public const string SubstituidoObrigatorio = "Informe o ciclo substituído da troca técnica.";
    public const string AtivoNovoIgualSubstituido = "O Ativo novo da troca técnica precisa ser outro Ativo.";
    public const string DataTrocaRotulo = "data da troca técnica";
    public const string DataTrocaInvalida = "Data da troca técnica inválida.";
    public const string SubstitutoFixo = "O ciclo substituído da troca técnica não pode ser removido nem trocado.";
    public const string TrocaTecnicaPelaOperacao =
        "A troca técnica é registrada pela ação Troca técnica (no ciclo Ativo do equipamento substituído) ou na inclusão do ciclo novo.";
    public const string TrocaTecnicaNaoDesfaz =
        "A troca técnica não pode ser desfeita: o ciclo substituído já tem devolução registrada ou o equipamento foi baixado. Faça a regularização operacional.";

    /// <summary>"O ciclo {substituído} já foi substituído pelo ciclo {substituto}."</summary>
    public static string JaSubstituido(string substituido, string substituto) => $"O ciclo {substituido} já foi substituído pelo ciclo {substituto}.";

    public static string MotivoMonitoramentoInvalido => $"Motivo de monitoramento inválido. Use: {string.Join(", ", CicloValores.MotivoMonitoramento)}.";
    public static string StatusOperacionalInvalido => $"Status operacional inválido. Use: {string.Join(", ", CicloValores.StatusOperacional)}.";

    // validateEntitiesForCiclo
    public const string ClienteNaoEncontrado = "Cliente não encontrado ou não pertence à Business Unit ativa.";
    public const string ClienteInativo = "O cliente informado não está ativo.";
    public const string ProjetoNaoEncontradoBu = "Projeto não encontrado ou não pertence à Business Unit ativa.";
    public const string ProjetoInativo = "O projeto informado não está ativo.";
    public const string ProjetoSemAcesso = "Acesso não autorizado ao projeto informado.";
    public const string ContratoNaoEncontrado = "Contrato não encontrado ou não pertence à Business Unit ativa.";
    public const string ContratoInativo = "O contrato informado não está ativo.";
    public const string ContratoOutroProjeto = "O contrato informado não pertence ao projeto selecionado.";

    // AJ-BI-01 (bloco B08): a loja (Cliente) com Vínculo de Cliente vigente e, no Ativo, com Código de Terceiros.
    public const string LojaSemVinculoProjeto = "A loja não tem Vínculo de Cliente vigente com o Projeto {0} em {1}.";
    public const string LojaSemVinculoContrato = "A loja não tem Vínculo de Cliente vigente com o Projeto {0} e o Contrato {1} em {2}.";
    public const string LojaSemCodigoTerceiros = "A loja {0} não tem Código de Terceiros.";

    /// <summary>"A loja não tem Vínculo de Cliente vigente com o Projeto {código} {e o Contrato {número}} em {data}." (data dd/MM/aaaa).</summary>
    public static string LojaSemVinculo(string projeto, string? contrato, DateTime data)
    {
        var dia = data.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        return contrato is null
            ? string.Format(System.Globalization.CultureInfo.InvariantCulture, LojaSemVinculoProjeto, projeto, dia)
            : string.Format(System.Globalization.CultureInfo.InvariantCulture, LojaSemVinculoContrato, projeto, contrato, dia);
    }

    /// <summary>"A loja {Nome Fantasia} não tem Código de Terceiros." (sem Nome Fantasia, a Razão Social).</summary>
    public static string LojaSemCodigo(string nome) => string.Format(System.Globalization.CultureInfo.InvariantCulture, LojaSemCodigoTerceiros, nome);

    // validateCicloSubstituto
    public const string SubstitutoProprio = "O ciclo substituto não pode ser o próprio ciclo.";
    public const string SubstitutoNaoEncontrado = "Ciclo substituto não encontrado ou não pertence à Business Unit ativa.";
    public const string SubstitutoInativo = "O ciclo substituto informado não está ativo.";

    // Encerramento e cancelamento
    public const string JaEncerrado = "Ciclo já está encerrado.";
    public const string MotivoEncerramentoObrigatorio = "Motivo de encerramento é obrigatório.";
    public const int MotivoEncerramentoMax = 500;
    public const string MotivoEncerramentoLongo = "Motivo de encerramento deve ter no máximo 500 caracteres.";
    public const string EncerradoNaoCancela = "Ciclo encerrado não pode ser cancelado.";
    public const int MotivoCancelamentoMax = 500;
    public const string MotivoCancelamentoLongo = "Motivo do cancelamento deve ter no máximo 500 caracteres.";

    /// <summary>Bloco B11 (ABI-07): a rota de encerramento faz a passagem para Encerrado (sem status final, ou com ENCERRADO).</summary>
    public static string StatusEncerramentoInvalido => $"Status de encerramento inválido. Use: {string.Join(", ", CicloStatus.FinaisEncerramento)}.";

    // Timeline
    public const string TimelineSemHistorico = "Histórico detalhado ainda não disponível para este ciclo.";
}

// ── Listagens ────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Query string das listagens de ciclos (listCiclos e listCiclosPorAtivo). Ids já lidos com <c>Number(...)</c> (inválido ou
/// 0 = sem filtro); datas como texto da tela. Os filtros fiscais (<see cref="NfSaida"/>, <see cref="NfSaidaSerie"/>,
/// <see cref="FilialId"/>, <see cref="ChaveAcesso"/>) só chegam pela listagem <c>GET /base-instalada</c> (o Node passou a
/// repassá-los em 29/11); <c>ciclos-por-ativo</c> e a exportação não os leem, como lá.
/// </summary>
public sealed record CicloListQuery(
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    string? Status = null,
    string? Situacao = null,
    string? StatusOperacional = null,
    int? AtivoId = null,
    int? ClienteId = null,
    int? ProjetoId = null,
    int? ContratoId = null,
    string? NumeroSerie = null,
    string? Patrimonio = null,
    string? CicloCodigo = null,
    string? DataInicio = null,
    string? DataFim = null,
    string? Sort = null,
    string? NfSaida = null,
    string? NfSaidaSerie = null,
    int? FilialId = null,
    string? ChaveAcesso = null,
    bool PendenciaOe = false);

/// <summary>Filtros resolvidos das listagens (BU explícita: as consultas do Node filtram a BU só no ciclo).</summary>
public sealed record CicloListFilter(
    int BusinessUnitId,
    IReadOnlyCollection<int>? RestrictToProjetoIds,
    string? Search,
    string? Status,
    string? Situacao,
    string? StatusOperacional,
    int? AtivoId,
    int? ClienteId,
    int? ProjetoId,
    int? ContratoId,
    string? NumeroSerie,
    string? Patrimonio,
    string? CicloCodigo,
    DateTime? DataInicio,
    DateTime? DataFim,
    string Sort,
    int Offset,
    int Limit)
{
    /// <summary><c>bic.nf_saida LIKE %x%</c>.</summary>
    public string? NfSaida { get; init; }

    /// <summary><c>bic.nf_saida_serie LIKE %x%</c>.</summary>
    public string? NfSaidaSerie { get; init; }

    /// <summary><c>bic.filial_saida_id = x</c>.</summary>
    public int? FilialId { get; init; }

    /// <summary><c>bic.chave_acesso_nf_saida LIKE %x%</c>.</summary>
    public string? ChaveAcesso { get; init; }

    /// <summary>Bloco B11 (ABI-10): só os ciclos com pendência para o OE (filtro "Com pendência para o OE").</summary>
    public bool PendenciaOe { get; init; }

    /// <summary>O dia de hoje (São Paulo) para as verificações do painel "Conferência para o OE" (Contrato vencido, datas futuras, vínculo vigente).</summary>
    public DateTime Hoje { get; init; }
}

/// <summary>
/// Linha de <c>GET /api/v1/base-instalada</c>: o <c>select</c> do listCiclos (chaves na ordem do Node, com monitoramento e
/// troca técnica em "SIM"/"NAO" e o DECIMAL como texto). Desde 29/11 o Node também seleciona <c>nf_saida</c>, as parcelas, o
/// valor da amortização, o fabricante e o modelo (as colunas da exportação que saíam vazias).
/// </summary>
public sealed record CicloListItemDto(
    int Id,
    int BusinessUnitId,
    string CicloCodigo,
    int AtivoId,
    int? ClienteId,
    int? ProjetoId,
    int? ContratoId,
    string? IdPricing,
    string? NumeroSerialLogico,
    string Status,
    string? StatusOperacional,
    string Situacao,
    string Monitoramento,
    string? MotivoMonitoramento,
    string TrocaTecnica,
    int? CicloSubstitutoId,
    DateTime DataInicio,
    DateTime? DataFim,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? NfSaida,
    int? ParcelaTotal,
    int? ParcelaAtual,
    [property: JsonConverter(typeof(DecimalTextJsonConverter))] decimal? ValorAmortizacao,
    string? AtivoDescricao,
    string? NumeroSerie,
    string? Patrimonio,
    string? FabricanteNome,
    string? ModeloNome,
    string? ClienteRazaoSocial,
    string? CodigoProjeto,
    string? ProjetoNome,
    string? NumeroContrato,
    string? TipoContrato,
    string? ClienteNomeFantasia,
    string? ClienteCodigoTerceiros,
    string? ClienteCidade,
    string? ClienteUf,
    string? CicloSubstituidoCodigo,
    string? CicloSubstituidoAtivoDescricao,
    string? CicloSubstituidoNumeroSerie)
{
    /// <summary>Bloco B11 (ABI-13): o Aditivo do ciclo (o ciclo fica no Contrato de origem).</summary>
    public int? AditivoId { get; init; }

    public string? NumeroAditivo { get; init; }

    /// <summary>Bloco B11 (ABI-10): quantos pontos o painel "Conferência para o OE" mostra para o ciclo (a coluna da consulta).</summary>
    public int PendenciasOe { get; init; }
}

/// <summary>Item do <c>historico</c> do detalhe e do histórico paginado (registros da trilha do ciclo).</summary>
public sealed record CicloAuditItemDto(int Id, string Action, string Result, DateTime? DataHora, string Usuario, JsonNode? OldValues, JsonNode? NewValues);

/// <summary>
/// Detalhe <c>GET /api/v1/base-instalada/:id</c>: o <c>select</c> do getCicloById (DECIMAL como texto, monitoramento e troca
/// técnica em "SIM"/"NAO"), os 20 registros mais recentes da trilha (<c>historico</c>) e a <c>version</c> por último
/// (attachVersion).
/// </summary>
public sealed record CicloDetailDto(
    int Id,
    int BusinessUnitId,
    string CicloCodigo,
    int AtivoId,
    int? ClienteId,
    int? ProjetoId,
    int? ContratoId,
    string? IdPricing,
    string? NumeroSerialLogico,
    string Status,
    string? StatusOperacional,
    string Situacao,
    string Monitoramento,
    string? MotivoMonitoramento,
    string? NfSaida,
    string? NfSaidaSerie,
    int? FilialSaidaId,
    DateTime? DataNfSaida,
    string? ChaveAcessoNfSaida,
    string? ObservacaoFiscal,
    string? XmlNf,
    string? NfDevolucao,
    string TrocaTecnica,
    int? CicloSubstitutoId,
    string? Observacao,
    string? Localizacao,
    [property: JsonConverter(typeof(DecimalTextJsonConverter))] decimal? ValorAmortizacao,
    int? ParcelaTotal,
    int? ParcelaAtual,
    [property: JsonConverter(typeof(DecimalTextJsonConverter))] decimal? SaldoResidual,
    DateTime DataInicio,
    DateTime? DataFim,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? AtivoDescricao,
    string? NumeroSerie,
    string? Patrimonio,
    string? AtivoStatus,
    string? CodigoTerceiros,
    string? FabricanteNome,
    string? ModeloNome,
    string? ClienteRazaoSocial,
    string? ClienteCnpj,
    string? ClienteCodigoTerceiros,
    string? CodigoProjeto,
    string? ProjetoNome,
    string? ProjetoStatus,
    string? NumeroContrato,
    string? TipoContrato,
    string? ContratoStatus,
    string? ClienteNomeFantasia,
    string? ClienteCidade,
    string? ClienteUf,
    string? FilialSaidaCodigo,
    string? FilialSaidaNome,
    string? FilialSaidaStatus,
    string? CicloSubstituidoCodigo,
    string? CicloSubstituidoAtivoDescricao,
    string? CicloSubstituidoNumeroSerie,
    string? NfDevolucaoNumero,
    string? NfDevolucaoSerie,
    DateTime? NfDevolucaoDataEmissao,
    string? NfDevolucaoChaveAcesso,
    string? NfDevolucaoXml,
    int? NfDevolucaoFilialEntradaId,
    string? NfDevolucaoFilialEntradaCodigo,
    string? NfDevolucaoFilialEntradaNome,
    string? NfDevolucaoFilialEntradaStatus,
    string? NfDevolucaoObservacao)
{
    /// <summary>Bloco B11 (ABI-13): o Aditivo do ciclo, com o número (o Contrato do ciclo é o de origem).</summary>
    public int? AditivoId { get; init; }

    public string? NumeroAditivo { get; init; }

    /// <summary>Bloco B11 (ABI-10): a Data de Implantação (informada na passagem a Ativo; corrigível no ciclo de Ativo em diante).</summary>
    public DateTime? DataAtivacao { get; init; }

    /// <summary>Bloco B12 (ABI-08/ABI-09): o ciclo de origem (com o código, para o link), o motivo da movimentação e a Data de Saída.</summary>
    public int? CicloOrigemId { get; init; }

    public string? CicloOrigemCodigo { get; init; }

    public string? MotivoMovimentacao { get; init; }

    public DateTime? DataSaidaLocalidadeOrigem { get; init; }

    /// <summary>Bloco B12 (ABI-08): os ciclos que nasceram deste (a origem mostra os ciclos derivados).</summary>
    public IReadOnlyList<CicloDerivadoDto> CiclosDerivados { get; init; } = [];

    /// <summary>Bloco B12 (ABI-17): "Substituído pelo ciclo {código}" — o ciclo novo da troca técnica (não Cancelado) que aponta para este.</summary>
    public int? SubstituidoPorId { get; init; }

    public string? SubstituidoPorCodigo { get; init; }

    /// <summary>Bloco B12 (ABI-08): a Troca de Endereço em andamento (origem Em movimentação ou destino ainda não efetivado), com o aviso da conclusão.</summary>
    public TrocaEnderecoAndamentoDto? TrocaEndereco { get; init; }

    public IReadOnlyList<CicloAuditItemDto> Historico { get; init; } = [];

    public int Version { get; init; }
}

/// <summary>Ciclo que nasceu de outro (bloco B12): id, código, status e o motivo da movimentação.</summary>
public sealed record CicloDerivadoDto(int Id, string CicloCodigo, string Status, string? MotivoMovimentacao);

/// <summary>
/// Troca de Endereço em andamento (bloco B12, ABI-08): o papel do ciclo (ORIGEM ou DESTINO), a origem e o destino, se o destino já foi efetivado
/// (chegou a Ativo ou tem operação posterior) e o aviso da conclusão.
/// </summary>
public sealed record TrocaEnderecoAndamentoDto(string Papel, int OrigemId, string OrigemCodigo, string OrigemStatus, int? DestinoId, string? DestinoCodigo,
    string? DestinoStatus, bool Efetivada, string? Aviso);

/// <summary>Histórico paginado: <c>{ data, total, page, pageSize, ciclo_id, ciclo_codigo }</c>.</summary>
public sealed record CicloHistoricoPageDto(
    [property: JsonPropertyName("data")] IReadOnlyList<CicloAuditItemDto> Data,
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("page")] int Page,
    [property: JsonPropertyName("pageSize")] int PageSize,
    [property: JsonPropertyName("ciclo_id")] int CicloId,
    [property: JsonPropertyName("ciclo_codigo")] string CicloCodigo);

/// <summary>Registro da trilha do ciclo (audit_logs + nome do autor, "Sistema" sem usuário).</summary>
public sealed record CicloAuditRow(int Id, string Action, string Result, DateTime? CreatedAt, string Usuario, string? OldValues, string? NewValues);

/// <summary>Ciclo de um ativo em <c>ciclos-por-ativo</c> (o <c>select</c> dos ciclos do listCiclosPorAtivo).</summary>
public sealed record CicloDoAtivoDto(
    int Id,
    string CicloCodigo,
    int AtivoId,
    string Status,
    string? StatusOperacional,
    string Situacao,
    string Monitoramento,
    string TrocaTecnica,
    string? NfSaida,
    string? NfDevolucao,
    [property: JsonConverter(typeof(DecimalTextJsonConverter))] decimal? ValorAmortizacao,
    int? ParcelaTotal,
    int? ParcelaAtual,
    [property: JsonConverter(typeof(DecimalTextJsonConverter))] decimal? SaldoResidual,
    DateTime DataInicio,
    DateTime? DataFim,
    int? ClienteId,
    int? ProjetoId,
    int? ContratoId,
    int? CicloSubstitutoId,
    string? Observacao,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? ClienteRazaoSocial,
    string? CodigoProjeto,
    string? ProjetoNome,
    string? NumeroContrato,
    string? TipoContrato,
    string? ClienteNomeFantasia,
    string? ClienteCodigoTerceiros,
    string? ClienteCidade,
    string? ClienteUf,
    string? CicloSubstituidoCodigo,
    string? CicloSubstituidoAtivoDescricao,
    string? CicloSubstituidoNumeroSerie)
{
    /// <summary>Bloco B11 (ABI-13): o Aditivo do ciclo.</summary>
    public int? AditivoId { get; init; }

    public string? NumeroAditivo { get; init; }

    /// <summary>Bloco B11 (ABI-10): a Data de Implantação.</summary>
    public DateTime? DataAtivacao { get; init; }

    /// <summary>Bloco B12 (ABI-08/ABI-09): o ciclo de origem, o motivo da movimentação e a Data de Saída (a tela liga a origem ao destino).</summary>
    public int? CicloOrigemId { get; init; }

    public string? MotivoMovimentacao { get; init; }

    public DateTime? DataSaidaLocalidadeOrigem { get; init; }
}

/// <summary>Ativo de <c>ciclos-por-ativo</c> (tipo, fabricante e modelo não excluídos).</summary>
public sealed record AtivoDoGrupoRow(int Id, string Descricao, string? NumeroSerie, string? NumeroSerieLogico, string? Patrimonio, string Status,
    string? TipoAtivo, string? Fabricante, string? Modelo);

/// <summary>Grupo de <c>GET /api/v1/base-instalada/ciclos-por-ativo</c>: o ativo, o status e o projeto atuais e os ciclos.</summary>
public sealed record CiclosPorAtivoDto(
    int AtivoId,
    string Descricao,
    string? NumeroSerie,
    string? NumeroSerieLogico,
    string? Patrimonio,
    string StatusAtivo,
    string? TipoAtivo,
    string? Fabricante,
    string? Modelo,
    int TotalCiclos,
    string StatusAtual,
    int? ProjetoIdAtual,
    string? ProjetoCodigoAtual,
    string? ProjetoNomeAtual,
    IReadOnlyList<CicloDoAtivoDto> Ciclos);

/// <summary>Contagem por status dos ciclos não encerrados de um projeto.</summary>
public sealed record ProjetoContagemDto(int Pendente, int EmImplantacao, int Ativo, int EmProcessoDevolucao, int Total);

/// <summary>Linha de <c>GET /api/v1/base-instalada/projetos-ativos</c>.</summary>
public sealed record ProjetoComAtivosDto(int Id, string CodigoProjeto, string NomeProjeto, string ProjetoStatus, IReadOnlyList<string> Cnpjs,
    string? ClientesNomes, ProjetoContagemDto Contagem);

/// <summary>Projeto com as contagens dos ciclos não encerrados (consulta agregada).</summary>
public sealed record ProjetoComAtivosRow(int Id, string CodigoProjeto, string NomeProjeto, string ProjetoStatus, int Pendente, int EmImplantacao,
    int Ativo, int EmProcessoDevolucao, int Total);

/// <summary>Cliente ativo vinculado a um projeto (para os CNPJs e nomes agregados).</summary>
public sealed record ProjetoClienteRow(int ProjetoId, string? Cnpj, string? RazaoSocial);

/// <summary>Visão do projeto: <c>{ project, summary }</c>.</summary>
public sealed record ProjectOverviewDto(ProjectOverviewProjetoDto Project, ProjectOverviewSummaryDto Summary);

public sealed record ProjectOverviewProjetoDto(int Id, string CodigoProjeto, string NomeProjeto, string Status, string? Segmento, DateTime? DataInicio,
    DateTime? DataFim, int BusinessUnitId);

/// <summary>Contagens da visão do projeto (camelCase, como o Node).</summary>
public sealed record ProjectOverviewSummaryDto(
    [property: JsonPropertyName("totalAtivos")] int TotalAtivos,
    [property: JsonPropertyName("totalCiclos")] int TotalCiclos,
    [property: JsonPropertyName("ciclosAtivos")] int CiclosAtivos,
    [property: JsonPropertyName("pendentes")] int Pendentes,
    [property: JsonPropertyName("emImplantacao")] int EmImplantacao,
    [property: JsonPropertyName("emDevolucao")] int EmDevolucao,
    [property: JsonPropertyName("devolvidos")] int Devolvidos,
    [property: JsonPropertyName("semMonitoramento")] int SemMonitoramento,
    [property: JsonPropertyName("clientes")] int Clientes,
    [property: JsonPropertyName("contratos")] int Contratos);

/// <summary>Contagens dos ciclos (não excluídos) de um projeto.</summary>
public sealed record ProjetoCicloStats(int TotalAtivos, int TotalCiclos, int CiclosAtivos, int Pendentes, int EmImplantacao, int EmDevolucao,
    int Devolvidos, int SemMonitoramento);

/// <summary>Projeto da BU para a visão (não excluído).</summary>
public sealed record ProjetoResumoRow(int Id, string CodigoProjeto, string NomeProjeto, string Status, string? Segmento, DateTime? DataInicio,
    DateTime? DataFim, int BusinessUnitId);

/// <summary>Campos do ciclo que o histórico, a timeline e as transições leem (BU ativa, não excluído).</summary>
public sealed record CicloResumoRow(int Id, string CicloCodigo, int? ProjetoId, string Status, string Situacao, DateTime DataInicio, DateTime? DataFim,
    DateTime CreatedAt);

/// <summary>Opção de <c>lookups/ciclos-substituiveis</c>: <c>meta</c>.</summary>
public sealed record CicloSubstituivelMeta(string CicloCodigo, string? AtivoDescricao, string? NumeroSerie, string? Patrimonio, string? ClienteNome,
    string? CodigoProjeto, string? NomeProjeto, string? NumeroContrato, string? LojaNome, string Status, string Situacao);

/// <summary>Filtros do lookup de ciclos substituíveis.</summary>
public sealed record CicloSubstituivelFilter(int BusinessUnitId, IReadOnlyCollection<int>? RestrictToProjetoIds, string? Search, int Limit,
    int? ProjetoId, int? ClienteId, int? AtivoId);

// ── Inclusão, alteração e encerramento ───────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Corpo do POST /api/v1/base-instalada (CreateCicloPayload). Ids e números como o valor JSON (o Node usa o que veio:
/// <c>if (!payload.ativo_id)</c>, <c>where id = ...</c>); textos como texto.
/// </summary>
public sealed record CreateCicloInput
{
    public JsonElement? AtivoId { get; init; }

    /// <summary>Presença importa: ausente no corpo = chave omitida na trilha (<c>undefined</c>).</summary>
    public Optional<JsonElement?> ClienteId { get; init; }
    public Optional<JsonElement?> ProjetoId { get; init; }
    public Optional<JsonElement?> ContratoId { get; init; }
    public string? IdPricing { get; init; }
    public string? NumeroSerialLogico { get; init; }
    public string? Status { get; init; }
    public string? StatusOperacional { get; init; }
    public JsonElement? Monitoramento { get; init; }
    public string? MotivoMonitoramento { get; init; }
    public string? NfSaida { get; init; }
    public string? NfSaidaSerie { get; init; }
    public JsonElement? FilialSaidaId { get; init; }
    public string? DataNfSaida { get; init; }
    public string? ChaveAcessoNfSaida { get; init; }
    public string? ObservacaoFiscal { get; init; }
    public string? XmlNf { get; init; }
    public string? NfDevolucao { get; init; }
    public JsonElement? TrocaTecnica { get; init; }
    public JsonElement? CicloSubstitutoId { get; init; }
    public string? Observacao { get; init; }
    public string? Localizacao { get; init; }
    public JsonElement? ValorAmortizacao { get; init; }
    public JsonElement? ParcelaTotal { get; init; }
    public JsonElement? ParcelaAtual { get; init; }
    public JsonElement? SaldoResidual { get; init; }
    public string? DataInicio { get; init; }

    /// <summary>Bloco B11 (ABI-10): a Data de Implantação, obrigatória na inclusão direta em Ativo (a aplicação não assume a data de hoje).</summary>
    public string? DataAtivacao { get; init; }

    /// <summary>Bloco B11 (ABI-13): o Aditivo (opcional) do Contrato do ciclo.</summary>
    public JsonElement? AditivoId { get; init; }

    /// <summary>
    /// Bloco B12 (ABI-17): a data da troca técnica (a Data da Solicitação de Devolução do ciclo substituído e a data do vínculo da loja); sem ela, a Data
    /// de Início; sem as duas, hoje.
    /// </summary>
    public string? DataTroca { get; init; }

    /// <summary>Bloco B12 (ABI-17): a versão do ciclo substituído carregada pela tela (só na troca técnica; ausente = sem conferência).</summary>
    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }

    /// <summary>
    /// Bloco B14 (ABI-04): a justificativa da passagem do substituído a Em processo de devolução na troca técnica confirmada por Solicitação de
    /// Conciliação (o motivo enviado pelo OE). Só da confirmação: não vem do corpo da rota.
    /// </summary>
    [JsonIgnore]
    public string? JustificativaDaTroca { get; init; }
}

/// <summary>Resposta da inclusão: <c>{ id, ciclo_codigo }</c>.</summary>
public sealed record CicloCriadoDto(int Id, string CicloCodigo);

/// <summary>Corpo do PUT/PATCH /api/v1/base-instalada/:id (UpdateCicloPayload): só os campos enviados.</summary>
public sealed record UpdateCicloInput
{
    public Optional<string?> Status { get; init; }
    public Optional<string?> StatusOperacional { get; init; }
    public Optional<JsonElement?> Monitoramento { get; init; }
    public Optional<string?> MotivoMonitoramento { get; init; }
    public Optional<string?> NfSaida { get; init; }
    public Optional<string?> NfSaidaSerie { get; init; }
    public Optional<JsonElement?> FilialSaidaId { get; init; }
    public Optional<string?> DataNfSaida { get; init; }
    public Optional<string?> ChaveAcessoNfSaida { get; init; }
    public Optional<string?> ObservacaoFiscal { get; init; }
    public Optional<string?> XmlNf { get; init; }
    public Optional<string?> NfDevolucao { get; init; }
    public Optional<JsonElement?> TrocaTecnica { get; init; }
    public Optional<JsonElement?> CicloSubstitutoId { get; init; }
    public Optional<string?> Observacao { get; init; }
    public Optional<string?> Localizacao { get; init; }
    public Optional<JsonElement?> ValorAmortizacao { get; init; }
    public Optional<JsonElement?> ParcelaTotal { get; init; }
    public Optional<JsonElement?> ParcelaAtual { get; init; }
    public Optional<JsonElement?> SaldoResidual { get; init; }
    public Optional<JsonElement?> ClienteId { get; init; }
    public Optional<JsonElement?> ProjetoId { get; init; }
    public Optional<JsonElement?> ContratoId { get; init; }

    /// <summary>Bloco B11 (ABI-13): o Aditivo do Contrato do ciclo (a troca do Contrato limpa o Aditivo não enviado).</summary>
    public Optional<JsonElement?> AditivoId { get; init; }

    /// <summary>Bloco B11 (ABI-10): a Data de Implantação, corrigível no ciclo de Ativo em diante.</summary>
    public Optional<string?> DataAtivacao { get; init; }

    /// <summary>Versão lida pela tela (concorrência otimista; ausente ou inválida = grava sem conferir).</summary>
    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }

    /// <summary>
    /// Bloco B14 (ABI-04): a data efetiva da Mudança de vínculo confirmada por Solicitação de Conciliação — o Vínculo de Cliente vigente é conferido nela
    /// (sem ela, na data do dia, como na tela). Só da confirmação: não vem do corpo da rota.
    /// </summary>
    [JsonIgnore]
    public DateTime? DataEfetivaDoVinculo { get; init; }
}

/// <summary>
/// Corpo do POST /api/v1/base-instalada/:id/encerrar (EncerrarCicloPayload, camelCase como no Node). Observação ausente some da trilha
/// (<c>undefined</c>). Bloco B11 (ABI-07): a rota faz a passagem para Encerrado — o status final, se vier, precisa ser ENCERRADO (a NF de devolução
/// saiu: a devolução é a passagem a Devolvido).
/// </summary>
public sealed record EncerrarCicloInput
{
    [JsonPropertyName("statusFinal")] public string? StatusFinal { get; init; }
    [JsonPropertyName("motivoEncerramento")] public string? MotivoEncerramento { get; init; }
    [JsonPropertyName("observacao")] public Optional<string?> Observacao { get; init; }

    /// <summary>Bloco B10 (ABI-14): a versão carregada pela tela (ausente ou inválida = sem conferência).</summary>
    [JsonPropertyName("version")] public JsonElement? Version { get; init; }
}

/// <summary>
/// Corpo do POST /api/v1/base-instalada/:id/transicionar-status (TransicaoController do Node). Os campos que podem sumir da
/// trilha, do evento ou do <c>metadata_json</c> (<c>undefined</c>) e as colunas da NF de devolução (gravadas só se vierem no
/// corpo) guardam a presença.
/// </summary>
public sealed record TransicionarStatusInput
{
    public string? Status { get; init; }
    public Optional<string?> Motivo { get; init; }
    public string? Justificativa { get; init; }
    public Optional<string?> DataEvento { get; init; }
    public Optional<string?> NfDevolucaoNumero { get; init; }
    public Optional<string?> NfDevolucaoSerie { get; init; }
    public Optional<string?> NfDevolucaoDataEmissao { get; init; }
    public Optional<string?> NfDevolucaoChaveAcesso { get; init; }
    public Optional<string?> NfDevolucaoXml { get; init; }
    public Optional<JsonElement?> NfDevolucaoFilialEntradaId { get; init; }
    public Optional<string?> NfDevolucaoObservacao { get; init; }

    /// <summary>Bloco B10 (ABI-14): a versão carregada pela tela (ausente ou inválida = sem conferência).</summary>
    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary>
/// Corpo (ou query string) do DELETE /api/v1/base-instalada/:id (bloco B11, ABI-07): o cancelamento é a passagem para Cancelado, com o motivo
/// obrigatório (até 500), e a versão carregada pela tela.
/// </summary>
public sealed record CancelarCicloInput
{
    [JsonPropertyName("motivo")] public string? Motivo { get; init; }

    [JsonPropertyName("version")] public JsonElement? Version { get; init; }
}

// ── Movimentações (bloco B12) ───────────────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Corpo do POST /api/v1/base-instalada/:id/troca-endereco (ABI-08): a loja de destino (<c>cliente_id</c>), a Data de Saída da Localidade de Origem,
/// o status do destino (Pendente — o padrão — ou Ativo, com a Data de Implantação) e a versão da origem carregada pela tela.
/// </summary>
public sealed record TrocaEnderecoInput
{
    public JsonElement? ClienteId { get; init; }
    public string? DataSaida { get; init; }
    public string? StatusDestino { get; init; }
    public string? DataAtivacao { get; init; }

    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary>Corpo da conclusão, da desistência e da conversão em devolução da Troca de Endereço (ABI-08).</summary>
public sealed record EtapaTrocaEnderecoInput
{
    /// <summary>Desistência: a justificativa (obrigatória).</summary>
    public string? Justificativa { get; init; }

    /// <summary>Conversão em devolução: o motivo da devolução (obrigatório).</summary>
    public string? Motivo { get; init; }

    /// <summary>Conversão em devolução: a Data da Solicitação de Devolução (sem ela, hoje).</summary>
    public string? DataEvento { get; init; }

    /// <summary>Conclusão: a observação do encerramento (opcional).</summary>
    public string? Observacao { get; init; }

    /// <summary>
    /// Bloco B15 (ABI-06): a data do encerramento da conclusão confirmada por Solicitação de Conciliação (a do OE); pela rota, a conclusão é na data do dia.
    /// Não vem do corpo HTTP.
    /// </summary>
    [JsonIgnore]
    public string? DataEncerramentoDaSolicitacao { get; init; }

    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary>
/// Corpo do POST /api/v1/base-instalada/:id/mudar-vinculo (ABI-09): o Contrato novo (do mesmo Projeto) ou o Projeto novo e um Contrato dele, o
/// Aditivo opcional do Contrato novo, a data efetiva e a versão carregada pela tela.
/// </summary>
public sealed record MudarVinculoInput
{
    public JsonElement? ProjetoId { get; init; }
    public JsonElement? ContratoId { get; init; }
    public JsonElement? AditivoId { get; init; }
    public string? DataEfetiva { get; init; }

    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary>Um ciclo envolvido numa movimentação: <c>{ id, ciclo_codigo, status }</c>.</summary>
public sealed record CicloMovimentadoDto(int Id, string CicloCodigo, string Status);

/// <summary>
/// Resposta das movimentações (bloco B12): a operação, o ciclo da rota, o outro ciclo da operação (o novo ou o que voltou) e o tipo do evento
/// registrado.
/// </summary>
public sealed record MovimentacaoDto(string Operacao, CicloMovimentadoDto Ciclo, CicloMovimentadoDto? Outro, string Evento);

/// <summary>Próxima transição: <c>{ status, label, requires, enabled, reason? }</c> (<c>reason</c> só quando desabilitada).</summary>
public sealed record ProximaTransicaoDto(
    string Status,
    string Label,
    IReadOnlyList<string> Requires,
    bool Enabled,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason)
{
    public static ProximaTransicaoDto From(NextTransition t) => new(t.Status, t.Label, t.Requires, t.Enabled, t.Reason);
}

/// <summary><c>data</c> da transição: <c>{ id, status, status_label, situacao, proximas_transicoes }</c>.</summary>
public sealed record TransicaoDto(int Id, string Status, string StatusLabel, string Situacao, IReadOnlyList<ProximaTransicaoDto> ProximasTransicoes);

/// <summary><c>data</c> de proximas-transicoes: <c>{ id, status, status_label, proximas_transicoes }</c>.</summary>
public sealed record ProximasTransicoesDto(int Id, string Status, string StatusLabel, IReadOnlyList<ProximaTransicaoDto> ProximasTransicoes);

/// <summary>Item de status-history (as colunas do Node + os rótulos).</summary>
public sealed record StatusHistoryItemDto(int Id, string? StatusAnterior, string StatusNovo, string? Motivo, string? Justificativa, DateTime ChangedAt,
    string ChangedByName, JsonNode? CicloCodigo, string? StatusAnteriorLabel, string StatusNovoLabel);

/// <summary>Classificação de cada ciclo no encerramento em lote.</summary>
public static class ResultadoLote
{
    public const string SeraEncerrado = "sera_encerrado";
    public const string JaEncerrado = "ja_encerrado";
    public const string StatusNaoPermite = "status_nao_permite";
    public const string SemAcesso = "sem_acesso";
    public const string NaoEncontrado = "nao_encontrado";
}

/// <summary>Item da prévia do lote: <c>{ id, ciclo_codigo, ativo_descricao, resultado, motivo }</c>.</summary>
public sealed record ItemLoteDto(int Id, string? CicloCodigo, string? AtivoDescricao, string Resultado, string? Motivo);

/// <summary>Contagem da prévia por classificação.</summary>
public sealed record ContagemLoteDto(int SeraEncerrado, int JaEncerrado, int StatusNaoPermite, int SemAcesso, int NaoEncontrado);

/// <summary>Prévia do lote: <c>{ total, contagem, itens }</c>.</summary>
public sealed record PreviaLoteDto(int Total, ContagemLoteDto Contagem, IReadOnlyList<ItemLoteDto> Itens);

/// <summary>Ciclo que não encerrou no lote: <c>{ id, ciclo_codigo, motivo }</c>.</summary>
public sealed record FalhaLoteDto(int Id, string? CicloCodigo, string Motivo);

/// <summary>Resultado do lote: <c>{ encerrados, falhas, ignorados }</c>.</summary>
public sealed record ResultadoLoteDto(int Encerrados, IReadOnlyList<FalhaLoteDto> Falhas, int Ignorados);
