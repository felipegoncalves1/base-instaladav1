namespace Techub.BaseInstalada.Domain.SolicitacoesOe;

/// <summary>Situações da Solicitação de Conciliação na aplicação (ABI-02, "Situações da solicitação na aplicação").</summary>
public static class SolicitacaoOeSituacao
{
    public const string AguardandoAnalise = "AGUARDANDO_ANALISE";
    public const string EmReanalise = "EM_REANALISE";
    public const string AguardandoCorrecaoOe = "AGUARDANDO_CORRECAO_OE";
    public const string Confirmada = "CONFIRMADA";
    public const string Recusada = "RECUSADA";
    public const string ConflitoVersao = "CONFLITO_VERSAO";

    public static readonly IReadOnlyList<string> Todas = [AguardandoAnalise, EmReanalise, AguardandoCorrecaoOe, Confirmada, Recusada, ConflitoVersao];

    /// <summary>Filtro padrão da fila (ABI-02): Aguardando análise, Em reanálise, Aguardando correção no OE e Conflito de versão.</summary>
    public static readonly IReadOnlyList<string> PadraoDaFila = [AguardandoAnalise, EmReanalise, AguardandoCorrecaoOe, ConflitoVersao];

    /// <summary>Não decidida: a solicitação ainda pode ser decidida (o aviso no ciclo e a dependência que bloqueia).</summary>
    public static readonly IReadOnlyList<string> NaoDecididas = [AguardandoAnalise, EmReanalise, AguardandoCorrecaoOe];

    public static bool IsValid(string? situacao) => situacao is not null && Todas.Contains(situacao);

    /// <summary>Confirmada ou Recusada (a contagem de "Atrasada" para; a versão nova vira conflito de versão).</summary>
    public static bool Decidida(string situacao) => situacao is Confirmada or Recusada;

    public static string Label(string? situacao) => situacao switch
    {
        AguardandoAnalise => "Aguardando análise",
        EmReanalise => "Em reanálise",
        AguardandoCorrecaoOe => "Aguardando correção no OE",
        Confirmada => "Confirmada",
        Recusada => "Recusada",
        ConflitoVersao => "Conflito de versão",
        _ => situacao ?? string.Empty,
    };
}

/// <summary>Tipos da operação da Solicitação de Conciliação (ABI-01, "Tipos da operação e dados propostos").</summary>
public static class SolicitacaoOeTipo
{
    public const string InclusaoCiclo = "INCLUSAO_CICLO";
    public const string MudancaStatus = "MUDANCA_STATUS";
    public const string Devolucao = "DEVOLUCAO";
    public const string Encerramento = "ENCERRAMENTO";
    public const string Cancelamento = "CANCELAMENTO";
    public const string TrocaTecnica = "TROCA_TECNICA";
    public const string RetiradaCobranca = "RETIRADA_COBRANCA";
    public const string CorrecaoDados = "CORRECAO_DADOS";
    public const string MudancaVinculo = "MUDANCA_VINCULO";
    public const string TrocaEndereco = "TROCA_ENDERECO";
    public const string DesistenciaTrocaEndereco = "DESISTENCIA_TROCA_ENDERECO";

    public static readonly IReadOnlyList<string> Todos =
    [
        InclusaoCiclo, MudancaStatus, Devolucao, Encerramento, Cancelamento, TrocaTecnica, RetiradaCobranca, CorrecaoDados, MudancaVinculo,
        TrocaEndereco, DesistenciaTrocaEndereco,
    ];

    /// <summary>Operações de dois ciclos: a solicitação fica no grupo do ciclo de origem na fila "Por ciclo" (ABI-02).</summary>
    public static readonly IReadOnlyList<string> DoisCiclos = [TrocaEndereco, TrocaTecnica, MudancaVinculo];

    public static bool IsValid(string? tipo) => tipo is not null && Todos.Contains(tipo);

    public static string Label(string? tipo) => tipo switch
    {
        InclusaoCiclo => "Inclusão de ciclo",
        MudancaStatus => "Mudança de status",
        Devolucao => "Devolução",
        Encerramento => "Encerramento",
        Cancelamento => "Cancelamento",
        TrocaTecnica => "Troca técnica",
        RetiradaCobranca => "Retirada da cobrança",
        CorrecaoDados => "Correção de dados",
        MudancaVinculo => "Mudança de vínculo",
        TrocaEndereco => "Troca de Endereço",
        DesistenciaTrocaEndereco => "Desistência da Troca de Endereço",
        _ => tipo ?? string.Empty,
    };
}

/// <summary>Situação de cada versão recebida.</summary>
public static class SolicitacaoOeVersaoSituacao
{
    /// <summary>A versão vigente (a única que pode ser decidida).</summary>
    public const string Vigente = "VIGENTE";

    /// <summary>Substituída por uma versão maior (ou recebida fora de ordem, menor que a vigente).</summary>
    public const string Substituida = "SUBSTITUIDA";

    /// <summary>Versão nova de uma solicitação já decidida (D-005, Q-022): gravada sem nova decisão.</summary>
    public const string ConflitoVersao = "CONFLITO_VERSAO";

    public static readonly IReadOnlyList<string> Todas = [Vigente, Substituida, ConflitoVersao];

    public static string Label(string? situacao) => situacao switch
    {
        Vigente => "Vigente",
        Substituida => "Substituída",
        ConflitoVersao => "Conflito de versão",
        _ => situacao ?? string.Empty,
    };
}

/// <summary>Papel do item nas operações de dois ciclos (opcional; sem papel, o primeiro item é o principal).</summary>
public static class SolicitacaoOeItemPapel
{
    public const string Origem = "ORIGEM";
    public const string Destino = "DESTINO";
    public const string Substituido = "SUBSTITUIDO";
    public const string Novo = "NOVO";

    public static readonly IReadOnlyList<string> Todos = [Origem, Destino, Substituido, Novo];

    /// <summary>O papel do ciclo de origem (o grupo da fila "Por ciclo" — ABI-02).</summary>
    public static bool EhOrigem(string? papel) => papel is Origem or Substituido;
}

/// <summary>Tipo da dependência gravada.</summary>
public static class SolicitacaoOeDependenciaTipo
{
    /// <summary>"Depende de": bloqueia até a outra chegar e ser decidida.</summary>
    public const string Dependencia = "DEPENDENCIA";

    /// <summary>Troca de Endereço relacionada da desistência: bloqueia só até a Troca de Endereço chegar.</summary>
    public const string Relacionada = "RELACIONADA";

    public static readonly IReadOnlyList<string> Todos = [Dependencia, Relacionada];
}

/// <summary>Situação do conflito de versão (ABI-02/ABI-04).</summary>
public static class SolicitacaoOeConflito
{
    public const string EmConciliacao = "EM_CONCILIACAO";
    public const string Conciliado = "CONCILIADO";
    public const string PendenteRegularizacao = "PENDENTE_REGULARIZACAO";

    public static readonly IReadOnlyList<string> Todos = [EmConciliacao, Conciliado, PendenteRegularizacao];

    public static string Label(string? situacao) => situacao switch
    {
        EmConciliacao => "Em conciliação",
        Conciliado => "Conciliado",
        PendenteRegularizacao => "Pendente de regularização",
        _ => situacao ?? string.Empty,
    };
}

/// <summary>Decisão gravada da solicitação (bloco B14 — ABI-04).</summary>
public static class SolicitacaoOeDecisao
{
    public const string Confirmada = SolicitacaoOeSituacao.Confirmada;
    public const string Recusada = SolicitacaoOeSituacao.Recusada;

    public static readonly IReadOnlyList<string> Todas = [Confirmada, Recusada];

    /// <summary>Só a solicitação Aguardando análise ou Em reanálise pode ser decidida (ABI-04).</summary>
    public static bool PodeDecidir(string situacao) => situacao is SolicitacaoOeSituacao.AguardandoAnalise or SolicitacaoOeSituacao.EmReanalise;

    /// <summary>Bloco B15 (ABI-05): o pedido de correção ao OE existe só para a solicitação Em reanálise (fora dela, confirmar ou recusar — RN-BI-I06).</summary>
    public static bool PodePedirCorrecao(string situacao) => situacao == SolicitacaoOeSituacao.EmReanalise;

    public static string Label(string? decisao) => SolicitacaoOeSituacao.Label(decisao);
}

/// <summary>Situação da resposta ao OE (ABI-02/ABI-04).</summary>
public static class SolicitacaoOeResposta
{
    public const string AguardandoEntrega = "AGUARDANDO_ENTREGA";
    public const string AceitaMiddleware = "ACEITA_MIDDLEWARE";
    public const string EntregueOe = "ENTREGUE_OE";
    public const string FalhaEntrega = "FALHA_ENTREGA";

    public static readonly IReadOnlyList<string> Todas = [AguardandoEntrega, AceitaMiddleware, EntregueOe, FalhaEntrega];

    /// <summary>
    /// Bloco B14: a situação depois de uma tentativa de entrega ao middleware (o despachante de webhooks) — entregue (2xx/409) = Aceita pelo middleware
    /// (a não ser que o middleware já tenha confirmado a entrega ao OE); falha definitiva = Falha na entrega só se ainda Aguardando entrega (outra
    /// assinatura já aceita não volta atrás). Nulo = não muda.
    /// </summary>
    public static string? DepoisDaEntrega(string? atual, bool entregue) => entregue
        ? atual is AguardandoEntrega or FalhaEntrega ? AceitaMiddleware : null
        : atual is AguardandoEntrega ? FalhaEntrega : null;

    public static string Label(string? situacao) => situacao switch
    {
        AguardandoEntrega => "Aguardando entrega",
        AceitaMiddleware => "Aceita pelo middleware",
        EntregueOe => "Entregue ao OE",
        FalhaEntrega => "Falha na entrega",
        _ => situacao ?? string.Empty,
    };
}

/// <summary>Indicadores da fila (ABI-02, "Indicadores"; podem aparecer juntos). Os códigos são os do filtro <c>indicador</c>.</summary>
public static class SolicitacaoOeIndicador
{
    public const string Atrasada = "ATRASADA";
    public const string BloqueadaDependencia = "BLOQUEADA_DEPENDENCIA";
    public const string Obsoleta = "OBSOLETA";
    public const string CadastroAusente = "CADASTRO_AUSENTE";
    public const string AlteradaNaBaseInstalada = "ALTERADA_NA_BASE_INSTALADA";
    public const string FalhaEntrega = "FALHA_ENTREGA";
    public const string EmConciliacao = "EM_CONCILIACAO";
    public const string PendenteRegularizacao = "PENDENTE_REGULARIZACAO";

    /// <summary>Bloco B15 (ABI-05): a versão vigente chegou depois de um pedido de correção ao OE.</summary>
    public const string NovaVersaoAposCorrecao = "NOVA_VERSAO_APOS_CORRECAO";

    public static readonly IReadOnlyList<string> Todos =
    [
        Atrasada, BloqueadaDependencia, Obsoleta, CadastroAusente, AlteradaNaBaseInstalada, FalhaEntrega, EmConciliacao, PendenteRegularizacao,
        NovaVersaoAposCorrecao,
    ];

    public static bool IsValid(string? indicador) => indicador is not null && Todos.Contains(indicador);

    public static string Label(string? indicador) => indicador switch
    {
        Atrasada => "Atrasada",
        BloqueadaDependencia => "Bloqueada por dependência",
        Obsoleta => "Obsoleta — desistência recebida",
        CadastroAusente => "Cadastro ausente",
        AlteradaNaBaseInstalada => "Alterada na Base Instalada depois da abertura",
        FalhaEntrega => "Falha na entrega da resposta",
        EmConciliacao => "Em conciliação",
        PendenteRegularizacao => "Pendente de regularização",
        NovaVersaoAposCorrecao => "Nova versão após correção",
        _ => indicador ?? string.Empty,
    };

    /// <summary>Prazo da análise (RN-BI-I03): mais de 3 dias corridos desde "Aberta em", sem a solicitação estar Confirmada nem Recusada.</summary>
    public static readonly TimeSpan PrazoAnalise = TimeSpan.FromDays(3);

    /// <summary>"Atrasada": a contagem não reinicia com versão nova (usa sempre "Aberta em").</summary>
    public static bool EstaAtrasada(string situacao, DateTime abertaEm, DateTime agora) =>
        !SolicitacaoOeSituacao.Decidida(situacao) && agora - abertaEm > PrazoAnalise;

    /// <summary>Idade em dias corridos (inteiros) desde a abertura.</summary>
    public static int IdadeEmDias(DateTime abertaEm, DateTime agora) => agora <= abertaEm ? 0 : (int)Math.Floor((agora - abertaEm).TotalDays);
}
