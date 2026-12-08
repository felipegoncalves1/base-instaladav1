using System.Text.Json.Nodes;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.BaseInstalada.Domain.SolicitacoesOe;

namespace Techub.BaseInstalada.Application.SolicitacoesOe;

/// <summary>Mensagens e códigos das Solicitações de Conciliação do OE (bloco B13 — ABI-01/ABI-02).</summary>
public static class SolicitacaoOeMessages
{
    public const string Module = "solicitacoes_oe";

    public const string Recebida = "Solicitação recebida.";
    public const string RecebimentoErro = "Erro ao receber a Solicitação de Conciliação.";

    public const string Desabilitada = "Integração com o OE desabilitada na aplicação de Base Instalada";
    public const string DesabilitadaCodigo = "INTEGRACAO_OE_DESABILITADA";

    public const string CredencialInvalida = "Credencial de integração inválida.";
    public const string CredencialInvalidaCodigo = "CREDENCIAL_INTEGRACAO_INVALIDA";

    public const string EstruturaInvalida = "Solicitação com estrutura inválida.";
    public const string EstruturaInvalidaCodigo = "ESTRUTURA_INVALIDA";

    public const string EmpresaNaoEncontradaCodigo = "EMPRESA_NAO_ENCONTRADA";
    public static string EmpresaNaoEncontrada(string codigo) => $"Empresa não encontrada para o Tenant {codigo}";

    public const string EmpresaNaoAtivaCodigo = "EMPRESA_NAO_ATIVA";
    public static string EmpresaNaoAtiva(string situacaoRotulo) => $"Empresa {situacaoRotulo} na Base Instalada";

    public const string JaDecidida = "Solicitação já decidida na aplicação de Base Instalada";
    public const string JaDecididaCodigo = "SOLICITACAO_JA_DECIDIDA";

    public const string ListarErro = "Erro ao listar as Solicitações do OE.";
    public const string ExportarErro = "Não foi possível exportar as Solicitações do OE.";
    public const string Listadas = "Solicitações do OE listadas.";
    public const string Resumo = "Resumo das Solicitações do OE.";
    public const string DoCicloErro = "Erro ao consultar as Solicitações do OE do ciclo.";

    public const string ConfiguracaoErro = "Erro ao gravar a configuração da integração com o OE.";
    public const string ConfiguracaoCarregada = "Configuração da integração com o OE.";
    public const string ConfiguracaoGravada = "Configuração da integração com o OE gravada.";
    public const string CredenciaisGeradas = "Chave de acesso e segredo de assinatura gerados. Copie agora: eles não aparecem de novo.";
    public const string HabilitadaObrigatoria = "Informe se a integração com o OE está habilitada.";
    public const string HorarioInvalido = "Horário do estado diário inválido. Use HH:mm (00:00 a 23:59).";
    public const string CriptografiaIndisponivel =
        "Não foi possível guardar o segredo de assinatura: a chave de criptografia da aplicação (WEBHOOK_ENCRYPTION_KEY) não está configurada ou é inválida.";

    /// <summary>Texto do aviso no ciclo (ABI-02).</summary>
    public static string AvisoNoCiclo(string numero, string tipoRotulo) => $"Há Solicitação do OE em análise para este ciclo: nº {numero} ({tipoRotulo})";

    // ── Bloco B14: análise (ABI-03) e decisão (ABI-04) ───────────────────────────────────────────────────────────────

    public const string NaoEncontrada = "Solicitação do OE não encontrada.";
    public const string AnaliseCarregada = "Análise da Solicitação do OE.";
    public const string AnaliseErro = "Erro ao carregar a análise da Solicitação do OE.";
    public const string VersaoNaoEncontrada = "Versão da Solicitação do OE não encontrada.";
    public const string DocumentoNaoEncontrado = "Documento da Solicitação do OE não encontrado.";
    public const string DocumentoErro = "Não foi possível abrir o documento da Solicitação do OE.";

    public const string Confirmada = "Solicitação confirmada.";
    public const string Recusada = "Solicitação recusada.";
    public const string Regularizada = "Regularização registrada. O conflito voltou a Em conciliação.";
    public const string DecisaoErro = "Erro ao gravar a decisão da Solicitação do OE.";

    public const string VersaoSubstituidaCodigo = "VERSAO_SUBSTITUIDA";
    public static string VersaoSubstituida(int vigente) => $"Esta versão foi substituída pela versão {vigente}.";

    public const string JaDecididaPorCodigo = "SOLICITACAO_JA_DECIDIDA";
    public static string JaDecididaPor(string? usuario, DateTime? em) =>
        $"Solicitação já decidida por {usuario ?? "outro usuário"} em {em?.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture) ?? "—"}.";

    public const string NaoDecidivelCodigo = "SOLICITACAO_NAO_DECIDIVEL";
    public static string NaoDecidivel(string situacaoRotulo) =>
        $"Só a solicitação Aguardando análise ou Em reanálise pode ser decidida. Esta está {situacaoRotulo}.";

    public const string VerificacaoImpedeCodigo = "VERIFICACAO_IMPEDE";
    public const string VerificacaoImpede = "A confirmação não aconteceu: há verificação que impede. Confira os motivos na análise.";

    public const string CienciaAlertasCodigo = "CIENCIA_ALERTAS";
    public const string CienciaAlertas = "Marque “Li os alertas e confirmo” para confirmar.";

    public const string RegularizacaoFiscalCodigo = "REGULARIZACAO_FISCAL";
    public const string RegularizacaoFiscal = "No cancelamento de ciclo com NF de Envio, marque “Regularização fiscal concluída” e informe a observação.";
    public const string ObservacaoObrigatoria = "Informe a observação da regularização fiscal.";

    public const string MotivoRecusaObrigatorio = "Informe o motivo da recusa.";
    public const string JustificativaRegularizacaoObrigatoria = "Informe a justificativa da regularização.";
    public const int TextoDecisaoMax = 1000;
    public static string TextoLongo(string rotulo) => $"{rotulo} permite no máximo {TextoDecisaoMax} caracteres.";

    public const string NaoPendenteRegularizacaoCodigo = "CONFLITO_NAO_PENDENTE";
    public const string NaoPendenteRegularizacao = "Só o conflito de versão Pendente de regularização pode ter a regularização registrada.";

    /// <summary>"Depende da solicitação nº {Nº}, recusada em {data}: {motivo da recusa}" (ABI-04, dependentes da recusada).</summary>
    public static string MotivoReanalise(string numero, DateTime recusadaEm, string? motivo) =>
        $"Depende da solicitação nº {numero}, recusada em {recusadaEm.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture)}: {motivo}";

    public const string SemCicloNaBaseInstalada = "Sem ciclo na Base Instalada para este Ativo";

    // ── Bloco B15: pedido de correção ao OE (ABI-05) e as movimentações (ABI-06) ──────────────────────────────────────

    public const string CorrecaoPedida = "Correção pedida ao OE. A solicitação ficou Aguardando correção no OE.";
    public const string PedidoCorrecaoCodigo = "PEDIDO_CORRECAO_NAO_DISPONIVEL";
    public const string PedidoCorrecaoSoEmReanalise =
        "O pedido de correção ao OE existe só para solicitações Em reanálise. Fora da reanálise, confirme ou recuse a solicitação.";
    public const string InconsistenciaObrigatoria = "Informe a inconsistência: o que impede a confirmação.";
    public const string OQueCorrigirObrigatorio = "Informe o que corrigir no OE.";
    public static string CampoAfetadoInvalido(string campo) => $"O campo {campo} não faz parte da solicitação.";

    /// <summary>A desistência da Troca de Endereço já efetivada (ABI-06: o destino Ativo ou com operação posterior).</summary>
    public const string MovimentacaoJaEfetivada = "A movimentação já foi efetivada na Base Instalada.";

    /// <summary>A volta a Ativo da origem Em movimentação (ABI-06): não é mudança de status.</summary>
    public const string VoltaAtivoSoPelaDesistencia = "A volta a Ativo só acontece pela desistência da Troca de Endereço.";

    /// <summary>O motivo da recusa da Troca de Endereço resolvida junto com a desistência (ABI-06).</summary>
    public const string MotivoMovimentacaoDesistida = "Movimentação desistida no OE";

    public static string LojaDestinoAusente(string codigo) =>
        $"Cliente {codigo} não existe na Base Instalada. A Troca de Endereço não cria a loja de destino: cadastre a loja, com o Vínculo de Cliente vigente com o Projeto e o Contrato, antes de confirmar.";

    public static string TrocaNaoRecebida(string numero) => $"Depende da solicitação nº {numero}, ainda não recebida.";

    // ── Bloco B14: rotas do middleware (consulta e resultado da conciliação, confirmação de entrega) ───────────────────

    public const string TenantObrigatorioCodigo = "TENANT_OBRIGATORIO";
    public const string TenantObrigatorio = "Informe o código do Tenant no cabeçalho X-Tenant-Id.";
    public const string SolicitacaoNaoEncontradaCodigo = "SOLICITACAO_NAO_ENCONTRADA";
    public static string SolicitacaoNaoEncontrada(string numero, string tenant) => $"Solicitação {numero} não encontrada para o Tenant {tenant}.";
    public const string SemConflitoCodigo = "SEM_CONFLITO_VERSAO";
    public const string SemConflito = "A solicitação não está em conflito de versão.";
    public const string VersaoDecididaDiferenteCodigo = "VERSAO_DECIDIDA_DIFERENTE";
    public static string VersaoDecididaDiferente(int? decidida) => $"A versão decidida na Base Instalada é a {decidida?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "—"}.";
    public const string EventoNaoERespostaCodigo = "EVENTO_NAO_E_RESPOSTA";
    public static string EventoNaoEResposta(string eventId) => $"O evento {eventId} não existe ou não é resposta ao OE.";
    public const string ConsultaRealizada = "Solicitação consultada.";
    public const string ConciliacaoGravada = "Resultado da conciliação gravado.";
    public const string ConciliacaoRepetida = "Resultado da conciliação já recebido (nada mudou).";
    public const string EntregaGravada = "Entrega da resposta ao OE registrada.";
    public const string IntegracaoErro = "Erro na integração com o OE.";
}

/// <summary>Constantes do registro do recebimento em <c>integration_logs</c> e na trilha.</summary>
public static class SolicitacaoOeRecebimento
{
    public const string FlowType = "OE_SOLICITACAO_CONCILIACAO";
    public const string SourceSystem = "NOVO_OE";
    public const string Endpoint = "/api/v1/integracoes/oe/solicitacoes";

    /// <summary>Ação da trilha do recebimento (gravada, repetida, gravada em conflito de versão ou recusada).</summary>
    public const string AcaoTrilha = "recebimento_solicitacao_oe";

    /// <summary>Ação da trilha da chamada recusada pela credencial (sem gravar nada).</summary>
    public const string AcaoCredencialRecusada = "acesso_negado_integracao_oe";

    public const string Gravada = "GRAVADA";
    public const string GravadaSubstituida = "GRAVADA_SUBSTITUIDA";
    public const string GravadaConflito = "GRAVADA_CONFLITO_VERSAO";
    public const string Repetida = "REPETIDA";
    public const string Recusada = "RECUSADA";

    /// <summary>Resultado na trilha (o texto da ABI-01).</summary>
    public static string ResultadoTrilha(string resultado) => resultado switch
    {
        Gravada or GravadaSubstituida => "gravada",
        Repetida => "repetida",
        GravadaConflito => "gravada em conflito de versão",
        _ => "recusada",
    };
}

/// <summary>Cabeçalhos da credencial técnica da rota de entrada (ABI-01).</summary>
public static class IntegracaoOeCabecalhos
{
    /// <summary>Chave de acesso do OE (gerada pela aplicação na habilitação).</summary>
    public const string ChaveAcesso = "x-oe-access-key";

    /// <summary>Assinatura <c>sha256=&lt;hex&gt;</c> do HMAC-SHA256 de <c>"{carimbo}.{corpo}"</c> com o segredo de assinatura.</summary>
    public const string Assinatura = "x-oe-signature";

    /// <summary>Carimbo de tempo da chamada: segundos Unix ou data e hora ISO 8601 com fuso; aceito até 5 minutos de diferença.</summary>
    public const string CarimboTempo = "x-oe-timestamp";

    public static readonly TimeSpan JanelaCarimbo = TimeSpan.FromMinutes(5);
}

/// <summary>Os cabeçalhos e o corpo bruto da chamada à rota de entrada.</summary>
public sealed record SolicitacaoOeChamada(string Corpo, string? ChaveAcesso, string? Assinatura, string? CarimboTempo, string? CorrelationId);

/// <summary>
/// Resultado do recebimento para a rota: o status HTTP e o <c>data</c> do sucesso, ou o erro (com os detalhes). A repetição devolve o mesmo
/// status e o mesmo conteúdo do primeiro recebimento.
/// </summary>
public sealed record SolicitacaoOeRespostaRecebimento(int Status, JsonObject? Data, Techub.Core.Application.Results.Error? Erro);

// ── Fila (ABI-02) ────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>Modos da fila (D-010): Por Projeto (padrão), Por ciclo e Todas.</summary>
public static class SolicitacaoOeModoFila
{
    public const string Projeto = "projeto";
    public const string Ciclo = "ciclo";
    public const string Todas = "todas";

    public static string Resolver(string? modo) => modo?.Trim().ToLowerInvariant() switch
    {
        Ciclo => Ciclo,
        Todas => Todas,
        _ => Projeto,
    };
}

/// <summary>Parâmetros da fila como chegam da tela (texto; vazio = sem filtro).</summary>
public sealed record SolicitacaoOeFilaQuery
{
    public string? Modo { get; init; }

    /// <summary>Situações separadas por vírgula; ausente = o padrão da fila; <c>todas</c> = sem filtro.</summary>
    public string? Situacao { get; init; }

    public string? Tipo { get; init; }
    public string? Indicador { get; init; }
    public string? ProjetoId { get; init; }
    public string? ProjetoCodigo { get; init; }
    public string? Contrato { get; init; }
    public string? Loja { get; init; }
    public string? Ciclo { get; init; }
    public string? NumeroSerie { get; init; }
    public string? Numero { get; init; }

    /// <summary>Busca única do cabeçalho de filtros (contém; ver <see cref="SolicitacaoOeFiltro.Busca"/>).</summary>
    public string? Busca { get; init; }

    public string? AbertaDe { get; init; }
    public string? AbertaAte { get; init; }
    public string? SomenteAtrasadas { get; init; }
    public string? Page { get; init; }
    public string? PageSize { get; init; }
}

/// <summary>Filtro resolvido da fila (repositório).</summary>
public sealed record SolicitacaoOeFiltro
{
    public IReadOnlyList<string>? Situacoes { get; init; }
    public IReadOnlyList<string>? Tipos { get; init; }
    public string? Indicador { get; init; }
    public string? ProjetoCodigo { get; init; }
    public string? Contrato { get; init; }
    public string? Loja { get; init; }
    public string? Ciclo { get; init; }
    public string? NumeroSerie { get; init; }
    public string? Numero { get; init; }

    /// <summary>
    /// Busca única (contém, sem caixa nem acento no SQL Server): Nº da solicitação, Contrato, Código de Terceiros e nome da loja (e o Nome Fantasia e
    /// a Razão Social do Cliente com aquele Código de Terceiros), código e nome do Projeto, ID do Ciclo no OE e código do ciclo (o do cabeçalho e os
    /// dos itens da versão vigente) e números de série (o do item principal, o proposto e os dos itens da versão vigente).
    /// </summary>
    public string? Busca { get; init; }

    public DateTime? AbertaDe { get; init; }

    /// <summary>Exclusivo (o dia seguinte ao "até").</summary>
    public DateTime? AbertaAteExclusivo { get; init; }

    public bool SomenteAtrasadas { get; init; }

    /// <summary>Projetos da abrangência do usuário (nulo = todos os da empresa: "Todos os Projetos da empresa" ou administrador global).</summary>
    public IReadOnlyCollection<int>? Abrangencia { get; init; }

    /// <summary>Agora (São Paulo), para a contagem de 3 dias.</summary>
    public DateTime Agora { get; init; }
}

/// <summary>Uma linha da fila lida do banco, com os indicadores calculados na consulta.</summary>
public sealed class SolicitacaoOeLinha
{
    public int Id { get; init; }
    public string NumeroSolicitacao { get; init; } = string.Empty;
    public int VersaoVigente { get; init; }
    public int? VersaoDecidida { get; init; }
    public string TipoOperacao { get; init; } = string.Empty;
    public string Situacao { get; init; } = string.Empty;
    public DateTime AbertaEm { get; init; }
    public string ResponsavelOeNome { get; init; } = string.Empty;
    public string? ProjetoCodigo { get; init; }
    public int? ProjetoId { get; init; }
    public string? ProjetoNome { get; init; }
    public string? NumeroContrato { get; init; }
    public string? LojaCodigoTerceiros { get; init; }
    public string? LojaNome { get; init; }
    public string? ClienteNomeFantasia { get; init; }
    public string? NumeroSerie { get; init; }
    public int? CicloIdInformado { get; init; }
    public int? CicloId { get; init; }
    public string? CicloCodigo { get; init; }
    public int? CicloAtivoId { get; init; }
    public int? AtivoIdPorSerie { get; init; }
    public string? IdCicloOe { get; init; }
    public bool Obsoleta { get; init; }

    /// <summary>Bloco B15 (ABI-05): a versão vigente chegou depois de um pedido de correção.</summary>
    public bool NovaVersaoAposCorrecao { get; init; }
    public string? ConflitoSituacao { get; init; }
    public string? RespostaSituacao { get; init; }
    public string? DecididaPorNome { get; init; }
    public DateTime? DecididaEm { get; init; }
    public string? MotivoReanalise { get; init; }
    public string? SolicitacaoRelacionada { get; init; }
    public bool Bloqueada { get; init; }
    public bool CadastroAusente { get; init; }
    public bool AlteradaNaBaseInstalada { get; init; }
}

/// <summary>Contadores do topo da fila (ABI-02): cada um é um filtro rápido.</summary>
public sealed record SolicitacaoOeContadoresDto(int AguardandoAnalise, int EmReanalise, int AguardandoCorrecaoOe, int ConflitoVersao, int Atrasadas,
    int FalhaEntrega);

/// <summary>Contadores de um grupo da fila (ABI-02: Aguardando análise, Em reanálise e Atrasadas).</summary>
public sealed record SolicitacaoOeContadoresGrupoDto(int AguardandoAnalise, int EmReanalise, int Atrasadas);

public sealed record SolicitacaoOeIndicadorDto(string Codigo, string Rotulo);

/// <summary>Uma linha da fila (colunas da ABI-02).</summary>
public sealed record SolicitacaoOeItemDto(
    int Id,
    string NumeroSolicitacao,
    int Versao,
    int? VersaoDecidida,
    string TipoOperacao,
    string TipoRotulo,
    string Situacao,
    string SituacaoRotulo,
    int? AtivoId,
    string? NumeroSerie,
    int? CicloId,
    string? CicloCodigo,
    string? IdCicloOe,
    int? ProjetoId,
    string? ProjetoCodigo,
    string? ProjetoNome,
    string? NumeroContrato,
    string? LojaCodigoTerceiros,
    string? LojaNome,
    DateTime AbertaEm,
    int IdadeDias,
    bool Atrasada,
    string ResponsavelOeNome,
    IReadOnlyList<SolicitacaoOeIndicadorDto> Indicadores,
    string? RespostaSituacao,
    string? ConflitoSituacao,
    string? DecididaPorNome,
    DateTime? DecididaEm,
    string? MotivoReanalise,
    string? SolicitacaoRelacionada);

/// <summary>Um grupo da fila (modo Por Projeto ou Por ciclo).</summary>
public sealed record SolicitacaoOeGrupoDto(
    string Chave,
    string Titulo,
    string? Subtitulo,
    bool NaoCadastrado,
    int Total,
    SolicitacaoOeContadoresGrupoDto Contadores,
    IReadOnlyList<SolicitacaoOeItemDto> Itens);

/// <summary>A fila: os contadores do topo e as linhas (agrupadas ou não).</summary>
public sealed record SolicitacaoOeFilaDto(
    string Modo,
    SolicitacaoOeContadoresDto Contadores,
    int Total,
    int Page,
    int PageSize,
    bool LimiteAtingido,
    IReadOnlyList<SolicitacaoOeGrupoDto> Grupos,
    IReadOnlyList<SolicitacaoOeItemDto> Itens);

/// <summary>
/// Resumo para o menu e o cartão da página Início (ABI-02). Bloco B14: <see cref="Proximas"/> — as próximas a analisar (até 3, Aguardando análise ou Em
/// reanálise, na ordem da fila), que o cartão liga à análise (ABI-03).
/// </summary>
public sealed record SolicitacaoOeResumoDto(int AguardandoAnalise, int EmReanalise, int Atrasadas)
{
    public IReadOnlyList<SolicitacaoOeProximaDto> Proximas { get; init; } = [];
}

/// <summary>Uma solicitação a analisar no cartão da página Início (bloco B14): o link leva à análise.</summary>
public sealed record SolicitacaoOeProximaDto(int Id, string NumeroSolicitacao, string TipoRotulo, string SituacaoRotulo, int IdadeDias, bool Atrasada);

/// <summary>Solicitação não decidida do ciclo (o aviso na tela do ciclo — ABI-02).</summary>
public sealed record SolicitacaoOeDoCicloDto(int Id, string NumeroSolicitacao, int Versao, string TipoOperacao, string TipoRotulo, string Situacao,
    string SituacaoRotulo, string Aviso);

// ── Configuração da integração (ABI-01) ──────────────────────────────────────────────────────────────────────────────

/// <summary>A configuração da integração com o OE, sem a chave e o segredo.</summary>
public sealed record IntegracaoOeConfiguracaoDto(bool Habilitada, bool CredenciaisGeradas, DateTime? CredenciaisGeradasEm, string HorarioEstadoDiario);

/// <summary>A chave de acesso e o segredo de assinatura, mostrados uma vez, na geração.</summary>
public sealed record IntegracaoOeCredenciaisDto(string ChaveAcesso, string SegredoAssinatura);

/// <summary>Resposta da gravação da configuração: a configuração e, quando gerados agora, a chave e o segredo.</summary>
public sealed record IntegracaoOeGravacaoDto(IntegracaoOeConfiguracaoDto Configuracao, IntegracaoOeCredenciaisDto? Credenciais);

/// <summary>Corpo da gravação da configuração.</summary>
public sealed record IntegracaoOeConfiguracaoInput(bool? Habilitada, string? HorarioEstadoDiario);

// ── Repositório ──────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>A empresa do código do Tenant (sem filtro de empresa: a chamada técnica não tem sessão).</summary>
public sealed record EmpresaDoTenant(int Id, string Codigo, string Status);

/// <summary>Situação de uma solicitação citada como dependência.</summary>
public sealed record SolicitacaoOeReferencia(int Id, string NumeroSolicitacao, string Situacao, int? VersaoDecidida, string? MotivoDecisao, string TipoOperacao);

/// <summary>Leituras e gravações das Solicitações de Conciliação (bloco B13).</summary>
public interface ISolicitacaoOeRepository
{
    /// <summary>A empresa (não excluída) com o código, sem diferenciar maiúsculas.</summary>
    Task<EmpresaDoTenant?> FindEmpresaPorCodigoAsync(string codigo, CancellationToken cancellationToken = default);

    /// <summary>A solicitação da empresa ativa com o Nº (rastreada).</summary>
    Task<SolicitacaoOe?> FindPorNumeroAsync(string numero, CancellationToken cancellationToken = default);

    /// <summary>A versão da solicitação (rastreada).</summary>
    Task<SolicitacaoOeVersao?> FindVersaoAsync(int solicitacaoId, int versao, CancellationToken cancellationToken = default);

    /// <summary>As solicitações da empresa ativa com os Nºs informados.</summary>
    Task<IReadOnlyList<SolicitacaoOeReferencia>> ListPorNumerosAsync(IReadOnlyCollection<string> numeros, CancellationToken cancellationToken = default);

    /// <summary>Há desistência recebida para a Troca de Endereço deste Nº?</summary>
    Task<bool> ExisteDesistenciaParaAsync(string numeroTrocaEndereco, CancellationToken cancellationToken = default);

    /// <summary>O código do Projeto do ciclo da empresa ativa (nulo se o ciclo não existe ou não tem Projeto).</summary>
    Task<string?> FindProjetoCodigoDoCicloAsync(int cicloId, CancellationToken cancellationToken = default);

    void Add(SolicitacaoOe solicitacao);

    void Add(SolicitacaoOeVersao versao);

    void Add(SolicitacaoOeItem item);

    void Add(SolicitacaoOeDependencia dependencia);

    void AddLog(IntegrationLog log);

    /// <summary>Descarta o pendente do contexto (gravação desfeita ou registro que falhou).</summary>
    void DiscardChanges();

    /// <summary>As linhas da fila (ordem padrão: atrasadas primeiro, da mais antiga para a mais nova), com o total.</summary>
    Task<(IReadOnlyList<SolicitacaoOeLinha> Linhas, int Total)> ListAsync(SolicitacaoOeFiltro filtro, int skip, int take,
        CancellationToken cancellationToken = default);

    /// <summary>Os contadores do topo sobre o filtro (sem situação, indicador e "somente atrasadas" — eles são os filtros rápidos).</summary>
    Task<SolicitacaoOeContadoresDto> ContarAsync(SolicitacaoOeFiltro filtro, CancellationToken cancellationToken = default);

    /// <summary>Solicitações não decididas do ciclo ou do Ativo dele (o aviso no ciclo).</summary>
    Task<IReadOnlyList<SolicitacaoOeLinha>> ListNaoDecididasDoCicloAsync(int cicloId, CancellationToken cancellationToken = default);

    /// <summary>O código do Projeto da empresa ativa (nulo se não existe).</summary>
    Task<string?> FindProjetoCodigoAsync(int projetoId, CancellationToken cancellationToken = default);
}
