namespace Techub.BaseInstalada.Domain.Ciclos;

/// <summary>Um campo recusado na passagem (o campo do formulário ou do corpo da rota e a mensagem).</summary>
public sealed record CampoInvalido(string Campo, string Mensagem);

/// <summary>Resultado da validação de uma passagem (<c>{ valid, reason }</c>); <see cref="Erros"/> traz os campos recusados, quando houver.</summary>
public sealed record TransitionValidation(bool Valid, string? Reason = null, IReadOnlyList<CampoInvalido>? Erros = null)
{
    public static TransitionValidation Ok { get; } = new(true);

    public static TransitionValidation Fail(string reason) => new(false, reason);

    /// <summary>Recusa com todos os campos de uma vez (a mensagem é a de cada campo, na ordem).</summary>
    public static TransitionValidation Fail(IReadOnlyList<CampoInvalido> erros) => new(false, string.Join(" ", erros.Select(e => e.Mensagem)), erros);
}

/// <summary>Próxima passagem possível (<c>{ status, label, requires, enabled, reason }</c>).</summary>
public sealed record NextTransition(string Status, string Label, IReadOnlyList<string> Requires, bool Enabled, string? Reason);

/// <summary>
/// Dados que o pedido de passagem traz (o corpo da rota): motivo, a NF de devolução e a data do evento — no Ativo, a Data de Implantação (ABI-10: o
/// usuário informa; a aplicação não assume a data de hoje). Sem pedido (<c>null</c>, em próximas transições) valem só os dados do ciclo e os campos
/// que o pedido traria não são conferidos.
/// </summary>
public sealed record TransitionPayload(string? Motivo, string? NfDevolucaoNumero, string? NfDevolucaoXml, DateTime? DataEvento = null);

/// <summary>Dados de fora do ciclo que a passagem confere (ABI-10): o número de série do Ativo do ciclo e o dia de hoje (datas não futuras).</summary>
public sealed record PassagemContexto(string? NumeroSerieAtivo, DateTime Hoje);

/// <summary>Como a passagem da tabela é feita (ABI-07).</summary>
public enum PassagemModo
{
    /// <summary>Pela passagem de status (tela, rota, encerramento, cancelamento, Solicitação de Conciliação, importação).</summary>
    Comum,

    /// <summary>Só pela Troca de Endereço (ABI-08): de e para Em movimentação. A passagem genérica responde "Use a Troca de Endereço".</summary>
    TrocaDeEndereco,

    /// <summary>Só pelo sistema: Em processo de devolução → Ativo, na desistência da troca técnica (ABI-17). A passagem genérica recusa.</summary>
    Sistema,
}

/// <summary>
/// Máquina de estados do ciclo (bloco B11, ABI-07 — a tabela de transições do OE, RN-BI-04; ABI-10 — campos obrigatórios por status de destino e
/// coerência das datas, RN-BI-05 e RN-BI-16). Uma tabela só (o segundo mapa do Node, que nenhum código usava, não foi trazido). Toda passagem fora
/// da tabela é recusada com "A passagem de {status atual} para {status novo} não é permitida."; as passagens de e para Em movimentação, com "Use a
/// Troca de Endereço". O cancelamento exige <c>base_instalada</c> excluir (<see cref="ExigeExcluir"/>); as demais, alterar.
/// </summary>
public static class CicloStateMachine
{
    public const string UseTrocaDeEndereco = "Use a Troca de Endereço";
    public const string TrocaTecnicaSemSubstituido = "Ciclo de troca técnica exige o ciclo substituído preenchido antes de ativar.";
    public const string MotivoCancelamento = "Informe o motivo do cancelamento.";
    public const string MotivoEncerramento = "Informe o motivo do encerramento.";
    public const string MotivoSolicitacaoDevolucao = "Informe o motivo da solicitação de devolução.";
    public const string MotivoDevolucao = "Informe o motivo da devolução.";

    /// <summary>"A passagem de {status atual} para {status novo} não é permitida." (com os rótulos dos status).</summary>
    public static string NaoPermitida(string from, string to) =>
        $"A passagem de {CicloStatus.LabelOrSelf(from)} para {CicloStatus.LabelOrSelf(to)} não é permitida.";

    /// <summary>"{Campo} é obrigatório para {Status}." (ABI-10; "obrigatória" no campo feminino).</summary>
    public static string Obrigatorio(string rotulo, string status, bool feminino = false) =>
        $"{rotulo} é {(feminino ? "obrigatória" : "obrigatório")} para {CicloStatus.LabelOrSelf(status)}.";

    /// <summary>A tabela de transições (RN-BI-04 do OE), com o modo de cada passagem.</summary>
    private static readonly Dictionary<(string From, string To), PassagemModo> Tabela = Montar();

    private static Dictionary<(string, string), PassagemModo> Montar()
    {
        var t = new Dictionary<(string, string), PassagemModo>();
        void Add(PassagemModo modo, string to, params string[] from)
        {
            foreach (var f in from) t[(f, to)] = modo;
        }

        const PassagemModo comum = PassagemModo.Comum;
        // Implantação
        Add(comum, CicloStatus.EmImplantacao, CicloStatus.Pendente);
        Add(comum, CicloStatus.Ativo, CicloStatus.Pendente, CicloStatus.EmImplantacao);
        // Saltos de Pendente e Em implantação para a devolução, o encerramento e o cancelamento
        Add(comum, CicloStatus.EmProcessoDevolucao, CicloStatus.Pendente, CicloStatus.EmImplantacao);
        Add(comum, CicloStatus.Devolvido, CicloStatus.Pendente, CicloStatus.EmImplantacao);
        Add(comum, CicloStatus.Encerrado, CicloStatus.Pendente, CicloStatus.EmImplantacao);
        Add(comum, CicloStatus.Cancelado, CicloStatus.Pendente, CicloStatus.EmImplantacao);
        // A partir de Ativo (Ativo → Cancelado e Em processo de devolução → Cancelado deixaram de existir)
        Add(PassagemModo.TrocaDeEndereco, CicloStatus.EmMovimentacao, CicloStatus.Ativo);
        Add(comum, CicloStatus.EmProcessoDevolucao, CicloStatus.Ativo);
        Add(comum, CicloStatus.Devolvido, CicloStatus.Ativo, CicloStatus.EmProcessoDevolucao);
        Add(comum, CicloStatus.Encerrado, CicloStatus.Ativo, CicloStatus.EmProcessoDevolucao, CicloStatus.Devolvido);
        // Em movimentação: só pela Troca de Endereço (conclusão, conversão em devolução e desistência)
        Add(PassagemModo.TrocaDeEndereco, CicloStatus.Encerrado, CicloStatus.EmMovimentacao);
        Add(PassagemModo.TrocaDeEndereco, CicloStatus.EmProcessoDevolucao, CicloStatus.EmMovimentacao);
        Add(PassagemModo.TrocaDeEndereco, CicloStatus.Ativo, CicloStatus.EmMovimentacao);
        // Desistência da troca técnica (ABI-17): só o sistema volta o substituído a Ativo
        Add(PassagemModo.Sistema, CicloStatus.Ativo, CicloStatus.EmProcessoDevolucao);
        return t;
    }

    /// <summary>O modo da passagem, ou nulo quando ela não está na tabela.</summary>
    public static PassagemModo? Modo(string from, string to) => Tabela.TryGetValue((from, to), out var modo) ? modo : null;

    /// <summary>As passagens que a passagem de status genérica oferece a partir do status (sem as da Troca de Endereço e as do sistema).</summary>
    public static IReadOnlyList<string> AllowedTransitions(string currentStatus) =>
        CicloStatus.Todos.Where(to => Modo(currentStatus, to) == PassagemModo.Comum).ToList();

    /// <summary>A passagem genérica aceita (está na tabela, no modo comum)?</summary>
    public static bool CanTransition(string from, string to) => Modo(from, to) == PassagemModo.Comum;

    /// <summary>O cancelamento exige <c>base_instalada</c> excluir (ABI-07); as demais passagens, alterar.</summary>
    public static bool ExigeExcluir(string to) => to == CicloStatus.Cancelado;

    /// <summary>
    /// Confere a passagem: a tabela (fora dela = recusa; Em movimentação pela passagem genérica = "Use a Troca de Endereço"), os campos obrigatórios do
    /// status de destino (ABI-10), a troca técnica, os motivos e, com o pedido e o contexto, a coerência das datas. Os campos recusados vêm todos de uma
    /// vez. Bloco B12: <paramref name="modo"/> é o caminho que pede a passagem — a passagem genérica pede <see cref="PassagemModo.Comum"/>; a Troca de
    /// Endereço (ABI-08), <see cref="PassagemModo.TrocaDeEndereco"/>; a desistência da troca técnica (ABI-17), <see cref="PassagemModo.Sistema"/>. A
    /// passagem só é aceita no modo dela. A volta a Ativo pela Troca de Endereço ou pelo sistema (desistências) não confere os campos do Ativo: o ciclo
    /// volta ao status que já tinha, com os dados que já tinha.
    /// </summary>
    public static TransitionValidation Validate(string from, string to, BaseInstaladaCiclo row, TransitionPayload? extra = null,
        PassagemContexto? contexto = null, PassagemModo modo = PassagemModo.Comum)
    {
        var modoDaTabela = Modo(from, to);
        if (modoDaTabela is null) return TransitionValidation.Fail(NaoPermitida(from, to));
        if (modo == PassagemModo.Comum)
        {
            if (modoDaTabela == PassagemModo.Sistema) return TransitionValidation.Fail(NaoPermitida(from, to));
            if (modoDaTabela == PassagemModo.TrocaDeEndereco) return TransitionValidation.Fail(UseTrocaDeEndereco);
        }
        else if (modoDaTabela != modo) return TransitionValidation.Fail(NaoPermitida(from, to));
        if (modo != PassagemModo.Comum && to == CicloStatus.Ativo) return TransitionValidation.Ok;

        var erros = Requisitos(to, row, extra, contexto);
        if (extra is not null && contexto is not null) erros.AddRange(DatasDaPassagem(to, row, extra.DataEvento, contexto.Hoje));
        return erros.Count == 0 ? TransitionValidation.Ok : TransitionValidation.Fail(erros);
    }

    /// <summary>
    /// As passagens oferecidas a partir do status (próximas transições), cada uma conferida só com os dados do ciclo — os campos que o pedido traz
    /// (motivo, NF de devolução, Data de Implantação) não desabilitam a passagem.
    /// </summary>
    public static IReadOnlyList<NextTransition> NextTransitions(string currentStatus, BaseInstaladaCiclo row, PassagemContexto? contexto = null) =>
        AllowedTransitions(currentStatus).Select(target =>
        {
            var erros = Requisitos(target, row, null, contexto);
            var result = erros.Count == 0 ? TransitionValidation.Ok : TransitionValidation.Fail(erros);
            return new NextTransition(target, CicloStatus.LabelOrSelf(target), RotulosExigidos(target), result.Valid, result.Valid ? null : result.Reason);
        }).ToList();

    /// <summary>Situação do ciclo: Encerrado e Cancelado (e o legado Inativo) = ENCERRADO; o resto, ATIVO.</summary>
    public static string SituacaoOf(string status) =>
        status is CicloStatus.Encerrado or CicloStatus.Cancelado or CicloStatus.Inativo ? CicloSituacao.Encerrado : CicloSituacao.Ativo;

    /// <summary>
    /// Grava no ciclo o status, a situação, o último status (quando e quem), a justificativa e os campos do destino (datas com
    /// <paramref name="dataEvento"/>, motivo). No Ativo, a data é a Data de Implantação informada; no Encerrado e no Cancelado, também a data de fim
    /// (o cancelamento passou a ser passagem de status, sem exclusão lógica — ABI-07). As colunas da NF de devolução chegam já resolvidas pelo chamador.
    /// </summary>
    public static void Apply(BaseInstaladaCiclo ciclo, string to, string? motivo, string? justificativa, DateTime dataEvento, DateTime agora,
        int actorId, Action<BaseInstaladaCiclo>? nfDevolucao = null)
    {
        ciclo.Status = to;
        ciclo.Situacao = SituacaoOf(to);
        ciclo.UltimoStatusEm = agora;
        ciclo.UltimoStatusPor = actorId;
        ciclo.JustificativaTransicao = string.IsNullOrEmpty(justificativa) ? null : justificativa;
        var temMotivo = !string.IsNullOrEmpty(motivo);
        switch (to)
        {
            case CicloStatus.Ativo:
                ciclo.DataAtivacao = dataEvento;
                break;
            case CicloStatus.EmProcessoDevolucao:
                ciclo.DataSolicitacaoDevolucao = dataEvento;
                if (temMotivo) ciclo.MotivoDevolucao = motivo;
                break;
            case CicloStatus.Devolvido:
                ciclo.DataDevolucao = dataEvento;
                if (temMotivo) ciclo.MotivoDevolucao = motivo;
                nfDevolucao?.Invoke(ciclo);
                break;
            case CicloStatus.Cancelado:
                ciclo.DataCancelamento = dataEvento;
                ciclo.DataFim = dataEvento;
                if (temMotivo) ciclo.MotivoCancelamento = motivo;
                break;
            case CicloStatus.Encerrado:
                ciclo.DataEncerramento = dataEvento;
                ciclo.DataFim = dataEvento;
                if (temMotivo) ciclo.MotivoEncerramento = motivo;
                break;
        }
    }

    // ── Campos obrigatórios por status de destino (ABI-10) ───────────────────────────────────────────────────────────

    /// <summary>Rótulos dos campos exigidos por status de destino (o <c>requires</c> das próximas transições).</summary>
    public static IReadOnlyList<string> RotulosExigidos(string to) => to switch
    {
        CicloStatus.Pendente or CicloStatus.EmImplantacao => ["Ativo", "Projeto"],
        CicloStatus.Ativo => ["Ativo", "Número de série do Ativo", "Cliente (loja)", "Projeto", "Contrato", "Data de Implantação"],
        CicloStatus.EmProcessoDevolucao => ["Motivo da devolução"],
        CicloStatus.Devolvido => ["Número da NF de devolução", "XML da NF de devolução", "Motivo da devolução"],
        CicloStatus.Encerrado => ["Motivo do encerramento"],
        CicloStatus.Cancelado => ["Motivo do cancelamento"],
        _ => [],
    };

    /// <summary>
    /// Os campos que faltam para o status de destino. Com <paramref name="extra"/> nulo (próximas transições), só os dados do ciclo; com o contexto
    /// nulo, o número de série não é conferido.
    /// </summary>
    private static List<CampoInvalido> Requisitos(string to, BaseInstaladaCiclo row, TransitionPayload? extra, PassagemContexto? contexto)
    {
        var erros = new List<CampoInvalido>();
        void Exige(bool falta, string campo, string rotulo, bool feminino = false)
        {
            if (falta) erros.Add(new CampoInvalido(campo, Obrigatorio(rotulo, to, feminino)));
        }

        switch (to)
        {
            case CicloStatus.Pendente:
            case CicloStatus.EmImplantacao:
                Exige(row.AtivoId == 0, "ativo_id", "Ativo");
                Exige(row.ProjetoId is null or 0, "projeto_id", "Projeto");
                break;
            case CicloStatus.Ativo:
                Exige(row.AtivoId == 0, "ativo_id", "Ativo");
                if (contexto is not null) Exige(row.AtivoId != 0 && string.IsNullOrWhiteSpace(contexto.NumeroSerieAtivo), "ativo_id", "Número de série do Ativo");
                Exige(row.ClienteId is null or 0, "cliente_id", "Cliente (loja)");
                Exige(row.ProjetoId is null or 0, "projeto_id", "Projeto");
                Exige(row.ContratoId is null or 0, "contrato_id", "Contrato");
                if (extra is not null) Exige(extra.DataEvento is null, "data_evento", "Data de Implantação", feminino: true);
                if (row.TrocaTecnica && row.CicloSubstitutoId is null) erros.Add(new CampoInvalido("ciclo_substituto_id", TrocaTecnicaSemSubstituido));
                break;
            case CicloStatus.EmProcessoDevolucao:
                if (extra is not null && Blank(Motivo(extra, row.MotivoDevolucao))) erros.Add(new CampoInvalido("motivo", MotivoSolicitacaoDevolucao));
                break;
            case CicloStatus.Devolvido:
                if (extra is not null)
                {
                    Exige(Blank(extra.NfDevolucaoNumero), "nf_devolucao_numero", "Número da NF de devolução");
                    Exige(Blank(extra.NfDevolucaoXml), "nf_devolucao_xml", "XML da NF de devolução");
                    if (Blank(Motivo(extra, row.MotivoDevolucao))) erros.Add(new CampoInvalido("motivo", MotivoDevolucao));
                }
                break;
            case CicloStatus.Encerrado:
                if (extra is not null && Blank(Motivo(extra, row.MotivoEncerramento))) erros.Add(new CampoInvalido("motivo", MotivoEncerramento));
                break;
            case CicloStatus.Cancelado:
                if (extra is not null && Blank(Motivo(extra, row.MotivoCancelamento))) erros.Add(new CampoInvalido("motivo", MotivoCancelamento));
                break;
        }
        return erros;
    }

    /// <summary>A data que a passagem grava, conferida pelas regras da ABI-10 (as que bloqueiam no OE, RN-BI-16).</summary>
    private static IEnumerable<CampoInvalido> DatasDaPassagem(string to, BaseInstaladaCiclo row, DateTime? dataEvento, DateTime hoje)
    {
        if (dataEvento is not { } data) yield break;
        switch (to)
        {
            case CicloStatus.Ativo:
                foreach (var erro in CicloDatas.Implantacao(data, row.DataNfSaida, hoje)) yield return new CampoInvalido("data_evento", erro);
                break;
            case CicloStatus.Devolvido:
                foreach (var erro in CicloDatas.Saida(data, CicloDatas.DataDevolucao, row.DataAtivacao, hoje)) yield return new CampoInvalido("data_evento", erro);
                break;
            case CicloStatus.Encerrado:
                foreach (var erro in CicloDatas.Saida(data, CicloDatas.DataEncerramento, row.DataAtivacao, hoje)) yield return new CampoInvalido("data_evento", erro);
                break;
        }
    }

    /// <summary><c>extra.motivo || ciclo.motivo_x</c>.</summary>
    private static string? Motivo(TransitionPayload extra, string? doCiclo) => !string.IsNullOrEmpty(extra.Motivo) ? extra.Motivo : doCiclo;

    private static bool Blank(string? value) => string.IsNullOrWhiteSpace(value);
}

/// <summary>
/// Coerência entre as datas do ciclo (bloco B11, ABI-10 — as que bloqueiam no OE, RN-BI-16). Vale na tela, na passagem de status, na confirmação
/// de Solicitação de Conciliação e na importação; o painel "Conferência para o OE" mostra o dado antigo que viola alguma delas.
/// </summary>
public static class CicloDatas
{
    public const string DataEnvio = "Data de Envio";
    public const string DataImplantacao = "Data de Implantação";
    public const string DataDevolucao = "Data de Devolução";
    public const string DataEncerramento = "data do encerramento";

    public const string ImplantacaoAntesDoEnvio = "A Data de Implantação não pode ser anterior à Data de Envio.";
    public const string SaidaAntesDaImplantacao = "A data de saída não pode ser anterior à Data de Implantação.";

    /// <summary>"A {data} não pode ser futura."</summary>
    public static string Futura(string data) => $"A {data} não pode ser futura.";

    /// <summary>
    /// Bloco B12: a data efetiva de uma movimentação (Data de Saída da Troca de Endereço, data efetiva da mudança de Contrato ou de Projeto, data da
    /// troca técnica) — não futura e não anterior à Data de Implantação do ciclo de origem (quando ela existe).
    /// </summary>
    public static IEnumerable<string> Movimentacao(DateTime data, string rotulo, DateTime? implantacao, DateTime hoje)
    {
        if (data.Date > hoje.Date) yield return Futura(rotulo);
        if (implantacao is { } i && data.Date < i.Date) yield return $"A {rotulo} não pode ser anterior à Data de Implantação.";
    }

    /// <summary>A Data de Envio informada: não futura.</summary>
    public static IEnumerable<string> Envio(DateTime envio, DateTime hoje)
    {
        if (envio.Date > hoje.Date) yield return Futura(DataEnvio);
    }

    /// <summary>A Data de Implantação informada: não futura e não anterior à Data de Envio (quando ela existe).</summary>
    public static IEnumerable<string> Implantacao(DateTime implantacao, DateTime? envio, DateTime hoje)
    {
        if (implantacao.Date > hoje.Date) yield return Futura(DataImplantacao);
        if (envio is { } e && implantacao.Date < e.Date) yield return ImplantacaoAntesDoEnvio;
    }

    /// <summary>A Data de Devolução ou a data do encerramento informada: não futura e não anterior à Data de Implantação (quando ela existe).</summary>
    public static IEnumerable<string> Saida(DateTime saida, string rotulo, DateTime? implantacao, DateTime hoje)
    {
        if (saida.Date > hoje.Date) yield return Futura(rotulo);
        if (implantacao is { } i && saida.Date < i.Date) yield return SaidaAntesDaImplantacao;
    }

    /// <summary>O ciclo (dado gravado) viola alguma regra de coerência? (painel "Conferência para o OE").</summary>
    public static bool Incoerentes(DateTime? envio, DateTime? implantacao, DateTime? devolucao, DateTime? encerramento, DateTime hoje) =>
        (implantacao is { } i && envio is { } e && i.Date < e.Date)
        || (implantacao is { } i2 && devolucao is { } d && d.Date < i2.Date)
        || (implantacao is { } i3 && encerramento is { } f && f.Date < i3.Date)
        || (envio is { } e2 && e2.Date > hoje.Date)
        || (implantacao is { } i4 && i4.Date > hoje.Date)
        || (devolucao is { } d2 && d2.Date > hoje.Date)
        || (encerramento is { } f2 && f2.Date > hoje.Date);
}
