using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>
/// Bloco B12 (Épico 5, ABI.2) — as movimentações do ciclo com dois ciclos numa só operação:
/// <list type="bullet">
/// <item><b>ABI-08 — Troca de Endereço:</b> a origem Ativa passa a Em movimentação e nasce o destino na loja nova (mesmo Ativo, Projeto e Contrato);
/// depois, a conclusão (a origem passa a Encerrado com o destino Ativo), a desistência (o destino passa a Cancelado e a origem volta a Ativo) ou a
/// conversão em devolução (a origem passa a Em processo de devolução).</item>
/// <item><b>ABI-09 — Mudar Contrato ou Projeto:</b> o ciclo Ativo passa a Encerrado e nasce o ciclo Ativo no vínculo novo, com a Data de Implantação
/// igual à data efetiva.</item>
/// <item><b>ABI-17 — troca técnica:</b> a inclusão do ciclo novo passa o substituído a Em processo de devolução; o cancelamento do ciclo novo antes de
/// Ativo devolve o substituído a Ativo (desistência).</item>
/// </list>
/// Toda passagem vai pela máquina de estados no modo dela (<see cref="PassagemModo"/>), com o histórico de status (a operação no metadata) e a versão
/// nova de cada ciclo; a operação toda — passagens, ciclo novo e o evento único com o estado operacional dos dois ciclos — vai numa transação
/// (<see cref="ExecutarOperacaoAsync"/>). Nenhum <c>ciclo.status_alterado</c> sai das passagens da operação (ABI-14). A trilha de cada ciclo usa as
/// ações que a timeline já lê (<c>transicao_status_ciclo</c>, <c>encerramento_ciclo</c>, <c>cancelamento_ciclo</c>, <c>criacao_ciclo</c>), com a
/// operação nos valores.
/// </summary>
public sealed partial class CicloService
{
    /// <summary>Uma passagem da operação: o ciclo, o papel dele no evento, o pedido e a versão lida pela tela (só a do ciclo da rota).</summary>
    private sealed record PassagemDaOperacao(int CicloId, string Papel, PedidoDePassagem Pedido, JsonElement? VersaoLida = null);

    /// <summary>Uma operação com dois ciclos (bloco B12).</summary>
    private sealed record OperacaoDeCiclos(string Operacao, string Evento, string PapelDoAgregado, IReadOnlyList<PassagemDaOperacao> Passagens)
    {
        /// <summary>A loja cuja cobertura fica travada no começo da transação (operações simultâneas da CLI-05), quando a operação confere o vínculo.</summary>
        public int? LojaParaTravar { get; init; }

        /// <summary>O que a operação confere dentro da transação, depois da trava (o Vínculo de Cliente vigente na data efetiva).</summary>
        public Func<CancellationToken, Task<Error?>>? ConferirNaTransacao { get; init; }

        /// <summary>Os ciclos que entram no evento sem passagem (o destino Ativo na conclusão, por exemplo): papel e id.</summary>
        public IReadOnlyList<(string Papel, int CicloId)> Outros { get; init; } = [];

        /// <summary>O ciclo novo, montado depois das passagens (os ciclos já passados pelo papel).</summary>
        public Func<IReadOnlyDictionary<string, BaseInstaladaCiclo>, BaseInstaladaCiclo>? NovoCiclo { get; init; }

        public string? PapelDoNovo { get; init; }

        /// <summary>Os campos da operação no <c>data</c> do evento.</summary>
        public Action<JsonObject, IReadOnlyDictionary<string, BaseInstaladaCiclo>>? Extra { get; init; }
    }

    /// <summary>Os ciclos da operação depois da gravação, pelo papel, e o status e a situação de antes de cada passagem.</summary>
    private sealed record OperacaoGravada(IReadOnlyDictionary<string, BaseInstaladaCiclo> Ciclos, IReadOnlyDictionary<string, (string Status, string Situacao)> Antes);

    private const string PapelOrigem = "origem";
    private const string PapelDestino = "destino";
    private const string PapelEncerrado = "encerrado";
    private const string PapelNovo = "novo";
    private const string PapelSubstituido = "substituido";

    // ── ABI-08: Troca de Endereço ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// POST /api/v1/base-instalada/:id/troca-endereco (ABI-08): a origem Ativa passa a Em movimentação e nasce o destino na loja informada, com o mesmo
    /// Ativo, Projeto e Contrato (e o Aditivo), a origem, o motivo Troca de Endereço e a Data de Saída; o destino nasce Pendente (o padrão) ou Ativo, com
    /// a Data de Implantação, e sem os campos de amortização. A loja de destino precisa estar Ativa, ser outra e ter Vínculo de Cliente vigente com o
    /// Projeto e o Contrato na Data de Saída (também no Projeto Bloqueado ou Inativo — exceção controlada da D-005, Q-021 a: nada de vínculo novo). Um só
    /// evento, <c>ciclo.troca_endereco_iniciada</c>.
    /// </summary>
    public async Task<Result<MovimentacaoDto>> IniciarTrocaEnderecoAsync(int id, TrocaEnderecoInput input, CancellationToken cancellationToken = default)
    {
        var ciclo = await repository.GetAsync(id, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado) return negado;
        if (await ConferirVersaoAsync(ciclo, input.Version, cancellationToken) is { } alterado) return alterado;
        if (ciclo.Status != CicloStatus.Ativo) return Error.Validation(CicloMessages.TrocaEnderecoSoDoAtivo);

        var erros = new List<CampoInvalido>();
        var loja = IdArg.From(input.ClienteId);
        if (!loja.Truthy) erros.Add(new CampoInvalido("cliente_id", CicloMessages.LojaDestinoObrigatoria));
        var saida = DataInformada(input.DataSaida);
        if (!saida.Informada) erros.Add(new CampoInvalido("data_saida", CicloMessages.DataSaidaObrigatoria));
        else if (saida.Valor is not { } dataSaidaInformada) erros.Add(new CampoInvalido("data_saida", CicloMessages.DataSaidaInvalida));
        else erros.AddRange(CicloDatas.Movimentacao(dataSaidaInformada, CicloMessages.DataSaidaRotulo, ciclo.DataAtivacao, Today)
            .Select(m => new CampoInvalido("data_saida", m)));
        var statusDestino = string.IsNullOrEmpty(input.StatusDestino) ? CicloStatus.Pendente : input.StatusDestino;
        if (!CicloMovimentacao.StatusDoDestino.Contains(statusDestino)) erros.Add(new CampoInvalido("status_destino", CicloMessages.StatusDoDestinoInvalido));
        DateTime? implantacao = null;
        if (statusDestino == CicloStatus.Ativo)
        {
            var informada = DataInformada(input.DataAtivacao);
            if (!informada.Informada)
                erros.Add(new CampoInvalido("data_ativacao", CicloStateMachine.Obrigatorio("Data de Implantação", CicloStatus.Ativo, feminino: true)));
            else if (informada.Valor is not { } valor) erros.Add(new CampoInvalido("data_ativacao", CicloMessages.DataImplantacaoInvalida));
            else
            {
                implantacao = valor;
                erros.AddRange(CicloDatas.Implantacao(valor, null, Today).Select(m => new CampoInvalido("data_ativacao", m)));
            }
        }
        if (erros.Count > 0) return Campos(erros);
        var dataSaida = saida.Valor!.Value;

        var lojaDestino = loja.Id is { } lojaId ? await repository.FindLojaAsync(lojaId, cancellationToken) : null;
        if (lojaDestino is null) return Error.Validation(CicloMessages.ClienteNaoEncontrado, "cliente_id");
        if (lojaDestino.Status != "ATIVO") return Error.Validation(CicloMessages.ClienteInativo, "cliente_id");
        if (lojaDestino.Id == ciclo.ClienteId) return Error.Validation(CicloMessages.LojaDestinoIgualOrigem, "cliente_id");
        if (ciclo.ProjetoId is not { } projeto) return Error.Validation(CicloStateMachine.Obrigatorio("Projeto", CicloStatus.Ativo), "projeto_id");
        if (statusDestino == CicloStatus.Ativo)
        {
            if (await LojaSemCodigoAsync(lojaDestino.Id, cancellationToken) is { } semCodigo) return semCodigo;
            if (string.IsNullOrWhiteSpace((await repository.FindAtivoDoCicloAsync(ciclo.AtivoId, cancellationToken))?.NumeroSerie))
                return Error.Validation(CicloStateMachine.Obrigatorio("Número de série do Ativo", CicloStatus.Ativo), "ativo_id");
        }

        var operacao = new OperacaoDeCiclos(CicloOperacao.TrocaEnderecoIniciada, CicloEventoMovimentacao.TrocaEnderecoIniciada, PapelOrigem,
        [
            new PassagemDaOperacao(id, PapelOrigem, new PedidoDePassagem(CicloStatus.EmMovimentacao, default, null, default, null, RotaDaPassagem.Movimentacao)
            {
                Modo = PassagemModo.TrocaDeEndereco,
                Operacao = "troca_endereco",
            }, input.Version),
        ])
        {
            LojaParaTravar = lojaDestino.Id,
            ConferirNaTransacao = ct => ConferirVinculoAsync(lojaDestino.Id, projeto, ciclo.ContratoId, dataSaida, ct),
            NovoCiclo = c =>
            {
                var novo = NovoCicloDaMovimentacao(c[PapelOrigem], statusDestino, dataSaida, CicloMotivoMovimentacao.TrocaEndereco);
                novo.ClienteId = lojaDestino.Id;
                novo.DataAtivacao = implantacao;
                novo.DataSaidaLocalidadeOrigem = dataSaida;
                return novo;
            },
            PapelDoNovo = PapelDestino,
            Extra = (data, c) =>
            {
                data["cicloOrigemId"] = c[PapelOrigem].Id;
                data["cicloDestinoId"] = c[PapelDestino].Id;
                data["dataSaida"] = Dia(dataSaida);
                data["lojaOrigemId"] = c[PapelOrigem].ClienteId;
                data["lojaDestinoId"] = lojaDestino.Id;
            },
        };
        var gravada = await ExecutarOperacaoAsync(operacao, cancellationToken);
        if (gravada.IsFailure) return gravada.Error!;
        var (origem, destino) = (gravada.Value.Ciclos[PapelOrigem], gravada.Value.Ciclos[PapelDestino]);

        await TrilhaDaPassagemDaOperacaoAsync(origem, gravada.Value.Antes[PapelOrigem], "troca_endereco", new AuditValues { ["ciclo_destino_id"] = destino.Id },
            cancellationToken);
        await TrilhaDoCicloNovoAsync(destino, "troca_endereco", cancellationToken);
        return Movimentacao("troca_endereco", origem, destino, operacao.Evento);
    }

    /// <summary>
    /// POST /api/v1/base-instalada/:id/troca-endereco/concluir (e o encerramento da origem Em movimentação pela rota de encerramento — ABI-08): a origem
    /// passa a Encerrado, com o motivo "Troca de Endereço", só com o destino Ativo (a aplicação não encerra a origem sozinha). Evento
    /// <c>ciclo.troca_endereco_concluida</c>, com o estado dos dois ciclos.
    /// </summary>
    public async Task<Result<MovimentacaoDto>> ConcluirTrocaEnderecoAsync(int id, EtapaTrocaEnderecoInput input, CancellationToken cancellationToken = default)
    {
        var ciclo = await repository.GetAsync(id, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado) return negado;
        if (await ConferirVersaoAsync(ciclo, input.Version, cancellationToken) is { } alterado) return alterado;
        if (ciclo.Status != CicloStatus.EmMovimentacao || await repository.FindDestinoDaTrocaAsync(id, cancellationToken) is not { } destino)
            return Error.Validation(CicloMessages.SemTrocaEmAndamento);
        if (destino.Status != CicloStatus.Ativo) return Error.Validation(CicloMessages.ConclusaoExigeDestinoAtivo(destino.CicloCodigo));

        var observacao = BaseInstaladaCiclo.TextoOuNulo(input.Observacao);
        var operacao = new OperacaoDeCiclos(CicloOperacao.TrocaEnderecoConcluida, CicloEventoMovimentacao.TrocaEnderecoConcluida, PapelOrigem,
        [
            new PassagemDaOperacao(id, PapelOrigem, new PedidoDePassagem(CicloStatus.Encerrado, new Optional<string?>(CicloMovimentacao.MotivoConclusao), null,
                string.IsNullOrWhiteSpace(input.DataEncerramentoDaSolicitacao) ? default : new Optional<string?>(input.DataEncerramentoDaSolicitacao), null,
                RotaDaPassagem.Movimentacao)
            {
                Modo = PassagemModo.TrocaDeEndereco,
                Operacao = "troca_endereco_conclusao",
                AoGravar = c =>
                {
                    if (observacao is not null) c.Observacao = observacao;
                },
            }, input.Version),
        ])
        {
            Outros = [(PapelDestino, destino.Id)],
            Extra = (data, c) =>
            {
                data["cicloOrigemId"] = c[PapelOrigem].Id;
                data["cicloDestinoId"] = c[PapelDestino].Id;
                data["motivo"] = CicloMovimentacao.MotivoConclusao;
            },
        };
        var gravada = await ExecutarOperacaoAsync(operacao, cancellationToken);
        if (gravada.IsFailure) return gravada.Error!;
        var origem = gravada.Value.Ciclos[PapelOrigem];
        var antes = gravada.Value.Antes[PapelOrigem];
        var depois = new AuditValues
        {
            ["status"] = origem.Status,
            ["situacao"] = origem.Situacao,
            ["data_fim"] = origem.DataFim is { } fim ? Dia(fim) : null,
            ["motivo_encerramento"] = origem.MotivoEncerramento,
            ["operacao"] = "troca_endereco_conclusao",
            ["ciclo_destino_id"] = destino.Id,
        };
        if (observacao is not null) depois["observacao"] = observacao;
        await audit.SuccessAsync("encerramento_ciclo", Entity, id, new AuditValues { ["status"] = antes.Status, ["situacao"] = antes.Situacao }, depois,
            cancellationToken);
        return Movimentacao("troca_endereco_conclusao", origem, gravada.Value.Ciclos[PapelDestino], operacao.Evento);
    }

    /// <summary>
    /// POST /api/v1/base-instalada/:id/troca-endereco/desistir (ABI-08; <c>:id</c> = a origem ou o destino): só antes da efetivação (o destino ainda não
    /// chegou a Ativo e nenhum outro ciclo o referencia — Q-060 b), com a justificativa. O destino passa a Cancelado, com o motivo "Movimentação
    /// desistida", e a origem volta a Ativo (a passagem que só a Troca de Endereço faz), na mesma transação. Não exige <c>base_instalada</c> excluir
    /// (Q-060 a). Evento <c>ciclo.troca_endereco_desistida</c>.
    /// </summary>
    public async Task<Result<MovimentacaoDto>> DesistirTrocaEnderecoAsync(int id, EtapaTrocaEnderecoInput input, CancellationToken cancellationToken = default)
    {
        var ciclo = await repository.GetAsync(id, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado) return negado;
        if (await ConferirVersaoAsync(ciclo, input.Version, cancellationToken) is { } alterado) return alterado;
        var justificativa = NodeCompat.JsTrim(input.Justificativa ?? string.Empty);
        if (justificativa.Length == 0) return Error.Validation(CicloMessages.JustificativaDesistenciaObrigatoria, "justificativa");
        if (justificativa.Length > CicloMessages.JustificativaMax) return Error.Validation(CicloMessages.JustificativaLonga, "justificativa");

        int origemId;
        CicloRefRow? destino;
        if (ciclo.Status == CicloStatus.EmMovimentacao)
        {
            origemId = id;
            destino = await repository.FindDestinoDaTrocaAsync(id, cancellationToken);
        }
        else if (ciclo.MotivoMovimentacao == CicloMotivoMovimentacao.TrocaEndereco && ciclo.CicloOrigemId is { } doDestino
                 && await repository.FindStatusAsync(doDestino, cancellationToken) == CicloStatus.EmMovimentacao)
        {
            origemId = doDestino;
            destino = new CicloRefRow(ciclo.Id, ciclo.CicloCodigo, ciclo.Status);
        }
        else return Error.Validation(CicloMessages.SemTrocaEmAndamento);
        if (destino is null) return Error.Validation(CicloMessages.SemTrocaEmAndamento);
        if (destino.Status is not (CicloStatus.Pendente or CicloStatus.EmImplantacao) || await repository.TemOperacaoPosteriorAsync(destino.Id, cancellationToken))
            return Error.Validation(CicloMessages.MovimentacaoEfetivada);

        // O destino primeiro: ele deixa de ser o ciclo vigente do Ativo antes de a origem voltar a ser.
        var operacao = new OperacaoDeCiclos(CicloOperacao.TrocaEnderecoDesistida, CicloEventoMovimentacao.TrocaEnderecoDesistida, PapelOrigem,
        [
            new PassagemDaOperacao(destino.Id, PapelDestino, new PedidoDePassagem(CicloStatus.Cancelado,
                new Optional<string?>(CicloMovimentacao.MotivoDesistencia), justificativa, default, null, RotaDaPassagem.Movimentacao)
            {
                Operacao = "troca_endereco_desistencia",
            }, destino.Id == id ? input.Version : null),
            new PassagemDaOperacao(origemId, PapelOrigem, new PedidoDePassagem(CicloStatus.Ativo, default, justificativa, default, null,
                RotaDaPassagem.Movimentacao)
            {
                Modo = PassagemModo.TrocaDeEndereco,
                Operacao = "troca_endereco_desistencia",
            }, origemId == id ? input.Version : null),
        ])
        {
            Extra = (data, c) =>
            {
                data["cicloOrigemId"] = c[PapelOrigem].Id;
                data["cicloDestinoId"] = c[PapelDestino].Id;
                data["motivo"] = CicloMovimentacao.MotivoDesistencia;
                data["justificativa"] = justificativa;
            },
        };
        var gravada = await ExecutarOperacaoAsync(operacao, cancellationToken);
        if (gravada.IsFailure) return gravada.Error!;
        var (origem, cancelado) = (gravada.Value.Ciclos[PapelOrigem], gravada.Value.Ciclos[PapelDestino]);
        await TrilhaDoCancelamentoDaOperacaoAsync(cancelado, gravada.Value.Antes[PapelDestino], "troca_endereco_desistencia", justificativa, cancellationToken);
        await TrilhaDaPassagemDaOperacaoAsync(origem, gravada.Value.Antes[PapelOrigem], "troca_endereco_desistencia",
            new AuditValues { ["justificativa"] = justificativa, ["ciclo_destino_id"] = cancelado.Id }, cancellationToken);
        return id == origem.Id
            ? Movimentacao("troca_endereco_desistencia", origem, cancelado, operacao.Evento)
            : Movimentacao("troca_endereco_desistencia", cancelado, origem, operacao.Evento);
    }

    /// <summary>
    /// POST /api/v1/base-instalada/:id/troca-endereco/converter-devolucao (ABI-08, Q-050 b): a origem Em movimentação passa a Em processo de devolução,
    /// com o motivo da devolução, quando a transferência vira devolução física. O destino não muda (a trava dele acaba: a origem deixou de estar Em
    /// movimentação). Evento <c>ciclo.troca_endereco_convertida_devolucao</c>.
    /// </summary>
    public async Task<Result<MovimentacaoDto>> ConverterTrocaEnderecoEmDevolucaoAsync(int id, EtapaTrocaEnderecoInput input,
        CancellationToken cancellationToken = default)
    {
        var ciclo = await repository.GetAsync(id, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado) return negado;
        if (await ConferirVersaoAsync(ciclo, input.Version, cancellationToken) is { } alterado) return alterado;
        if (ciclo.Status != CicloStatus.EmMovimentacao) return Error.Validation(CicloMessages.SemTrocaEmAndamento);
        var motivo = NodeCompat.JsTrim(input.Motivo ?? string.Empty);
        if (motivo.Length > CicloMessages.MotivoCancelamentoMax) return Error.Validation(CicloMessages.JustificativaLonga, "motivo");
        var destino = await repository.FindDestinoDaTrocaAsync(id, cancellationToken);

        var operacao = new OperacaoDeCiclos(CicloOperacao.TrocaEnderecoConvertidaDevolucao, CicloEventoMovimentacao.TrocaEnderecoConvertidaDevolucao,
            PapelOrigem,
        [
            new PassagemDaOperacao(id, PapelOrigem, new PedidoDePassagem(CicloStatus.EmProcessoDevolucao, new Optional<string?>(motivo), null,
                string.IsNullOrWhiteSpace(input.DataEvento) ? default : new Optional<string?>(input.DataEvento), null, RotaDaPassagem.Movimentacao)
            {
                Modo = PassagemModo.TrocaDeEndereco,
                Operacao = "troca_endereco_conversao_devolucao",
            }, input.Version),
        ])
        {
            Outros = destino is null ? [] : [(PapelDestino, destino.Id)],
            Extra = (data, c) =>
            {
                data["cicloOrigemId"] = c[PapelOrigem].Id;
                data["cicloDestinoId"] = c.TryGetValue(PapelDestino, out var d) ? d.Id : null;
                data["motivo"] = motivo;
            },
        };
        var gravada = await ExecutarOperacaoAsync(operacao, cancellationToken);
        if (gravada.IsFailure) return gravada.Error!;
        var origem = gravada.Value.Ciclos[PapelOrigem];
        await TrilhaDaPassagemDaOperacaoAsync(origem, gravada.Value.Antes[PapelOrigem], "troca_endereco_conversao_devolucao",
            new AuditValues { ["motivo"] = motivo, ["ciclo_destino_id"] = destino?.Id }, cancellationToken);
        return Movimentacao("troca_endereco_conversao_devolucao", origem, gravada.Value.Ciclos.GetValueOrDefault(PapelDestino), operacao.Evento);
    }

    /// <summary>
    /// A Troca de Endereço ainda não efetivada de que o ciclo é o destino (D-005, Q-021 c): o ciclo nasceu de uma Troca de Endereço, ainda não chegou a
    /// Ativo e a origem continua Em movimentação.
    /// </summary>
    private async Task<bool> DestinoNaoEfetivadoAsync(BaseInstaladaCiclo ciclo, CancellationToken cancellationToken) =>
        ciclo.MotivoMovimentacao == CicloMotivoMovimentacao.TrocaEndereco && ciclo.CicloOrigemId is { } origem
        && ciclo.Status is CicloStatus.Pendente or CicloStatus.EmImplantacao
        && await repository.FindStatusAsync(origem, cancellationToken) == CicloStatus.EmMovimentacao;

    // ── ABI-09: Mudar Contrato ou Projeto ───────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// POST /api/v1/base-instalada/:id/mudar-vinculo (ABI-09): do ciclo Ativo, o Contrato novo (do mesmo Projeto) ou o Projeto novo e um Contrato dele,
    /// com a data efetiva (obrigatória, não futura, não anterior à Data de Implantação). O ciclo passa a Encerrado, com o motivo "Mudança de Contrato" ou
    /// "Mudança de Projeto" e a data efetiva, e nasce o ciclo Ativo no vínculo novo (Data de Implantação = data efetiva, origem no anterior, sem os campos
    /// de amortização). Os dois Projetos são conferidos contra a abrangência do usuário, e não contra o Projeto ativo [proposta]: fora dela, 403
    /// <c>projeto-fora-do-contexto</c>. O Projeto e o Contrato novos precisam estar Ativos (sem a exceção do Projeto Bloqueado ou Inativo); a loja continua
    /// a mesma e precisa de Vínculo de Cliente vigente com eles na data efetiva. Evento <c>ciclo.mudanca_vinculo_registrada</c>.
    /// </summary>
    public async Task<Result<MovimentacaoDto>> MudarVinculoAsync(int id, MudarVinculoInput input, CancellationToken cancellationToken = default)
    {
        var ciclo = await repository.GetAsync(id, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (ciclo.ProjetoId is { } projetoAtual
            && await projetoContexto.VerificarAsync(projetoAtual, ProjetoContextoModo.Abrangencia, Entity, cancellationToken: cancellationToken) is { } negado)
            return negado;
        if (await ConferirVersaoAsync(ciclo, input.Version, cancellationToken) is { } alterado) return alterado;
        if (ciclo.Status != CicloStatus.Ativo) return Error.Validation(CicloMessages.MudancaSoDoAtivo);

        var erros = new List<CampoInvalido>();
        var contratoArg = IdArg.From(input.ContratoId);
        if (!contratoArg.Truthy) erros.Add(new CampoInvalido("contrato_id", CicloMessages.MudancaContratoObrigatorio));
        var efetiva = DataInformada(input.DataEfetiva);
        if (!efetiva.Informada) erros.Add(new CampoInvalido("data_efetiva", CicloMessages.DataEfetivaObrigatoria));
        else if (efetiva.Valor is not { } dataInformada) erros.Add(new CampoInvalido("data_efetiva", CicloMessages.DataEfetivaInvalida));
        else erros.AddRange(CicloDatas.Movimentacao(dataInformada, CicloMessages.DataEfetivaRotulo, ciclo.DataAtivacao, Today)
            .Select(m => new CampoInvalido("data_efetiva", m)));
        if (erros.Count > 0) return Campos(erros);
        var dataEfetiva = efetiva.Valor!.Value;

        var projetoArg = IdArg.From(input.ProjetoId);
        var projetoNovo = projetoArg.Truthy ? projetoArg.Id : ciclo.ProjetoId;
        if (projetoNovo is not { } projetoId) return Error.Validation(CicloStateMachine.Obrigatorio("Projeto", CicloStatus.Ativo), "projeto_id");
        var projeto = await repository.FindProjetoStatusAsync(projetoId, cancellationToken);
        if (projeto is null) return Error.Validation(CicloMessages.ProjetoNaoEncontradoBu, "projeto_id");
        if (projetoId != ciclo.ProjetoId
            && await projetoContexto.VerificarAsync(projetoId, ProjetoContextoModo.Abrangencia, Entity, cancellationToken: cancellationToken) is { } foraDaAbrangencia)
            return foraDaAbrangencia;
        // Destino Ativo (D-005, Q-021 a): a verificação "Projeto aceita inclusão" da PRJ-03, sem a exceção da troca técnica e da Troca de Endereço.
        if (ProjetoInclusao.Recusa(projeto.Value.Codigo, projeto.Value.Status, ProjetoInclusaoTipo.Ciclo) is { } recusaProjeto)
            return Error.Validation(recusaProjeto, "projeto_id");
        var contratoId = contratoArg.Id;
        var contrato = contratoId is { } k ? await repository.FindContratoAsync(k, cancellationToken) : null;
        if (contrato is null) return Error.Validation(CicloMessages.ContratoNaoEncontrado, "contrato_id");
        if (contrato.Tipo != ContratoTipo.Contrato) return Error.Validation(CicloMessages.ContratoDoCicloAditivo, "contrato_id");
        if (contrato.ProjetoId != projetoId) return Error.Validation(CicloMessages.ContratoOutroProjeto, "contrato_id");
        if (contrato.Status != ContratoStatus.Ativo)
            return Error.Validation(CicloMessages.ContratoNaoAceitaCiclo(contrato.NumeroContrato, ContratoStatus.Label(contrato.Status)), "contrato_id");
        var motivo = projetoId != ciclo.ProjetoId ? CicloMotivoMovimentacao.MudancaProjeto
            : contratoId != ciclo.ContratoId ? CicloMotivoMovimentacao.MudancaContrato
            : null;
        if (motivo is null) return Error.Validation(CicloMessages.MudancaSemDiferenca, "contrato_id");
        var aditivo = IdArg.From(input.AditivoId);
        if (aditivo.Truthy && await ValidateAditivoAsync(aditivo, contratoArg, cancellationToken) is { } aditivoInvalido) return aditivoInvalido;
        if (ciclo.ClienteId is not { } loja) return Error.Validation(CicloStateMachine.Obrigatorio("Cliente (loja)", CicloStatus.Ativo), "cliente_id");
        if (await repository.FindClienteStatusAsync(loja, cancellationToken) is not "ATIVO") return Error.Validation(CicloMessages.ClienteInativo, "cliente_id");
        if (await LojaSemCodigoAsync(loja, cancellationToken) is { } semCodigo) return semCodigo;

        var rotulo = CicloMotivoMovimentacao.Label(motivo);
        var operacao = new OperacaoDeCiclos(CicloOperacao.MudancaVinculo, CicloEventoMovimentacao.MudancaVinculoRegistrada, PapelEncerrado,
        [
            new PassagemDaOperacao(id, PapelEncerrado, new PedidoDePassagem(CicloStatus.Encerrado, new Optional<string?>(rotulo), null,
                new Optional<string?>(Dia(dataEfetiva)), null, RotaDaPassagem.Movimentacao)
            {
                Operacao = "mudanca_vinculo",
            }, input.Version),
        ])
        {
            LojaParaTravar = loja,
            ConferirNaTransacao = ct => ConferirVinculoAsync(loja, projetoId, contratoId, dataEfetiva, ct),
            NovoCiclo = c =>
            {
                var anterior = c[PapelEncerrado];
                var novo = NovoCicloDaMovimentacao(anterior, CicloStatus.Ativo, dataEfetiva, motivo);
                novo.ProjetoId = projetoId;
                novo.ContratoId = contratoId;
                novo.AditivoId = aditivo.Truthy ? aditivo.Id : null;
                novo.DataAtivacao = dataEfetiva;
                novo.Localizacao = anterior.Localizacao; // a loja continua a mesma
                return novo;
            },
            PapelDoNovo = PapelNovo,
            Extra = (data, c) =>
            {
                data["motivoMovimentacao"] = motivo;
                data["cicloEncerradoId"] = c[PapelEncerrado].Id;
                data["cicloNovoId"] = c[PapelNovo].Id;
                data["dataEfetiva"] = Dia(dataEfetiva);
                data["projetoAnteriorId"] = ciclo.ProjetoId;
                data["projetoNovoId"] = projetoId;
                data["contratoAnteriorId"] = ciclo.ContratoId;
                data["contratoNovoId"] = contratoId;
            },
        };
        var gravada = await ExecutarOperacaoAsync(operacao, cancellationToken);
        if (gravada.IsFailure) return gravada.Error!;
        var (encerrado, novoCiclo) = (gravada.Value.Ciclos[PapelEncerrado], gravada.Value.Ciclos[PapelNovo]);
        var antes = gravada.Value.Antes[PapelEncerrado];
        await audit.SuccessAsync("encerramento_ciclo", Entity, id, new AuditValues { ["status"] = antes.Status, ["situacao"] = antes.Situacao }, new AuditValues
        {
            ["status"] = encerrado.Status,
            ["situacao"] = encerrado.Situacao,
            ["data_fim"] = encerrado.DataFim is { } fim ? Dia(fim) : null,
            ["motivo_encerramento"] = encerrado.MotivoEncerramento,
            ["operacao"] = "mudanca_vinculo",
            ["ciclo_novo_id"] = novoCiclo.Id,
        }, cancellationToken);
        await TrilhaDoCicloNovoAsync(novoCiclo, "mudanca_vinculo", cancellationToken);
        return Movimentacao("mudanca_vinculo", encerrado, novoCiclo, operacao.Evento);
    }

    // ── ABI-17: troca técnica ───────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// A troca técnica na inclusão (ABI-17): o ciclo substituído, Ativo e ainda sem substituto (o ciclo novo Cancelado pela desistência não conta), do
    /// contexto do usuário, e a data da troca (não futura, não anterior à Data de Implantação do substituído). O Ativo novo precisa ser outro.
    /// </summary>
    private async Task<Result<(BaseInstaladaCiclo Substituido, DateTime DataTroca)>> PrepararTrocaTecnicaAsync(IdArg substituto, CreateCicloInput input,
        CancellationToken cancellationToken)
    {
        var substituido = substituto.Id is { } id ? await repository.GetAsync(id, cancellationToken) : null;
        if (substituido is null) return Error.Validation(CicloMessages.SubstitutoNaoEncontrado, "ciclo_substituto_id");
        if (await ForaDoContextoAsync(substituido.ProjetoId, cancellationToken) is { } negado) return negado;
        if (await ConferirVersaoAsync(substituido, input.Version, cancellationToken) is { } alterado) return alterado;
        if (substituido.Status != CicloStatus.Ativo) return Error.Validation(CicloMessages.SubstituidoSoAtivo, "ciclo_substituto_id");
        if (await repository.FindSubstitutoAsync(substituido.Id, cancellationToken) is { } substitutoAtual)
            return Error.Validation(CicloMessages.JaSubstituido(substituido.CicloCodigo, substitutoAtual.CicloCodigo), "ciclo_substituto_id");
        if (NodeCompat.ToNumber(input.AtivoId) == substituido.AtivoId) return Error.Validation(CicloMessages.AtivoNovoIgualSubstituido, "ativo_id");
        var texto = !string.IsNullOrWhiteSpace(input.DataTroca) ? input.DataTroca : input.DataInicio;
        var data = DataInformada(texto);
        if (data.Informada && data.Valor is null) return Error.Validation(CicloMessages.DataTrocaInvalida, "data_troca");
        var dataTroca = data.Valor ?? Today;
        var erros = CicloDatas.Movimentacao(dataTroca, CicloMessages.DataTrocaRotulo, substituido.DataAtivacao, Today)
            .Select(m => new CampoInvalido("data_troca", m)).ToList();
        if (erros.Count > 0) return Campos(erros);
        return Result.Success((substituido, dataTroca));
    }

    /// <summary>
    /// A passagem do substituído na troca técnica (ABI-17), dentro da transação da inclusão: de Ativo a Em processo de devolução, com o motivo "Troca
    /// técnica" e a Data da Solicitação de Devolução = a data da troca. Recusa (nada gravado) se o substituído mudou depois da leitura.
    /// </summary>
    private async Task<Result<BaseInstaladaCiclo>> PassarSubstituidoAsync(int substituidoId, DateTime dataTroca, JsonElement? versaoLida,
        CancellationToken cancellationToken, string? justificativa = null)
    {
        var substituido = await repository.GetAsync(substituidoId, cancellationToken);
        if (substituido is null) return Error.Validation(CicloMessages.SubstitutoNaoEncontrado, "ciclo_substituto_id");
        if (ConcurrencyConflictException.ParseExpectedVersion(versaoLida) is { } lida && substituido.Version != lida)
            return await CicloAlteradoAsync(substituidoId, cancellationToken);
        // Bloco B14 (ABI-04): na troca técnica confirmada por Solicitação de Conciliação, o motivo enviado pelo OE fica na justificativa da passagem.
        var pedido = new PedidoDePassagem(CicloStatus.EmProcessoDevolucao, new Optional<string?>(CicloMovimentacao.MotivoTrocaTecnica),
            BaseInstaladaCiclo.TextoOuNulo(justificativa), new Optional<string?>(Dia(dataTroca)), null, RotaDaPassagem.Movimentacao)
        {
            Operacao = "troca_tecnica",
        };
        if (substituido.Status != CicloStatus.Ativo) return Error.Validation(CicloMessages.SubstituidoSoAtivo, "ciclo_substituto_id");
        var (validacao, data) = await ValidarNaMaquinaAsync(substituido, pedido, cancellationToken);
        if (!validacao.Valid) return Error.Validation(validacao.Reason ?? TransicaoInvalida, "ciclo_substituto_id");
        AplicarPassagem(substituido, pedido, substituido.Status, data!.Value, clock.Now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return substituido;
    }

    /// <summary>
    /// O substituído que o cancelamento do ciclo novo devolve a Ativo (ABI-17, D-005 Q-021 b): o ciclo novo é de troca técnica, ainda não chegou a Ativo
    /// e o substituído não está Ativo (a troca técnica anterior ao bloco B12 não mudou o substituído: o cancelamento é o comum). Nulo = cancelamento comum.
    /// </summary>
    private async Task<BaseInstaladaCiclo?> SubstituidoParaDesfazerAsync(BaseInstaladaCiclo ciclo, CancellationToken cancellationToken)
    {
        if (!ciclo.TrocaTecnica || ciclo.CicloSubstitutoId is not { } substituidoId || ciclo.Status is not (CicloStatus.Pendente or CicloStatus.EmImplantacao))
            return null;
        var substituido = await repository.GetAsync(substituidoId, cancellationToken);
        return substituido is null || substituido.Status == CicloStatus.Ativo ? null : substituido;
    }

    /// <summary>
    /// A desistência da troca técnica (ABI-17, D-005 Q-021 b): o ciclo novo passa a Cancelado, com o motivo informado, e o substituído volta de Em processo
    /// de devolução a Ativo (a passagem que só o sistema faz), na mesma transação. Recusada se o substituído está Devolvido (ou em outro status), tem NF de
    /// devolução ou o Ativo dele foi Baixado; e se o Ativo do substituído já tem outro ciclo vigente (RN-BI-02). Evento <c>ciclo.troca_tecnica_desistida</c>.
    /// </summary>
    private async Task<Result<BaseInstaladaCiclo>> DesistirTrocaTecnicaAsync(BaseInstaladaCiclo novo, BaseInstaladaCiclo substituido, PedidoDePassagem pedido,
        JsonElement? versaoLida, CancellationToken cancellationToken)
    {
        var temNfDevolucao = !string.IsNullOrWhiteSpace(substituido.NfDevolucaoNumero) || !string.IsNullOrWhiteSpace(substituido.NfDevolucao)
                             || !string.IsNullOrWhiteSpace(substituido.NfDevolucaoXml);
        if (substituido.Status != CicloStatus.EmProcessoDevolucao || temNfDevolucao
            || await repository.FindAtivoStatusAsync(substituido.AtivoId, cancellationToken) == AtivoStatus.Baixado)
            return Error.Validation(CicloMessages.TrocaTecnicaNaoDesfaz);
        if (await repository.FindCicloVigenteDoAtivoAsync(substituido.AtivoId, substituido.Id, cancellationToken) is { } vigente)
            return VigenteError(await repository.FindAtivoDoCicloAsync(substituido.AtivoId, cancellationToken), vigente.Codigo);

        var motivo = pedido.Motivo.Value;
        var operacao = new OperacaoDeCiclos(CicloOperacao.TrocaTecnicaDesistida, CicloEventoMovimentacao.TrocaTecnicaDesistida, PapelNovo,
        [
            new PassagemDaOperacao(novo.Id, PapelNovo, pedido with { Operacao = "troca_tecnica_desistencia", AoGravar = null }, versaoLida),
            new PassagemDaOperacao(substituido.Id, PapelSubstituido, new PedidoDePassagem(CicloStatus.Ativo, default, motivo, default, null,
                RotaDaPassagem.Movimentacao)
            {
                Modo = PassagemModo.Sistema,
                Operacao = "troca_tecnica_desistencia",
                // A devolução pedida pela troca técnica fica desfeita (o histórico de status guarda a passagem).
                AoGravar = c =>
                {
                    c.DataSolicitacaoDevolucao = null;
                    c.MotivoDevolucao = null;
                },
            }),
        ])
        {
            Extra = (data, c) =>
            {
                data["cicloNovoId"] = c[PapelNovo].Id;
                data["cicloSubstituidoId"] = c[PapelSubstituido].Id;
                data["motivo"] = motivo;
            },
        };
        var gravada = await ExecutarOperacaoAsync(operacao, cancellationToken);
        if (gravada.IsFailure) return gravada.Error!;
        var (cancelado, devolvido) = (gravada.Value.Ciclos[PapelNovo], gravada.Value.Ciclos[PapelSubstituido]);
        await TrilhaDoCancelamentoDaOperacaoAsync(cancelado, gravada.Value.Antes[PapelNovo], "troca_tecnica_desistencia", null, cancellationToken);
        await TrilhaDaPassagemDaOperacaoAsync(devolvido, gravada.Value.Antes[PapelSubstituido], "troca_tecnica_desistencia",
            new AuditValues { ["motivo"] = motivo, ["ciclo_substituto_id"] = cancelado.Id }, cancellationToken);
        return cancelado;
    }

    // ── A operação com dois ciclos ──────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Executa a operação numa transação: trava a cobertura da loja (quando confere o vínculo) e confere o que precisa, faz cada passagem pela máquina de
    /// estados no modo dela — uma gravação por passagem, na ordem (a ordem importa para o índice do ciclo vigente) —, grava o ciclo novo e o evento único
    /// com o estado dos ciclos. Qualquer recusa ou falha desfaz tudo (no SQL Server; o InMemory dos testes não tem transação). O ciclo alterado depois da
    /// leitura responde com o autor e a hora (409, ABI-14).
    /// </summary>
    private async Task<Result<OperacaoGravada>> ExecutarOperacaoAsync(OperacaoDeCiclos operacao, CancellationToken cancellationToken)
    {
        var ciclos = new Dictionary<string, BaseInstaladaCiclo>();
        var antes = new Dictionary<string, (string Status, string Situacao)>();

        async Task<Result> TrabalhoAsync(CancellationToken ct)
        {
            ciclos.Clear();
            antes.Clear();
            if (operacao.LojaParaTravar is { } loja) await TravarCoberturaAsync(loja, ct);
            if (operacao.ConferirNaTransacao is not null && await operacao.ConferirNaTransacao(ct) is { } recusa) return Result.Failure(recusa);
            var agora = clock.Now;
            foreach (var passagem in operacao.Passagens)
            {
                var alvo = await repository.GetAsync(passagem.CicloId, ct);
                if (alvo is null) return Result.Failure(Error.NotFound(CicloMessages.NotFound));
                if (ConcurrencyConflictException.ParseExpectedVersion(passagem.VersaoLida) is { } lida && alvo.Version != lida)
                    return Result.Failure(await CicloAlteradoAsync(alvo.Id, ct));
                var (validacao, data) = await ValidarNaMaquinaAsync(alvo, passagem.Pedido, ct);
                if (!validacao.Valid)
                    return Result.Failure(validacao.Erros is { Count: > 0 } campos ? Campos(campos) : Error.Validation(validacao.Reason ?? TransicaoInvalida));
                if (await ConferirPassagemAsync(alvo, passagem.Pedido, ct) is { } recusada) return Result.Failure(recusada);
                antes[passagem.Papel] = (alvo.Status, alvo.Situacao);
                AplicarPassagem(alvo, passagem.Pedido, alvo.Status, data!.Value, agora);
                ciclos[passagem.Papel] = alvo;
                await unitOfWork.SaveChangesAsync(ct);
            }
            foreach (var (papel, outroId) in operacao.Outros)
            {
                if (await repository.GetAsync(outroId, ct) is { } outro) ciclos[papel] = outro;
            }
            if (operacao.NovoCiclo is not null)
            {
                var novo = operacao.NovoCiclo(ciclos);
                if (await repository.FindCicloVigenteDoAtivoAsync(novo.AtivoId, cancellationToken: ct) is { } vigente)
                    return Result.Failure(VigenteError(await repository.FindAtivoDoCicloAsync(novo.AtivoId, ct), vigente.Codigo));
                novo.CicloCodigo = BaseInstaladaCiclo.FormatCodigo(clock.Now.Year, await codigos.NextNumberAsync(ct));
                repository.Add(novo);
                try
                {
                    await unitOfWork.SaveChangesAsync(ct);
                }
                catch (UniqueConstraintViolationException ex) when (ex.IndexName == SingleActiveCycleIndex)
                {
                    return Result.Failure(VigenteError(await repository.FindAtivoDoCicloAsync(novo.AtivoId, ct), null));
                }
                ciclos[operacao.PapelDoNovo!] = novo;
            }
            // ABI-14: um só evento da operação, com o estado operacional dos dois ciclos, na mesma transação.
            await eventos.RegistrarOperacaoAsync(operacao.Evento, ciclos[operacao.PapelDoAgregado], operacao.Operacao,
                ciclos.Select(c => (c.Key, c.Value)).ToList(), data => operacao.Extra?.Invoke(data, ciclos), ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }

        Result gravado;
        try
        {
            gravado = operacao.LojaParaTravar is not null
                ? await CoberturaConcorrente.ExecutarAsync(vinculos, () => unitOfWork.ExecuteInTransactionAsync(TrabalhoAsync, cancellationToken))
                : await unitOfWork.ExecuteInTransactionAsync(TrabalhoAsync, cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            repository.DiscardChanges();
            return await CicloAlteradoAsync(operacao.Passagens[0].CicloId, cancellationToken);
        }
        if (gravado.IsFailure)
        {
            repository.DiscardChanges(); // nada da operação recusada fica pendente no contexto
            return gravado.Error!;
        }
        return new OperacaoGravada(ciclos, antes);
    }

    /// <summary>
    /// O ciclo novo de uma movimentação (Troca de Endereço, mudança de Contrato ou de Projeto): o mesmo Ativo, a loja, o Projeto, o Contrato e o Aditivo
    /// da origem (a operação troca o que muda), os traços do equipamento (monitoramento, status operacional e série lógica), a origem e o motivo. Os campos
    /// de amortização não passam ao ciclo novo (PH-02: os da origem ficam como estão), nem as NFs e as datas da origem.
    /// </summary>
    private BaseInstaladaCiclo NovoCicloDaMovimentacao(BaseInstaladaCiclo origem, string status, DateTime dataInicio, string motivo) => new()
    {
        BusinessUnitId = origem.BusinessUnitId,
        AtivoId = origem.AtivoId,
        ClienteId = origem.ClienteId,
        ProjetoId = origem.ProjetoId,
        ContratoId = origem.ContratoId,
        AditivoId = origem.AditivoId,
        Status = status,
        Situacao = CicloSituacao.Ativo,
        Monitoramento = origem.Monitoramento,
        MotivoMonitoramento = origem.MotivoMonitoramento,
        StatusOperacional = origem.StatusOperacional,
        NumeroSerialLogico = origem.NumeroSerialLogico,
        DataInicio = dataInicio,
        UltimoStatusEm = clock.Now,
        UltimoStatusPor = currentUser.Id,
        CicloOrigemId = origem.Id,
        MotivoMovimentacao = motivo,
    };

    // ── Trilha e resposta ───────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>A trilha da passagem que faz parte da operação (<c>transicao_status_ciclo</c>, que a timeline lê), com a operação e os campos dela.</summary>
    private Task TrilhaDaPassagemDaOperacaoAsync(BaseInstaladaCiclo ciclo, (string Status, string Situacao) antes, string operacao, AuditValues extras,
        CancellationToken cancellationToken)
    {
        var novos = new AuditValues { ["status"] = ciclo.Status, ["situacao"] = ciclo.Situacao, ["operacao"] = operacao };
        foreach (var (campo, valor) in extras) novos[campo] = valor;
        return audit.SuccessAsync("transicao_status_ciclo", Entity, ciclo.Id, new AuditValues { ["status"] = antes.Status, ["situacao"] = antes.Situacao },
            novos, cancellationToken);
    }

    /// <summary>A trilha do cancelamento que faz parte da operação (<c>cancelamento_ciclo</c>, com as chaves do cancelamento e a operação).</summary>
    private Task TrilhaDoCancelamentoDaOperacaoAsync(BaseInstaladaCiclo ciclo, (string Status, string Situacao) antes, string operacao, string? justificativa,
        CancellationToken cancellationToken)
    {
        var novos = new AuditValues
        {
            ["status"] = ciclo.Status,
            ["situacao"] = ciclo.Situacao,
            ["motivo_cancelamento"] = ciclo.MotivoCancelamento,
            ["data_cancelamento"] = ciclo.DataCancelamento is { } data ? Dia(data) : null,
            ["operacao"] = operacao,
        };
        if (justificativa is not null) novos["justificativa"] = justificativa;
        return audit.SuccessAsync("cancelamento_ciclo", Entity, ciclo.Id, new AuditValues { ["status"] = antes.Status, ["situacao"] = antes.Situacao }, novos,
            cancellationToken);
    }

    /// <summary>A trilha do ciclo novo da operação (<c>criacao_ciclo</c>, como a inclusão), com a origem, o motivo e a Data de Saída.</summary>
    private Task TrilhaDoCicloNovoAsync(BaseInstaladaCiclo ciclo, string operacao, CancellationToken cancellationToken) =>
        audit.SuccessAsync("criacao_ciclo", Entity, ciclo.Id, newValues: new AuditValues
        {
            ["business_unit_id"] = ciclo.BusinessUnitId,
            ["ciclo_codigo"] = ciclo.CicloCodigo,
            ["ativo_id"] = ciclo.AtivoId,
            ["cliente_id"] = ciclo.ClienteId,
            ["projeto_id"] = ciclo.ProjetoId,
            ["contrato_id"] = ciclo.ContratoId,
            ["status"] = ciclo.Status,
            ["situacao"] = ciclo.Situacao,
            ["monitoramento"] = CicloValores.SimNao(ciclo.Monitoramento),
            ["data_inicio"] = Dia(ciclo.DataInicio),
            ["operacao"] = operacao,
            ["ciclo_origem_id"] = ciclo.CicloOrigemId,
            ["motivo_movimentacao"] = ciclo.MotivoMovimentacao,
            ["data_saida_localidade_origem"] = ciclo.DataSaidaLocalidadeOrigem is { } saida ? Dia(saida) : null,
        }, cancellationToken: cancellationToken);

    private static MovimentacaoDto Movimentacao(string operacao, BaseInstaladaCiclo ciclo, BaseInstaladaCiclo? outro, string evento) =>
        new(operacao, new CicloMovimentadoDto(ciclo.Id, ciclo.CicloCodigo, ciclo.Status),
            outro is null ? null : new CicloMovimentadoDto(outro.Id, outro.CicloCodigo, outro.Status), evento);

    private static string Dia(DateTime data) => data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
