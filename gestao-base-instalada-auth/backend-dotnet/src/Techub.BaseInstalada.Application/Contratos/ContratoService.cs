using FluentValidation;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Comum;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;
using Techub.Core.Application.Validation;

namespace Techub.BaseInstalada.Application.Contratos;

/// <summary>
/// Contratos da BU ativa — mesmas regras, mensagens, trilha e evento do ContratosService do Node: número único por projeto,
/// projeto ativo, período, escopo por projeto (PROJECT_RESTRICTED: listagem só dos projetos permitidos, 403 fora deles) e
/// concorrência otimista (<c>version</c>). A mudança de data do evento é comparada pela data de calendário (ADR-012).
/// <para>
/// AJ-CTR-01 (bloco B08): quando o Contrato passa a Encerrado ou a Cancelado (na edição da situação ou no cancelamento), os Vínculos de Cliente Ativos
/// com ele são encerrados na mesma gravação, com a justificativa "Encerramento do Contrato" ou "Cancelamento do Contrato" — Vigência Final na data do
/// dia (a anterior é mantida; o que ainda não começou fica com a Final igual à Inicial e a marca "Encerrado antes do início"). Os vínculos da loja
/// no nível do Projeto não são encerrados; a operação recusada não encerra nenhum.
/// </para>
/// <para>
/// AJ-CTR-02 (bloco B09): a lista, as opções (<c>/lookups/contratos</c>), a leitura e a gravação seguem o Projeto ativo (CTX-03, modo
/// <see cref="ProjetoContextoModo.ProjetoAtivo"/>): com Projeto ativo, só os Contratos dele; com "Todos os Projetos", os da abrangência. O Aditivo segue
/// o Projeto dele (o mesmo do Contrato de origem). O Contrato novo sem Projeto informado assume o Projeto ativo. Contrato (ou Projeto escolhido) fora
/// do contexto: 403 <c>projeto-fora-do-contexto</c>, com a negação na trilha.
/// </para>
/// <para>
/// ABI-13 (bloco B11): o Aditivo tem o Contrato pai (<c>contrato_pai_id</c>) — obrigatório na inclusão e na alteração; Contrato do tipo Contrato, do mesmo
/// Projeto e da mesma empresa, não Cancelado. De Aditivo para Contrato, o Contrato pai é limpo. O tipo e o Contrato pai só mudam enquanto o registro não
/// tem ciclo, Vínculo de Cliente nem Aditivo ligado (409 <c>CONTRATO_COM_LIGACOES</c>, com a lista); o primeiro preenchimento do Contrato pai no Aditivo
/// antigo continua livre e leva ao Contrato pai os ciclos que ainda apontavam para o Aditivo (a conversão da ABI-13 roda de novo para ele: Contrato =
/// o pai, Aditivo = ele, com a trilha <c>conversao_ciclo_aditivo</c> e o evento <c>ciclo.alterado</c> de cada ciclo, na mesma transação).
/// </para>
/// </summary>
public sealed class ContratoService(
    IContratoRepository repository,
    IValidator<CreateContratoInput> createValidator,
    IUnitOfWork unitOfWork,
    AuditService audit,
    DomainEventService domainEvents,
    IEntitySnapshotService snapshots,
    ICurrentBusinessUnit currentBusinessUnit,
    ICurrentOperationalScope currentScope,
    ICurrentUser currentUser,
    IClock clock,
    IVinculoClienteRepository vinculosClientes,
    VinculoClienteTrilha trilhaVinculos,
    ProjetoContextoGuard projetoContexto,
    Ciclos.CicloEventos cicloEventos)
{
    public static readonly IReadOnlyList<string> SortableFields =
        ["numero_contrato", "tipo", "status", "data_inicio", "data_fim", "created_at", "projeto_id"];

    /// <summary>Motivos gravados na trilha dos vínculos encerrados pelo Contrato (AJ-CTR-01).</summary>
    public const string MotivoEncerramentoVinculos = "encerramento_contrato";
    public const string MotivoCancelamentoVinculos = "cancelamento_contrato";

    private static readonly string[] ChangeTrackedFields =
        ["projeto_id", "numero_contrato", "tipo", "contrato_pai_id", "descricao", "data_inicio", "data_fim", "status"];

    private int BusinessUnitId => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Business Unit ativa não definida: a rota precisa de [RequirePermission].");

    // ── Consulta ─────────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<PagedResult<ContratoListItemDto>> ListAsync(ContratoListQuery query, CancellationToken cancellationToken = default)
    {
        var page = Paging.ResolvePage(query.Page);
        var pageSize = Paging.ResolvePageSize(query.PageSize);
        if (currentScope.HasNoProjectAccess()) return new PagedResult<ContratoListItemDto>([], 0, page, pageSize);

        var sort = query.Sort is { } s && SortableFields.Contains(s) ? s : "numero_contrato";
        var filter = new ContratoListFilter(NullIfEmpty(query.Search), NullIfEmpty(query.Status), NullIfEmpty(query.Tipo),
            query.ProjetoId is 0 ? null : query.ProjetoId, NullIfEmpty(query.NumeroContrato), NodeDates.ParseFilter(query.DataInicio),
            NodeDates.ParseFilter(query.DataFim), currentScope.ProjetosDoContexto(), sort, Paging.Offset(page, pageSize), pageSize)
        {
            SemContratoPai = query.SemContratoPai,
        };
        var (items, total) = await repository.ListAsync(filter, cancellationToken);
        return new PagedResult<ContratoListItemDto>(items, total, page, pageSize);
    }

    public async Task<Result<ContratoDetailDto>> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var contrato = await repository.GetDetailAsync(id, cancellationToken);
        if (contrato is null) return Error.NotFound(ContratoMessages.NotFound);
        if (await ForaDoContextoAsync(contrato.ProjetoId, cancellationToken) is { } negado) return negado;
        // ABI-13: o formulário mostra o tipo e o Contrato pai travados quando há ciclo, Vínculo de Cliente ou Aditivo ligado.
        return contrato with { TipoBloqueado = (await repository.ListLigacoesAsync(id, cancellationToken)).Algum };
    }

    /// <summary>
    /// GET /api/v1/contratos/opcoes-contrato-pai?projeto_id= (bloco B11, ABI-13): as opções de Contrato pai do Aditivo — Contratos do tipo Contrato do
    /// Projeto (e da empresa), não Cancelados, sem o próprio registro. Projeto fora do contexto = lista vazia.
    /// </summary>
    public async Task<IReadOnlyList<ContratoPaiOpcaoDto>> OpcoesContratoPaiAsync(int? projetoId, int? excetoId, CancellationToken cancellationToken = default)
    {
        if (projetoId is not { } projeto || projeto == 0 || !currentScope.ProjetoNoContexto(projeto, ProjetoContextoModo.ProjetoAtivo)) return [];
        return await repository.ListOpcoesContratoPaiAsync(projeto, excetoId is 0 ? null : excetoId, cancellationToken);
    }

    /// <summary>
    /// O Projeto ativo para as rotas de um Contrato que não passam pelo detalhe (histórico, dossiê): nulo = no contexto (ou Contrato inexistente, que
    /// a rota responde como antes).
    /// </summary>
    public async Task<Error?> VerificarContextoAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is not { } contratoId || await repository.GetDetailAsync(contratoId, cancellationToken) is not { } contrato) return null;
        return await ForaDoContextoAsync(contrato.ProjetoId, cancellationToken);
    }

    /// <summary>
    /// GET /api/v1/lookups/contratos: rótulo "NÚMERO (TIPO)"; cliente só filtra quando não há projeto. Bloco B09 (AJ-CTR-02): só os Contratos do contexto
    /// (o Projeto ativo ou a abrangência); o Projeto pedido fora do contexto devolve a lista vazia.
    /// </summary>
    public async Task<IReadOnlyList<LookupItemDto<ContratoLookupMeta>>> LookupAsync(string? search, string? pageSize, int? projetoId, int? clienteId,
        CancellationToken cancellationToken = default, string? tipo = null, int? contratoPaiId = null)
    {
        var projeto = projetoId is 0 ? null : projetoId;
        if (currentScope.HasNoProjectAccess() || (projeto is { } p && !currentScope.ProjetoNoContexto(p, ProjetoContextoModo.ProjetoAtivo))) return [];
        var cliente = projeto is null && clienteId is not 0 ? clienteId : null;
        // Bloco B11 (ABI-13): `tipo` (o Contrato do ciclo: só CONTRATO) e `contrato_pai_id` (o Aditivo do ciclo: só os do Contrato escolhido).
        var tipoNormalizado = string.IsNullOrWhiteSpace(tipo) ? null : CreateContratoValidator.Normalize(tipo);
        if (tipoNormalizado is not null && !ContratoTipo.IsValid(tipoNormalizado)) return [];
        return await repository.LookupAsync(LookupParams.ResolveSearch(search), LookupParams.ResolvePageSize(pageSize), projeto, cliente,
            currentScope.ProjetosDoContexto(), cancellationToken, tipoNormalizado, contratoPaiId is 0 ? null : contratoPaiId);
    }

    // ── Inclusão, alteração e cancelamento ───────────────────────────────────────────────────────────────────────────

    public async Task<Result<CreatedDto>> CreateAsync(CreateContratoInput input, CancellationToken cancellationToken = default)
    {
        // AJ-CTR-02: o Contrato novo sem Projeto informado assume o Projeto ativo (com "Todos os Projetos", o Projeto continua obrigatório).
        if (!NodeCompat.IsTruthy(input.ProjetoId) && currentScope.ProjetoAtivo() is { } ativo)
            input = input with { ProjetoId = System.Text.Json.JsonSerializer.SerializeToElement(ativo) };
        if (await createValidator.ValidateToErrorAsync(input, cancellationToken) is { } invalid) return invalid;
        var numero = input.NumeroContrato!.Trim();
        // ABI-12: até 50 caracteres; único no Projeto sem diferença entre maiúsculas e minúsculas (abaixo).
        if (numero.Length > ContratoMessages.NumeroMaxLength) return Error.Validation(ContratoMessages.NumeroMaximo, "numero_contrato");
        var tipo = CreateContratoValidator.Normalize(input.Tipo);
        if (!ContratoTipo.IsValid(tipo)) return Error.Validation(ContratoMessages.InvalidTipo);

        var projetoId = NodeCompat.ToNumber(input.ProjetoId);
        if (await ValidateProjetoAsync(projetoId, cancellationToken) is { } projetoError) return projetoError;
        if (await repository.ExistsNumeroAsync(projetoId!.Value, numero, null, cancellationToken))
            return Error.Validation(ContratoMessages.DuplicateNumero, "numero_contrato");
        if (NodeDates.FimAntesDoInicio(input.DataInicio, input.DataFim)) return Error.Validation(NodeDates.FimAntesDoInicioMessage, "data_fim");

        // ABI-13: o Aditivo nasce com o Contrato pai (Contrato do tipo Contrato do mesmo Projeto, não Cancelado); no Contrato, o campo é ignorado.
        int? contratoPaiId = null;
        if (tipo == ContratoTipo.Aditivo)
        {
            if (!NodeCompat.IsTruthy(input.ContratoPaiId)) return Error.Validation(ContratoMessages.ContratoPaiObrigatorio, "contrato_pai_id");
            contratoPaiId = NodeCompat.ToNumber(input.ContratoPaiId);
            if (await ConferirContratoPaiAsync(contratoPaiId, projetoId.Value, null, cancellationToken) is { } paiInvalido) return paiInvalido;
        }

        var businessUnitId = BusinessUnitId;
        var contrato = Contrato.Create(businessUnitId, projetoId.Value, numero, tipo, input.Descricao,
            NodeDates.ParseForStorage(input.DataInicio), NodeDates.ParseForStorage(input.DataFim), input.Status);
        contrato.ContratoPaiId = contratoPaiId;
        repository.Add(contrato);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var criacao = new AuditValues
        {
            ["business_unit_id"] = businessUnitId,
            ["projeto_id"] = projetoId.Value,
            ["numero_contrato"] = numero,
            ["tipo"] = tipo,
            ["status"] = contrato.Status,
        };
        if (contratoPaiId is not null) criacao["contrato_pai_id"] = contratoPaiId;
        await audit.SuccessAsync("criacao_contrato", "contratos", contrato.Id, newValues: criacao, cancellationToken: cancellationToken);
        return new CreatedDto(contrato.Id);
    }

    /// <summary>
    /// Bloco B14 (ABI-03): as validações da inclusão sem gravar (a prévia dos cadastros que a confirmação de uma Solicitação de Conciliação vai criar),
    /// com as mesmas mensagens da inclusão pela tela: número (obrigatório, até 50, único no Projeto quando o Projeto já existe), tipo, período e, no
    /// Aditivo, o Contrato pai. <paramref name="projetoId"/> nulo = o Projeto também será criado (não há unicidade a conferir). Lista vazia = os dados
    /// bastam.
    /// </summary>
    public async Task<IReadOnlyList<ErrorDetail>> ValidarInclusaoAsync(CreateContratoInput input, int? projetoId, CancellationToken cancellationToken = default)
    {
        var errors = new List<ErrorDetail>();
        var numero = (input.NumeroContrato ?? string.Empty).Trim();
        if (numero.Length == 0) errors.Add(ErrorDetail.Field("numero_contrato", ContratoMessages.NumeroRequired));
        else if (numero.Length > ContratoMessages.NumeroMaxLength) errors.Add(ErrorDetail.Field("numero_contrato", ContratoMessages.NumeroMaximo));
        else if (projetoId is { } projeto && await repository.ExistsNumeroAsync(projeto, numero, null, cancellationToken))
            errors.Add(ErrorDetail.Field("numero_contrato", ContratoMessages.DuplicateNumero));
        var tipo = CreateContratoValidator.Normalize(input.Tipo);
        if (!ContratoTipo.IsValid(tipo)) errors.Add(ErrorDetail.Field("tipo", ContratoMessages.InvalidTipo));
        if (NodeDates.FimAntesDoInicio(input.DataInicio, input.DataFim)) errors.Add(ErrorDetail.Field("data_fim", NodeDates.FimAntesDoInicioMessage));
        if (tipo == ContratoTipo.Aditivo)
        {
            if (!NodeCompat.IsTruthy(input.ContratoPaiId)) errors.Add(ErrorDetail.Field("contrato_pai_id", ContratoMessages.ContratoPaiObrigatorio));
            else if (projetoId is { } projeto
                     && await ConferirContratoPaiAsync(NodeCompat.ToNumber(input.ContratoPaiId), projeto, null, cancellationToken) is { } pai)
                errors.AddRange(pai.Details ?? [ErrorDetail.Field("contrato_pai_id", pai.Message)]);
        }
        return errors;
    }

    public async Task<Result> UpdateAsync(int id, UpdateContratoInput input, CancellationToken cancellationToken = default)
    {
        var contrato = await repository.GetAsync(id, cancellationToken);
        if (contrato is null) return Error.NotFound(ContratoMessages.NotFound);
        if (await ForaDoContextoAsync(contrato.ProjetoId, cancellationToken) is { } negado) return negado;

        // Mesma ordem do Node: projeto, número (e unicidade no projeto de destino), tipo, descrição, período, situação.
        var updates = new AuditValues();
        var projetoDestino = input.ProjetoId.HasValue ? NodeCompat.ToNumber(input.ProjetoId.Value) : contrato.ProjetoId;
        if (input.ProjetoId.HasValue)
        {
            if (!NodeCompat.IsTruthy(input.ProjetoId.Value)) return Error.Validation(ContratoMessages.ProjetoRequired, "projeto_id");
            // O contrato que continua no mesmo projeto não é "Contrato novo" no projeto (PRJ-03): a verificação de inclusão vale só na troca.
            if (await ValidateProjetoAsync(projetoDestino, cancellationToken, verificarInclusao: projetoDestino != contrato.ProjetoId) is { } projetoError)
                return projetoError;
            updates["projeto_id"] = projetoDestino!.Value;
        }
        if (input.NumeroContrato.HasValue)
        {
            var numero = (input.NumeroContrato.Value ?? string.Empty).Trim();
            if (numero.Length == 0) return Error.Validation(ContratoMessages.NumeroRequired, "numero_contrato");
            // ABI-12: até 50, conferido no valor alterado (o número antigo maior, ainda não corrigido, volta da tela e é aceito).
            if (numero.Length > ContratoMessages.NumeroMaxLength && !string.Equals(numero, contrato.NumeroContrato, StringComparison.Ordinal))
                return Error.Validation(ContratoMessages.NumeroMaximo, "numero_contrato");
            if ((!string.Equals(numero, contrato.NumeroContrato, StringComparison.Ordinal) || projetoDestino != contrato.ProjetoId)
                && await repository.ExistsNumeroAsync(projetoDestino!.Value, numero, id, cancellationToken))
                return Error.Validation(ContratoMessages.DuplicateNumero, "numero_contrato");
            updates["numero_contrato"] = numero;
        }
        else if (input.ProjetoId.HasValue && projetoDestino != contrato.ProjetoId
                 && await repository.ExistsNumeroAsync(projetoDestino!.Value, contrato.NumeroContrato, id, cancellationToken))
        {
            return Error.Validation(ContratoMessages.DuplicateNumero, "numero_contrato");
        }
        if (input.Tipo.HasValue)
        {
            var tipo = CreateContratoValidator.Normalize(input.Tipo.Value);
            if (!ContratoTipo.IsValid(tipo)) return Error.Validation(ContratoMessages.InvalidTipo);
            updates["tipo"] = tipo;
        }
        // ABI-13: o Contrato pai — obrigatório no Aditivo (inclusão e alteração), limpo no Contrato; o tipo e o Contrato pai travados com ligações.
        var tipoFinal = updates.TryGetValue("tipo", out var tipoNovo) ? (string)tipoNovo! : contrato.Tipo;
        int? paiFinal = tipoFinal != ContratoTipo.Aditivo ? null
            : input.ContratoPaiId.HasValue ? (NodeCompat.IsTruthy(input.ContratoPaiId.Value) ? NodeCompat.ToNumber(input.ContratoPaiId.Value) : null)
            : contrato.ContratoPaiId;
        if (tipoFinal == ContratoTipo.Aditivo && paiFinal is null) return Error.Validation(ContratoMessages.ContratoPaiObrigatorio, "contrato_pai_id");
        var tipoMuda = tipoFinal != contrato.Tipo;
        var paiMuda = paiFinal != contrato.ContratoPaiId;
        if (paiFinal is not null && (paiMuda || tipoMuda || projetoDestino != contrato.ProjetoId)
            && await ConferirContratoPaiAsync(paiFinal, projetoDestino!.Value, id, cancellationToken) is { } paiInvalido)
            return paiInvalido;
        var primeiroPreenchimento = !tipoMuda && contrato.Tipo == ContratoTipo.Aditivo && contrato.ContratoPaiId is null && paiFinal is not null;
        if ((tipoMuda || paiMuda) && !primeiroPreenchimento
            && await repository.ListLigacoesAsync(id, cancellationToken) is { Algum: true } ligacoes)
            return LigacoesError(ligacoes);
        if (paiMuda) updates["contrato_pai_id"] = paiFinal;

        if (input.Descricao.HasValue) updates["descricao"] = Projeto.TextoOuNulo(input.Descricao.Value);

        var novoInicio = input.DataInicio.HasValue ? NullIfEmpty(input.DataInicio.Value) : NodeDates.ToDateStr(contrato.DataInicio);
        var novoFim = input.DataFim.HasValue ? NullIfEmpty(input.DataFim.Value) : NodeDates.ToDateStr(contrato.DataFim);
        if ((input.DataInicio.HasValue || input.DataFim.HasValue) && NodeDates.FimAntesDoInicio(novoInicio, novoFim))
            return Error.Validation(NodeDates.FimAntesDoInicioMessage, "data_fim");
        if (input.DataInicio.HasValue) updates["data_inicio"] = NullIfEmpty(input.DataInicio.Value);
        if (input.DataFim.HasValue) updates["data_fim"] = NullIfEmpty(input.DataFim.Value);

        if (input.Status.HasValue)
        {
            if (!ContratoStatus.IsValid(input.Status.Value)) return Error.Validation(ContratoMessages.InvalidStatus);
            updates["status"] = input.Status.Value;
        }
        if (updates.Count == 0) return Result.Success();

        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && contrato.Version != expectedVersion)
            return ConcurrencyConflictException.ToError();

        var dataInicio = updates.TryGetValue("data_inicio", out var inicio) ? NodeDates.ParseForStorage((string?)inicio) : contrato.DataInicio;
        var dataFim = updates.TryGetValue("data_fim", out var fim) ? NodeDates.ParseForStorage((string?)fim) : contrato.DataFim;
        var statusAnterior = contrato.Status;
        var before = new AuditValues
        {
            ["projeto_id"] = contrato.ProjetoId,
            ["numero_contrato"] = contrato.NumeroContrato,
            ["tipo"] = contrato.Tipo,
            ["contrato_pai_id"] = contrato.ContratoPaiId,
            ["descricao"] = contrato.Descricao,
            ["data_inicio"] = Iso(contrato.DataInicio),
            ["data_fim"] = Iso(contrato.DataFim),
            ["status"] = contrato.Status,
        };
        Apply(contrato, updates, dataInicio, dataFim);
        var changes = FieldChanges.Compute(before, updates, ChangeTrackedFields,
            new FieldChangeOptions { DateFields = ["data_inicio", "data_fim"], UtcOffset = clock.UtcOffset });
        // Bloco B10 (ABI-14): a gravação e o evento contrato.alterado na mesma transação (falha no evento = nada fica).
        var vinculosEncerrados = 0;
        var ciclosConvertidos = new List<(int Id, int? ContratoAnterior)>();
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // ABI-13: o primeiro preenchimento do Contrato pai leva os ciclos que ainda apontam para o Aditivo ao Contrato de origem (a conversão roda de
            // novo para este Aditivo), na mesma transação.
            if (primeiroPreenchimento) ciclosConvertidos = await ConverterCiclosDoAditivoAsync(id, paiFinal!.Value, ct);
            // AJ-CTR-01: passou a Encerrado ou a Cancelado → os vínculos Ativos com o Contrato, na mesma gravação.
            vinculosEncerrados = contrato.Status != statusAnterior && contrato.Status is ContratoStatus.Encerrado or ContratoStatus.Cancelado
                ? await EncerrarVinculosAsync(id, contrato.Status == ContratoStatus.Encerrado, ct)
                : 0;
            await unitOfWork.SaveChangesAsync(ct);
            if (changes.Count > 0)
            {
                var payload = EventPayload.FromSnapshot(await snapshots.ContratoAsync(id, ct));
                payload["camposAlterados"] = FieldChanges.FieldNames(changes);
                payload["changes"] = FieldChanges.ToJson(changes);
                await domainEvents.AddAsync(new DomainEventRequest("contrato.alterado", "contrato", id)
                {
                    BusinessUnitId = BusinessUnitId,
                    ActorUserId = currentUser.Id,
                    Payload = payload,
                }, ct);
                await unitOfWork.SaveChangesAsync(ct);
            }
            return Result.Success();
        }, cancellationToken);
        if (vinculosEncerrados > 0) updates["vinculos_clientes_encerrados"] = vinculosEncerrados;

        await audit.SuccessAsync("edicao_contrato", "contratos", id, new AuditValues
        {
            ["numero_contrato"] = before["numero_contrato"],
            ["tipo"] = before["tipo"],
            ["status"] = before["status"],
            ["projeto_id"] = before["projeto_id"],
            ["contrato_pai_id"] = before["contrato_pai_id"],
        }, updates, cancellationToken);
        foreach (var (cicloId, contratoAnterior) in ciclosConvertidos)
            await audit.SuccessAsync("conversao_ciclo_aditivo", "base_instalada_ciclos", cicloId,
                new AuditValues { ["contrato_id"] = contratoAnterior, ["aditivo_id"] = null },
                new AuditValues { ["contrato_id"] = paiFinal, ["aditivo_id"] = id, ["origem"] = "contrato_pai_informado" }, cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// ABI-13: os ciclos que apontam para o Aditivo passam ao Contrato pai, com o Aditivo no campo novo (a versão soma 1; o evento <c>ciclo.alterado</c>
    /// com o estado operacional vai na transação, para o ciclo não excluído). Devolve os ciclos convertidos para a trilha.
    /// </summary>
    private async Task<List<(int Id, int? ContratoAnterior)>> ConverterCiclosDoAditivoAsync(int aditivoId, int contratoPaiId, CancellationToken ct)
    {
        var convertidos = new List<(int, int?)>();
        foreach (var ciclo in await repository.ListCiclosNoAditivoAsync(aditivoId, ct))
        {
            var anterior = ciclo.ContratoId;
            ciclo.ContratoId = contratoPaiId;
            ciclo.AditivoId = aditivoId;
            ciclo.Version += 1;
            ciclo.UpdatedAt = clock.Now;
            convertidos.Add((ciclo.Id, anterior));
            if (ciclo.DeletedAt is not null) continue;
            var mudancas = new List<FieldChange> { new("contrato_id", anterior, contratoPaiId), new("aditivo_id", null, aditivoId) };
            await cicloEventos.RegistrarAsync("ciclo.alterado", ciclo, Ciclos.CicloOperacao.Alteracao, data =>
            {
                data["camposAlterados"] = FieldChanges.FieldNames(mudancas);
                data["alteracoes"] = FieldChanges.FieldNames(mudancas);
                data["changes"] = FieldChanges.ToJson(mudancas);
                data["motivo"] = "Contrato pai do Aditivo informado (ABI-13)";
            }, ct);
        }
        return convertidos;
    }

    /// <summary>
    /// ABI-13: o Contrato pai escolhido — da empresa e não Cancelado (o Cancelado é excluído logicamente), do tipo Contrato, do Projeto do Aditivo e
    /// diferente do próprio registro.
    /// </summary>
    private async Task<Error?> ConferirContratoPaiAsync(int? paiId, int projetoId, int? proprioId, CancellationToken cancellationToken)
    {
        var pai = paiId is { } id && id != proprioId ? await repository.FindContratoPaiAsync(id, cancellationToken) : null;
        return pai is null || pai.Tipo != ContratoTipo.Contrato || pai.ProjetoId != projetoId || pai.Status == ContratoStatus.Cancelado
            ? Error.Validation(ContratoMessages.ContratoPaiInvalido, "contrato_pai_id")
            : null;
    }

    /// <summary>409 <c>CONTRATO_COM_LIGACOES</c> com a lista do que está ligado (um detalhe por ciclo, a quantidade de vínculos e um por Aditivo).</summary>
    private static Error LigacoesError(ContratoLigacoes ligacoes)
    {
        var detalhes = new List<ErrorDetail>();
        detalhes.AddRange(ligacoes.Ciclos.Select(c => ErrorDetail.Of(("code", "CICLO"), ("ciclo_codigo", c))));
        if (ligacoes.Vinculos > 0) detalhes.Add(ErrorDetail.Of(("code", "VINCULOS_CLIENTES"), ("quantidade", ligacoes.Vinculos)));
        detalhes.AddRange(ligacoes.Aditivos.Select(a => ErrorDetail.Of(("code", "ADITIVO"), ("numero_contrato", a))));
        return new Error(ErrorType.Conflict, ContratoMessages.TravaTipoContratoPai(ligacoes.Ciclos, ligacoes.Vinculos, ligacoes.Aditivos),
            ContratoMessages.ComLigacoesCode, detalhes);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var contrato = await repository.GetAsync(id, cancellationToken);
        if (contrato is null) return Error.NotFound(ContratoMessages.NotFound);
        if (await ForaDoContextoAsync(contrato.ProjetoId, cancellationToken) is { } negado) return negado;
        if (await repository.HasActiveCicloAsync(id, cancellationToken)) return Error.Conflict(ContratoMessages.HasActiveCycles);

        var previous = new AuditValues { ["numero_contrato"] = contrato.NumeroContrato, ["tipo"] = contrato.Tipo, ["status"] = contrato.Status };
        var now = clock.Now;
        var jaCancelado = contrato.Status == ContratoStatus.Cancelado;
        contrato.Cancelar(now);
        // AJ-CTR-01: o cancelamento encerra os vínculos Ativos com o Contrato na mesma gravação.
        var vinculosEncerrados = jaCancelado ? 0 : await EncerrarVinculosAsync(id, encerramento: false, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var novos = new AuditValues { ["status"] = ContratoStatus.Cancelado, ["deleted_at"] = NodeCompat.ToIsoUtc(now, clock.UtcOffset) };
        if (vinculosEncerrados > 0) novos["vinculos_clientes_encerrados"] = vinculosEncerrados;
        await audit.SuccessAsync("cancelamento_contrato", "contratos", id, previous, novos, cancellationToken);
        return Result.Success();
    }

    // ── Apoio ────────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Encerra os Vínculos de Cliente Ativos com o Contrato pela regra da AJ-PRJ-01 (<see cref="Domain.Clientes.VinculoCliente.EncerrarPorEfeito"/>),
    /// com a trilha e o evento de cada um gravados junto (o chamador grava). Devolve quantos foram encerrados.
    /// </summary>
    private async Task<int> EncerrarVinculosAsync(int contratoId, bool encerramento, CancellationToken cancellationToken)
    {
        var justificativa = encerramento ? ContratoMessages.JustificativaEncerramentoVinculo : ContratoMessages.JustificativaCancelamentoVinculo;
        var motivo = encerramento ? MotivoEncerramentoVinculos : MotivoCancelamentoVinculos;
        var hoje = clock.Now.Date;
        var encerrados = 0;
        foreach (var vinculo in await vinculosClientes.ListAtivosDoContratoAsync(contratoId, cancellationToken))
        {
            var antes = vinculo.Vigencia;
            if (!vinculo.EncerrarPorEfeito(hoje, justificativa)) continue;
            encerrados++;
            await trilhaVinculos.EncerramentoAsync(vinculo, antes, motivo, null, cancellationToken);
        }
        return encerrados;
    }

    /// <summary>
    /// validateProjeto do Node: da BU e não excluído, "Projeto aceita inclusão" (PRJ-03: só Ativo) e no contexto da sessão (AJ-CTR-02: o Projeto ativo
    /// ou, com "Todos os Projetos", a abrangência — 403 <c>projeto-fora-do-contexto</c>).
    /// </summary>
    private async Task<Error?> ValidateProjetoAsync(int? projetoId, CancellationToken cancellationToken, bool verificarInclusao = true)
    {
        var projeto = await repository.FindProjetoAsync(projetoId, cancellationToken);
        if (projeto is null) return Error.Validation(ContratoMessages.ProjetoNotFound, "projeto_id");
        // Verificação "Projeto aceita inclusão" (PRJ-03): só o Projeto Ativo aceita Contrato novo.
        if (verificarInclusao && ProjetoInclusao.Recusa(projeto.CodigoProjeto, projeto.Status, ProjetoInclusaoTipo.Contrato) is { } recusa)
            return Error.Validation(recusa, "projeto_id");
        return await ForaDoContextoAsync(projeto.Id, cancellationToken);
    }

    /// <summary>Verificação "Projeto no contexto" (CTX-03, modo Projeto ativo): nulo = no contexto; senão o 403 com a negação na trilha.</summary>
    private Task<Error?> ForaDoContextoAsync(int projetoId, CancellationToken cancellationToken) =>
        projetoContexto.VerificarAsync(projetoId, ProjetoContextoModo.ProjetoAtivo, "contratos", cancellationToken: cancellationToken);

    private static void Apply(Contrato contrato, IReadOnlyDictionary<string, object?> updates, DateTime? dataInicio, DateTime? dataFim)
    {
        foreach (var (field, value) in updates)
        {
            switch (field)
            {
                case "projeto_id": contrato.ProjetoId = (int)value!; break;
                case "numero_contrato": contrato.NumeroContrato = (string)value!; break;
                case "tipo": contrato.Tipo = (string)value!; break;
                case "contrato_pai_id": contrato.ContratoPaiId = (int?)value; break;
                case "descricao": contrato.Descricao = (string?)value; break;
                case "data_inicio": contrato.DataInicio = dataInicio; break;
                case "data_fim": contrato.DataFim = dataFim; break;
                case "status": contrato.Status = (string)value!; break;
            }
        }
    }

    private string? Iso(DateTime? value) => value is { } date ? NodeCompat.ToIsoUtc(date, clock.UtcOffset) : null;

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
