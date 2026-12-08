using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Ativos;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Cadastros;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Application.Contratos;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Projetos;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.SolicitacoesOe;

/// <summary>
/// Confirmação e recusa da Solicitação de Conciliação e a regularização do conflito de versão (bloco B14 — ABI-04), módulo <c>solicitacoes_oe</c>
/// alterar, na abrangência do usuário (não no Projeto ativo [proposta]). A decisão é humana, uma solicitação por vez, só na versão vigente e só
/// Aguardando análise ou Em reanálise; a primeira decisão gravada vale.
/// <para>
/// <b>Confirmação:</b> as verificações da ABI-03 de novo (a mesma função — <see cref="SolicitacaoOeAvaliador"/>); com alertas, a ciência; no
/// cancelamento com NF de Envio, a regularização fiscal com a observação. Numa só transação (<c>ExecuteInTransactionAsync</c> — as operações chamadas
/// reaproveitam a transação aberta, ADR-039): os cadastros que faltam pelas inclusões da tela (Projeto e loja com a origem Integração, o Vínculo de
/// Cliente da loja nova com a vigência do Projeto, Contrato, Aditivo, Modelo, Ativo), a operação pelos mesmos serviços da operação manual
/// (<see cref="CicloService"/>: inclusão, troca técnica, passagem de status — <c>PassarAsync</c> —, correção, mudança de vínculo; <see cref="AtivoService"/>
/// para o número de série), a decisão e o evento da resposta (<c>conciliacao.confirmada</c>, com o estado operacional dos ciclos envolvidos). Os eventos
/// da operação e dos cadastros levam em <c>metadata.solicitacaoOe</c> o Nº e a versão (<see cref="DomainEventContexto"/>); a trilha das operações é
/// adiada até o fim (<see cref="TrilhaAdiada"/>). Falha em qualquer passo = nada gravado (a transação do SQL Server; o InMemory dos testes não tem
/// transação).
/// </para>
/// <para>
/// <b>Recusa:</b> motivo obrigatório; nenhum dado do ciclo muda; a resposta <c>conciliacao.recusada</c> leva o estado que deve prevalecer (o estado atual
/// dos ciclos na aplicação — RN-BI-I06); as dependentes diretas ainda não decididas passam a Em reanálise, com o motivo e o link, e cada uma gera o aviso
/// <c>conciliacao.reanalise</c> — tudo na mesma transação. As dependentes das dependentes continuam "Bloqueada por dependência" (calculado).
/// </para>
/// </summary>
public sealed class SolicitacaoOeDecisaoService(
    ISolicitacaoOeAnaliseRepository repository,
    SolicitacaoOeAcesso acesso,
    SolicitacaoOeAvaliador avaliador,
    CicloService ciclos,
    ICicloRepository cicloRepository,
    CicloEventos cicloEventos,
    ProjetoService projetos,
    ContratoService contratos,
    ClienteService clientes,
    VinculoClienteService vinculos,
    CadastrosAuxService catalogo,
    AtivoService ativos,
    DomainEventService eventos,
    DomainEventContexto contextoDosEventos,
    TrilhaAdiada trilha,
    AuditService audit,
    IUnitOfWork unitOfWork,
    OperationalScopeContext escopo,
    ICurrentUser currentUser,
    IClock clock)
{
    private const string Entidade = SolicitacaoOeAcesso.Entidade;

    /// <summary>
    /// O que a operação gravou: os ciclos envolvidos pelo papel, os identificadores da Inclusão de ciclo (e dos ciclos novos das movimentações) e os
    /// cadastros criados. Bloco B15 (ABI-06): na desistência de uma Troca de Endereço não decidida, a Troca recusada na mesma ação e as dependentes dela
    /// que passaram a Em reanálise.
    /// </summary>
    private sealed record OperacaoExecutada(IReadOnlyList<(string Papel, int CicloId)> Ciclos, JsonObject? Identificadores, JsonObject Criados)
    {
        public SolicitacaoOe? TrocaRecusada { get; init; }
        public IReadOnlyList<SolicitacaoOe> Reanalise { get; init; } = [];
    }

    /// <summary>O instante, o usuário (nome e login) e o código da empresa da decisão (as respostas ao OE levam os três).</summary>
    private sealed record ContextoDaDecisao(DateTime Agora, string? Nome, string? Login, string CodigoTenant);

    // ── Confirmação ────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<Result<SolicitacaoOeDecididaDto>> ConfirmarAsync(int id, SolicitacaoOeConfirmarInput input, CancellationToken cancellationToken = default)
    {
        var carregada = await acesso.CarregarAsync(id, cancellationToken);
        if (carregada.IsFailure) return carregada.Error!;
        var s = carregada.Value;
        if (await DecidivelAsync(s, input.Versao, cancellationToken) is { } naoDecidivel) return naoDecidivel;

        var a = await avaliador.AvaliarAsync(s, null, input.TipoAtivoId, cancellationToken);
        if (a is null) return Error.NotFound(SolicitacaoOeMessages.VersaoNaoEncontrada);
        if (a.Impede)
            return new Error((ErrorType)422, SolicitacaoOeMessages.VerificacaoImpede, SolicitacaoOeMessages.VerificacaoImpedeCodigo,
                a.Verificacoes.Where(v => v.Resultado == SolicitacaoOeResultadoVerificacao.Impede)
                    .Select(v => ErrorDetail.Of(("code", v.Codigo), ("message", v.Mensagem))).ToList());

        var observacao = BaseInstaladaCiclo.TextoOuNulo(input.Observacao);
        var erros = new List<ErrorDetail>();
        string? codigo = null;
        if (a.TemAlertas && input.CienteAlertas != true)
        {
            erros.Add(ErrorDetail.Field("ciente_alertas", SolicitacaoOeMessages.CienciaAlertas));
            codigo = SolicitacaoOeMessages.CienciaAlertasCodigo;
        }
        if (a.CancelamentoComNf)
        {
            if (input.RegularizacaoFiscal != true) erros.Add(ErrorDetail.Field("regularizacao_fiscal", SolicitacaoOeMessages.RegularizacaoFiscal));
            if (observacao is null) erros.Add(ErrorDetail.Field("observacao", SolicitacaoOeMessages.ObservacaoObrigatoria));
            if (erros.Count > 0) codigo ??= SolicitacaoOeMessages.RegularizacaoFiscalCodigo;
        }
        if (observacao is { Length: > SolicitacaoOeMessages.TextoDecisaoMax })
            erros.Add(ErrorDetail.Field("observacao", SolicitacaoOeMessages.TextoLongo("Observação")));
        if (erros.Count > 0) return new Error(ErrorType.Validation, (string)erros[0]["message"]!, codigo, erros);

        var agora = clock.Now;
        var usuario = await repository.FindUsuarioAsync(currentUser.Id ?? 0, cancellationToken);
        var contexto = new ContextoDaDecisao(agora, usuario.Nome, usuario.Login, a.CodigoTenant);
        OperacaoExecutada? executada = null;
        SolicitacaoOe? decidida = null;
        var gravado = await NaTransacaoDaDecisaoAsync(s, a.CodigoTenant, async tx =>
        {
            var operacao = await ExecutarAsync(a, observacao, contexto, tx);
            if (operacao.IsFailure) return Result.Failure(operacao.Error!);
            executada = operacao.Value;
            var atual = await repository.GetAsync(id, tx);
            if (atual is null) return Result.Failure(Error.NotFound(SolicitacaoOeMessages.NaoEncontrada));
            if (await DecidivelAsync(atual, s.VersaoVigente, tx) is { } corrida) return Result.Failure(corrida);
            var estados = await EstadosAsync(executada.Ciclos, tx);
            var payload = new JsonObject
            {
                ["operacao"] = "CONFIRMACAO",
                ["numeroSolicitacao"] = atual.NumeroSolicitacao,
                ["versao"] = atual.VersaoVigente,
                ["tipoOperacao"] = atual.TipoOperacao,
                ["codigoTenant"] = a.CodigoTenant,
                ["decisao"] = SolicitacaoOeDecisao.Confirmada,
                ["motivo"] = observacao,
                ["decididaPor"] = SolicitacaoOeEventos.Usuario(currentUser.Id, usuario.Nome, usuario.Login),
                ["decididaEm"] = SolicitacaoOeEventos.Instante(agora, clock),
            };
            if (executada.Identificadores is { } identificadores) payload["identificadores"] = identificadores;
            if (executada.Criados.Count > 0) payload["cadastrosCriados"] = executada.Criados;
            payload["estadosOperacionais"] = estados;
            Decidir(atual, SolicitacaoOeDecisao.Confirmada, observacao, agora, executada.Ciclos, estados);
            atual.RespostaEventoId = await eventos.AddAsync(SolicitacaoOeEventos.Pedido(SolicitacaoOeEventos.Confirmada, atual, payload, currentUser.Id), tx);
            atual.RespostaSituacao = SolicitacaoOeResposta.AguardandoEntrega;
            atual.RespostaEntregueEm = null;
            await unitOfWork.SaveChangesAsync(tx);
            decidida = atual;
            return Result.Success();
        }, cancellationToken);
        if (gravado.IsFailure) return gravado.Error!;

        await audit.SuccessAsync("confirmacao_solicitacao_oe", Entidade, id, new AuditValues { ["situacao"] = s.Situacao }, new AuditValues
        {
            ["numero_solicitacao"] = decidida!.NumeroSolicitacao,
            ["versao"] = decidida.VersaoDecidida,
            ["tipo_operacao"] = decidida.TipoOperacao,
            ["situacao"] = decidida.Situacao,
            ["observacao"] = observacao,
            ["ciente_alertas"] = a.TemAlertas ? true : null,
            ["regularizacao_fiscal"] = a.CancelamentoComNf ? true : null,
            ["ciclos"] = executada!.Ciclos.Select(c => new Dictionary<string, object?> { ["papel"] = c.Papel, ["ciclo_id"] = c.CicloId }).ToList(),
            ["evento"] = decidida.RespostaEventoId,
            ["troca_endereco_recusada"] = executada.TrocaRecusada?.NumeroSolicitacao,
        }, cancellationToken);
        // Bloco B15 (ABI-06): a Troca de Endereço recusada na mesma ação da desistência e as dependentes dela em reanálise.
        if (executada.TrocaRecusada is { } troca) await TrilhaDaRecusaAsync(troca, SolicitacaoOeSituacao.AguardandoAnalise, executada.Reanalise, cancellationToken);
        return await DecididaAsync(decidida, executada.Ciclos, executada.Reanalise.Select(r => r.NumeroSolicitacao).ToList(), cancellationToken);
    }

    // ── Recusa ─────────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<Result<SolicitacaoOeDecididaDto>> RecusarAsync(int id, SolicitacaoOeRecusarInput input, CancellationToken cancellationToken = default)
    {
        var carregada = await acesso.CarregarAsync(id, cancellationToken);
        if (carregada.IsFailure) return carregada.Error!;
        var s = carregada.Value;
        if (await DecidivelAsync(s, input.Versao, cancellationToken) is { } naoDecidivel) return naoDecidivel;
        var motivo = BaseInstaladaCiclo.TextoOuNulo(input.Motivo);
        if (motivo is null) return Error.Validation(SolicitacaoOeMessages.MotivoRecusaObrigatorio, "motivo");
        if (motivo.Length > SolicitacaoOeMessages.TextoDecisaoMax) return Error.Validation(SolicitacaoOeMessages.TextoLongo("Motivo"), "motivo");
        var a = await avaliador.AvaliarAsync(s, null, null, cancellationToken);
        if (a is null) return Error.NotFound(SolicitacaoOeMessages.VersaoNaoEncontrada);

        var usuario = await repository.FindUsuarioAsync(currentUser.Id ?? 0, cancellationToken);
        var contexto = new ContextoDaDecisao(clock.Now, usuario.Nome, usuario.Login, a.CodigoTenant);
        var prevalecer = await CiclosQueDevemPrevalecerAsync(a, cancellationToken);
        SolicitacaoOe? decidida = null;
        var reanalise = new List<SolicitacaoOe>();
        var gravado = await NaTransacaoDaDecisaoAsync(s, a.CodigoTenant, async tx =>
        {
            var atual = await repository.GetAsync(id, tx);
            if (atual is null) return Result.Failure(Error.NotFound(SolicitacaoOeMessages.NaoEncontrada));
            if (await DecidivelAsync(atual, s.VersaoVigente, tx) is { } corrida) return Result.Failure(corrida);
            reanalise.AddRange(await RecusarNaTransacaoAsync(atual, motivo, prevalecer.Ciclos, prevalecer.SemCiclo, contexto, null, tx));
            await unitOfWork.SaveChangesAsync(tx);
            decidida = atual;
            return Result.Success();
        }, cancellationToken);
        if (gravado.IsFailure) return gravado.Error!;

        await TrilhaDaRecusaAsync(decidida!, s.Situacao, reanalise, cancellationToken);
        return await DecididaAsync(decidida!, prevalecer.Ciclos, reanalise.Select(r => r.NumeroSolicitacao).ToList(), cancellationToken);
    }

    /// <summary>
    /// A recusa dentro da transação da decisão (ABI-04): a decisão, o evento <c>conciliacao.recusada</c> com o estado que deve prevalecer (o estado atual,
    /// na aplicação, dos ciclos envolvidos — RN-BI-I06; a recusa não altera dado do ciclo) e as dependentes diretas ainda não decididas Em reanálise, cada
    /// uma com o aviso ao OE (as dependentes delas continuam bloqueadas). Bloco B15 (ABI-06): a recusa da Troca de Endereço feita na ação da desistência
    /// não manda a desistência (<paramref name="excetoNumero"/>) para reanálise.
    /// </summary>
    private async Task<IReadOnlyList<SolicitacaoOe>> RecusarNaTransacaoAsync(SolicitacaoOe atual, string motivo, IReadOnlyList<(string Papel, int CicloId)> ciclos,
        bool semCiclo, ContextoDaDecisao contexto, string? excetoNumero, CancellationToken tx)
    {
        var estados = await EstadosAsync(ciclos, tx);
        var payload = new JsonObject
        {
            ["operacao"] = "RECUSA",
            ["numeroSolicitacao"] = atual.NumeroSolicitacao,
            ["versao"] = atual.VersaoVigente,
            ["tipoOperacao"] = atual.TipoOperacao,
            ["codigoTenant"] = contexto.CodigoTenant,
            ["decisao"] = SolicitacaoOeDecisao.Recusada,
            ["motivo"] = motivo,
            ["decididaPor"] = SolicitacaoOeEventos.Usuario(currentUser.Id, contexto.Nome, contexto.Login),
            ["decididaEm"] = SolicitacaoOeEventos.Instante(contexto.Agora, clock),
            ["semCicloNaBaseInstalada"] = semCiclo,
        };
        if (semCiclo) payload["mensagem"] = SolicitacaoOeMessages.SemCicloNaBaseInstalada;
        payload["estadosOperacionais"] = estados;
        Decidir(atual, SolicitacaoOeDecisao.Recusada, motivo, contexto.Agora, ciclos, estados);
        atual.RespostaEventoId = await eventos.AddAsync(SolicitacaoOeEventos.Pedido(SolicitacaoOeEventos.Recusada, atual, payload, currentUser.Id), tx);
        atual.RespostaSituacao = SolicitacaoOeResposta.AguardandoEntrega;
        atual.RespostaEntregueEm = null;

        var reanalise = new List<SolicitacaoOe>();
        foreach (var dependente in await repository.ListDependentesAsync(atual.NumeroSolicitacao, tx))
        {
            if (!SolicitacaoOeSituacao.NaoDecididas.Contains(dependente.Situacao) || dependente.Situacao == SolicitacaoOeSituacao.EmReanalise
                || dependente.NumeroSolicitacao == excetoNumero)
                continue;
            var motivoReanalise = SolicitacaoOeMessages.MotivoReanalise(atual.NumeroSolicitacao, contexto.Agora, motivo);
            dependente.Situacao = SolicitacaoOeSituacao.EmReanalise;
            dependente.MotivoReanalise = motivoReanalise.Length <= 1000 ? motivoReanalise : motivoReanalise[..1000];
            dependente.SolicitacaoRecusadaId = atual.Id;
            dependente.RespostaEventoId = await eventos.AddAsync(SolicitacaoOeEventos.Pedido(SolicitacaoOeEventos.Reanalise, dependente,
                SolicitacaoOeEventos.ReanalisePayload(dependente, dependente.VersaoVigente, contexto.CodigoTenant, dependente.MotivoReanalise,
                    atual.NumeroSolicitacao, atual.VersaoDecidida, atual.TipoOperacao), currentUser.Id), tx);
            dependente.RespostaSituacao = SolicitacaoOeResposta.AguardandoEntrega;
            reanalise.Add(dependente);
        }
        return reanalise;
    }

    /// <summary>A trilha da recusa (depois do commit) e a de cada dependente que passou a Em reanálise.</summary>
    private async Task TrilhaDaRecusaAsync(SolicitacaoOe decidida, string situacaoAntes, IReadOnlyList<SolicitacaoOe> reanalise, CancellationToken cancellationToken)
    {
        await audit.SuccessAsync("recusa_solicitacao_oe", Entidade, decidida.Id, new AuditValues { ["situacao"] = situacaoAntes }, new AuditValues
        {
            ["numero_solicitacao"] = decidida.NumeroSolicitacao,
            ["versao"] = decidida.VersaoDecidida,
            ["tipo_operacao"] = decidida.TipoOperacao,
            ["situacao"] = decidida.Situacao,
            ["motivo"] = decidida.MotivoDecisao,
            ["dependentes_em_reanalise"] = reanalise.Select(r => r.NumeroSolicitacao).ToList(),
            ["evento"] = decidida.RespostaEventoId,
        }, cancellationToken);
        foreach (var r in reanalise)
            await audit.SuccessAsync("reanalise_solicitacao_oe", Entidade, r.Id, null, new AuditValues
            {
                ["numero_solicitacao"] = r.NumeroSolicitacao,
                ["situacao"] = r.Situacao,
                ["motivo"] = r.MotivoReanalise,
                ["solicitacao_recusada"] = decidida.NumeroSolicitacao,
                ["evento"] = r.RespostaEventoId,
            }, cancellationToken);
    }

    // ── Pedido de correção ao OE (bloco B15 — ABI-05) ──────────────────────────────────────────────────────────────

    /// <summary>
    /// POST /api/v1/solicitacoes-oe/:id/pedir-correcao (ABI-05): só na solicitação Em reanálise, na versão vigente; a inconsistência e o que corrigir são
    /// obrigatórios, os campos afetados (opcionais) são os dos dados propostos. Numa transação: a solicitação passa a Aguardando correção no OE, o pedido
    /// fica gravado (quem e quando) e o evento <c>conciliacao.correcao_solicitada</c> vai ao OE pelo outbox (a resposta Aguardando entrega). A versão
    /// corrigida que chegar depois volta a Aguardando análise, com "Nova versão após correção" (o recebimento — ABI-01).
    /// </summary>
    public async Task<Result<SolicitacaoOeDecididaDto>> PedirCorrecaoAsync(int id, SolicitacaoOePedirCorrecaoInput input, CancellationToken cancellationToken = default)
    {
        var carregada = await acesso.CarregarAsync(id, cancellationToken);
        if (carregada.IsFailure) return carregada.Error!;
        var s = carregada.Value;
        if (await DecidivelAsync(s, input.Versao, cancellationToken) is { } naoDecidivel) return naoDecidivel;
        if (!SolicitacaoOeDecisao.PodePedirCorrecao(s.Situacao))
            return new Error(ErrorType.Conflict, SolicitacaoOeMessages.PedidoCorrecaoSoEmReanalise, SolicitacaoOeMessages.PedidoCorrecaoCodigo);

        var inconsistencia = BaseInstaladaCiclo.TextoOuNulo(input.Inconsistencia);
        var oQueCorrigir = BaseInstaladaCiclo.TextoOuNulo(input.OQueCorrigir);
        var erros = new List<ErrorDetail>();
        if (inconsistencia is null) erros.Add(ErrorDetail.Field("inconsistencia", SolicitacaoOeMessages.InconsistenciaObrigatoria));
        else if (inconsistencia.Length > SolicitacaoOeMessages.TextoDecisaoMax) erros.Add(ErrorDetail.Field("inconsistencia", SolicitacaoOeMessages.TextoLongo("Inconsistência")));
        if (oQueCorrigir is null) erros.Add(ErrorDetail.Field("o_que_corrigir", SolicitacaoOeMessages.OQueCorrigirObrigatorio));
        else if (oQueCorrigir.Length > SolicitacaoOeMessages.TextoDecisaoMax) erros.Add(ErrorDetail.Field("o_que_corrigir", SolicitacaoOeMessages.TextoLongo("O que corrigir")));
        var camposDaSolicitacao = await CamposDaVersaoAsync(s, cancellationToken);
        var campos = (input.CamposAfetados ?? []).Select(c => c?.Trim() ?? string.Empty).Where(c => c.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        foreach (var campo in campos.Where(c => !camposDaSolicitacao.Contains(c)))
            erros.Add(ErrorDetail.Field("campos_afetados", SolicitacaoOeMessages.CampoAfetadoInvalido(campo)));
        if (erros.Count > 0) return new Error(ErrorType.Validation, (string)erros[0]["message"]!, null, erros);

        var agora = clock.Now;
        var usuario = await repository.FindUsuarioAsync(currentUser.Id ?? 0, cancellationToken);
        var codigoTenant = await repository.FindCodigoEmpresaAsync(s.BusinessUnitId, cancellationToken) ?? string.Empty;
        SolicitacaoOe? pedida = null;
        var gravado = await NaTransacaoDaDecisaoAsync(s, codigoTenant, async tx =>
        {
            var atual = await repository.GetAsync(id, tx);
            if (atual is null) return Result.Failure(Error.NotFound(SolicitacaoOeMessages.NaoEncontrada));
            if (await DecidivelAsync(atual, s.VersaoVigente, tx) is { } corrida) return Result.Failure(corrida);
            if (!SolicitacaoOeDecisao.PodePedirCorrecao(atual.Situacao))
                return Result.Failure(new Error(ErrorType.Conflict, SolicitacaoOeMessages.PedidoCorrecaoSoEmReanalise, SolicitacaoOeMessages.PedidoCorrecaoCodigo));
            atual.Situacao = SolicitacaoOeSituacao.AguardandoCorrecaoOe;
            atual.CorrecaoInconsistencia = inconsistencia;
            atual.CorrecaoOQueCorrigir = oQueCorrigir;
            atual.CorrecaoCamposJson = new JsonArray(campos.Select(c => (JsonNode?)JsonValue.Create(c)).ToArray()).ToJsonString();
            atual.CorrecaoSolicitadaPor = currentUser.Id;
            atual.CorrecaoSolicitadaEm = agora;
            atual.NovaVersaoAposCorrecao = false;
            var payload = new JsonObject
            {
                ["operacao"] = "PEDIDO_CORRECAO",
                ["numeroSolicitacao"] = atual.NumeroSolicitacao,
                ["versao"] = atual.VersaoVigente,
                ["tipoOperacao"] = atual.TipoOperacao,
                ["codigoTenant"] = codigoTenant,
                ["situacao"] = SolicitacaoOeSituacao.AguardandoCorrecaoOe,
                ["inconsistencia"] = inconsistencia,
                ["oQueCorrigir"] = oQueCorrigir,
                ["camposAfetados"] = new JsonArray(campos.Select(c => (JsonNode?)JsonValue.Create(c)).ToArray()),
                ["solicitadaPor"] = SolicitacaoOeEventos.Usuario(currentUser.Id, usuario.Nome, usuario.Login),
                ["solicitadaEm"] = SolicitacaoOeEventos.Instante(agora, clock),
            };
            atual.RespostaEventoId = await eventos.AddAsync(SolicitacaoOeEventos.Pedido(SolicitacaoOeEventos.CorrecaoSolicitada, atual, payload, currentUser.Id), tx);
            atual.RespostaSituacao = SolicitacaoOeResposta.AguardandoEntrega;
            atual.RespostaEntregueEm = null;
            await unitOfWork.SaveChangesAsync(tx);
            pedida = atual;
            return Result.Success();
        }, cancellationToken);
        if (gravado.IsFailure) return gravado.Error!;

        await audit.SuccessAsync("correcao_solicitada_oe", Entidade, id, new AuditValues { ["situacao"] = s.Situacao }, new AuditValues
        {
            ["numero_solicitacao"] = pedida!.NumeroSolicitacao,
            ["versao"] = pedida.VersaoVigente,
            ["situacao"] = pedida.Situacao,
            ["inconsistencia"] = inconsistencia,
            ["o_que_corrigir"] = oQueCorrigir,
            ["campos_afetados"] = campos,
            ["evento"] = pedida.RespostaEventoId,
        }, cancellationToken);
        return await DecididaAsync(pedida, [], [], cancellationToken);
    }

    /// <summary>Os campos dos dados propostos da versão vigente (a seleção dos campos afetados no pedido de correção).</summary>
    private async Task<IReadOnlySet<string>> CamposDaVersaoAsync(SolicitacaoOe s, CancellationToken cancellationToken)
    {
        var versao = (await repository.ListVersoesAsync(s.Id, cancellationToken)).FirstOrDefault(v => v.Versao == s.VersaoVigente);
        if (versao is null || string.IsNullOrWhiteSpace(versao.DadosPropostosJson)) return new HashSet<string>(StringComparer.Ordinal);
        try
        {
            return (JsonNode.Parse(versao.DadosPropostosJson) as JsonObject ?? []).Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }
    }

    // ── Regularização do conflito de versão ────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// "Registrar regularização" (ABI-04 [proposta]): só no conflito Pendente de regularização, com justificativa; grava o usuário, a data e a hora e o
    /// evento <c>conciliacao.regularizada</c> (o pedido de nova conciliação ao middleware); o conflito volta a Em conciliação (a solicitação continua em
    /// "Conflito de versão" até o novo resultado). Os ciclos são ajustados antes, pelas operações normais da aplicação, com as permissões delas.
    /// </summary>
    public async Task<Result<SolicitacaoOeDecididaDto>> RegularizarAsync(int id, SolicitacaoOeRegularizarInput input, CancellationToken cancellationToken = default)
    {
        var carregada = await acesso.CarregarAsync(id, cancellationToken);
        if (carregada.IsFailure) return carregada.Error!;
        var s = carregada.Value;
        if (s.ConflitoSituacao != SolicitacaoOeConflito.PendenteRegularizacao)
            return new Error(ErrorType.Conflict, SolicitacaoOeMessages.NaoPendenteRegularizacao, SolicitacaoOeMessages.NaoPendenteRegularizacaoCodigo);
        var justificativa = BaseInstaladaCiclo.TextoOuNulo(input.Justificativa);
        if (justificativa is null) return Error.Validation(SolicitacaoOeMessages.JustificativaRegularizacaoObrigatoria, "justificativa");
        if (justificativa.Length > SolicitacaoOeMessages.TextoDecisaoMax) return Error.Validation(SolicitacaoOeMessages.TextoLongo("Justificativa"), "justificativa");

        var agora = clock.Now;
        var usuario = await repository.FindUsuarioAsync(currentUser.Id ?? 0, cancellationToken);
        var codigoTenant = await repository.FindCodigoEmpresaAsync(s.BusinessUnitId, cancellationToken) ?? string.Empty;
        var envolvidos = CiclosDaDecisao(s);
        string? eventoId = null;
        var gravado = await unitOfWork.ExecuteInTransactionAsync(async tx =>
        {
            var estados = await EstadosAsync(envolvidos, tx);
            s.RegularizadaPor = currentUser.Id;
            s.RegularizadaEm = agora;
            s.RegularizacaoJustificativa = justificativa;
            s.ConflitoSituacao = SolicitacaoOeConflito.EmConciliacao;
            s.ConflitoResultadoJson = null; // o próximo resultado do middleware vale, mesmo igual ao anterior
            s.ConflitoAtualizadoEm = agora;
            s.Situacao = SolicitacaoOeSituacao.ConflitoVersao;
            var payload = new JsonObject
            {
                ["operacao"] = "REGULARIZACAO",
                ["numeroSolicitacao"] = s.NumeroSolicitacao,
                ["versaoDecidida"] = s.VersaoDecidida,
                ["versaoVigente"] = s.VersaoVigente,
                ["codigoTenant"] = codigoTenant,
                ["decisao"] = s.Decisao,
                ["justificativa"] = justificativa,
                ["regularizadaPor"] = SolicitacaoOeEventos.Usuario(currentUser.Id, usuario.Nome, usuario.Login),
                ["regularizadaEm"] = SolicitacaoOeEventos.Instante(agora, clock),
                ["estadosOperacionais"] = estados,
            };
            eventoId = await eventos.AddAsync(SolicitacaoOeEventos.Pedido(SolicitacaoOeEventos.Regularizada, s, payload, currentUser.Id), tx);
            await unitOfWork.SaveChangesAsync(tx);
            return Result.Success();
        }, cancellationToken);
        if (gravado.IsFailure) return gravado.Error!;

        await audit.SuccessAsync("regularizacao_solicitacao_oe", Entidade, id, new AuditValues { ["conflito_situacao"] = SolicitacaoOeConflito.PendenteRegularizacao },
            new AuditValues
            {
                ["numero_solicitacao"] = s.NumeroSolicitacao,
                ["conflito_situacao"] = s.ConflitoSituacao,
                ["justificativa"] = justificativa,
                ["evento"] = eventoId,
            }, cancellationToken);
        return await DecididaAsync(s, envolvidos, [], cancellationToken);
    }

    // ── Apoio ──────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Pode ser decidida? Já decidida = "Solicitação já decidida por {usuário} em {data e hora}." (a primeira decisão vale); a versão analisada
    /// precisa ser a vigente ("Esta versão foi substituída pela versão {n}."); só Aguardando análise ou Em reanálise.
    /// </summary>
    private async Task<Error?> DecidivelAsync(SolicitacaoOe s, int? versao, CancellationToken cancellationToken)
    {
        if (s.Decisao is not null || s.VersaoDecidida is not null || SolicitacaoOeSituacao.Decidida(s.Situacao))
        {
            var autor = s.DecididaPor is { } u ? (await repository.FindUsuarioAsync(u, cancellationToken)).Nome : null;
            return new Error(ErrorType.Conflict, SolicitacaoOeMessages.JaDecididaPor(autor, s.DecididaEm), SolicitacaoOeMessages.JaDecididaPorCodigo);
        }
        if (versao is null) return Error.Validation("Informe a versão analisada.", "versao");
        if (versao != s.VersaoVigente)
            return new Error(ErrorType.Conflict, SolicitacaoOeMessages.VersaoSubstituida(s.VersaoVigente), SolicitacaoOeMessages.VersaoSubstituidaCodigo,
                [ErrorDetail.Of(("code", SolicitacaoOeMessages.VersaoSubstituidaCodigo), ("versaoVigente", s.VersaoVigente))]);
        if (!SolicitacaoOeDecisao.PodeDecidir(s.Situacao))
            return new Error(ErrorType.Conflict, SolicitacaoOeMessages.NaoDecidivel(SolicitacaoOeSituacao.Label(s.Situacao)),
                SolicitacaoOeMessages.NaoDecidivelCodigo);
        return null;
    }

    /// <summary>
    /// A transação da decisão: a trilha adiada, os metadados da solicitação nos eventos e a abrangência no lugar do Projeto ativo (a decisão segue a
    /// abrangência — as operações chamadas conferem o "Projeto no contexto" nela). O conflito de concorrência na gravação da solicitação = outra decisão
    /// gravou antes (a mensagem do já decidida).
    /// </summary>
    private async Task<Result> NaTransacaoDaDecisaoAsync(SolicitacaoOe s, string codigoTenant, Func<CancellationToken, Task<Result>> trabalho,
        CancellationToken cancellationToken)
    {
        var original = escopo.Scope;
        var confirmada = false;
        trilha.Iniciar();
        contextoDosEventos.Ligar(new JsonObject
        {
            ["numeroSolicitacao"] = s.NumeroSolicitacao,
            ["versao"] = s.VersaoVigente,
            ["codigoTenant"] = codigoTenant,
        });
        if (original is not null) escopo.Set(original with { ActiveProjectId = null });
        try
        {
            Result resultado;
            try
            {
                resultado = await unitOfWork.ExecuteInTransactionAsync(trabalho, cancellationToken);
            }
            catch (ConcurrencyConflictException)
            {
                cicloRepository.DiscardChanges();
                var atual = await repository.GetAsync(s.Id, cancellationToken);
                var autor = atual?.DecididaPor is { } u ? (await repository.FindUsuarioAsync(u, cancellationToken)).Nome : null;
                resultado = Result.Failure(new Error(ErrorType.Conflict, SolicitacaoOeMessages.JaDecididaPor(autor, atual?.DecididaEm),
                    SolicitacaoOeMessages.JaDecididaPorCodigo));
            }
            if (resultado.IsFailure) cicloRepository.DiscardChanges();
            confirmada = resultado.IsSuccess;
            return resultado;
        }
        finally
        {
            contextoDosEventos.Desligar();
            if (original is not null) escopo.Set(original);
            await trilha.ConcluirAsync(confirmada, CancellationToken.None);
        }
    }

    /// <summary>Os cadastros que faltam (na ordem da ABI-04) e a operação do tipo, pelos serviços da operação manual.</summary>
    private async Task<Result<OperacaoExecutada>> ExecutarAsync(SolicitacaoOeAvaliacao a, string? observacao, ContextoDaDecisao contexto,
        CancellationToken cancellationToken)
    {
        var criados = new JsonObject();
        if (await CriarCadastrosAsync(a, criados, cancellationToken) is { } erroCadastro) return erroCadastro;
        var tipo = a.Versao.TipoOperacao;
        var cicloId = a.CicloDo(SolicitacaoOePapelCiclo.Ciclo)?.Ciclo.Id;
        if (a.Operacao is { } operacao && await MovimentacaoAsync(a, operacao, criados, contexto, cancellationToken) is { } movimentacao) return movimentacao;
        switch (tipo)
        {
            case SolicitacaoOeTipo.InclusaoCiclo:
            {
                var nf = a.Dados["nfEnvio"] as JsonObject;
                var dataEnvio = a.Data("dataEnvio") ?? (nf is null ? null : SolicitacaoOeLeitor.Data(nf["dataEmissao"]));
                var criado = await ciclos.CreateAsync(new CreateCicloInput
                {
                    AtivoId = Json(a.Plano.AtivoId),
                    ClienteId = Opcional(a.Plano.LojaId),
                    ProjetoId = Opcional(a.Plano.ProjetoId),
                    ContratoId = Opcional(a.Plano.ContratoId),
                    AditivoId = Json(a.Plano.AditivoId),
                    Status = a.Texto("status")?.ToUpperInvariant(),
                    DataAtivacao = Dia(a.Data("dataImplantacao")),
                    NfSaida = nf is null ? null : SolicitacaoOeLeitor.Texto(nf["numero"]),
                    NfSaidaSerie = nf is null ? null : SolicitacaoOeLeitor.Texto(nf["serie"]),
                    DataNfSaida = Dia(dataEnvio),
                    ChaveAcessoNfSaida = nf is null ? null : SolicitacaoOeLeitor.Texto(nf["chaveAcesso"]),
                    XmlNf = a.Documento(SolicitacaoOeLeitor.DocumentoNfEnvio),
                    Monitoramento = JsonSerializer.SerializeToElement(true),
                    DataInicio = Dia(a.DataDaOperacao),
                }, cancellationToken);
                if (criado.IsFailure) return criado.Error!;
                var item = a.Ciclos.FirstOrDefault()?.Item;
                var identificadores = new JsonObject
                {
                    ["idCicloOe"] = item?.IdCicloOe,
                    ["cicloId"] = criado.Value.Id,
                    ["cicloCodigo"] = criado.Value.CicloCodigo,
                    ["ativoId"] = a.Plano.AtivoId,
                    ["ativoCriado"] = criados.ContainsKey("ativoId"),
                };
                return new OperacaoExecutada([(SolicitacaoOePapelCiclo.Ciclo, criado.Value.Id)], identificadores, criados);
            }
            case SolicitacaoOeTipo.MudancaStatus:
            case SolicitacaoOeTipo.Devolucao:
            case SolicitacaoOeTipo.Encerramento:
            case SolicitacaoOeTipo.Cancelamento:
            {
                var passou = await ciclos.TransicionarAsync(cicloId!.Value, Passagem(a, observacao), cancellationToken);
                if (passou.IsFailure) return passou.Error!;
                var envolvidos = new List<(string, int)> { (SolicitacaoOePapelCiclo.Ciclo, cicloId.Value) };
                if (a.CicloDo(SolicitacaoOePapelCiclo.Substituido) is { } substituido) envolvidos.Add((SolicitacaoOePapelCiclo.Substituido, substituido.Ciclo.Id));
                return new OperacaoExecutada(envolvidos, null, criados);
            }
            case SolicitacaoOeTipo.TrocaTecnica:
            {
                var substituido = a.CicloDo(SolicitacaoOePapelCiclo.Substituido)!.Ciclo;
                var criado = await ciclos.CreateAsync(new CreateCicloInput
                {
                    AtivoId = Json(a.Plano.AtivoId),
                    TrocaTecnica = JsonSerializer.SerializeToElement(true),
                    CicloSubstitutoId = Json(substituido.Id),
                    Status = a.Texto("statusCicloNovo")?.ToUpperInvariant(),
                    DataAtivacao = Dia(a.Data("dataImplantacao")),
                    DataTroca = Dia(a.Data("dataDevolucaoSubstituida")),
                    Monitoramento = JsonSerializer.SerializeToElement(true),
                    JustificativaDaTroca = a.Texto("motivoDevolucaoSubstituida"),
                }, cancellationToken);
                if (criado.IsFailure) return criado.Error!;
                return new OperacaoExecutada([(SolicitacaoOePapelCiclo.Novo, criado.Value.Id), (SolicitacaoOePapelCiclo.Substituido, substituido.Id)], null, criados);
            }
            case SolicitacaoOeTipo.RetiradaCobranca:
                // A aplicação não guarda cobrança: nada do ciclo muda; a decisão é registrada (RN-BI-18 do OE: a devolução é iniciada pela operação normal).
                return new OperacaoExecutada([(SolicitacaoOePapelCiclo.Ciclo, cicloId!.Value)], null, criados);
            case SolicitacaoOeTipo.CorrecaoDados:
            {
                var ciclo = a.CicloDo(SolicitacaoOePapelCiclo.Ciclo)!;
                if (Ativo(a.Texto("numeroSerie")) is { } serie && !string.Equals(serie, ciclo.Ativo?.NumeroSerie, StringComparison.Ordinal))
                {
                    var alterado = await ativos.UpdateAsync(ciclo.Ciclo.AtivoId, new UpdateAtivoInput { NumeroSerie = new Optional<string?>(serie) }, cancellationToken);
                    if (alterado.IsFailure) return alterado.Error!;
                }
                var nfEnvio = a.Dados["nfEnvio"] as JsonObject;
                var nfDevolucao = a.Dados["nfDevolucao"] as JsonObject;
                var corrigido = await ciclos.CorrigirDadosAsync(ciclo.Ciclo.Id, new CorrecaoCicloInput
                {
                    DataEnvio = Dia(a.Data("dataEnvio")),
                    NfEnvio = Nf(nfEnvio),
                    XmlNfEnvio = nfEnvio is null ? null : a.Documento(SolicitacaoOeLeitor.DocumentoNfEnvio),
                    DataImplantacao = Dia(a.Data("dataImplantacao")),
                    DataSolicitacaoDevolucao = Dia(a.Data("dataSolicitacaoDevolucao")),
                    DataDevolucao = Dia(a.Data("dataDevolucao")),
                    NfDevolucao = Nf(nfDevolucao),
                    XmlNfDevolucao = nfDevolucao is null ? null : a.Documento(SolicitacaoOeLeitor.DocumentoNfDevolucao),
                }, cancellationToken);
                if (corrigido.IsFailure) return corrigido.Error!;
                return new OperacaoExecutada([(SolicitacaoOePapelCiclo.Ciclo, ciclo.Ciclo.Id)], null, criados);
            }
            case SolicitacaoOeTipo.MudancaVinculo:
            {
                var ciclo = a.CicloDo(SolicitacaoOePapelCiclo.Ciclo)!.Ciclo;
                var alterado = await ciclos.UpdateAsync(ciclo.Id, new UpdateCicloInput
                {
                    ClienteId = a.Plano.LojaId is { } loja && loja != ciclo.ClienteId ? Opcional(loja) : default,
                    ProjetoId = a.Plano.ProjetoId is { } projeto && projeto != ciclo.ProjetoId ? Opcional(projeto) : default,
                    ContratoId = a.Plano.ContratoId is { } contrato && contrato != ciclo.ContratoId ? Opcional(contrato) : default,
                    DataEfetivaDoVinculo = a.DataDaOperacao,
                }, cancellationToken);
                if (alterado.IsFailure) return alterado.Error!;
                return new OperacaoExecutada([(SolicitacaoOePapelCiclo.Ciclo, ciclo.Id)], null, criados);
            }
            default:
                return Error.Validation($"Tipo da operação desconhecido: {tipo}.");
        }
    }

    /// <summary>
    /// Bloco B15 (ABI-06): as movimentações pelas operações da ABI-08 e da ABI-09 (<see cref="CicloService"/> — as mesmas da tela, com as regras, o
    /// histórico de status, o evento único com os dois ciclos e a trilha), dentro da transação da decisão: a Troca de Endereço, a conclusão (o encerramento
    /// da origem Em movimentação), a conversão em devolução, a mudança de Contrato ou de Projeto a partir de Ativo e os casos da desistência. Nulo = a
    /// operação não é movimentação (segue o tipo).
    /// </summary>
    private async Task<Result<OperacaoExecutada>?> MovimentacaoAsync(SolicitacaoOeAvaliacao a, string operacao, JsonObject criados, ContextoDaDecisao contexto,
        CancellationToken cancellationToken)
    {
        switch (operacao)
        {
            case SolicitacaoOeOperacao.TrocaEndereco:
            {
                var origem = a.CicloDo(SolicitacaoOePapelCiclo.Origem)!.Ciclo;
                var r = await ciclos.IniciarTrocaEnderecoAsync(origem.Id, new TrocaEnderecoInput
                {
                    ClienteId = Json(a.Plano.LojaId),
                    DataSaida = Dia(a.Data("dataSaidaLocalidadeOrigem")),
                    StatusDestino = a.Texto("statusDestino")?.ToUpperInvariant() ?? CicloStatus.Pendente,
                    DataAtivacao = Dia(a.Data("dataImplantacao")),
                }, cancellationToken);
                if (r.IsFailure) return r.Error!;
                var destino = r.Value.Outro!;
                var identificadores = new JsonObject
                {
                    ["idCicloOeDestino"] = a.Texto("idCicloOeDestino") ?? a.Ciclos.FirstOrDefault(c => c.Papel == SolicitacaoOePapelCiclo.Destino)?.Item?.IdCicloOe,
                    ["cicloDestinoId"] = destino.Id,
                    ["cicloDestinoCodigo"] = destino.CicloCodigo,
                };
                return new OperacaoExecutada([(SolicitacaoOePapelCiclo.Origem, origem.Id), (SolicitacaoOePapelCiclo.Destino, destino.Id)], identificadores, criados);
            }
            case SolicitacaoOeOperacao.ConclusaoTrocaEndereco:
            {
                var origem = a.CicloDo(SolicitacaoOePapelCiclo.Ciclo)!.Ciclo;
                var r = await ciclos.ConcluirTrocaEnderecoAsync(origem.Id, new EtapaTrocaEnderecoInput
                {
                    Observacao = a.Texto("motivo") is { } motivoOe ? $"Encerramento confirmado da Solicitação do OE nº {a.Solicitacao.NumeroSolicitacao}: {motivoOe}" : null,
                    DataEncerramentoDaSolicitacao = Dia(a.Data("dataEncerramento") ?? a.Data("dataEfetiva")),
                }, cancellationToken);
                if (r.IsFailure) return r.Error!;
                return new OperacaoExecutada(Envolvidos((SolicitacaoOePapelCiclo.Ciclo, origem.Id), (SolicitacaoOePapelCiclo.Destino, r.Value.Outro?.Id)), null, criados);
            }
            case SolicitacaoOeOperacao.ConversaoDevolucao:
            {
                var origem = a.CicloDo(SolicitacaoOePapelCiclo.Ciclo)!.Ciclo;
                var devolucao = a.Versao.TipoOperacao == SolicitacaoOeTipo.Devolucao;
                var r = await ciclos.ConverterTrocaEnderecoEmDevolucaoAsync(origem.Id, new EtapaTrocaEnderecoInput
                {
                    Motivo = devolucao ? a.Texto("motivoDevolucao") : a.Texto("motivo"),
                    DataEvento = Dia(devolucao ? a.Data("dataSolicitacaoDevolucao") : a.Data("dataEfetiva")),
                }, cancellationToken);
                if (r.IsFailure) return r.Error!;
                return new OperacaoExecutada(Envolvidos((SolicitacaoOePapelCiclo.Ciclo, origem.Id), (SolicitacaoOePapelCiclo.Destino, r.Value.Outro?.Id)), null, criados);
            }
            case SolicitacaoOeOperacao.MudancaVinculoComCicloNovo:
            {
                var atual = a.CicloDo(SolicitacaoOePapelCiclo.Ciclo)!.Ciclo;
                var r = await ciclos.MudarVinculoAsync(atual.Id, new MudarVinculoInput
                {
                    ProjetoId = Json(a.Plano.ProjetoId),
                    ContratoId = Json(a.Plano.ContratoId ?? atual.ContratoId),
                    DataEfetiva = Dia(a.DataDaOperacao),
                }, cancellationToken);
                if (r.IsFailure) return r.Error!;
                var novo = r.Value.Outro!;
                return new OperacaoExecutada([(SolicitacaoOePapelCiclo.Ciclo, atual.Id), (SolicitacaoOePapelCiclo.Novo, novo.Id)],
                    new JsonObject { ["cicloNovoId"] = novo.Id, ["cicloNovoCodigo"] = novo.CicloCodigo }, criados);
            }
            case SolicitacaoOeOperacao.DesistenciaDesfazTroca:
            {
                var origem = a.CicloDo(SolicitacaoOePapelCiclo.Origem)!.Ciclo;
                var destino = a.CicloDo(SolicitacaoOePapelCiclo.Destino)!.Ciclo;
                var r = await ciclos.DesistirTrocaEnderecoAsync(origem.Id, new EtapaTrocaEnderecoInput
                {
                    Justificativa = a.Versao.Justificativa ?? SolicitacaoOeMessages.MotivoMovimentacaoDesistida,
                }, cancellationToken);
                if (r.IsFailure) return r.Error!;
                return new OperacaoExecutada([(SolicitacaoOePapelCiclo.Origem, origem.Id), (SolicitacaoOePapelCiclo.Destino, destino.Id)], null, criados);
            }
            case SolicitacaoOeOperacao.DesistenciaSemAlteracao:
                return new OperacaoExecutada(CiclosExistentes(a), null, criados);
            case SolicitacaoOeOperacao.DesistenciaRecusaTroca:
            {
                // A Troca de Endereço nunca foi aplicada: nenhum ciclo muda; ela fica Recusada na mesma transação ("Movimentação desistida no OE"), com a
                // própria resposta ao OE, e a desistência não vai para reanálise.
                var troca = a.TrocaRelacionada is { } t ? await repository.GetAsync(t.Id, cancellationToken) : null;
                if (troca is null || troca.Decisao is not null || SolicitacaoOeSituacao.Decidida(troca.Situacao))
                    return new Error(ErrorType.Conflict, SolicitacaoOeMessages.JaDecididaPor(null, troca?.DecididaEm), SolicitacaoOeMessages.JaDecididaPorCodigo);
                var envolvidos = CiclosExistentes(a);
                var reanalise = await RecusarNaTransacaoAsync(troca, SolicitacaoOeMessages.MotivoMovimentacaoDesistida, envolvidos, envolvidos.Count == 0,
                    contexto, a.Solicitacao.NumeroSolicitacao, cancellationToken);
                return new OperacaoExecutada(envolvidos, new JsonObject { ["trocaEnderecoRecusada"] = troca.NumeroSolicitacao }, criados)
                {
                    TrocaRecusada = troca,
                    Reanalise = reanalise,
                };
            }
            default:
                return null;
        }
    }

    private static List<(string Papel, int CicloId)> CiclosExistentes(SolicitacaoOeAvaliacao a) =>
        a.Ciclos.Where(c => c.Ciclo is not null).Select(c => (c.Papel, c.Ciclo!.Ciclo.Id)).ToList();

    private static List<(string Papel, int CicloId)> Envolvidos(params (string Papel, int? CicloId)[] ciclos) =>
        ciclos.Where(c => c.CicloId is not null).Select(c => (c.Papel, c.CicloId!.Value)).ToList();

    /// <summary>
    /// Os cadastros que faltam, criados pelas mesmas regras e validações da inclusão pela tela (D-010), na ordem: Projeto; Contrato e Aditivo; Cliente
    /// (loja), com o Vínculo de Cliente; Modelo; Ativo. Nunca altera um cadastro que já existe. Devolve o erro do primeiro que falhar.
    /// </summary>
    private async Task<Error?> CriarCadastrosAsync(SolicitacaoOeAvaliacao a, JsonObject criados, CancellationToken cancellationToken)
    {
        var plano = a.Plano;
        if (plano.ProjetoACriar is { } projeto)
        {
            var r = await projetos.CreateIntegracaoAsync(projeto, cancellationToken);
            if (r.IsFailure) return r.Error;
            plano.ProjetoId = r.Value.Id;
            criados["projetoId"] = r.Value.Id;
        }
        if (plano.ContratoACriar is { } contrato)
        {
            var r = await contratos.CreateAsync(contrato with { ProjetoId = Json(plano.ProjetoId) }, cancellationToken);
            if (r.IsFailure) return r.Error;
            plano.ContratoId = r.Value.Id;
            criados["contratoId"] = r.Value.Id;
        }
        if (plano.AditivoACriar is { } aditivo)
        {
            var r = await contratos.CreateAsync(aditivo with { ProjetoId = Json(plano.ProjetoId), ContratoPaiId = Json(plano.ContratoId) }, cancellationToken);
            if (r.IsFailure) return r.Error;
            plano.AditivoId = r.Value.Id;
            criados["aditivoId"] = r.Value.Id;
        }
        if (plano.LojaACriar is { } loja)
        {
            var r = await clientes.CreateIntegracaoAsync(loja, cancellationToken);
            if (r.IsFailure) return r.Error;
            plano.LojaId = r.Value.Id;
            criados["clienteId"] = r.Value.Id;
            // O Vínculo de Cliente da loja nova com o Projeto da solicitação, sem Contrato, com a vigência do Projeto (CLI-04).
            var v = await vinculos.CreateAsync(new CreateVinculoClienteInput
            {
                ClienteId = r.Value.Id,
                ProjetoId = plano.ProjetoId,
                VigenciaInicial = Dia(plano.ProjetoInicio),
                VigenciaFinal = Dia(plano.ProjetoFim),
                Justificativa = $"Criado na confirmação da Solicitação do OE nº {a.Solicitacao.NumeroSolicitacao}.",
            }, cancellationToken);
            if (v.IsFailure) return v.Error;
            criados["vinculoClienteId"] = v.Value.Id;
        }
        if (plano.ModeloACriar is { } modelo)
        {
            var r = await catalogo.CreateModeloAsync(modelo, cancellationToken);
            if (r.IsFailure) return r.Error;
            plano.ModeloId = r.Value.Id;
            criados["modeloId"] = r.Value.Id;
        }
        if (plano.AtivoACriar is { } ativo)
        {
            var r = await ativos.CreateAsync(ativo with { ModeloId = Json(plano.ModeloId) }, cancellationToken);
            if (r.IsFailure) return r.Error;
            plano.AtivoId = r.Value.Id;
            criados["ativoId"] = r.Value.Id;
        }
        return null;
    }

    /// <summary>A passagem de status da solicitação, pela rota genérica (a mesma máquina, o mesmo histórico e o mesmo evento da passagem manual).</summary>
    private static TransicionarStatusInput Passagem(SolicitacaoOeAvaliacao a, string? observacao)
    {
        string destino;
        string? motivo;
        DateTime? data;
        switch (a.Versao.TipoOperacao)
        {
            case SolicitacaoOeTipo.MudancaStatus:
                destino = a.Texto("statusNovo")!.ToUpperInvariant();
                motivo = a.Texto("motivo");
                data = destino == CicloStatus.Ativo ? a.Data("dataImplantacao") : a.Data("dataEfetiva");
                break;
            case SolicitacaoOeTipo.Devolucao:
                destino = a.Texto("statusNovo")!.ToUpperInvariant();
                motivo = a.Texto("motivoDevolucao");
                data = destino == CicloStatus.Devolvido ? a.Data("dataDevolucao") : a.Data("dataSolicitacaoDevolucao");
                break;
            case SolicitacaoOeTipo.Encerramento:
                destino = CicloStatus.Encerrado;
                motivo = a.Texto("motivo");
                data = a.Data("dataEncerramento");
                break;
            default:
                destino = CicloStatus.Cancelado;
                motivo = a.Texto("motivo");
                data = a.Data("dataCancelamento");
                break;
        }
        var nf = a.Dados["nfDevolucao"] as JsonObject;
        var devolvido = destino == CicloStatus.Devolvido;
        return new TransicionarStatusInput
        {
            Status = destino,
            Motivo = motivo is null ? default : new Optional<string?>(motivo),
            Justificativa = destino == CicloStatus.Cancelado && a.CancelamentoComNf && observacao is not null
                ? $"Regularização fiscal concluída: {observacao}"
                : null,
            DataEvento = data is null ? default : new Optional<string?>(Dia(data)),
            NfDevolucaoNumero = devolvido && nf is not null ? new Optional<string?>(SolicitacaoOeLeitor.Texto(nf["numero"])) : default,
            NfDevolucaoSerie = devolvido && nf is not null ? new Optional<string?>(SolicitacaoOeLeitor.Texto(nf["serie"])) : default,
            NfDevolucaoDataEmissao = devolvido && nf is not null ? new Optional<string?>(Dia(SolicitacaoOeLeitor.Data(nf["dataEmissao"]))) : default,
            NfDevolucaoChaveAcesso = devolvido && nf is not null ? new Optional<string?>(SolicitacaoOeLeitor.Texto(nf["chaveAcesso"])) : default,
            NfDevolucaoXml = devolvido ? new Optional<string?>(a.Documento(SolicitacaoOeLeitor.DocumentoNfDevolucao)) : default,
        };
    }

    /// <summary>
    /// Os ciclos cujo estado deve prevalecer na recusa (RN-BI-I06): o estado atual, na aplicação, dos ciclos envolvidos — na Inclusão de ciclo, o ciclo
    /// vigente do Ativo, se houver (senão "Sem ciclo na Base Instalada para este Ativo"); na troca técnica, o substituído.
    /// </summary>
    public async Task<(IReadOnlyList<(string Papel, int CicloId)> Ciclos, bool SemCiclo)> CiclosQueDevemPrevalecerAsync(SolicitacaoOeAvaliacao a,
        CancellationToken cancellationToken)
    {
        if (a.Versao.TipoOperacao == SolicitacaoOeTipo.InclusaoCiclo)
        {
            var serie = Ativo(a.Texto("numeroSerie"));
            var ativo = serie is null ? null : await repository.FindAtivoPorSerieAsync(serie, cancellationToken);
            return ativo?.CicloVigenteId is { } vigente ? ([(SolicitacaoOePapelCiclo.Ciclo, vigente)], false) : ([], true);
        }
        var existentes = a.Ciclos.Where(c => c.Ciclo is not null).Select(c => (c.Papel, c.Ciclo!.Ciclo.Id)).ToList();
        return (existentes, existentes.Count == 0);
    }

    /// <summary>O estado operacional de cada ciclo pelo papel (a estrutura da ABI-14), lido do banco dentro da transação.</summary>
    private async Task<JsonObject> EstadosAsync(IEnumerable<(string Papel, int CicloId)> envolvidos, CancellationToken cancellationToken)
    {
        var estados = new JsonObject();
        foreach (var (papel, cicloId) in envolvidos)
            if (await cicloRepository.GetAsync(cicloId, cancellationToken) is { } ciclo) estados[papel] = await cicloEventos.EstadoAsync(ciclo, cancellationToken);
        return estados;
    }

    private void Decidir(SolicitacaoOe s, string decisao, string? motivo, DateTime agora, IEnumerable<(string Papel, int CicloId)> envolvidos, JsonObject estados)
    {
        s.Situacao = decisao;
        s.Decisao = decisao;
        s.VersaoDecidida = s.VersaoVigente;
        s.DecididaPor = currentUser.Id;
        s.DecididaEm = agora;
        s.MotivoDecisao = motivo;
        s.DecisaoEstadoJson = new JsonObject
        {
            ["ciclos"] = new JsonArray(envolvidos.Select(c => (JsonNode?)new JsonObject { ["papel"] = c.Papel, ["cicloId"] = c.CicloId }).ToArray()),
            ["estadosOperacionais"] = estados.DeepClone(),
        }.ToJsonString();
    }

    /// <summary>Os ciclos gravados com a decisão (a consulta do middleware e a regularização relêem o estado atual deles).</summary>
    public static IReadOnlyList<(string Papel, int CicloId)> CiclosDaDecisao(SolicitacaoOe s)
    {
        if (string.IsNullOrEmpty(s.DecisaoEstadoJson) || JsonNode.Parse(s.DecisaoEstadoJson)?["ciclos"] is not JsonArray lista) return [];
        return lista.OfType<JsonObject>()
            .Select(c => (Papel: SolicitacaoOeLeitor.Texto(c["papel"]) ?? SolicitacaoOePapelCiclo.Ciclo, Id: SolicitacaoOeLeitor.Inteiro(c["cicloId"])))
            .Where(c => c.Id is not null).Select(c => (c.Papel, c.Id!.Value)).ToList();
    }

    private async Task<Result<SolicitacaoOeDecididaDto>> DecididaAsync(SolicitacaoOe s, IEnumerable<(string Papel, int CicloId)> envolvidos,
        IReadOnlyList<string> reanalise, CancellationToken cancellationToken)
    {
        var lista = new List<SolicitacaoOeCicloEnvolvidoDto>();
        foreach (var (papel, cicloId) in envolvidos)
        {
            var c = await repository.FindCicloAsync(cicloId, cancellationToken);
            lista.Add(new SolicitacaoOeCicloEnvolvidoDto(papel, SolicitacaoOePapelCiclo.Label(papel), cicloId, c?.Ciclo.CicloCodigo, c?.Ciclo.Status,
                c is null ? null : CicloStatus.LabelOrSelf(c.Ciclo.Status), null, c is not null));
        }
        int? devolucao = s.Situacao == SolicitacaoOeSituacao.Confirmada && s.TipoOperacao == SolicitacaoOeTipo.RetiradaCobranca
                         && lista.FirstOrDefault() is { Existe: true, Status: CicloStatus.Ativo or CicloStatus.Pendente or CicloStatus.EmImplantacao } ciclo
            ? ciclo.Id
            : null;
        return new SolicitacaoOeDecididaDto(s.Id, s.NumeroSolicitacao, s.Situacao, SolicitacaoOeSituacao.Label(s.Situacao), s.Decisao, s.RespostaSituacao,
            s.RespostaEventoId, lista, devolucao, reanalise);
    }

    private static NfCorrigida? Nf(JsonObject? nf) => nf is null
        ? null
        : new NfCorrigida(SolicitacaoOeLeitor.Texto(nf["numero"]), SolicitacaoOeLeitor.Texto(nf["serie"]), Dia(SolicitacaoOeLeitor.Data(nf["dataEmissao"])),
            SolicitacaoOeLeitor.Texto(nf["chaveAcesso"]));

    private static string? Ativo(string? serie) => Domain.Ativos.Ativo.NormalizarNumeroSerie(serie);

    private static string? Dia(DateTime? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static JsonElement? Json(int? valor) => valor is { } v ? JsonSerializer.SerializeToElement(v) : null;

    private static Optional<JsonElement?> Opcional(int? valor) => valor is { } v ? new Optional<JsonElement?>(JsonSerializer.SerializeToElement(v)) : default;
}
