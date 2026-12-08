using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.SolicitacoesOe;

namespace Techub.BaseInstalada.Application.SolicitacoesOe;

// ── Análise (ABI-03) e decisão (ABI-04) — bloco B14 ─────────────────────────────────────────────────────────────────────

/// <summary>Resultado de cada verificação da análise (ABI-03): Impede (o Confirmar fica desabilitado) ou Alerta.</summary>
public static class SolicitacaoOeResultadoVerificacao
{
    public const string Impede = "IMPEDE";
    public const string Alerta = "ALERTA";
}

/// <summary>Códigos das verificações da análise (ABI-03, Bloco 2), na ordem da tabela da história.</summary>
public static class SolicitacaoOeVerificacaoCodigo
{
    public const string VersaoVigente = "VERSAO_VIGENTE";
    public const string DependenciaNaoDecidida = "DEPENDENCIA_NAO_DECIDIDA";
    public const string DependenciaRecusada = "DEPENDENCIA_RECUSADA";
    public const string MovimentacaoObsoleta = "MOVIMENTACAO_OBSOLETA";
    public const string CadastroACriar = "CADASTRO_A_CRIAR";
    public const string CadastroInsuficiente = "CADASTRO_INSUFICIENTE";
    public const string TransicaoForaDaTabela = "TRANSICAO_FORA_DA_TABELA";
    public const string CampoObrigatorio = "CAMPO_OBRIGATORIO";
    public const string CoerenciaDatas = "COERENCIA_DATAS";
    public const string CicloVigente = "CICLO_VIGENTE";
    public const string SerieEmUso = "SERIE_EM_USO";
    public const string CicloEncerrado = "CICLO_ENCERRADO";
    public const string LojaVinculo = "LOJA_VINCULO";
    public const string ProjetoNaoAtivo = "PROJETO_NAO_ATIVO";
    public const string ContratoNaoAtivo = "CONTRATO_NAO_ATIVO";
    public const string ContratoVencido = "CONTRATO_VENCIDO";
    public const string AtivoStatus = "ATIVO_STATUS";
    public const string CancelamentoComNf = "CANCELAMENTO_COM_NF";
    public const string AlteradaNaBaseInstalada = "ALTERADA_NA_BASE_INSTALADA";
    public const string Atrasada = "ATRASADA";

    // Fora da tabela da história, mas necessárias para a confirmação não falhar sem explicação:
    /// <summary>O ciclo da aplicação citado pelo OE não existe (ou o OE não informou o ciclo).</summary>
    public const string CicloNaoEncontrado = "CICLO_NAO_ENCONTRADO";

    /// <summary>Valor que a operação da aplicação recusaria (chave de acesso, Contrato de outro Projeto, ciclo substituído que não está Ativo…).</summary>
    public const string ValorInvalido = "VALOR_INVALIDO";
}

/// <summary>
/// Bloco B15 (ABI-06): a operação que a confirmação executa, quando não é a direta do tipo — as movimentações usam as operações da ABI-08 e da ABI-09
/// (<c>CicloService</c>), e a desistência depende da Troca de Endereço relacionada.
/// </summary>
public static class SolicitacaoOeOperacao
{
    /// <summary>A Troca de Endereço (ABI-08: a origem a Em movimentação e o destino na loja nova).</summary>
    public const string TrocaEndereco = "TROCA_ENDERECO";

    /// <summary>O encerramento da origem Em movimentação (a conclusão da ABI-08, com o destino Ativo).</summary>
    public const string ConclusaoTrocaEndereco = "CONCLUSAO_TROCA_ENDERECO";

    /// <summary>Em movimentação → Em processo de devolução (a conversão em devolução da ABI-08).</summary>
    public const string ConversaoDevolucao = "CONVERSAO_DEVOLUCAO";

    /// <summary>A mudança de Contrato ou de Projeto a partir de Ativo (ABI-09: ciclo encerrado e ciclo novo).</summary>
    public const string MudancaVinculoComCicloNovo = "MUDANCA_VINCULO_CICLO_NOVO";

    /// <summary>A mudança de vínculo em Pendente ou Em implantação (ABI-04: no próprio ciclo).</summary>
    public const string MudancaVinculoNoCiclo = "MUDANCA_VINCULO_NO_CICLO";

    /// <summary>Desistência de Troca de Endereço não decidida: nada muda nos ciclos e a Troca fica Recusada na mesma ação.</summary>
    public const string DesistenciaRecusaTroca = "DESISTENCIA_RECUSA_TROCA";

    /// <summary>Desistência de Troca de Endereço recusada: confirmada sem alterar dados.</summary>
    public const string DesistenciaSemAlteracao = "DESISTENCIA_SEM_ALTERACAO";

    /// <summary>Desistência de Troca de Endereço confirmada e não efetivada: a desistência da ABI-08 (a origem volta a Ativo, o destino a Cancelado).</summary>
    public const string DesistenciaDesfazTroca = "DESISTENCIA_DESFAZ_TROCA";
}

/// <summary>Situação de cada linha da comparação (ABI-03, Bloco 1).</summary>
public static class SolicitacaoOeSituacaoCampo
{
    public const string Muda = "MUDA";
    public const string Igual = "IGUAL";
    public const string Divergente = "DIVERGENTE";

    public static string Label(string situacao) => situacao switch
    {
        Muda => "Muda",
        Igual => "Igual",
        Divergente => "Divergente",
        _ => situacao,
    };
}

/// <summary>Os cadastros que a confirmação cria (ABI-04, "Cadastros criados na confirmação") e a situação de cada um na prévia (ABI-03).</summary>
public static class SolicitacaoOeCadastro
{
    public const string Projeto = "PROJETO";
    public const string Contrato = "CONTRATO";
    public const string Aditivo = "ADITIVO";
    public const string Loja = "LOJA";
    public const string VinculoCliente = "VINCULO_CLIENTE";
    public const string Modelo = "MODELO";
    public const string Ativo = "ATIVO";

    public const string Existe = "EXISTE";
    public const string Criar = "CRIAR";
    public const string Insuficiente = "INSUFICIENTE";

    /// <summary>O nome do cadastro nas mensagens ("Projeto PRJ01 não existe na Base Instalada…", "Cliente 000244/04 …").</summary>
    public static string Rotulo(string cadastro) => cadastro switch
    {
        Projeto => "Projeto",
        Contrato => "Contrato",
        Aditivo => "Aditivo",
        Loja => "Cliente",
        VinculoCliente => "Vínculo de Cliente",
        Modelo => "Modelo",
        Ativo => "Ativo",
        _ => cadastro,
    };
}

/// <summary>Papel de cada ciclo envolvido (o mesmo nome do <c>estadosOperacionais</c> da resposta ao OE).</summary>
public static class SolicitacaoOePapelCiclo
{
    public const string Ciclo = "ciclo";
    public const string Novo = "novo";
    public const string Substituido = "substituido";
    public const string Origem = "origem";
    public const string Destino = "destino";

    public static string Label(string papel) => papel switch
    {
        Ciclo => "Ciclo",
        Novo => "Ciclo novo",
        Substituido => "Ciclo substituído",
        Origem => "Ciclo de origem",
        Destino => "Ciclo de destino",
        _ => papel,
    };
}

public sealed record SolicitacaoOeVerificacaoDto(string Codigo, string Resultado, string Mensagem, string? Link);

public sealed record SolicitacaoOeLinhaComparacaoDto(string Campo, string Rotulo, string? AntesOe, string? Atual, string? Proposto, string Situacao,
    string SituacaoRotulo);

public sealed record SolicitacaoOeBlocoComparacaoDto(string Chave, string Titulo, int? CicloId, string? CicloCodigo,
    IReadOnlyList<SolicitacaoOeLinhaComparacaoDto> Linhas);

public sealed record SolicitacaoOeDadoDto(string Rotulo, string? Valor);

public sealed record SolicitacaoOeDiferencaDto(string Rotulo, string? NaBaseInstalada, string? Recebido);

/// <summary>Uma linha da prévia dos cadastros (ABI-03): o que existe (com as diferenças só como informação), o que será criado e o que falta.</summary>
public sealed record SolicitacaoOeCadastroPreviaDto(string Cadastro, string Rotulo, string Valor, string Situacao, int? Id,
    IReadOnlyList<SolicitacaoOeDadoDto> Dados, IReadOnlyList<string> Motivos, IReadOnlyList<SolicitacaoOeDiferencaDto> Diferencas, string? Link);

public sealed record SolicitacaoOeOpcaoDto(int Id, string Nome);

public sealed record SolicitacaoOeCicloEnvolvidoDto(string Papel, string PapelRotulo, int? Id, string? CicloCodigo, string? Status, string? StatusRotulo,
    string? IdCicloOe, bool Existe);

public sealed record SolicitacaoOeRefDto(int? Id, string? Codigo, string? Nome);

public sealed record SolicitacaoOeRespostaDto(string Situacao, string Rotulo, string? EventoId, DateTime? EntregueEm, int Tentativas, string? UltimaFalha);

public sealed record SolicitacaoOeDecisaoDto(string Decisao, string Rotulo, int? Versao, string? DecididaPorNome, string? DecididaPorLogin,
    DateTime? DecididaEm, string? Motivo);

public sealed record SolicitacaoOeDivergenciaDto(string Campo, string? NaBaseInstalada, string? Proposto);

public sealed record SolicitacaoOeConflitoDto(string Situacao, string Rotulo, int? VersaoOe, IReadOnlyList<SolicitacaoOeDivergenciaDto> Divergencias,
    DateTime? AtualizadoEm, string? RegularizadaPorNome, DateTime? RegularizadaEm, string? Justificativa);

public sealed record SolicitacaoOeDependenciaDto(int? Id, string NumeroSolicitacao, string? TipoOperacao, string? TipoRotulo, string? Situacao,
    string? SituacaoRotulo, DateTime? DecididaEm, bool Recebida);

public sealed record SolicitacaoOeDependenciasDto(IReadOnlyList<SolicitacaoOeDependenciaDto> DependeDe, IReadOnlyList<SolicitacaoOeDependenciaDto> Dependentes,
    string? Ordem);

public sealed record SolicitacaoOeCampoAlteradoDto(string Campo, string? Anterior, string? Novo);

public sealed record SolicitacaoOeAlteracaoDto(DateTime Em, string Evento, string? Usuario, string? Registro, IReadOnlyList<SolicitacaoOeCampoAlteradoDto> Campos);

public sealed record SolicitacaoOeDocumentoDto(int Indice, string Tipo, string Rotulo, string? NomeArquivo);

public sealed record SolicitacaoOeVersaoDto(int Versao, string Situacao, string SituacaoRotulo, DateTime RegistradaEm, DateTime RecebidaEm, string ResponsavelNome,
    IReadOnlyList<string> CamposAlterados, bool Aberta);

public sealed record SolicitacaoOeHistoricoDto(DateTime Em, string Tipo, string Descricao, string? Usuario, SolicitacaoOeRespostaDto? Entrega);

public sealed record SolicitacaoOeEstadoPrevalecerDto(bool SemCiclo, string? Mensagem, IReadOnlyList<SolicitacaoOeCicloEnvolvidoDto> Ciclos);

/// <summary>
/// O que a tela oferece (o servidor confere de novo em cada rota). Bloco B15: "Pedir correção ao OE" só Em reanálise (ABI-05) e o efeito da confirmação
/// quando depende do caso (ABI-06 — a desistência, as saídas de Em movimentação, a mudança de vínculo a partir de Ativo).
/// </summary>
public sealed record SolicitacaoOeAcoesDto(bool PodeDecidir, bool PodeRegularizar, bool PodePedirCorrecao, bool ExigeCienciaAlertas,
    bool ExigeRegularizacaoFiscal, int? CicloParaIniciarDevolucao, string? EfeitoConfirmacao);

/// <summary>Bloco B15 (ABI-05): o último pedido de correção ao OE (a inconsistência, o que corrigir, os campos afetados, quem e quando).</summary>
public sealed record SolicitacaoOePedidoCorrecaoDto(string? Inconsistencia,
    [property: System.Text.Json.Serialization.JsonPropertyName("o_que_corrigir")] string? OQueCorrigir, IReadOnlyList<SolicitacaoOeCampoDto> CamposAfetados,
    string? SolicitadaPorNome, DateTime? SolicitadaEm);

/// <summary>Um campo dos dados propostos (a seleção dos campos afetados no pedido de correção — ABI-05).</summary>
public sealed record SolicitacaoOeCampoDto(string Campo, string Rotulo);

/// <summary>A análise de uma Solicitação de Conciliação (ABI-03): cabeçalho e os sete blocos.</summary>
public sealed record SolicitacaoOeAnaliseDto(
    int Id,
    string NumeroSolicitacao,
    int Versao,
    int VersaoVigente,
    int? VersaoDecidida,
    bool SomenteLeitura,
    string TipoOperacao,
    string TipoRotulo,
    string Situacao,
    string SituacaoRotulo,
    IReadOnlyList<SolicitacaoOeIndicadorDto> Indicadores,
    DateTime AbertaEm,
    int IdadeDias,
    bool Atrasada,
    string ResponsavelOeNome,
    string ResponsavelOeLogin,
    string? Justificativa,
    string? SolicitacaoRelacionada,
    string? MotivoReanalise,
    int? SolicitacaoRecusadaId,
    SolicitacaoOeRefDto? Projeto,
    SolicitacaoOeRefDto? Contrato,
    SolicitacaoOeRefDto? Loja,
    SolicitacaoOeRefDto? Ativo,
    IReadOnlyList<SolicitacaoOeCicloEnvolvidoDto> Ciclos,
    SolicitacaoOeRespostaDto? Resposta,
    SolicitacaoOeDecisaoDto? Decisao,
    SolicitacaoOeConflitoDto? Conflito,
    IReadOnlyList<SolicitacaoOeBlocoComparacaoDto> Comparacao,
    IReadOnlyList<SolicitacaoOeVerificacaoDto> Verificacoes,
    bool PodeConfirmar,
    IReadOnlyList<string> MotivosQueImpedem,
    IReadOnlyList<SolicitacaoOeCadastroPreviaDto> Cadastros,
    IReadOnlyList<SolicitacaoOeOpcaoDto> TiposAtivo,
    int? TipoAtivoId,
    SolicitacaoOeDependenciasDto Dependencias,
    IReadOnlyList<SolicitacaoOeAlteracaoDto> Alteracoes,
    IReadOnlyList<SolicitacaoOeDocumentoDto> Documentos,
    int? CicloDocumentoAtualId,
    IReadOnlyList<SolicitacaoOeVersaoDto> Versoes,
    IReadOnlyList<SolicitacaoOeHistoricoDto> Historico,
    SolicitacaoOeEstadoPrevalecerDto EstadoQueDevePrevalecer,
    SolicitacaoOeAcoesDto Acoes,
    SolicitacaoOePedidoCorrecaoDto? PedidoCorrecao,
    IReadOnlyList<SolicitacaoOeCampoDto> CamposDaSolicitacao);

/// <summary>Corpo da confirmação (ABI-04): a versão analisada, a ciência dos alertas, a regularização fiscal do cancelamento com NF e o Tipo de Ativo do Modelo a criar.</summary>
public sealed record SolicitacaoOeConfirmarInput
{
    public int? Versao { get; init; }
    public bool? CienteAlertas { get; init; }
    public bool? RegularizacaoFiscal { get; init; }
    public string? Observacao { get; init; }
    public int? TipoAtivoId { get; init; }
}

/// <summary>Corpo da recusa (ABI-04): a versão analisada e o motivo (obrigatório).</summary>
public sealed record SolicitacaoOeRecusarInput
{
    public int? Versao { get; init; }
    public string? Motivo { get; init; }
}

/// <summary>
/// Bloco B15 (ABI-05): corpo do pedido de correção ao OE — a versão analisada, a inconsistência e o que corrigir (obrigatórios, até 1000 caracteres) e
/// os campos afetados (opcional; os nomes dos campos dos dados propostos).
/// </summary>
public sealed record SolicitacaoOePedirCorrecaoInput
{
    public int? Versao { get; init; }
    public string? Inconsistencia { get; init; }

    [System.Text.Json.Serialization.JsonPropertyName("o_que_corrigir")]
    public string? OQueCorrigir { get; init; }

    public IReadOnlyList<string>? CamposAfetados { get; init; }
}

/// <summary>Corpo do registro da regularização do conflito de versão (ABI-04): a justificativa (obrigatória).</summary>
public sealed record SolicitacaoOeRegularizarInput
{
    public string? Justificativa { get; init; }
}

/// <summary>Resposta da decisão: a solicitação como ficou, a resposta ao OE e os ciclos envolvidos (inclusive os criados).</summary>
public sealed record SolicitacaoOeDecididaDto(int Id, string NumeroSolicitacao, string Situacao, string SituacaoRotulo, string? Decisao,
    string? RespostaSituacao, string? RespostaEventoId, IReadOnlyList<SolicitacaoOeCicloEnvolvidoDto> Ciclos, int? CicloParaIniciarDevolucao,
    IReadOnlyList<string> Reanalise);

// ── Leituras da análise e da decisão (Data) ──────────────────────────────────────────────────────────────────────────

public sealed record AtivoDaAnalise(int Id, string? NumeroSerie, string Status, int? ModeloId, string? PartNumber, string Descricao, DateTime UpdatedAt);

public sealed record LojaDaAnalise(int Id, string? CodigoTerceiros, string RazaoSocial, string? NomeFantasia, string Status, string? Cnpj, string? Endereco,
    string? Numero, string? Complemento, string? Bairro, string? Cidade, string? Uf, string? Cep)
{
    public string Nome => string.IsNullOrWhiteSpace(NomeFantasia) ? RazaoSocial : NomeFantasia;
}

public sealed record ProjetoDaAnalise(int Id, string Codigo, string Nome, string Status, DateTime? DataInicio, DateTime? DataFim);

public sealed record ContratoDaAnalise(int Id, int ProjetoId, string Numero, string Tipo, string Status, DateTime? DataFim, int? ContratoPaiId);

public sealed record ModeloDaAnalise(int Id, string? PartNumber, string? CodigoProduto, string Nome, int TipoAtivoId);

/// <summary>Um ciclo citado pelo OE, com os cadastros dele (sem rastreamento).</summary>
public sealed record CicloDaAnalise(BaseInstaladaCiclo Ciclo, AtivoDaAnalise? Ativo, LojaDaAnalise? Loja, ProjetoDaAnalise? Projeto,
    ContratoDaAnalise? Contrato, ContratoDaAnalise? Aditivo);

/// <summary>O Ativo pelo número de série (ou pelo id), com o ciclo vigente dele (em qualquer empresa — a regra do ciclo único da inclusão).</summary>
public sealed record AtivoPorSerie(int Id, string? NumeroSerie, string Status, int? ModeloId, string Descricao, int? CicloVigenteId, string? CicloVigenteCodigo);

public sealed record EventoDaAnalise(string EventId, string EventType, string AggregateType, int? AggregateId, DateTime OccurredAt, string? Usuario,
    string PayloadJson);

public sealed record TrilhaDaSolicitacao(DateTime Em, string Acao, string Resultado, string? Usuario, string? NewValues);

public sealed record RespostaRegistrada(string EventId, string EventType, DateTime OccurredAt, int Entregas, int Tentativas, string? UltimaFalha);

/// <summary>Leituras e gravações da análise (ABI-03) e da decisão (ABI-04) das Solicitações de Conciliação (bloco B14).</summary>
public interface ISolicitacaoOeAnaliseRepository
{
    /// <summary>A solicitação da empresa ativa (rastreada).</summary>
    Task<SolicitacaoOe?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>A solicitação está na abrangência (a mesma regra da fila — ABI-02)? Nulo = todos os Projetos da empresa.</summary>
    Task<bool> NaAbrangenciaAsync(int id, IReadOnlyCollection<int>? abrangencia, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SolicitacaoOeVersao>> ListVersoesAsync(int solicitacaoId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SolicitacaoOeItem>> ListItensAsync(int solicitacaoId, int versao, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SolicitacaoOeDependencia>> ListDependenciasAsync(int solicitacaoId, int versao, CancellationToken cancellationToken = default);

    /// <summary>As solicitações da empresa ativa com os Nºs (sem rastreamento).</summary>
    Task<IReadOnlyList<SolicitacaoOe>> ListPorNumerosAsync(IReadOnlyCollection<string> numeros, CancellationToken cancellationToken = default);

    /// <summary>As solicitações da empresa ativa cuja versão vigente depende ("Depende de") do Nº (rastreadas: a recusa as passa a Em reanálise).</summary>
    Task<IReadOnlyList<SolicitacaoOe>> ListDependentesAsync(string numero, CancellationToken cancellationToken = default);

    /// <summary>O Nº da desistência recebida para a Troca de Endereço (nulo = nenhuma).</summary>
    Task<string?> FindDesistenciaDeAsync(string numeroTroca, CancellationToken cancellationToken = default);

    Task<CicloDaAnalise?> FindCicloAsync(int cicloId, CancellationToken cancellationToken = default);

    Task<ProjetoDaAnalise?> FindProjetoPorCodigoAsync(string codigo, CancellationToken cancellationToken = default);

    Task<ProjetoDaAnalise?> FindProjetoPorIdAsync(int projetoId, CancellationToken cancellationToken = default);

    Task<ContratoDaAnalise?> FindContratoPorNumeroAsync(int projetoId, string numero, CancellationToken cancellationToken = default);

    Task<LojaDaAnalise?> FindLojaPorCodigoAsync(string codigoTerceiros, CancellationToken cancellationToken = default);

    Task<ModeloDaAnalise?> FindModeloPorPartNumberAsync(string partNumber, CancellationToken cancellationToken = default);

    Task<AtivoPorSerie?> FindAtivoPorSerieAsync(string numeroSerie, CancellationToken cancellationToken = default);

    Task<AtivoPorSerie?> FindAtivoAsync(int ativoId, CancellationToken cancellationToken = default);

    /// <summary>Fabricantes (não excluídos) da empresa ativa.</summary>
    Task<IReadOnlyList<SolicitacaoOeOpcaoDto>> ListFabricantesAsync(CancellationToken cancellationToken = default);

    /// <summary>Tecnologias de Equipamento (não excluídas) da empresa ativa.</summary>
    Task<IReadOnlyList<SolicitacaoOeOpcaoDto>> ListTecnologiasAsync(CancellationToken cancellationToken = default);

    /// <summary>Tipos de Ativo Ativos da empresa ativa (a escolha do Tipo de Ativo do Modelo a criar — ABI-03 [proposta]).</summary>
    Task<IReadOnlyList<SolicitacaoOeOpcaoDto>> ListTiposAtivoAsync(CancellationToken cancellationToken = default);

    /// <summary>As vigências dos Vínculos de Cliente da loja no Projeto (Ativos e Encerrados).</summary>
    Task<IReadOnlyList<VinculoVigencia>> ListVinculosAsync(int lojaId, int projetoId, CancellationToken cancellationToken = default);

    /// <summary>Os eventos de domínio dos ciclos e dos Ativos depois da data (ABI-03, Bloco 4), em ordem.</summary>
    Task<IReadOnlyList<EventoDaAnalise>> ListEventosAsync(IReadOnlyCollection<int> cicloIds, IReadOnlyCollection<int> ativoIds, DateTime desde,
        CancellationToken cancellationToken = default);

    /// <summary>A trilha da solicitação (recebimentos, decisões, reanálises, conciliações, regularizações e entregas), em ordem.</summary>
    Task<IReadOnlyList<TrilhaDaSolicitacao>> ListTrilhaAsync(int solicitacaoId, CancellationToken cancellationToken = default);

    /// <summary>As respostas ao OE (eventos do agregado <c>solicitacao_oe</c>) com as entregas aos webhooks.</summary>
    Task<IReadOnlyList<RespostaRegistrada>> ListRespostasAsync(int solicitacaoId, CancellationToken cancellationToken = default);

    Task<(string? Nome, string? Login)> FindUsuarioAsync(int userId, CancellationToken cancellationToken = default);

    Task<string?> FindCodigoEmpresaAsync(int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>A solicitação cuja última resposta ao OE é o evento (em qualquer empresa — a confirmação de entrega não informa o Tenant), rastreada.</summary>
    Task<SolicitacaoOe?> FindPorRespostaEventoAsync(string eventId, CancellationToken cancellationToken = default);
}
