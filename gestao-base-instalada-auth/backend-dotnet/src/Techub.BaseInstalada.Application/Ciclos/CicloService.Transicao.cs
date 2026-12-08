using System.Text.Json;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Filiais;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Ciclos;

public sealed partial class CicloService
{
    public const string TransicaoInvalida = "Transição inválida.";

    /// <summary>De onde veio a passagem de status: a trilha de cada rota continua com a ação dela (a timeline do ciclo as lê).</summary>
    private enum RotaDaPassagem
    {
        Transicao,
        Encerramento,
        Cancelamento,

        /// <summary>Bloco B12: a passagem faz parte de uma movimentação (a operação grava a trilha dos dois ciclos).</summary>
        Movimentacao,
    }

    /// <summary>O pedido de passagem já resolvido pela rota.</summary>
    private sealed record PedidoDePassagem(
        string Destino,
        Optional<string?> Motivo,
        string? Justificativa,
        Optional<string?> DataEvento,
        TransicionarStatusInput? Corpo,
        RotaDaPassagem Rota)
    {
        /// <summary>O que a rota grava junto no ciclo, depois de a passagem ser aceita (a observação do encerramento).</summary>
        public Action<BaseInstaladaCiclo>? AoGravar { get; init; }

        /// <summary>Bloco B12: o caminho da passagem na tabela da ABI-07 (comum, Troca de Endereço ou sistema).</summary>
        public PassagemModo Modo { get; init; } = PassagemModo.Comum;

        /// <summary>
        /// Bloco B12: a operação com dois ciclos de que a passagem faz parte (Troca de Endereço, mudança de Contrato ou de Projeto, troca técnica e as
        /// desistências) — gravada no histórico de status. A passagem da operação não gera evento próprio (o evento é o da operação), não passa pela
        /// trava do destino da Troca de Endereço e não vira desistência da troca técnica.
        /// </summary>
        public string? Operacao { get; init; }

        public bool DaOperacao => Operacao is not null;
    }

    /// <summary>
    /// POST /api/v1/base-instalada/:id/transicionar-status: a passagem de status genérica. Bloco B11 (ABI-07 e ABI-10): a tabela do OE (fora dela, "A
    /// passagem de {atual} para {novo} não é permitida."; de e para Em movimentação, "Use a Troca de Endereço"), os campos obrigatórios do status de
    /// destino (todos de uma vez), a Data de Implantação informada na passagem a Ativo (sem assumir a data de hoje) e a coerência das datas. A
    /// recusa grava <c>tentativa_transicao_invalida</c>. O cancelamento por esta rota exige <c>base_instalada</c> excluir (conferido na rota).
    /// <para>
    /// AJ-BI-01 (bloco B08): na passagem a Em implantação com loja e na passagem a Ativo, a loja precisa ter Vínculo de Cliente vigente na data
    /// efetiva da operação (a data informada; no Ativo, a Data de Implantação) para o Projeto e o Contrato do ciclo — com a cobertura da loja
    /// travada na transação; no Ativo, a loja precisa ter Código de Terceiros. As saídas (devolução, encerramento, cancelamento) não conferem.
    /// </para>
    /// <para>
    /// Bloco B10 (ABI-14): a versão carregada pela tela (<c>version</c>) é conferida; o evento (operação "mudança de status", status anterior e novo,
    /// data efetiva e o estado operacional com a versão nova) vai na mesma gravação do ciclo — falha no evento = nada muda. Bloco B11: o tipo do
    /// evento segue o status de destino — <c>ciclo.encerrado</c>, <c>ciclo.cancelado</c> ou <c>ciclo.status_alterado</c> —, o mesmo qualquer que
    /// seja a rota (um só caminho).
    /// </para>
    /// </summary>
    public async Task<Result<TransicaoDto>> TransicionarAsync(int id, TransicionarStatusInput input, CancellationToken cancellationToken = default)
    {
        var ciclo = await repository.GetAsync(id, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado) return negado;
        if (await ConferirVersaoAsync(ciclo, input.Version, cancellationToken) is { } alterado) return alterado;

        var passou = await PassarAsync(ciclo, new PedidoDePassagem(input.Status!, input.Motivo, input.Justificativa, input.DataEvento, input,
            RotaDaPassagem.Transicao), input.Version, cancellationToken);
        if (passou.IsFailure) return passou.Error!;
        var atual = passou.Value;
        return new TransicaoDto(id, atual.Status, CicloStatus.LabelOrSelf(atual.Status), atual.Situacao,
            CicloStateMachine.NextTransitions(atual.Status, atual).Select(ProximaTransicaoDto.From).ToList());
    }

    /// <summary>GET /api/v1/base-instalada/:id/proximas-transicoes: as passagens da tabela a partir do status atual (sem as da Troca de Endereço).</summary>
    public async Task<Result<ProximasTransicoesDto>> ProximasTransicoesAsync(int id, CancellationToken cancellationToken = default)
    {
        var ciclo = await repository.GetAsync(id, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado) return negado;
        var ativo = await repository.FindAtivoDoCicloAsync(ciclo.AtivoId, cancellationToken);
        // Bloco B12 (ABI-08): o destino de uma Troca de Endereço ainda não efetivada só passa a Em implantação e a Ativo.
        var destinoTravado = await DestinoNaoEfetivadoAsync(ciclo, cancellationToken);
        return new ProximasTransicoesDto(id, ciclo.Status, CicloStatus.LabelOrSelf(ciclo.Status),
            CicloStateMachine.NextTransitions(ciclo.Status, ciclo, new PassagemContexto(ativo?.NumeroSerie, Today))
                .Where(t => !destinoTravado || CicloMovimentacao.PassagemDoDestinoPermitida(t.Status))
                .Select(ProximaTransicaoDto.From).ToList());
    }

    /// <summary>
    /// GET /api/v1/base-instalada/:id/status-history (getStatusHistory, já com <c>u.name</c>/<c>u.login</c> — ADR-014): as
    /// mudanças de status em ordem, com "nome (login)" do autor, o <c>cicloCodigo</c> do <c>metadata_json</c> e os rótulos.
    /// </summary>
    public async Task<Result<IReadOnlyList<StatusHistoryItemDto>>> StatusHistoryAsync(int id, CancellationToken cancellationToken = default)
    {
        var ciclo = await repository.FindResumoAsync(id, BusinessUnitId, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado) return negado;

        var rows = await repository.ListStatusHistoryAsync(id, BusinessUnitId, cancellationToken);
        return rows.Select(h => new StatusHistoryItemDto(h.Id, h.StatusAnterior, h.StatusNovo, h.Motivo, h.Justificativa, h.ChangedAt, h.ChangedByName,
            // JSON_EXTRACT(metadata_json, '$.cicloCodigo'), já convertido pelo mysql2 (texto sem aspas; ausente = null)
            Js.Parse(h.MetadataJson) is JsonObject meta && meta.TryGetPropertyValue("cicloCodigo", out var codigo) ? codigo?.DeepClone() : null,
            string.IsNullOrEmpty(h.StatusAnterior) ? null : CicloStatus.LabelOrSelf(h.StatusAnterior),
            CicloStatus.LabelOrSelf(h.StatusNovo))).ToList();
    }

    /// <summary>
    /// A passagem de status (um só caminho para a transição genérica, o encerramento e o cancelamento — ABI-07): confere a tabela, os campos e as
    /// datas, grava status, situação, os campos do destino, o histórico de status, a versão nova e o evento numa gravação, e depois a trilha da rota.
    /// Devolve o ciclo depois da passagem.
    /// <para>
    /// Bloco B12: o cancelamento do ciclo novo de uma troca técnica antes de Ativo é a desistência da troca (ABI-17) — o substituído volta a Ativo na
    /// mesma operação, com um só evento. O destino de uma Troca de Endereço ainda não efetivada só passa a Em implantação e a Ativo (ABI-08). As
    /// operações com dois ciclos usam as mesmas peças (<see cref="ValidarNaMaquinaAsync"/>, <see cref="ConferirPassagemAsync"/> e
    /// <see cref="AplicarPassagem"/>) em <see cref="ExecutarOperacaoAsync"/>.
    /// </para>
    /// </summary>
    private async Task<Result<BaseInstaladaCiclo>> PassarAsync(BaseInstaladaCiclo ciclo, PedidoDePassagem pedido, JsonElement? versaoLida,
        CancellationToken cancellationToken)
    {
        // ABI-17: o cancelamento do ciclo novo da troca técnica antes de Ativo devolve o substituído a Ativo (desistência da troca técnica).
        if (!pedido.DaOperacao && pedido.Destino == CicloStatus.Cancelado
            && await SubstituidoParaDesfazerAsync(ciclo, cancellationToken) is { } substituido)
            return await DesistirTrocaTecnicaAsync(ciclo, substituido, pedido, versaoLida, cancellationToken);

        var id = ciclo.Id;
        var target = pedido.Destino;
        var atual = ciclo.Status;
        var motivo = pedido.Motivo.Value;

        var (validation, dataEvento) = await ValidarNaMaquinaAsync(ciclo, pedido, cancellationToken);
        if (!validation.Valid)
        {
            if (pedido.Rota == RotaDaPassagem.Transicao)
            {
                var tentativa = new AuditValues { ["status"] = target };
                if (pedido.Motivo.HasValue) tentativa["motivo"] = motivo; // undefined some do JSON
                await audit.LogAsync("tentativa_transicao_invalida", Entity, AuditResult.Error, id, new AuditValues { ["status"] = atual }, tentativa,
                    cancellationToken);
            }
            return Error.Validation(validation.Reason ?? TransicaoInvalida);
        }
        if (await ConferirPassagemAsync(ciclo, pedido, cancellationToken) is { } recusada) return recusada;

        var situacaoAnterior = ciclo.Situacao;
        var agora = clock.Now;
        var data = dataEvento!.Value;

        async Task GravarAsync(BaseInstaladaCiclo alvo, CancellationToken ct)
        {
            AplicarPassagem(alvo, pedido, atual, data, agora);
            // ABI-14: a versão nova e o evento com o estado operacional, gravados junto com o ciclo e o histórico de status.
            await eventos.RegistrarAsync(TipoDoEvento(target), alvo, CicloOperacao.MudancaStatus, evento =>
            {
                evento["statusAnterior"] = atual;
                evento["statusNovo"] = target;
                if (pedido.Motivo.HasValue) evento["motivo"] = motivo;
                evento["changedBy"] = currentUser.Id;
                evento["changes"] = FieldChanges.ToJson([new FieldChange("status", atual, target)]);
                // A data efetiva informada (Data de Implantação, de devolução…), além da hora real da operação (occurredAt).
                var dia = data.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                evento["dataEfetiva"] = dia;
                if (target == CicloStatus.Encerrado)
                {
                    evento["statusFinal"] = target;
                    evento["dataFim"] = dia;
                }
                if (target == CicloStatus.Devolvido && alvo.NfDevolucaoXml is { } xml) evento["nfDevolucaoXml"] = xml;
            }, ct);
        }

        // AJ-BI-01: Em implantação com loja e Ativo conferem o Vínculo de Cliente vigente na data efetiva (as saídas não conferem).
        var conferirVinculo = CicloStatus.ConfereVinculoNaPassagem(target) && ciclo.ClienteId is not null && ciclo.ProjetoId is not null;
        if (conferirVinculo)
        {
            var gravado = await CoberturaConcorrente.ExecutarAsync(vinculos, () => unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var alvo = await repository.GetAsync(id, ct);
                if (alvo is null) return Result.Failure(Error.NotFound(CicloMessages.NotFound));
                await TravarCoberturaAsync(alvo.ClienteId!.Value, ct);
                // Depois de uma corrida perdida o ciclo é lido de novo: a transição (e a versão carregada pela tela) é conferida outra vez no estado atual.
                if (alvo.Status != atual) return Result.Failure(Error.Validation(TransicaoInvalida));
                if (ConcurrencyConflictException.ParseExpectedVersion(versaoLida) is { } lida && alvo.Version != lida)
                    return Result.Failure(await CicloAlteradoAsync(id, ct));
                if (await ConferirVinculoAsync(alvo.ClienteId!.Value, alvo.ProjetoId!.Value, alvo.ContratoId, data, ct) is { } semVinculo)
                    return Result.Failure(semVinculo);
                await GravarAsync(alvo, ct);
                await unitOfWork.SaveChangesAsync(ct); // ciclo + histórico de status + evento numa transação
                return Result.Success();
            }, cancellationToken));
            if (gravado.IsFailure) return gravado.Error!;
            ciclo = await repository.GetAsync(id, cancellationToken) ?? ciclo;
        }
        else
        {
            await GravarAsync(ciclo, cancellationToken);
            // ciclo + histórico de status + evento num SaveChanges (uma transação)
            if (await SalvarAsync(id, cancellationToken) is { } conflito) return conflito;
        }

        await TrilhaDaPassagemAsync(pedido, ciclo, atual, situacaoAnterior, cancellationToken);
        return ciclo;
    }

    /// <summary>
    /// A data do evento e a máquina de estados: a tabela no modo do pedido, os campos do destino e as datas (ABI-07/ABI-10). No Ativo, a data é a Data
    /// de Implantação informada (sem ela, a passagem é recusada); nas demais, a data informada ou hoje; na volta a Ativo das desistências (bloco B12),
    /// a Data de Implantação que o ciclo já tinha. Bloco B12 (ABI-08): o destino de uma Troca de Endereço ainda não efetivada só passa a Em implantação e
    /// a Ativo pela passagem comum (a recusa conta como passagem inválida).
    /// </summary>
    private async Task<(TransitionValidation Validacao, DateTime? Data)> ValidarNaMaquinaAsync(BaseInstaladaCiclo ciclo, PedidoDePassagem pedido,
        CancellationToken cancellationToken)
    {
        var target = pedido.Destino;
        var corpo = pedido.Corpo;
        if (!pedido.DaOperacao && !CicloMovimentacao.PassagemDoDestinoPermitida(target) && await DestinoNaoEfetivadoAsync(ciclo, cancellationToken))
            return (TransitionValidation.Fail(CicloMessages.DestinoNaoEfetivado), null);

        var volta = pedido.Modo != PassagemModo.Comum && target == CicloStatus.Ativo;
        var dataInformada = string.IsNullOrEmpty(pedido.DataEvento.Value) ? (DateTime?)null : CicloValues.ToDateColumn(pedido.DataEvento.Value);
        var dataEvento = volta ? ciclo.DataAtivacao ?? Today : target == CicloStatus.Ativo ? dataInformada : dataInformada ?? Today;
        var contexto = new PassagemContexto(
            target == CicloStatus.Ativo && !volta ? (await repository.FindAtivoDoCicloAsync(ciclo.AtivoId, cancellationToken))?.NumeroSerie : null, Today);
        var validation = CicloStateMachine.Validate(ciclo.Status, target, ciclo,
            new TransitionPayload(pedido.Motivo.Value, corpo?.NfDevolucaoNumero.Value, corpo?.NfDevolucaoXml.Value, dataEvento), contexto, pedido.Modo);
        return (validation, dataEvento);
    }

    /// <summary>As conferências da passagem fora da máquina de estados: a filial de entrada da NF de devolução (AJ-BI-03) e a loja do Ativo (AJ-BI-01).</summary>
    private async Task<Error?> ConferirPassagemAsync(BaseInstaladaCiclo ciclo, PedidoDePassagem pedido, CancellationToken cancellationToken)
    {
        var target = pedido.Destino;
        var corpo = pedido.Corpo;
        // AJ-BI-03: a filial de entrada da NF de devolução (gravada só na confirmação da devolução) precisa ser da empresa ativa e estar Ativa,
        // salvo quando o valor não muda. Recusa sem gravar nada.
        if (target == CicloStatus.Devolvido && corpo is not null && corpo.NfDevolucaoFilialEntradaId.HasValue
            && NodeCompat.IsTruthy(corpo.NfDevolucaoFilialEntradaId.Value)
            && Changing(corpo.NfDevolucaoFilialEntradaId, ciclo.NfDevolucaoFilialEntradaId)
            && await ValidateFilialAsync(IdArg.From(corpo.NfDevolucaoFilialEntradaId.Value), FilialUsoCiclo.Entrada, cancellationToken) is { } entradaInvalida)
            return entradaInvalida;

        // AJ-BI-01: no Ativo, a loja precisa ter Código de Terceiros (a volta a Ativo das desistências devolve o status que o ciclo já tinha).
        if (target == CicloStatus.Ativo && pedido.Modo == PassagemModo.Comum && ciclo.ClienteId is { } lojaDoAtivo
            && await LojaSemCodigoAsync(lojaDoAtivo, cancellationToken) is { } semCodigo)
            return semCodigo;
        return null;
    }

    /// <summary>
    /// Grava a passagem já aceita no ciclo: status, situação, os campos do destino (com a data do evento), o que a rota acrescenta, o histórico de status
    /// (com a rota e a operação no metadata) e a versão nova. Bloco B12: a volta a Ativo das desistências mantém a Data de Implantação do ciclo.
    /// </summary>
    private void AplicarPassagem(BaseInstaladaCiclo alvo, PedidoDePassagem pedido, string atual, DateTime data, DateTime agora)
    {
        var target = pedido.Destino;
        var motivo = pedido.Motivo.Value;
        var corpo = pedido.Corpo;
        var implantacao = alvo.DataAtivacao;
        CicloStateMachine.Apply(alvo, target, motivo, pedido.Justificativa, data, agora, currentUser.Id ?? 0,
            corpo is null ? null : c => ApplyNfDevolucao(c, corpo));
        if (pedido.Modo != PassagemModo.Comum && target == CicloStatus.Ativo) alvo.DataAtivacao = implantacao;
        pedido.AoGravar?.Invoke(alvo);
        var metadata = new JsonObject();
        if (pedido.DataEvento.HasValue) metadata["data_evento"] = pedido.DataEvento.Value;
        metadata["cicloCodigo"] = alvo.CicloCodigo;
        if (pedido.Rota is RotaDaPassagem.Encerramento or RotaDaPassagem.Cancelamento)
            metadata["rota"] = pedido.Rota == RotaDaPassagem.Encerramento ? "encerramento" : "cancelamento";
        if (pedido.Operacao is { } operacao) metadata["operacao"] = operacao;
        // Bloco B14 (ABI-04): a passagem feita pela confirmação de uma Solicitação de Conciliação registra o Nº e a versão no histórico de status.
        if (contextoDosEventos?.SolicitacaoOe is { } solicitacaoOe) metadata["solicitacaoOe"] = solicitacaoOe.DeepClone();
        repository.AddStatusHistory(new CicloStatusHistory
        {
            CicloId = alvo.Id,
            BusinessUnitId = alvo.BusinessUnitId,
            StatusAnterior = atual,
            StatusNovo = target,
            Motivo = BaseInstaladaCiclo.OuNulo(motivo),
            Justificativa = BaseInstaladaCiclo.OuNulo(pedido.Justificativa),
            ChangedBy = currentUser.Id,
            ChangedAt = agora,
            MetadataJson = metadata.ToJsonString(),
        });
        MarcarAlteracao(alvo);
    }

    /// <summary>O tipo do evento pelo status de destino (o mesmo para qualquer rota): Encerrado, Cancelado ou a mudança de status.</summary>
    private static string TipoDoEvento(string destino) => destino switch
    {
        CicloStatus.Encerrado => "ciclo.encerrado",
        CicloStatus.Cancelado => "ciclo.cancelado",
        _ => "ciclo.status_alterado",
    };

    /// <summary>A trilha de cada rota, com as chaves de antes (a timeline do ciclo lê <c>transicao_status_ciclo</c>, <c>encerramento_ciclo</c> e <c>cancelamento_ciclo</c>).</summary>
    private async Task TrilhaDaPassagemAsync(PedidoDePassagem pedido, BaseInstaladaCiclo ciclo, string statusAnterior, string situacaoAnterior,
        CancellationToken cancellationToken)
    {
        var motivo = pedido.Motivo.Value;
        switch (pedido.Rota)
        {
            case RotaDaPassagem.Transicao:
            {
                var novos = new AuditValues { ["status"] = ciclo.Status, ["situacao"] = ciclo.Situacao };
                if (pedido.Motivo.HasValue) novos["motivo"] = motivo;
                await audit.SuccessAsync("transicao_status_ciclo", Entity, ciclo.Id,
                    new AuditValues { ["status"] = statusAnterior, ["situacao"] = situacaoAnterior }, novos, cancellationToken);
                break;
            }
            case RotaDaPassagem.Encerramento:
                // As chaves do encerramento de antes; a observação vem anexada pela rota (EncerrarAsync).
                break;
            case RotaDaPassagem.Cancelamento:
                await audit.SuccessAsync("cancelamento_ciclo", Entity, ciclo.Id,
                    new AuditValues { ["status"] = statusAnterior, ["situacao"] = situacaoAnterior }, new AuditValues
                    {
                        ["status"] = CicloStatus.Cancelado,
                        ["situacao"] = CicloSituacao.Encerrado,
                        ["motivo_cancelamento"] = motivo,
                        ["data_cancelamento"] = ciclo.DataCancelamento?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    }, cancellationToken);
                break;
        }
    }

    /// <summary>Colunas da NF de devolução enviadas no corpo (<c>if (x !== undefined) updates[x] = x || null</c>).</summary>
    private static void ApplyNfDevolucao(BaseInstaladaCiclo c, TransicionarStatusInput input)
    {
        if (input.NfDevolucaoNumero.HasValue) c.NfDevolucaoNumero = BaseInstaladaCiclo.OuNulo(input.NfDevolucaoNumero.Value);
        if (input.NfDevolucaoSerie.HasValue) c.NfDevolucaoSerie = BaseInstaladaCiclo.OuNulo(input.NfDevolucaoSerie.Value);
        if (input.NfDevolucaoDataEmissao.HasValue) c.NfDevolucaoDataEmissao = CicloValues.ToDateColumn(BaseInstaladaCiclo.OuNulo(input.NfDevolucaoDataEmissao.Value));
        if (input.NfDevolucaoChaveAcesso.HasValue) c.NfDevolucaoChaveAcesso = BaseInstaladaCiclo.OuNulo(input.NfDevolucaoChaveAcesso.Value);
        if (input.NfDevolucaoXml.HasValue) c.NfDevolucaoXml = BaseInstaladaCiclo.OuNulo(input.NfDevolucaoXml.Value);
        if (input.NfDevolucaoFilialEntradaId.HasValue)
            c.NfDevolucaoFilialEntradaId = CicloValues.ToIntColumn(NodeCompat.IsTruthy(input.NfDevolucaoFilialEntradaId.Value)
                ? CicloValues.Raw(input.NfDevolucaoFilialEntradaId.Value) : null);
        if (input.NfDevolucaoObservacao.HasValue) c.NfDevolucaoObservacao = BaseInstaladaCiclo.OuNulo(input.NfDevolucaoObservacao.Value);
    }
}
