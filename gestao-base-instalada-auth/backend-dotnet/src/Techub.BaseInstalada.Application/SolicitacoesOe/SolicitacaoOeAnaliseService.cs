using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Export;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.SolicitacoesOe;

/// <summary>
/// A tela de análise de uma Solicitação de Conciliação (bloco B14 — ABI-03), <c>solicitacoes_oe</c> consultar, no mesmo escopo da fila (abrangência,
/// não o Projeto ativo [proposta]). Cabeçalho e os sete blocos: comparação, verificações (recalculadas a cada abertura e no "Verificar de novo" — a
/// mesma função da confirmação, <see cref="SolicitacaoOeAvaliador"/>) com a prévia dos cadastros a criar, dependências, alterações na Base Instalada
/// desde a abertura (os eventos de domínio dos ciclos e do Ativo), documentos (o XML recebido com o DANFE), versões (a Substituída abre só para
/// leitura) e o histórico (recebimentos, decisões, reanálises, conciliações e as respostas ao OE com a situação da entrega).
/// </summary>
public sealed class SolicitacaoOeAnaliseService(
    ISolicitacaoOeAnaliseRepository repository,
    SolicitacaoOeAcesso acesso,
    SolicitacaoOeAvaliador avaliador,
    SolicitacaoOeDecisaoService decisoes,
    ICurrentOperationalScope scope,
    IClock clock)
{
    private static readonly IReadOnlyDictionary<string, string> RotulosDosCampos = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["numeroSerie"] = "Número de série", ["partNumber"] = "Part Number", ["codigoProjeto"] = "Projeto", ["numeroContrato"] = "Contrato",
        ["numeroAditivo"] = "Aditivo", ["codigoTerceiros"] = "Loja", ["status"] = "Status inicial", ["statusNovo"] = "Status novo",
        ["dataEnvio"] = "Data de Envio", ["nfEnvio"] = "NF de Envio", ["dataImplantacao"] = "Data de Implantação", ["dataEfetiva"] = "Data efetiva",
        ["motivo"] = "Motivo", ["motivoDevolucao"] = "Motivo da devolução", ["dataSolicitacaoDevolucao"] = "Data da Solicitação de Devolução",
        ["dataDevolucao"] = "Data de Devolução", ["nfDevolucao"] = "NF de devolução", ["dataEncerramento"] = "Data do encerramento",
        ["dataCancelamento"] = "Data do cancelamento", ["numeroSerieNovo"] = "Número de série da máquina nova", ["partNumberNovo"] = "Part Number da máquina nova",
        ["statusCicloNovo"] = "Status do ciclo novo", ["dataDevolucaoSubstituida"] = "Data da devolução da substituída",
        ["motivoDevolucaoSubstituida"] = "Motivo da devolução da substituída", ["dataRetiradaCobranca"] = "Data da Retirada", ["dataRetirada"] = "Data da Retirada",
        ["codigoTerceirosDestino"] = "Loja de destino", ["dataSaidaLocalidadeOrigem"] = "Data de Saída da Localidade de Origem",
        ["idCicloOeDestino"] = "ID do Ciclo no OE do destino", ["statusDestino"] = "Status do destino", ["codigoTerceirosOrigem"] = "Loja de origem",
    };

    /// <summary>
    /// GET /api/v1/solicitacoes-oe/:id?versao=&amp;tipo_ativo_id= — a análise da versão (sem versão = a vigente; a Substituída abre só para leitura).
    /// </summary>
    public async Task<Result<SolicitacaoOeAnaliseDto>> AnaliseAsync(int id, int? versao, int? tipoAtivoId, CancellationToken cancellationToken = default)
    {
        var carregada = await acesso.CarregarAsync(id, cancellationToken);
        if (carregada.IsFailure) return carregada.Error!;
        var s = carregada.Value;
        var a = await avaliador.AvaliarAsync(s, versao, tipoAtivoId, cancellationToken);
        if (a is null) return Error.NotFound(SolicitacaoOeMessages.VersaoNaoEncontrada);

        var agora = clock.Now;
        var podeAlterar = scope.Pode(SolicitacaoOeMessages.Module, PermissionAction.Update);
        var somenteLeitura = a.Versao.Versao != s.VersaoVigente || !SolicitacaoOeDecisao.PodeDecidir(s.Situacao);
        var impedem = a.Verificacoes.Where(v => v.Resultado == SolicitacaoOeResultadoVerificacao.Impede).Select(v => v.Mensagem).ToList();
        var ciclosDto = SolicitacaoOeAcesso.Ciclos(a.Ciclos);

        // Cabeçalho: Projeto, Contrato, loja e Ativo — os da aplicação (pelos códigos) ou, na falta, os recebidos.
        var cicloPrincipal = a.Ciclos.FirstOrDefault(c => c.Ciclo is not null)?.Ciclo;
        SolicitacaoOeRefDto? Ref(string cadastro, string? codigo, string? nome = null)
        {
            var previa = a.Previa.FirstOrDefault(p => p.Cadastro == cadastro);
            if (previa is not null) return new SolicitacaoOeRefDto(previa.Id, previa.Valor, nome);
            return codigo is null ? null : new SolicitacaoOeRefDto(null, codigo, nome);
        }
        var projeto = Ref(SolicitacaoOeCadastro.Projeto, s.ProjetoCodigo)
                      ?? (cicloPrincipal?.Projeto is { } p ? new SolicitacaoOeRefDto(p.Id, p.Codigo, p.Nome) : null);
        var contrato = Ref(SolicitacaoOeCadastro.Contrato, s.NumeroContrato)
                       ?? (cicloPrincipal?.Contrato is { } k ? new SolicitacaoOeRefDto(k.Id, k.Numero, null) : null);
        var loja = Ref(SolicitacaoOeCadastro.Loja, s.LojaCodigoTerceiros, s.LojaNome)
                   ?? (cicloPrincipal?.Loja is { } l ? new SolicitacaoOeRefDto(l.Id, l.CodigoTerceiros, l.Nome) : null);
        var ativo = Ref(SolicitacaoOeCadastro.Ativo, s.NumeroSerieProposto)
                    ?? (cicloPrincipal?.Ativo is { } at ? new SolicitacaoOeRefDto(at.Id, at.NumeroSerie, at.Descricao) : null)
                    ?? (s.NumeroSerie is { } serie ? new SolicitacaoOeRefDto(null, serie, null) : null);

        // Resposta ao OE: a situação da entrega da última resposta, com as tentativas e a última falha.
        var respostas = await repository.ListRespostasAsync(s.Id, cancellationToken);
        SolicitacaoOeRespostaDto? resposta = null;
        if (s.RespostaSituacao is { } situacaoResposta)
        {
            var r = respostas.FirstOrDefault(x => x.EventId == s.RespostaEventoId);
            resposta = new SolicitacaoOeRespostaDto(situacaoResposta, SolicitacaoOeResposta.Label(situacaoResposta), s.RespostaEventoId, s.RespostaEntregueEm,
                r?.Tentativas ?? 0, r?.UltimaFalha);
        }
        SolicitacaoOeDecisaoDto? decisao = null;
        if (s.Decisao is { } d)
        {
            var (nome, login) = s.DecididaPor is { } u ? await repository.FindUsuarioAsync(u, cancellationToken) : (null, null);
            decisao = new SolicitacaoOeDecisaoDto(d, SolicitacaoOeDecisao.Label(d), s.VersaoDecidida, nome, login, s.DecididaEm, s.MotivoDecisao);
        }
        SolicitacaoOeConflitoDto? conflito = null;
        if (s.ConflitoSituacao is { } c)
        {
            var regularizou = s.RegularizadaPor is { } u ? (await repository.FindUsuarioAsync(u, cancellationToken)).Nome : null;
            conflito = new SolicitacaoOeConflitoDto(c, SolicitacaoOeConflito.Label(c), s.ConflitoVersaoOe, Divergencias(s.ConflitoDivergenciasJson),
                s.ConflitoAtualizadoEm, regularizou, s.RegularizadaEm, s.RegularizacaoJustificativa);
        }

        // Estado que deve prevalecer (a recusa).
        var prevalecer = await decisoes.CiclosQueDevemPrevalecerAsync(a, cancellationToken);
        var ciclosPrevalecer = new List<SolicitacaoOeCicloEnvolvidoDto>();
        foreach (var (papel, cicloId) in prevalecer.Ciclos)
            if (await repository.FindCicloAsync(cicloId, cancellationToken) is { } cp)
                ciclosPrevalecer.Add(new SolicitacaoOeCicloEnvolvidoDto(papel, SolicitacaoOePapelCiclo.Label(papel), cp.Ciclo.Id, cp.Ciclo.CicloCodigo,
                    cp.Ciclo.Status, CicloStatus.LabelOrSelf(cp.Ciclo.Status), null, true));

        var indicadores = new List<SolicitacaoOeIndicadorDto>();
        void Indicador(bool presente, string codigo)
        {
            if (presente) indicadores.Add(new SolicitacaoOeIndicadorDto(codigo, SolicitacaoOeIndicador.Label(codigo)));
        }
        var atrasada = SolicitacaoOeIndicador.EstaAtrasada(s.Situacao, s.AbertaEm, agora);
        Indicador(atrasada, SolicitacaoOeIndicador.Atrasada);
        Indicador(SolicitacaoOeSituacao.NaoDecididas.Contains(s.Situacao)
                  && a.Verificacoes.Any(v => v.Codigo is SolicitacaoOeVerificacaoCodigo.DependenciaNaoDecidida), SolicitacaoOeIndicador.BloqueadaDependencia);
        Indicador(s.Obsoleta, SolicitacaoOeIndicador.Obsoleta);
        Indicador(SolicitacaoOeSituacao.NaoDecididas.Contains(s.Situacao) && a.Previa.Any(p => p.Situacao != SolicitacaoOeCadastro.Existe),
            SolicitacaoOeIndicador.CadastroAusente);
        Indicador(SolicitacaoOeSituacao.NaoDecididas.Contains(s.Situacao)
                  && a.Verificacoes.Any(v => v.Codigo == SolicitacaoOeVerificacaoCodigo.AlteradaNaBaseInstalada), SolicitacaoOeIndicador.AlteradaNaBaseInstalada);
        Indicador(s.RespostaSituacao == SolicitacaoOeResposta.FalhaEntrega, SolicitacaoOeIndicador.FalhaEntrega);
        Indicador(s.ConflitoSituacao == SolicitacaoOeConflito.EmConciliacao, SolicitacaoOeIndicador.EmConciliacao);
        Indicador(s.ConflitoSituacao == SolicitacaoOeConflito.PendenteRegularizacao, SolicitacaoOeIndicador.PendenteRegularizacao);
        Indicador(s.NovaVersaoAposCorrecao, SolicitacaoOeIndicador.NovaVersaoAposCorrecao);

        var naoDecididas = a.DependeDe.Where(x => !x.Recebida || (x.Situacao is { } st && SolicitacaoOeSituacao.NaoDecididas.Contains(st))).ToList();
        var dependentesAbertas = a.Dependentes.Where(x => x.Situacao is { } st && SolicitacaoOeSituacao.NaoDecididas.Contains(st)).ToList();
        var ordem = naoDecididas.Count > 0
            ? $"Decida primeiro a solicitação nº {string.Join(", nº ", naoDecididas.Select(x => x.NumeroSolicitacao))}, de que esta depende."
            : dependentesAbertas.Count > 0
                ? $"Decida esta solicitação antes das que dependem dela: nº {string.Join(", nº ", dependentesAbertas.Select(x => x.NumeroSolicitacao))}."
                : null;

        var ciclosDosEventos = a.Ciclos.Where(x => x.Ciclo is not null).ToDictionary(x => x.Ciclo!.Ciclo.Id, x => x.Ciclo!.Ciclo.CicloCodigo);
        var alteracoes = a.Eventos.Select(e => new SolicitacaoOeAlteracaoDto(e.OccurredAt, e.EventType, e.Usuario,
            e.AggregateType == "ciclo" && e.AggregateId is { } cid && ciclosDosEventos.TryGetValue(cid, out var codigo) ? codigo : $"{e.AggregateType} {e.AggregateId}",
            CamposDoEvento(e.PayloadJson))).ToList();

        var documentos = (a.Documentos ?? []).OfType<JsonObject>().Select((doc, i) =>
        {
            var tipo = SolicitacaoOeLeitor.Texto(doc["tipo"])?.ToUpperInvariant() ?? string.Empty;
            return new SolicitacaoOeDocumentoDto(i, tipo, tipo == SolicitacaoOeLeitor.DocumentoNfDevolucao ? "XML da NF de devolução" : "XML da NF de envio",
                SolicitacaoOeLeitor.Texto(doc["nomeArquivo"]));
        }).ToList();
        int? cicloDocumentoAtual = a.Versao.TipoOperacao == SolicitacaoOeTipo.CorrecaoDados
                                   && a.CicloDo(SolicitacaoOePapelCiclo.Ciclo) is { } cd
                                   && (!string.IsNullOrEmpty(cd.Ciclo.XmlNf) || !string.IsNullOrEmpty(cd.Ciclo.NfDevolucaoXml))
            ? cd.Ciclo.Id
            : null;

        var versoes = Versoes(a.Versoes, a.Versao.Versao);
        var historico = await HistoricoAsync(s, respostas, cancellationToken);

        var cicloDevolucao = s.Situacao == SolicitacaoOeSituacao.Confirmada && s.TipoOperacao == SolicitacaoOeTipo.RetiradaCobranca
                             && a.CicloDo(SolicitacaoOePapelCiclo.Ciclo) is { } cr
                             && CicloStateMachine.CanTransition(cr.Ciclo.Status, CicloStatus.EmProcessoDevolucao)
            ? cr.Ciclo.Id
            : (int?)null;
        var acoes = new SolicitacaoOeAcoesDto(
            podeAlterar && !somenteLeitura,
            podeAlterar && s.ConflitoSituacao == SolicitacaoOeConflito.PendenteRegularizacao,
            // Bloco B15 (ABI-05): "Pedir correção ao OE" só na solicitação Em reanálise (fora dela, confirmar ou recusar).
            podeAlterar && !somenteLeitura && SolicitacaoOeDecisao.PodePedirCorrecao(s.Situacao),
            a.TemAlertas,
            a.CancelamentoComNf,
            cicloDevolucao,
            a.EfeitoDaConfirmacao);

        // Bloco B15 (ABI-05): o último pedido de correção e os campos da solicitação (a seleção dos campos afetados).
        var camposDaSolicitacao = a.Dados.Select(p => new SolicitacaoOeCampoDto(p.Key, RotulosDosCampos.GetValueOrDefault(p.Key, p.Key))).ToList();
        SolicitacaoOePedidoCorrecaoDto? pedidoCorrecao = null;
        if (s.CorrecaoSolicitadaEm is not null)
        {
            var nomeDoPedido = s.CorrecaoSolicitadaPor is { } u ? (await repository.FindUsuarioAsync(u, cancellationToken)).Nome : null;
            var afetados = new List<SolicitacaoOeCampoDto>();
            if (!string.IsNullOrEmpty(s.CorrecaoCamposJson) && JsonNode.Parse(s.CorrecaoCamposJson) is JsonArray lista)
                afetados.AddRange(lista.Select(SolicitacaoOeLeitor.Texto).Where(c => c is not null)
                    .Select(c => new SolicitacaoOeCampoDto(c!, RotulosDosCampos.GetValueOrDefault(c!, c!))));
            pedidoCorrecao = new SolicitacaoOePedidoCorrecaoDto(s.CorrecaoInconsistencia, s.CorrecaoOQueCorrigir, afetados, nomeDoPedido, s.CorrecaoSolicitadaEm);
        }

        return new SolicitacaoOeAnaliseDto(s.Id, s.NumeroSolicitacao, a.Versao.Versao, s.VersaoVigente, s.VersaoDecidida, somenteLeitura, a.Versao.TipoOperacao,
            SolicitacaoOeTipo.Label(a.Versao.TipoOperacao), s.Situacao, SolicitacaoOeSituacao.Label(s.Situacao), indicadores, s.AbertaEm,
            SolicitacaoOeIndicador.IdadeEmDias(s.AbertaEm, agora), atrasada, a.Versao.ResponsavelOeNome, a.Versao.ResponsavelOeLogin, a.Versao.Justificativa,
            a.Versao.SolicitacaoRelacionada, s.MotivoReanalise, s.SolicitacaoRecusadaId, projeto, contrato, loja, ativo, ciclosDto, resposta, decisao, conflito,
            a.Comparacao, a.Verificacoes, impedem.Count == 0, impedem, a.Previa, a.TiposAtivo, a.TipoAtivoId,
            new SolicitacaoOeDependenciasDto(a.DependeDe, a.Dependentes, ordem), alteracoes, documentos, cicloDocumentoAtual, versoes, historico,
            new SolicitacaoOeEstadoPrevalecerDto(prevalecer.SemCiclo, prevalecer.SemCiclo ? SolicitacaoOeMessages.SemCicloNaBaseInstalada : null, ciclosPrevalecer),
            acoes, pedidoCorrecao, camposDaSolicitacao);
    }

    /// <summary>
    /// GET /api/v1/solicitacoes-oe/:id/documentos/:indice — o XML recebido na versão (sem versão = a vigente), com o mesmo acesso da análise; a rota gera
    /// o DANFE dele (<c>formato=danfe</c>, o renderizador de PDF é da Api).
    /// </summary>
    public async Task<Result<ExportFile>> DocumentoAsync(int id, int indice, int? versao, CancellationToken cancellationToken = default)
    {
        var carregada = await acesso.CarregarAsync(id, cancellationToken);
        if (carregada.IsFailure) return carregada.Error!;
        var s = carregada.Value;
        var v = (await repository.ListVersoesAsync(s.Id, cancellationToken)).FirstOrDefault(x => x.Versao == (versao ?? s.VersaoVigente));
        if (v is null || string.IsNullOrEmpty(v.DocumentosJson) || JsonNode.Parse(v.DocumentosJson) is not JsonArray docs || indice < 0 || indice >= docs.Count
            || docs[indice] is not JsonObject doc || doc["conteudo"] is not JsonValue conteudo || !conteudo.TryGetValue<string>(out var xml))
            return Error.NotFound(SolicitacaoOeMessages.DocumentoNaoEncontrado);
        var nome = SolicitacaoOeLeitor.Texto(doc["nomeArquivo"]) ?? $"solicitacao-{s.NumeroSolicitacao}-v{v.Versao}-{indice + 1}.xml";
        return new ExportFile(nome.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ? nome : nome + ".xml", "application/xml; charset=utf-8",
            Encoding.UTF8.GetBytes(xml));
    }

    private static IReadOnlyList<SolicitacaoOeDivergenciaDto> Divergencias(string? json)
    {
        if (string.IsNullOrEmpty(json) || JsonNode.Parse(json) is not JsonArray lista) return [];
        return lista.OfType<JsonObject>().Select(d => new SolicitacaoOeDivergenciaDto(SolicitacaoOeLeitor.Texto(d["campo"]) ?? "—",
            Texto(d["valorBaseInstalada"]), Texto(d["valorProposto"]))).ToList();
    }

    private static string? Texto(JsonNode? valor) => valor switch
    {
        null => null,
        JsonValue v => SolicitacaoOeLeitor.Data(v) is { } dia && (SolicitacaoOeLeitor.Texto(v)?.Length ?? 0) >= 10 && char.IsAsciiDigit(SolicitacaoOeLeitor.Texto(v)![0])
            ? SolicitacaoOeAvaliador.Dia(dia)
            : SolicitacaoOeLeitor.Texto(v),
        _ => valor.ToJsonString(),
    };

    /// <summary>Os campos alterados de um evento (<c>changes</c> da edição; status anterior e novo da passagem).</summary>
    private static IReadOnlyList<SolicitacaoOeCampoAlteradoDto> CamposDoEvento(string payloadJson)
    {
        try
        {
            if (JsonNode.Parse(payloadJson)?["data"] is not JsonObject data) return [];
            if (data["changes"] is JsonArray changes)
                return changes.OfType<JsonObject>().Select(c => new SolicitacaoOeCampoAlteradoDto(SolicitacaoOeLeitor.Texto(c["field"]) ?? "—",
                    Texto(c["oldValue"]), Texto(c["newValue"]))).ToList();
            if (data["statusNovo"] is not null)
                return [new SolicitacaoOeCampoAlteradoDto("status", SolicitacaoOeLeitor.Texto(data["statusAnterior"]) is { } antes ? CicloStatus.LabelOrSelf(antes) : null,
                    SolicitacaoOeLeitor.Texto(data["statusNovo"]) is { } novo ? CicloStatus.LabelOrSelf(novo) : null)];
            return [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>As versões com os campos que mudaram em relação à anterior (dados propostos, justificativa, dados cadastrais e documentos).</summary>
    private static IReadOnlyList<SolicitacaoOeVersaoDto> Versoes(IReadOnlyList<SolicitacaoOeVersao> versoes, int aberta)
    {
        var lista = new List<SolicitacaoOeVersaoDto>();
        SolicitacaoOeVersao? anterior = null;
        foreach (var v in versoes.OrderBy(x => x.Versao))
        {
            var campos = new List<string>();
            if (anterior is not null)
            {
                var antes = JsonNode.Parse(anterior.DadosPropostosJson) as JsonObject ?? [];
                var depois = JsonNode.Parse(v.DadosPropostosJson) as JsonObject ?? [];
                foreach (var chave in antes.Select(p => p.Key).Union(depois.Select(p => p.Key)).Distinct())
                    if (!JsonNode.DeepEquals(antes[chave], depois[chave])) campos.Add(RotulosDosCampos.GetValueOrDefault(chave, chave));
                if (!string.Equals(anterior.Justificativa, v.Justificativa, StringComparison.Ordinal)) campos.Add("Justificativa do OE");
                if (!JsonNode.DeepEquals(JsonNode.Parse(anterior.CadastrosJson), JsonNode.Parse(v.CadastrosJson))) campos.Add("Dados cadastrais");
                if (!string.Equals(anterior.DocumentosJson ?? string.Empty, v.DocumentosJson ?? string.Empty, StringComparison.Ordinal)) campos.Add("Documentos");
                if (anterior.TipoOperacao != v.TipoOperacao) campos.Insert(0, "Tipo da operação");
            }
            lista.Add(new SolicitacaoOeVersaoDto(v.Versao, v.SituacaoVersao, SolicitacaoOeVersaoSituacao.Label(v.SituacaoVersao), v.VersaoRegistradaEm, v.RecebidaEm,
                v.ResponsavelOeNome, campos, v.Versao == aberta));
            anterior = v;
        }
        return lista;
    }

    /// <summary>O histórico (Bloco 7): a trilha da solicitação e as respostas ao OE com a situação da entrega, as tentativas e a última falha.</summary>
    private async Task<IReadOnlyList<SolicitacaoOeHistoricoDto>> HistoricoAsync(SolicitacaoOe s, IReadOnlyList<RespostaRegistrada> respostas,
        CancellationToken cancellationToken)
    {
        var lista = new List<SolicitacaoOeHistoricoDto>();
        foreach (var t in await repository.ListTrilhaAsync(s.Id, cancellationToken))
        {
            var valores = string.IsNullOrEmpty(t.NewValues) ? null : JsonNode.Parse(t.NewValues) as JsonObject;
            string? V(string chave) => valores?[chave] is JsonNode n ? (n is JsonValue ? SolicitacaoOeLeitor.Texto(n) : n.ToJsonString()) : null;
            var descricao = t.Acao switch
            {
                SolicitacaoOeRecebimento.AcaoTrilha => $"Recebimento da versão {V("versao")}: {V("resultado")}",
                "confirmacao_solicitacao_oe" => $"Confirmada na versão {V("versao")}" + (V("observacao") is { } o ? $": {o}" : "."),
                "recusa_solicitacao_oe" => $"Recusada na versão {V("versao")}: {V("motivo")}",
                "reanalise_solicitacao_oe" => $"Em reanálise: {V("motivo")}",
                "conciliacao_solicitacao_oe" => $"Resultado da conciliação do middleware: {V("resultado_rotulo") ?? V("resultado")}",
                "regularizacao_solicitacao_oe" => $"Regularização registrada: {V("justificativa")}",
                "correcao_solicitada_oe" => $"Correção pedida ao OE: {V("inconsistencia")} — o que corrigir: {V("o_que_corrigir")}",
                "entrega_resposta_oe" => V("resultado") == "NAO_ACEITA" ? "O OE não aceitou a resposta da versão decidida (conflito de versão)." : "Entrega ao OE confirmada pelo middleware.",
                _ => t.Acao,
            };
            lista.Add(new SolicitacaoOeHistoricoDto(t.Em, t.Acao, descricao, t.Usuario, null));
        }
        foreach (var r in respostas)
        {
            var situacao = r.EventId == s.RespostaEventoId && s.RespostaSituacao is { } atual
                ? atual
                : r.Entregas == 0 ? SolicitacaoOeResposta.AguardandoEntrega : SolicitacaoOeResposta.AceitaMiddleware;
            var rotulo = r.EventType switch
            {
                SolicitacaoOeEventos.Confirmada => "Resposta ao OE: confirmação",
                SolicitacaoOeEventos.Recusada => "Resposta ao OE: recusa",
                SolicitacaoOeEventos.Reanalise => "Resposta ao OE: aviso de reanálise",
                SolicitacaoOeEventos.Regularizada => "Pedido de nova conciliação ao middleware",
                SolicitacaoOeEventos.CorrecaoSolicitada => "Resposta ao OE: pedido de correção",
                _ => r.EventType,
            };
            lista.Add(new SolicitacaoOeHistoricoDto(r.OccurredAt, r.EventType, rotulo, null, new SolicitacaoOeRespostaDto(situacao, SolicitacaoOeResposta.Label(situacao),
                r.EventId, r.EventId == s.RespostaEventoId ? s.RespostaEntregueEm : null, r.Tentativas, r.UltimaFalha)));
        }
        return lista.OrderBy(h => h.Em).ToList();
    }
}
