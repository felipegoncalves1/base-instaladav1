using System.Text.Json;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Ativos;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Filiais;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>
/// Gravações da Base Instalada (BaseInstaladaService do Node): inclusão (código pela SEQUENCE, um ciclo ATIVO por ativo),
/// alteração (concorrência otimista, vínculos só em PENDENTE/EM_IMPLANTACAO, troca técnica, dados fiscais e o XML da NF),
/// encerramento, cancelamento e a transição de status (máquina de estados). Regras, mensagens, campos de erro, trilha e
/// eventos na ordem do Node; trilha e eventos depois de gravar.
/// <para>
/// Bloco B08 (AJ-BI-01): a loja do ciclo é o Cliente (loja) — a Localidade saiu (o <c>localidade_id</c> enviado é ignorado; o gravado fica
/// preservado). A loja precisa ter Vínculo de Cliente vigente (CLI-04) na data efetiva da operação, para o Projeto e o Contrato do ciclo, na inclusão
/// com loja (data informada), na troca de loja, Projeto ou Contrato (data do dia), na passagem a Em implantação com loja e na passagem a Ativo (Data de
/// Implantação); as saídas não conferem. Recusa no campo Cliente. No Ativo, a loja sem Código de Terceiros é recusada. Toda operação que confere o
/// vínculo trava a cobertura da loja (<c>vinculos_clientes_cobertura</c>) no começo da transação, como as operações da CLI-05.
/// </para>
/// <para>
/// Bloco B09 (AJ-BI-02): as gravações seguem o Projeto ativo (CTX-03, modo <see cref="ProjetoContextoModo.ProjetoAtivo"/>) — a inclusão sem Projeto
/// informado assume o Projeto ativo; o ciclo (ou o Projeto escolhido) fora do contexto é recusado com 403 <c>projeto-fora-do-contexto</c>, com a
/// negação na trilha. Com "Todos os Projetos", a abrangência, como antes.
/// </para>
/// <para>
/// Bloco B10 (ABI-14): o evento de cada operação é gravado na mesma transação da operação, com o estado operacional do ciclo
/// (<see cref="CicloEventos"/>) — falha no evento = a operação é desfeita ("Não foi possível registrar a operação. Tente de novo."). Uma operação = um
/// evento. A versão do ciclo começa em 1 e soma 1 a cada alteração de dado ou de status; as rotas de alteração (edição, transição, encerramento e
/// cancelamento) conferem a versão carregada pela tela, e o ciclo alterado nesse meio-tempo é recusado com "O ciclo foi alterado por {usuário} em
/// {data e hora}. Recarregue antes de salvar.". O XML das NFs vai só nos eventos que registram ou alteram a NF.
/// </para>
/// </summary>
public sealed partial class CicloService(
    ICicloRepository repository,
    ICicloCodigoGenerator codigos,
    IUnitOfWork unitOfWork,
    AtivoService ativos,
    IVinculoClienteRepository vinculos,
    FilialService filiais,
    AuditService audit,
    CicloEventos eventos,
    ICurrentBusinessUnit currentBusinessUnit,
    ICurrentOperationalScope currentScope,
    ICurrentUser currentUser,
    IClock clock,
    ProjetoContextoGuard projetoContexto,
    DomainEventContexto? contextoDosEventos = null)
{
    private const string Entity = "base_instalada_ciclos";

    /// <summary>Índice único "um ciclo ATIVO por ativo" (rede de segurança da inclusão simultânea).</summary>
    public const string SingleActiveCycleIndex = "ux_base_instalada_single_active_cycle";

    private static readonly string[] FiscalFields = ["nf_saida", "nf_saida_serie", "filial_saida_id", "data_nf_saida", "chave_acesso_nf_saida", "observacao_fiscal"];

    private int BusinessUnitId => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Business Unit ativa não definida: a rota precisa de [RequirePermission].");

    /// <summary>
    /// Data de hoje no horário de São Paulo (<c>todaySaoPaulo</c> do Node desde 29/11): <c>data_inicio</c> padrão, fim do
    /// encerramento e do cancelamento e datas da transição. O "agora" (<c>ultimo_status_em</c>) é <c>clock.Now</c>.
    /// </summary>
    private DateTime Today => clock.Now.Date;

    // ── Inclusão ─────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>POST /api/v1/base-instalada (createCiclo): <c>{ id, ciclo_codigo }</c>.</summary>
    public async Task<Result<CicloCriadoDto>> CreateAsync(CreateCicloInput input, CancellationToken cancellationToken = default)
    {
        if (!NodeCompat.IsTruthy(input.AtivoId)) return Error.Validation(CicloMessages.AtivoObrigatorio, "ativo_id");

        // Bloco B12 (ABI-17): a troca técnica numa só operação — o substituído Ativo, sem substituto, passa a Em processo de devolução na mesma gravação,
        // e o ciclo novo herda dele a loja, o Projeto, o Contrato e o Aditivo (o que vier no corpo para esses campos é ignorado).
        BaseInstaladaCiclo? substituido = null;
        var dataTroca = default(DateTime);
        if (CicloValues.ToBool(input.TrocaTecnica) && IdArg.From(input.CicloSubstitutoId) is { Truthy: true } substitutoDaTroca)
        {
            var preparo = await PrepararTrocaTecnicaAsync(substitutoDaTroca, input, cancellationToken);
            if (preparo.IsFailure) return preparo.Error!;
            (substituido, dataTroca) = preparo.Value;
            input = input with
            {
                ClienteId = Opcional(substituido.ClienteId),
                ProjetoId = Opcional(substituido.ProjetoId),
                ContratoId = Opcional(substituido.ContratoId),
                AditivoId = substituido.AditivoId is { } aditivoDoSubstituido ? JsonSerializer.SerializeToElement(aditivoDoSubstituido) : null,
            };
        }

        // AJ-BI-02: a inclusão sem Projeto informado assume o Projeto ativo (com "Todos os Projetos", como antes).
        if (!NodeCompat.IsTruthy(input.ProjetoId.Value) && currentScope.ProjetoAtivo() is { } projetoAtivo)
            input = input with { ProjetoId = new Optional<JsonElement?>(JsonSerializer.SerializeToElement(projetoAtivo)) };

        // ABI-07: a inclusão só aceita Pendente, Em implantação ou Ativo (sem status = Pendente).
        string status;
        if (string.IsNullOrEmpty(input.Status)) status = CicloStatus.Pendente;
        else if (CicloStatus.Cadastro.Contains(input.Status)) status = input.Status;
        else return Error.Validation(CicloMessages.InclusaoStatusInvalido, "status");
        var cliente = IdArg.From(input.ClienteId.Value);
        var projeto = IdArg.From(input.ProjetoId.Value);
        var contrato = IdArg.From(input.ContratoId.Value);
        var trocaTecnica = CicloValues.ToBool(input.TrocaTecnica);
        var substituto = IdArg.From(input.CicloSubstitutoId);

        // ABI-10: os campos obrigatórios do status de destino, todos de uma vez. Ativo: loja, Contrato, Data de Implantação (informada pelo usuário —
        // a aplicação não assume a data de hoje) e, na troca técnica, o ciclo substituído; o número de série do Ativo é conferido com o Ativo, abaixo.
        var dataAtivacao = status == CicloStatus.Ativo ? DataInformada(input.DataAtivacao) : default;
        var obrigatorios = new List<CampoInvalido>();
        if (!projeto.Truthy) obrigatorios.Add(new CampoInvalido("projeto_id", CicloStateMachine.Obrigatorio("Projeto", status)));
        if (status == CicloStatus.Ativo)
        {
            if (!cliente.Truthy) obrigatorios.Add(new CampoInvalido("cliente_id", CicloStateMachine.Obrigatorio("Cliente (loja)", status)));
            if (!contrato.Truthy) obrigatorios.Add(new CampoInvalido("contrato_id", CicloStateMachine.Obrigatorio("Contrato", status)));
            if (!dataAtivacao.Informada)
                obrigatorios.Add(new CampoInvalido("data_ativacao", CicloStateMachine.Obrigatorio("Data de Implantação", status, feminino: true)));
            else if (dataAtivacao.Valor is null) obrigatorios.Add(new CampoInvalido("data_ativacao", CicloMessages.DataImplantacaoInvalida));
        }
        // Bloco B12 (ABI-17): a troca técnica é registrada com o ciclo substituído (sem ele, não há o que substituir; no Ativo, a mensagem da ABI-07).
        if (trocaTecnica && !substituto.Truthy)
            obrigatorios.Add(new CampoInvalido("ciclo_substituto_id", status == CicloStatus.Ativo
                ? CicloStateMachine.TrocaTecnicaSemSubstituido
                : CicloMessages.SubstituidoObrigatorio));
        if (obrigatorios.Count > 0) return Campos(obrigatorios);

        var monitoramento = CicloValues.ToBool(input.Monitoramento);
        if (!monitoramento && string.IsNullOrEmpty(input.MotivoMonitoramento)) return Error.Validation(CicloMessages.MotivoMonitoramentoObrigatorio);
        if (!string.IsNullOrEmpty(input.MotivoMonitoramento) && !CicloValores.MotivoMonitoramento.Contains(input.MotivoMonitoramento))
            return Error.Validation(CicloMessages.MotivoMonitoramentoInvalido);
        if (!string.IsNullOrEmpty(input.StatusOperacional) && !CicloValores.StatusOperacional.Contains(input.StatusOperacional))
            return Error.Validation(CicloMessages.StatusOperacionalInvalido);

        // `where id = payload.ativo_id`: o MySQL converte texto numérico; outro valor nunca casa.
        var ativoId = NodeCompat.ToNumber(input.AtivoId);
        var ativoInvalido = ativoId is { } aid ? await ativos.ValidateForCicloAsync(aid, cancellationToken) : Error.Validation(AtivoMessages.CicloNaoEncontrado, "ativo_id");
        if (ativoInvalido is not null) return ativoInvalido;
        var ativoDoCiclo = await repository.FindAtivoDoCicloAsync(ativoId!.Value, cancellationToken);
        // ABI-10: no Ativo, o Ativo precisa ter número de série.
        if (status == CicloStatus.Ativo && string.IsNullOrWhiteSpace(ativoDoCiclo?.NumeroSerie))
            return Error.Validation(CicloStateMachine.Obrigatorio("Número de série do Ativo", status), "ativo_id");

        // D-005 (Q-021 a): o ciclo da Troca Técnica de equipamento já instalado continua aceito no Projeto Inativo ou Bloqueado.
        if ((cliente.Truthy || projeto.Truthy || contrato.Truthy)
            && await ValidateEntitiesAsync(cliente, projeto, contrato, cancellationToken, trocaTecnica ? substituto : null) is { } vinculoInvalido)
            return vinculoInvalido;
        // ABI-13: o Aditivo (opcional) é do Contrato do ciclo.
        var aditivo = IdArg.From(input.AditivoId);
        if (aditivo.Truthy && await ValidateAditivoAsync(aditivo, contrato, cancellationToken) is { } aditivoInvalido) return aditivoInvalido;

        // AJ-BI-01: inclusão em Ativo com loja sem Código de Terceiros é recusada.
        if (status == CicloStatus.Ativo && cliente is { Truthy: true, Id: { } lojaAtivo } && await LojaSemCodigoAsync(lojaAtivo, cancellationToken) is { } semCodigo)
            return semCodigo;

        var filial = IdArg.From(input.FilialSaidaId);
        if (filial.Truthy && await ValidateFilialAsync(filial, FilialUsoCiclo.Saida, cancellationToken) is { } filialInvalida) return filialInvalida;

        if (!string.IsNullOrEmpty(input.ChaveAcessoNfSaida) && CicloValues.Digits(input.ChaveAcessoNfSaida) != 44)
            return Error.Validation(CicloMessages.ChaveAcessoInvalida);

        // ABI-10: a Data de Envio e a Data de Implantação não futuras; a de Implantação não anterior à de Envio.
        var dataEnvio = CicloValues.ToDateColumn(input.DataNfSaida);
        var datas = new List<CampoInvalido>();
        if (dataEnvio is { } envio) datas.AddRange(CicloDatas.Envio(envio, Today).Select(m => new CampoInvalido("data_nf_saida", m)));
        if (dataAtivacao.Valor is { } implantacao)
            datas.AddRange(CicloDatas.Implantacao(implantacao, dataEnvio, Today).Select(m => new CampoInvalido("data_ativacao", m)));
        if (datas.Count > 0) return Campos(datas);

        var dataInicioTexto = string.IsNullOrEmpty(input.DataInicio) ? Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : input.DataInicio;
        var businessUnitId = BusinessUnitId;
        var ciclo = new BaseInstaladaCiclo
        {
            BusinessUnitId = businessUnitId,
            AtivoId = ativoId!.Value,
            ClienteId = CicloValues.ToIntColumn(CicloValues.Raw(input.ClienteId.Value)),
            ProjetoId = CicloValues.ToIntColumn(CicloValues.Raw(input.ProjetoId.Value)),
            ContratoId = CicloValues.ToIntColumn(CicloValues.Raw(input.ContratoId.Value)),
            AditivoId = aditivo.Truthy ? aditivo.Id : null,
            DataAtivacao = dataAtivacao.Valor,
            IdPricing = BaseInstaladaCiclo.TextoOuNulo(input.IdPricing),
            NumeroSerialLogico = BaseInstaladaCiclo.TextoOuNulo(input.NumeroSerialLogico),
            Status = status,
            StatusOperacional = BaseInstaladaCiclo.OuNulo(input.StatusOperacional),
            Monitoramento = monitoramento,
            MotivoMonitoramento = monitoramento ? null : BaseInstaladaCiclo.OuNulo(input.MotivoMonitoramento),
            NfSaida = BaseInstaladaCiclo.TextoOuNulo(input.NfSaida),
            NfSaidaSerie = BaseInstaladaCiclo.TextoOuNulo(input.NfSaidaSerie),
            FilialSaidaId = CicloValues.ToIntColumn(CicloValues.Raw(input.FilialSaidaId)),
            DataNfSaida = CicloValues.ToDateColumn(input.DataNfSaida),
            ChaveAcessoNfSaida = BaseInstaladaCiclo.TextoOuNulo(input.ChaveAcessoNfSaida),
            ObservacaoFiscal = BaseInstaladaCiclo.TextoOuNulo(input.ObservacaoFiscal),
            XmlNf = BaseInstaladaCiclo.TextoOuNulo(input.XmlNf),
            NfDevolucao = BaseInstaladaCiclo.TextoOuNulo(input.NfDevolucao),
            TrocaTecnica = trocaTecnica,
            CicloSubstitutoId = trocaTecnica ? CicloValues.ToIntColumn(CicloValues.Raw(input.CicloSubstitutoId)) : null,
            Observacao = BaseInstaladaCiclo.TextoOuNulo(input.Observacao),
            Localizacao = BaseInstaladaCiclo.TextoOuNulo(input.Localizacao),
            ValorAmortizacao = CicloValues.ToDecimalColumn(CicloValues.Raw(input.ValorAmortizacao)),
            ParcelaTotal = CicloValues.ToIntColumn(CicloValues.Raw(input.ParcelaTotal)),
            ParcelaAtual = CicloValues.ToIntColumn(CicloValues.Raw(input.ParcelaAtual)),
            SaldoResidual = CicloValues.ToDecimalColumn(CicloValues.Raw(input.SaldoResidual)),
            DataInicio = CicloValues.ToDateColumn(dataInicioTexto)!.Value,
            DataFim = null,
            Situacao = CicloSituacao.Ativo,
        };

        // Um ciclo vigente por Ativo (ABI-07, RN-BI-02 do OE: Pendente, Em implantação ou Ativo — em qualquer BU, como o Node), conferido e gravado na
        // mesma transação; o índice único filtrado pelo status é a rede de segurança da gravação simultânea. AJ-BI-01: com loja e Projeto, a cobertura da
        // loja fica travada no começo da transação e o Vínculo de Cliente vigente é conferido na data informada (Data de Início; na troca técnica, a data
        // da troca) — a operação que perde a corrida confere de novo. Bloco B12: na troca técnica, o substituído passa a Em processo de devolução antes do
        // ciclo novo, na mesma transação, e o evento é um só (ciclo.troca_tecnica_registrada); o ciclo novo de um Ativo cujo último ciclo está Em processo
        // de devolução ou Devolvido guarda esse ciclo como origem ("Devolução com ciclo novo", ABI-08).
        int? duplicado = null;
        Error? semVinculo = null;
        Error? vigente = null;
        Error? recusaDaTroca = null;
        BaseInstaladaCiclo? substituidoGravado = null;
        Result gravado;
        try
        {
            gravado = await CoberturaConcorrente.ExecutarAsync(vinculos, () => unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                recusaDaTroca = null;
                substituidoGravado = null;
                if (ciclo.ClienteId is { } loja && ciclo.ProjetoId is { } projetoDoCiclo)
                {
                    await TravarCoberturaAsync(loja, ct);
                    semVinculo = await ConferirVinculoAsync(loja, projetoDoCiclo, ciclo.ContratoId, substituido is null ? ciclo.DataInicio : dataTroca, ct);
                    if (semVinculo is not null) return Result.Failure(semVinculo);
                }
                if (await repository.FindCicloVigenteDoAtivoAsync(ciclo.AtivoId, cancellationToken: ct) is { } existente)
                {
                    duplicado = existente.Id;
                    vigente = VigenteError(ativoDoCiclo, existente.Codigo);
                    return Result.Failure(vigente);
                }
                if (substituido is not null)
                {
                    var passou = await PassarSubstituidoAsync(substituido.Id, dataTroca, input.Version, ct, input.JustificativaDaTroca);
                    if (passou.IsFailure) return Result.Failure(recusaDaTroca = passou.Error!);
                    substituidoGravado = passou.Value;
                }
                (ciclo.CicloOrigemId, ciclo.MotivoMovimentacao) = (null, null);
                if (await repository.FindUltimoCicloDoAtivoAsync(ciclo.AtivoId, ct) is { Status: CicloStatus.EmProcessoDevolucao or CicloStatus.Devolvido } ultimo)
                    (ciclo.CicloOrigemId, ciclo.MotivoMovimentacao) = (ultimo.Id, CicloMotivoMovimentacao.DevolucaoCicloNovo);
                ciclo.CicloCodigo = BaseInstaladaCiclo.FormatCodigo(clock.Now.Year, await codigos.NextNumberAsync(ct));
                repository.Add(ciclo);
                try
                {
                    await unitOfWork.SaveChangesAsync(ct);
                }
                catch (UniqueConstraintViolationException ex) when (ex.IndexName == SingleActiveCycleIndex)
                {
                    return Result.Failure(VigenteError(ativoDoCiclo, null));
                }
                // ABI-14: o evento na mesma transação, com o estado operacional (o ciclo já tem id e a versão 1). O XML incluído vai no evento.
                if (substituidoGravado is { } c1)
                    await eventos.RegistrarOperacaoAsync(CicloEventoMovimentacao.TrocaTecnicaRegistrada, ciclo, CicloOperacao.TrocaTecnica,
                        [(PapelNovo, ciclo), (PapelSubstituido, c1)], data =>
                        {
                            data["cicloNovoId"] = ciclo.Id;
                            data["cicloSubstituidoId"] = c1.Id;
                            data["dataTroca"] = Dia(dataTroca);
                            if (ciclo.XmlNf is { } xmlDaTroca) data["xmlNf"] = xmlDaTroca;
                        }, ct);
                else
                    await eventos.RegistrarAsync("ciclo.criado", ciclo, CicloOperacao.Inclusao, data =>
                    {
                        if (ciclo.XmlNf is { } xml) data["xmlNf"] = xml;
                    }, ct);
                await unitOfWork.SaveChangesAsync(ct);
                return Result.Success();
            }, cancellationToken));
        }
        catch (ConcurrencyConflictException) when (substituido is not null)
        {
            // O substituído foi alterado por outra operação depois da leitura (na segunda tentativa também): nada foi gravado.
            repository.DiscardChanges();
            return await CicloAlteradoAsync(substituido.Id, cancellationToken);
        }
        if (semVinculo is not null) return semVinculo;
        if (recusaDaTroca is not null)
        {
            repository.DiscardChanges();
            return recusaDaTroca;
        }
        if (gravado.IsFailure)
        {
            repository.DiscardChanges();
            if (vigente is null && await repository.FindCicloVigenteDoAtivoAsync(ciclo.AtivoId, cancellationToken: cancellationToken) is { } concorrente)
            {
                duplicado = concorrente.Id;
                vigente = VigenteError(ativoDoCiclo, concorrente.Codigo);
            }
            await audit.LogAsync("tentativa_ciclo_duplicado", Entity, AuditResult.Error, duplicado, newValues: new AuditValues
            {
                ["ativo_id"] = CicloValues.Raw(input.AtivoId),
                ["business_unit_id"] = businessUnitId,
            }, cancellationToken: cancellationToken);
            return vigente ?? gravado.Error!;
        }

        var id = ciclo.Id;
        var criacao = new AuditValues
        {
            ["business_unit_id"] = businessUnitId,
            ["ciclo_codigo"] = ciclo.CicloCodigo,
            ["ativo_id"] = CicloValues.Raw(input.AtivoId),
        };
        // `cliente_id: payload.cliente_id`: ausente no corpo = chave omitida (undefined no JSON.stringify).
        if (input.ClienteId.HasValue) criacao["cliente_id"] = CicloValues.Raw(input.ClienteId.Value);
        if (input.ProjetoId.HasValue) criacao["projeto_id"] = CicloValues.Raw(input.ProjetoId.Value);
        if (input.ContratoId.HasValue) criacao["contrato_id"] = CicloValues.Raw(input.ContratoId.Value);
        criacao["status"] = status;
        criacao["situacao"] = CicloSituacao.Ativo;
        criacao["monitoramento"] = CicloValores.SimNao(monitoramento);
        criacao["data_inicio"] = dataInicioTexto;
        if (ciclo.CicloOrigemId is { } origemDoCiclo)
        {
            criacao["ciclo_origem_id"] = origemDoCiclo;
            criacao["motivo_movimentacao"] = ciclo.MotivoMovimentacao;
        }
        await audit.SuccessAsync("criacao_ciclo", Entity, id, newValues: criacao, cancellationToken: cancellationToken);
        // ABI-17: na troca técnica, a trilha do substituído registra a passagem a Em processo de devolução, com o ciclo novo.
        if (substituidoGravado is not null)
            await TrilhaDaPassagemDaOperacaoAsync(substituidoGravado, (CicloStatus.Ativo, CicloSituacao.Ativo), "troca_tecnica", new AuditValues
            {
                ["motivo"] = CicloMovimentacao.MotivoTrocaTecnica,
                ["data_solicitacao_devolucao"] = Dia(dataTroca),
                ["ciclo_substituto_id"] = id,
            }, cancellationToken);
        return new CicloCriadoDto(id, ciclo.CicloCodigo);
    }

    /// <summary>Um id como o valor JSON opcional do corpo (presente; nulo quando não há).</summary>
    private static Optional<JsonElement?> Opcional(int? valor) =>
        new(valor is { } v ? JsonSerializer.SerializeToElement(v) : null);

    /// <summary>409 "O Ativo {série} já tem o ciclo vigente {código}." no campo do Ativo (ABI-07).</summary>
    private static Error VigenteError((string? NumeroSerie, string Descricao)? ativo, string? codigo) =>
        Error.Conflict(CicloMessages.CicloVigente(string.IsNullOrWhiteSpace(ativo?.NumeroSerie) ? ativo?.Descricao : ativo.Value.NumeroSerie,
            codigo ?? "em aberto"), "ativo_id");

    /// <summary>Erro de validação com vários campos (a mensagem é a do primeiro; cada campo no detalhe).</summary>
    private static Error Campos(IReadOnlyList<CampoInvalido> erros) =>
        new(ErrorType.Validation, erros[0].Mensagem, Details: erros.Select(e => ErrorDetail.Field(e.Campo, e.Mensagem)).ToList());

    /// <summary>Data do corpo: vazia = não informada; informada e inválida = <c>Valor</c> nulo.</summary>
    private static (bool Informada, DateTime? Valor) DataInformada(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? (false, null) : (true, Comum.NodeDates.ParseFilter(texto));

    // ── Alteração ────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>PUT/PATCH /api/v1/base-instalada/:id (updateCiclo): só os campos enviados; status só pela transição.</summary>
    public async Task<Result> UpdateAsync(int id, UpdateCicloInput input, CancellationToken cancellationToken = default)
    {
        var ciclo = await repository.GetAsync(id, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (ciclo.Situacao == CicloSituacao.Encerrado) return Error.Validation(CicloMessages.EncerradoNaoAltera);
        if (await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado) return negado;

        var updates = new AuditValues();
        if (input.Status.HasValue && input.Status.Value != ciclo.Status) return Error.Validation(CicloMessages.StatusPelaTransicao);

        if (input.StatusOperacional.HasValue)
        {
            if (input.StatusOperacional.Value is { } operacional && !CicloValores.StatusOperacional.Contains(operacional))
                return Error.Validation(CicloMessages.StatusOperacionalInvalido);
            updates["status_operacional"] = input.StatusOperacional.Value;
        }

        var monitoramento = input.Monitoramento.HasValue ? CicloValues.ToBool(input.Monitoramento.Value) : ciclo.Monitoramento;
        if (input.Monitoramento.HasValue) updates["monitoramento"] = monitoramento;
        var motivo = input.MotivoMonitoramento.HasValue ? BaseInstaladaCiclo.OuNulo(input.MotivoMonitoramento.Value) : ciclo.MotivoMonitoramento;
        if (!monitoramento)
        {
            if (string.IsNullOrEmpty(motivo)) return Error.Validation(CicloMessages.MotivoMonitoramentoObrigatorio);
            if (!CicloValores.MotivoMonitoramento.Contains(motivo)) return Error.Validation(CicloMessages.MotivoMonitoramentoInvalido);
        }
        if (input.MotivoMonitoramento.HasValue) updates["motivo_monitoramento"] = monitoramento ? null : motivo;

        if (input.NfSaida.HasValue) updates["nf_saida"] = BaseInstaladaCiclo.OuNulo(input.NfSaida.Value);
        if (input.NfSaidaSerie.HasValue) updates["nf_saida_serie"] = BaseInstaladaCiclo.OuNulo(input.NfSaidaSerie.Value);
        if (input.DataNfSaida.HasValue) updates["data_nf_saida"] = input.DataNfSaida.Value;
        if (input.ObservacaoFiscal.HasValue) updates["observacao_fiscal"] = BaseInstaladaCiclo.OuNulo(input.ObservacaoFiscal.Value);

        if (input.FilialSaidaId.HasValue)
        {
            // AJ-BI-03: a filial de saída precisa ser da empresa ativa e estar Ativa, salvo quando o valor não muda (a já gravada, mesmo
            // inativada depois, não impede a gravação de outro campo).
            var raw = CicloValues.Raw(input.FilialSaidaId.Value);
            if (raw is not null && Changing(input.FilialSaidaId, ciclo.FilialSaidaId)
                && await ValidateFilialAsync(IdArg.From(input.FilialSaidaId.Value), FilialUsoCiclo.Saida, cancellationToken) is { } filialInvalida)
                return filialInvalida;
            updates["filial_saida_id"] = raw;
        }

        if (input.ChaveAcessoNfSaida.HasValue)
        {
            var chave = input.ChaveAcessoNfSaida.Value;
            if (!string.IsNullOrEmpty(chave) && CicloValues.Digits(chave) != 44) return Error.Validation(CicloMessages.ChaveAcessoInvalida);
            updates["chave_acesso_nf_saida"] = BaseInstaladaCiclo.OuNulo(chave);
        }

        if (input.XmlNf.HasValue)
        {
            updates["xml_nf"] = BaseInstaladaCiclo.OuNulo(input.XmlNf.Value);
            // Campos fiscais vindos do XML quando a tela não os mandou; XML ilegível não impede a gravação.
            if (!string.IsNullOrEmpty(input.XmlNf.Value) && NfeXmlKeys.TryRead(input.XmlNf.Value) is { } nfe)
            {
                if (!input.NfSaida.HasValue && nfe.Numero is not null) updates["nf_saida"] = nfe.Numero;
                if (!input.NfSaidaSerie.HasValue && nfe.Serie is not null) updates["nf_saida_serie"] = nfe.Serie;
                if (!input.DataNfSaida.HasValue && nfe.DataEmissao is not null) updates["data_nf_saida"] = nfe.DataEmissao;
                if (!input.ChaveAcessoNfSaida.HasValue && nfe.ChaveAcesso is not null) updates["chave_acesso_nf_saida"] = nfe.ChaveAcesso;
            }
        }
        if (input.NfDevolucao.HasValue) updates["nf_devolucao"] = BaseInstaladaCiclo.OuNulo(input.NfDevolucao.Value);

        // Bloco B12 (ABI-17): a referência ao ciclo substituído da troca técnica fica preenchida e não é removida nem trocada; a troca técnica nova é
        // registrada pela operação (que passa o substituído a Em processo de devolução), e não pela alteração. Reenviar os mesmos valores não conta; o ciclo
        // antigo marcado como troca técnica sem substituído pode ser desmarcado.
        var temSubstituido = ciclo.TrocaTecnica && ciclo.CicloSubstitutoId is not null;
        if (input.TrocaTecnica.HasValue)
        {
            var troca = CicloValues.ToBool(input.TrocaTecnica.Value);
            if (troca != ciclo.TrocaTecnica)
            {
                if (temSubstituido) return Error.Validation(CicloMessages.SubstitutoFixo, "ciclo_substituto_id");
                if (troca) return Error.Validation(CicloMessages.TrocaTecnicaPelaOperacao, "troca_tecnica");
            }
            updates["troca_tecnica"] = troca;
            if (!troca) updates["ciclo_substituto_id"] = null;
        }

        if (input.CicloSubstitutoId.HasValue && Changing(input.CicloSubstitutoId, ciclo.CicloSubstitutoId))
        {
            if (temSubstituido) return Error.Validation(CicloMessages.SubstitutoFixo, "ciclo_substituto_id");
            if (CicloValues.Raw(input.CicloSubstitutoId.Value) is not null)
                return Error.Validation(CicloMessages.TrocaTecnicaPelaOperacao, "ciclo_substituto_id");
        }

        if (input.Observacao.HasValue) updates["observacao"] = BaseInstaladaCiclo.OuNulo(input.Observacao.Value);
        if (input.Localizacao.HasValue) updates["localizacao"] = BaseInstaladaCiclo.OuNulo(input.Localizacao.Value);
        if (input.ValorAmortizacao.HasValue) updates["valor_amortizacao"] = CicloValues.Raw(input.ValorAmortizacao.Value);
        if (input.ParcelaTotal.HasValue) updates["parcela_total"] = CicloValues.Raw(input.ParcelaTotal.Value);
        if (input.ParcelaAtual.HasValue) updates["parcela_atual"] = CicloValues.Raw(input.ParcelaAtual.Value);
        if (input.SaldoResidual.HasValue) updates["saldo_residual"] = CicloValues.Raw(input.SaldoResidual.Value);

        // Vínculos: só a mudança DE FATO (reenviar os mesmos valores não conta) exige PENDENTE/EM_IMPLANTACAO e revalida.
        // AJ-BI-01: a troca da loja, do Projeto ou do Contrato confere o Vínculo de Cliente vigente da loja na data do dia (na transação, com a
        // cobertura da loja travada). A alteração de outro campo não confere o vínculo.
        (int Loja, int Projeto, int? Contrato)? conferirVinculo = null;
        var trocaLoja = Changing(input.ClienteId, ciclo.ClienteId);
        var trocaProjeto = Changing(input.ProjetoId, ciclo.ProjetoId);
        var trocaContrato = Changing(input.ContratoId, ciclo.ContratoId);
        var trocaAditivo = Changing(input.AditivoId, ciclo.AditivoId);
        if (trocaLoja || trocaProjeto || trocaContrato || trocaAditivo)
        {
            // Bloco B12 (ABI-09): a partir de Ativo (Ativo, Em movimentação, Em processo de devolução e Devolvido), a loja, o Projeto e o Contrato não
            // mudam no próprio ciclo — a loja muda pela Troca de Endereço; o Projeto e o Contrato, por Mudar Contrato ou Projeto (cada campo com a sua).
            if (ciclo.Status is not (CicloStatus.Pendente or CicloStatus.EmImplantacao))
            {
                var travados = new List<CampoInvalido>();
                if (trocaLoja) travados.Add(new CampoInvalido("cliente_id", CicloMessages.LojaPelaTrocaDeEndereco));
                if (trocaProjeto) travados.Add(new CampoInvalido("projeto_id", CicloMessages.VinculoPelaMudanca));
                if (trocaContrato) travados.Add(new CampoInvalido("contrato_id", CicloMessages.VinculoPelaMudanca));
                else if (trocaAditivo) travados.Add(new CampoInvalido("aditivo_id", CicloMessages.VinculoPelaMudanca));
                return Campos(travados);
            }
            // Bloco B12 (ABI-08): o destino de uma Troca de Endereço ainda não efetivada fica na loja, no Projeto e no Contrato da operação.
            if (await DestinoNaoEfetivadoAsync(ciclo, cancellationToken)) return Error.Validation(CicloMessages.DestinoNaoEfetivado);
            // `payload.x ?? row.x`: null no corpo vale o valor atual do ciclo para a validação.
            var cliente = Target(input.ClienteId, ciclo.ClienteId);
            var projeto = Target(input.ProjetoId, ciclo.ProjetoId);
            var contrato = Target(input.ContratoId, ciclo.ContratoId);
            // O ciclo que continua no mesmo projeto não é "ciclo novo" no projeto (PRJ-03): a verificação de inclusão vale só na troca do projeto.
            // ABI-13: o Contrato trocado precisa ser do tipo Contrato (o ciclo antigo que ainda aponta para um Aditivo sem Contrato pai fica como está).
            if ((cliente.Truthy || projeto.Truthy || contrato.Truthy)
                && await ValidateEntitiesAsync(cliente, projeto, contrato, cancellationToken,
                    verificarInclusao: trocaProjeto, conferirTipoContrato: trocaContrato,
                    // Bloco B12 (ABI-09; pendência do B09): o Projeto novo é conferido contra a abrangência do usuário, e não contra o Projeto ativo.
                    modoDoProjeto: trocaProjeto ? ProjetoContextoModo.Abrangencia : ProjetoContextoModo.ProjetoAtivo) is { } vinculoInvalido)
                return vinculoInvalido;
            // ABI-13: o Aditivo enviado é do Contrato do ciclo; a troca do Contrato limpa o Aditivo que não veio.
            if (input.AditivoId.HasValue && IdArg.From(input.AditivoId.Value) is { Truthy: true } aditivo
                && await ValidateAditivoAsync(aditivo, input.ContratoId.HasValue ? IdArg.From(input.ContratoId.Value) : IdArg.From(ciclo.ContratoId),
                    cancellationToken) is { } aditivoInvalido)
                return aditivoInvalido;
            // A loja, o Projeto e o Contrato que o ciclo terá (o enviado vazio apaga).
            var lojaFinal = input.ClienteId.HasValue ? NodeCompat.ToNumber(input.ClienteId.Value) : ciclo.ClienteId;
            var projetoFinal = input.ProjetoId.HasValue ? NodeCompat.ToNumber(input.ProjetoId.Value) : ciclo.ProjetoId;
            var contratoFinal = input.ContratoId.HasValue ? NodeCompat.ToNumber(input.ContratoId.Value) : ciclo.ContratoId;
            // A troca só do Aditivo não confere o vínculo (o Vínculo de Cliente é do Contrato de origem — CLI-04).
            var trocaVinculo = trocaLoja || trocaProjeto || trocaContrato;
            if (trocaVinculo && lojaFinal is { } lojaAlvo and not 0 && projetoFinal is { } projetoAlvo and not 0)
                conferirVinculo = (lojaAlvo, projetoAlvo, contratoFinal is 0 ? null : contratoFinal);
        }
        if (input.ClienteId.HasValue) updates["cliente_id"] = CicloValues.Raw(input.ClienteId.Value);
        if (input.ProjetoId.HasValue) updates["projeto_id"] = CicloValues.Raw(input.ProjetoId.Value);
        if (input.ContratoId.HasValue) updates["contrato_id"] = CicloValues.Raw(input.ContratoId.Value);
        if (input.AditivoId.HasValue) updates["aditivo_id"] = NodeCompat.IsTruthy(input.AditivoId.Value) ? CicloValues.Raw(input.AditivoId.Value) : null;
        else if (trocaContrato && ciclo.AditivoId is not null) updates["aditivo_id"] = null;

        // ABI-10: a Data de Implantação é corrigível no ciclo de Ativo em diante (o painel "Conferência para o OE" leva até aqui); no Ativo e em
        // movimentação, não fica vazia.
        if (input.DataAtivacao.HasValue)
        {
            if (!CicloStatus.DeAtivoEmDiante.Contains(ciclo.Status)) return Error.Validation(CicloMessages.DataImplantacaoAntesDoAtivo, "data_ativacao");
            var informada = DataInformada(input.DataAtivacao.Value);
            if (!informada.Informada && ciclo.Status is CicloStatus.Ativo or CicloStatus.EmMovimentacao)
                return Error.Validation(CicloStateMachine.Obrigatorio("Data de Implantação", ciclo.Status, feminino: true), "data_ativacao");
            if (informada.Informada && informada.Valor is null) return Error.Validation(CicloMessages.DataImplantacaoInvalida, "data_ativacao");
            updates["data_ativacao"] = informada.Valor?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        }
        if (ConferirDatasDaEdicao(ciclo, updates) is { } datasInvalidas) return datasInvalidas;

        if (updates.Count == 0) return Result.Success();
        var expected = ConcurrencyConflictException.ParseExpectedVersion(input.Version);
        if (expected is { } versaoLida && ciclo.Version != versaoLida) return await CicloAlteradoAsync(id, cancellationToken);

        var before = Row(ciclo);
        // ABI-14: uma alteração = um evento, com o estado operacional e a versão depois da alteração; sem mudança de fato, nada muda (nem a versão).
        var alteracao = Alteracao(before, updates);
        if (conferirVinculo is { } alvo)
        {
            // Bloco B14 (ABI-04): a Mudança de vínculo confirmada por Solicitação de Conciliação confere o vínculo na data efetiva recebida do OE.
            var hoje = input.DataEfetivaDoVinculo ?? Today;
            var gravado = await CoberturaConcorrente.ExecutarAsync(vinculos, () => unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await TravarCoberturaAsync(alvo.Loja, ct);
                if (await ConferirVinculoAsync(alvo.Loja, alvo.Projeto, alvo.Contrato, hoje, ct) is { } semVinculo) return Result.Failure(semVinculo);
                // Depois de uma corrida perdida o rastreamento foi descartado: o ciclo é lido de novo (e a versão lida, conferida de novo).
                var atual = await repository.GetAsync(id, ct);
                if (atual is null) return Result.Failure(Error.NotFound(CicloMessages.NotFound));
                if (expected is { } lida && atual.Version != lida) return Result.Failure(await CicloAlteradoAsync(id, ct));
                Apply(atual, updates);
                if (alteracao is { } evento) await RegistrarAlteracaoAsync(atual, evento, ct);
                await unitOfWork.SaveChangesAsync(ct);
                return Result.Success();
            }, cancellationToken));
            if (gravado.IsFailure) return gravado.Error!;
        }
        else
        {
            Apply(ciclo, updates);
            if (alteracao is { } evento) await RegistrarAlteracaoAsync(ciclo, evento, cancellationToken);
            if (await SalvarAsync(id, cancellationToken) is { } conflito) return conflito;
        }

        await audit.SuccessAsync("edicao_ciclo", Entity, id, new AuditValues
        {
            ["status"] = before["status"],
            ["status_operacional"] = before["status_operacional"],
            ["situacao"] = before["situacao"],
            ["monitoramento"] = CicloValores.SimNao((int)before["monitoramento"]! == 1),
            ["cliente_id"] = before["cliente_id"],
            ["projeto_id"] = before["projeto_id"],
            ["contrato_id"] = before["contrato_id"],
        }, updates, cancellationToken);
        return Result.Success();
    }

    /// <summary>O evento de uma alteração: o tipo e as mudanças.</summary>
    private sealed record AlteracaoDoCiclo(string Tipo, IReadOnlyList<FieldChange> Mudancas);

    private static readonly string[] CamposNfEnvio = ["nf_saida", "nf_saida_serie", "data_nf_saida", "chave_acesso_nf_saida", "xml_nf"];

    /// <summary>
    /// ABI-14: as mudanças de fato da alteração (datas pela data de calendário, DECIMAL pelo número, <c>monitoramento</c> e <c>troca_tecnica</c> como
    /// booleano — reenviar o mesmo valor não conta; nulo = nada mudou). Só dados fiscais = <c>ciclo.dados_fiscais_alterados</c>; qualquer outro campo
    /// (inclusive a troca da loja, que deixou de ter <c>ciclo.localidade_alterada</c>, e a troca técnica, que deixou de ter <c>ciclo.troca_tecnica_*</c>)
    /// = <c>ciclo.alterado</c>.
    /// </summary>
    private AlteracaoDoCiclo? Alteracao(AuditValues before, AuditValues updates)
    {
        var mudancas = FieldChanges.Compute(before, updates, updates.Keys.ToList(), new FieldChangeOptions
        {
            DateFields = ["data_nf_saida", "data_ativacao", "data_solicitacao_devolucao", "data_devolucao", "nf_devolucao_data_emissao"],
            NumericFields = ["valor_amortizacao", "saldo_residual"],
            BooleanFields = ["monitoramento", "troca_tecnica"],
            UtcOffset = clock.UtcOffset,
        });
        if (mudancas.Count == 0) return null;
        var tipo = mudancas.All(m => FiscalFields.Contains(m.Field)) ? "ciclo.dados_fiscais_alterados" : "ciclo.alterado";
        return new AlteracaoDoCiclo(tipo, mudancas);
    }

    /// <summary>A versão seguinte, a hora e o evento da alteração, acrescentados antes da gravação (vão juntos no mesmo <c>SaveChanges</c>).</summary>
    private Task RegistrarAlteracaoAsync(BaseInstaladaCiclo ciclo, AlteracaoDoCiclo alteracao, CancellationToken cancellationToken)
    {
        MarcarAlteracao(ciclo);
        return eventos.RegistrarAsync(alteracao.Tipo, ciclo, CicloOperacao.Alteracao, data =>
        {
            data["camposAlterados"] = FieldChanges.FieldNames(alteracao.Mudancas);
            data["alteracoes"] = FieldChanges.FieldNames(alteracao.Mudancas);
            data["changes"] = FieldChanges.ToJson(alteracao.Mudancas);
            if (alteracao.Tipo == "ciclo.dados_fiscais_alterados")
            {
                var novos = new JsonObject();
                foreach (var change in alteracao.Mudancas) novos[change.Field] = FieldChanges.ToNode(change.NewValue);
                data["novosDados"] = novos;
            }
            if (alteracao.Mudancas.FirstOrDefault(m => m.Field == "cliente_id") is { } loja)
            {
                data["lojaAnterior"] = FieldChanges.ToNode(loja.OldValue);
                data["lojaNova"] = FieldChanges.ToNode(loja.NewValue);
            }
            // ABI-14: o XML só nos eventos que incluem, trocam ou corrigem a NF.
            if (alteracao.Mudancas.Any(m => CamposNfEnvio.Contains(m.Field)) && ciclo.XmlNf is { } xmlEnvio) data["xmlNf"] = xmlEnvio;
            if (alteracao.Mudancas.Any(m => CamposNfDevolucao.Contains(m.Field)) && ciclo.NfDevolucaoXml is { } xmlDevolucao) data["nfDevolucaoXml"] = xmlDevolucao;
        }, cancellationToken);
    }

    /// <summary>
    /// ABI-14: a versão do ciclo soma 1 nesta operação (o interceptor de versão não soma de novo; o valor lido continua o token de concorrência) e a hora
    /// da alteração é a da operação — o estado operacional do evento sai com as duas.
    /// </summary>
    private void MarcarAlteracao(BaseInstaladaCiclo ciclo)
    {
        ciclo.Version += 1;
        ciclo.UpdatedAt = clock.Now;
    }

    /// <summary>Grava a operação do ciclo (ciclo, histórico e evento juntos); outra gravação no meio-tempo = a recusa do ciclo alterado.</summary>
    private async Task<Error?> SalvarAsync(int id, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (ConcurrencyConflictException)
        {
            repository.DiscardChanges(); // nada desta operação fica pendente no contexto (o lote segue para o próximo ciclo)
            return await CicloAlteradoAsync(id, cancellationToken);
        }
    }

    /// <summary>409 <c>CONCURRENCY_CONFLICT</c> com a mensagem do ciclo alterado (ABI-14): quem gravou por último e quando.</summary>
    private async Task<Error> CicloAlteradoAsync(int id, CancellationToken cancellationToken)
    {
        var (usuario, em) = await repository.FindUltimaAlteracaoAsync(id, cancellationToken);
        return new Error(ErrorType.Conflict, CicloMessages.CicloAlterado(usuario, em), ConcurrencyConflictException.Code);
    }

    /// <summary>A versão enviada pela tela (ausente ou inválida = sem conferência, ADR-011) diferente da atual = a recusa do ciclo alterado.</summary>
    private async Task<Error?> ConferirVersaoAsync(BaseInstaladaCiclo ciclo, JsonElement? versaoEnviada, CancellationToken cancellationToken) =>
        ConcurrencyConflictException.ParseExpectedVersion(versaoEnviada) is { } lida && ciclo.Version != lida
            ? await CicloAlteradoAsync(ciclo.Id, cancellationToken)
            : null;

    // ── Validações compartilhadas (validateEntitiesForCiclo, validateCicloSubstituto, filial) ────────────────────────

    /// <summary>
    /// validateEntitiesForCiclo do Node: loja (cliente), projeto (e escopo) e contrato, nessa ordem. Desde a AJ-BI-01 (bloco B08) a Localidade e as
    /// ligações antigas saíram: o Vínculo de Cliente vigente é conferido na transação da gravação (<see cref="ConferirVinculoAsync"/>).
    /// </summary>
    private async Task<Error?> ValidateEntitiesAsync(IdArg cliente, IdArg projeto, IdArg contrato, CancellationToken cancellationToken,
        IdArg? substitutoDaTroca = null, bool verificarInclusao = true, bool conferirTipoContrato = true,
        ProjetoContextoModo modoDoProjeto = ProjetoContextoModo.ProjetoAtivo)
    {
        if (cliente.Truthy)
        {
            var status = cliente.Id is { } c ? await repository.FindClienteStatusAsync(c, cancellationToken) : null;
            if (status is null) return Error.Validation(CicloMessages.ClienteNaoEncontrado, "cliente_id");
            if (status != "ATIVO") return Error.Validation(CicloMessages.ClienteInativo, "cliente_id");
        }
        if (projeto.Truthy)
        {
            var found = projeto.Id is { } p ? await repository.FindProjetoStatusAsync(p, cancellationToken) : null;
            if (found is null) return Error.Validation(CicloMessages.ProjetoNaoEncontradoBu, "projeto_id");
            // Verificação "Projeto aceita inclusão" (PRJ-03), com a exceção da Troca Técnica do equipamento já instalado no mesmo Projeto.
            var troca = substitutoDaTroca is { Truthy: true, Id: { } substitutoId }
                        && await repository.FindProjetoDoCicloAsync(substitutoId, cancellationToken) == projeto.Id;
            if (verificarInclusao && ProjetoInclusao.Recusa(found.Value.Codigo, found.Value.Status, ProjetoInclusaoTipo.Ciclo, troca) is { } recusa)
                return Error.Validation(recusa, "projeto_id");
            var foraDoContexto = modoDoProjeto == ProjetoContextoModo.ProjetoAtivo
                ? await ForaDoContextoAsync(projeto.Id!.Value, cancellationToken)
                : await projetoContexto.VerificarAsync(projeto.Id!.Value, modoDoProjeto, Entity, cancellationToken: cancellationToken);
            if (foraDoContexto is not null) return foraDoContexto;
        }
        if (contrato.Truthy)
        {
            var found = contrato.Id is { } ct ? await repository.FindContratoAsync(ct, cancellationToken) : null;
            if (found is null) return Error.Validation(CicloMessages.ContratoNaoEncontrado, "contrato_id");
            // ABI-13 (D-004, Q-009): o ciclo fica no Contrato de origem — o Aditivo não é escolhido como Contrato do ciclo.
            if (conferirTipoContrato && found.Tipo != Domain.Contratos.ContratoTipo.Contrato)
                return Error.Validation(CicloMessages.ContratoDoCicloAditivo, "contrato_id");
            if (found.Status != "ATIVO") return Error.Validation(CicloMessages.ContratoInativo, "contrato_id");
            if (projeto.Truthy && found.ProjetoId != projeto.Id) return Error.Validation(CicloMessages.ContratoOutroProjeto, "contrato_id");
        }
        return null;
    }

    /// <summary>ABI-13: o Aditivo do ciclo precisa ser um Aditivo do Contrato do ciclo (o Contrato pai dele); sem Contrato no ciclo, não há Aditivo.</summary>
    private async Task<Error?> ValidateAditivoAsync(IdArg aditivo, IdArg contrato, CancellationToken cancellationToken)
    {
        if (!contrato.Truthy || contrato.Id is not { } contratoId) return Error.Validation(CicloMessages.AditivoSemContrato, "aditivo_id");
        var found = aditivo.Id is { } id ? await repository.FindContratoAsync(id, cancellationToken) : null;
        if (found is null) return Error.Validation(CicloMessages.AditivoNaoEncontrado, "aditivo_id");
        return found.Tipo != Domain.Contratos.ContratoTipo.Aditivo || found.ContratoPaiId != contratoId
            ? Error.Validation(CicloMessages.AditivoDeOutroContrato, "aditivo_id")
            : null;
    }

    /// <summary>
    /// ABI-10 na edição: a Data de Envio alterada não futura; a Data de Implantação alterada não futura e não posterior à saída já gravada (Data de
    /// Devolução ou do encerramento); e, se uma das duas mudou, a de Implantação não anterior à de Envio. Só as datas alteradas são conferidas (o dado
    /// antigo incoerente aparece no painel "Conferência para o OE").
    /// </summary>
    private Error? ConferirDatasDaEdicao(BaseInstaladaCiclo ciclo, AuditValues updates)
    {
        var envioMudou = updates.TryGetValue("data_nf_saida", out var envioNovo);
        var implantacaoMudou = updates.TryGetValue("data_ativacao", out var implantacaoNova);
        if (!envioMudou && !implantacaoMudou) return null;
        var envio = envioMudou ? CicloValues.ToDateColumn(envioNovo is string e && e.Length > 0 ? e : null) : ciclo.DataNfSaida;
        var implantacao = implantacaoMudou ? CicloValues.ToDateColumn(implantacaoNova) : ciclo.DataAtivacao;
        var erros = new List<CampoInvalido>();
        if (envioMudou && envio is { } dataEnvio) erros.AddRange(CicloDatas.Envio(dataEnvio, Today).Select(m => new CampoInvalido("data_nf_saida", m)));
        if (implantacao is { } dataImplantacao)
        {
            var campo = implantacaoMudou ? "data_ativacao" : "data_nf_saida";
            if (implantacaoMudou && dataImplantacao.Date > Today)
                erros.Add(new CampoInvalido(campo, CicloDatas.Futura(CicloDatas.DataImplantacao)));
            if (envio is { } e2 && dataImplantacao.Date < e2.Date) erros.Add(new CampoInvalido(campo, CicloDatas.ImplantacaoAntesDoEnvio));
            if (implantacaoMudou && ((ciclo.DataDevolucao is { } d && d.Date < dataImplantacao.Date)
                                     || (ciclo.DataEncerramento is { } f && f.Date < dataImplantacao.Date)))
                erros.Add(new CampoInvalido(campo, CicloDatas.SaidaAntesDaImplantacao));
        }
        return erros.Count > 0 ? Campos(erros) : null;
    }

    /// <summary>
    /// Vínculo de Cliente vigente (AJ-BI-01, a verificação "vínculo vigente numa data" da CLI-04): a loja precisa ter vínculo no Projeto, sem Contrato
    /// ou com o Contrato do ciclo, cuja vigência cubra a data (conta o encerrado depois da data; o "Encerrado antes do início" nunca). Recusa no campo
    /// Cliente com o Projeto, o Contrato e a data.
    /// </summary>
    private async Task<Error?> ConferirVinculoAsync(int lojaId, int projetoId, int? contratoId, DateTime data, CancellationToken cancellationToken)
    {
        var daLoja = await vinculos.ListDaLojaAsync(lojaId, projetoId, somenteAtivos: false, cancellationToken);
        if (CoberturaDosCiclos.VigenteNumaData(daLoja.Select(v => v.Vigencia), projetoId, contratoId, data)) return null;
        var projeto = (await repository.FindProjetoStatusAsync(projetoId, cancellationToken))?.Codigo
                      ?? projetoId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var contrato = contratoId is { } k ? (await repository.FindContratoAsync(k, cancellationToken))?.NumeroContrato : null;
        return Error.Validation(CicloMessages.LojaSemVinculo(projeto, contrato, data), "cliente_id");
    }

    /// <summary>A loja sem Código de Terceiros não passa o ciclo a Ativo nem entra num ciclo incluído em Ativo (AJ-BI-01): a recusa, ou nulo.</summary>
    private async Task<Error?> LojaSemCodigoAsync(int lojaId, CancellationToken cancellationToken)
    {
        var loja = await repository.FindLojaAsync(lojaId, cancellationToken);
        if (loja is null || !string.IsNullOrWhiteSpace(loja.CodigoTerceiros)) return null;
        return Error.Validation(CicloMessages.LojaSemCodigo(string.IsNullOrWhiteSpace(loja.NomeFantasia) ? loja.RazaoSocial : loja.NomeFantasia), "cliente_id");
    }

    /// <summary>Trava a cobertura dos ciclos da loja nesta transação (operações simultâneas da CLI-05): quem perde a corrida confere de novo.</summary>
    private async Task TravarCoberturaAsync(int lojaId, CancellationToken cancellationToken)
    {
        var cobertura = await vinculos.CoberturaAsync(lojaId, BusinessUnitId, cancellationToken);
        await vinculos.TocarCoberturaAsync(cobertura, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Filial de uma NF do ciclo (AJ-BI-03): da empresa ativa e Ativa; id que não é número = não encontrada (no campo da filial).</summary>
    private Task<Error?> ValidateFilialAsync(IdArg filial, FilialUsoCiclo uso, CancellationToken cancellationToken) =>
        filial.Id is { } id
            ? filiais.ValidateForCicloAsync(id, uso, cancellationToken)
            : Task.FromResult<Error?>(Error.Validation(FilialMessages.CicloNaoEncontrada, FilialService.CicloField(uso)));

    // ── Apoio ────────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// O Projeto do ciclo (não nulo) fora do contexto (AJ-BI-02: o Projeto ativo ou, com "Todos os Projetos", a abrangência): o 403
    /// <c>projeto-fora-do-contexto</c> com a negação na trilha; nulo = no contexto (ou ciclo sem Projeto).
    /// </summary>
    private Task<Error?> ForaDoContextoAsync(int? projetoId, CancellationToken cancellationToken) =>
        projetoContexto.VerificarProjetoAtivoAsync(projetoId, Entity, cancellationToken);

    /// <summary><c>payload.x !== undefined &amp;&amp; norm(payload.x) !== norm(row.x)</c> (<c>norm</c> = <c>Number</c>, null = null).</summary>
    private static bool Changing(Optional<JsonElement?> value, int? atual)
    {
        if (!value.HasValue) return false;
        var raw = CicloValues.Raw(value.Value);
        if (raw is null) return atual is not null;
        return NodeCompat.ToNumber(value.Value) is not { } numero || numero != atual;
    }

    /// <summary><c>payload.x ?? (row.x ? Number(row.x) : undefined)</c>.</summary>
    private static IdArg Target(Optional<JsonElement?> value, int? atual) =>
        value.HasValue && CicloValues.Raw(value.Value) is not null ? IdArg.From(value.Value) : IdArg.From(atual);

    /// <summary><c>payload.ciclo_substituto_id !== row.ciclo_substituto_id</c> (igualdade estrita: texto nunca é igual a número).</summary>
    private static bool SameId(object? raw, int? atual) => raw switch
    {
        null => atual is null,
        int i => atual == i,
        long l => atual == l,
        double d => atual == d,
        _ => false,
    };

    private static bool Truthy(object? raw) => raw switch
    {
        null => false,
        int i => i != 0,
        long l => l != 0,
        double d => d != 0 && !double.IsNaN(d),
        string s => s.Length > 0,
        bool b => b,
        _ => true,
    };

    /// <summary>Valores atuais do ciclo como o mysql2 entrega (tinyint 0/1, DECIMAL texto, DATE como data).</summary>
    private static AuditValues Row(BaseInstaladaCiclo c) => new()
    {
        ["status"] = c.Status,
        ["status_operacional"] = c.StatusOperacional,
        ["situacao"] = c.Situacao,
        ["monitoramento"] = c.Monitoramento ? 1 : 0,
        ["motivo_monitoramento"] = c.MotivoMonitoramento,
        ["nf_saida"] = c.NfSaida,
        ["nf_saida_serie"] = c.NfSaidaSerie,
        ["filial_saida_id"] = c.FilialSaidaId,
        ["data_nf_saida"] = c.DataNfSaida,
        ["chave_acesso_nf_saida"] = c.ChaveAcessoNfSaida,
        ["observacao_fiscal"] = c.ObservacaoFiscal,
        ["xml_nf"] = c.XmlNf,
        ["nf_devolucao"] = c.NfDevolucao,
        ["troca_tecnica"] = c.TrocaTecnica ? 1 : 0,
        ["ciclo_substituto_id"] = c.CicloSubstitutoId,
        ["observacao"] = c.Observacao,
        ["localizacao"] = c.Localizacao,
        ["valor_amortizacao"] = c.ValorAmortizacao is { } v ? DecimalTextJsonConverter.Format(v) : null,
        ["parcela_total"] = c.ParcelaTotal,
        ["parcela_atual"] = c.ParcelaAtual,
        ["saldo_residual"] = c.SaldoResidual is { } r ? DecimalTextJsonConverter.Format(r) : null,
        ["cliente_id"] = c.ClienteId,
        ["projeto_id"] = c.ProjetoId,
        ["contrato_id"] = c.ContratoId,
        ["aditivo_id"] = c.AditivoId,
        ["data_ativacao"] = c.DataAtivacao,
        // Bloco B14 (ABI-04): os campos da devolução que a Correção de dados da Solicitação de Conciliação corrige.
        ["data_solicitacao_devolucao"] = c.DataSolicitacaoDevolucao,
        ["data_devolucao"] = c.DataDevolucao,
        ["nf_devolucao_numero"] = c.NfDevolucaoNumero,
        ["nf_devolucao_serie"] = c.NfDevolucaoSerie,
        ["nf_devolucao_data_emissao"] = c.NfDevolucaoDataEmissao,
        ["nf_devolucao_chave_acesso"] = c.NfDevolucaoChaveAcesso,
        ["nf_devolucao_xml"] = c.NfDevolucaoXml,
    };

    /// <summary>Grava as alterações no ciclo (os valores do corpo convertidos para as colunas, como o MySQL faria).</summary>
    private static void Apply(BaseInstaladaCiclo c, IReadOnlyDictionary<string, object?> updates)
    {
        foreach (var (field, value) in updates)
        {
            switch (field)
            {
                case "status_operacional": c.StatusOperacional = (string?)value; break;
                case "monitoramento": c.Monitoramento = (bool)value!; break;
                case "motivo_monitoramento": c.MotivoMonitoramento = (string?)value; break;
                case "nf_saida": c.NfSaida = (string?)value; break;
                case "nf_saida_serie": c.NfSaidaSerie = (string?)value; break;
                case "data_nf_saida": c.DataNfSaida = CicloValues.ToDateColumn(value); break;
                case "observacao_fiscal": c.ObservacaoFiscal = (string?)value; break;
                case "filial_saida_id": c.FilialSaidaId = CicloValues.ToIntColumn(value); break;
                case "chave_acesso_nf_saida": c.ChaveAcessoNfSaida = (string?)value; break;
                case "xml_nf": c.XmlNf = (string?)value; break;
                case "nf_devolucao": c.NfDevolucao = (string?)value; break;
                case "troca_tecnica": c.TrocaTecnica = (bool)value!; break;
                case "ciclo_substituto_id": c.CicloSubstitutoId = CicloValues.ToIntColumn(value); break;
                case "observacao": c.Observacao = (string?)value; break;
                case "localizacao": c.Localizacao = (string?)value; break;
                case "valor_amortizacao": c.ValorAmortizacao = CicloValues.ToDecimalColumn(value); break;
                case "parcela_total": c.ParcelaTotal = CicloValues.ToIntColumn(value); break;
                case "parcela_atual": c.ParcelaAtual = CicloValues.ToIntColumn(value); break;
                case "saldo_residual": c.SaldoResidual = CicloValues.ToDecimalColumn(value); break;
                case "cliente_id": c.ClienteId = CicloValues.ToIntColumn(value); break;
                case "projeto_id": c.ProjetoId = CicloValues.ToIntColumn(value); break;
                case "contrato_id": c.ContratoId = CicloValues.ToIntColumn(value); break;
                case "aditivo_id": c.AditivoId = CicloValues.ToIntColumn(value); break;
                case "data_ativacao": c.DataAtivacao = CicloValues.ToDateColumn(value); break;
                case "data_solicitacao_devolucao": c.DataSolicitacaoDevolucao = CicloValues.ToDateColumn(value); break;
                case "data_devolucao": c.DataDevolucao = CicloValues.ToDateColumn(value); break;
                case "nf_devolucao_numero": c.NfDevolucaoNumero = (string?)value; break;
                case "nf_devolucao_serie": c.NfDevolucaoSerie = (string?)value; break;
                case "nf_devolucao_data_emissao": c.NfDevolucaoDataEmissao = CicloValues.ToDateColumn(value); break;
                case "nf_devolucao_chave_acesso": c.NfDevolucaoChaveAcesso = (string?)value; break;
                case "nf_devolucao_xml": c.NfDevolucaoXml = (string?)value; break;
            }
        }
    }
}
