using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;
using Techub.Core.Application.Security;
using Techub.Core.Domain.ValueObjects;

namespace Techub.BaseInstalada.Application.Integracoes;

/// <summary>Recusa de regra durante o processamento de um item (o <c>buildAppError</c> do Node): a mensagem vai para o resultado do item.</summary>
public sealed class IntegracaoItemException(string message) : Exception(message);

/// <summary>Resultado do processamento: o <c>data</c> da resposta e a situação final (que decide o status HTTP).</summary>
public sealed record EscopoProcessResult(JsonObject Data, string Status);

/// <summary>
/// Recebimento do escopo contratado (IntegracaoEscopoService do Node): idempotência (chave ou sistema de origem + id externo de uma importação
/// PROCESSADO/IGNORADO_POR_IDEMPOTENCIA), registro da importação, um item por vez numa transação — cliente, projeto, vínculo, contrato, localidade,
/// fabricante, tecnologia, tipo e modelo localizados ou criados, item do escopo, ativos planejados e ciclos PENDENTES (ou o excedente cancelado
/// no reenvio) —, acesso por projeto do solicitante restrito, situação final, eventos e o registro em <c>integration_logs</c>; e o reparo de uma
/// importação (ativos/ciclos faltantes e acesso). Trilha e eventos nos mesmos pontos do Node. Desde o Node de 30/11 (item 81 da seção 6), a trilha e
/// os eventos de cada item vão pela transação do item (<see cref="ItemTrail"/>: o <c>AuditService.logWith(trx)</c> e o <c>recordEvent(params, trx)</c>) —
/// desfeito o item, não sobra trilha nem evento de registro que não existe; a trilha e os eventos da importação em si continuam fora.
/// Diferença intencional (ADR-019): o código do ciclo vem da SEQUENCE (<see cref="ICicloCodigoGenerator"/>), não do <c>INT-TMP-&lt;uuid&gt;</c>
/// trocado por <c>BI-&lt;ano&gt;-&lt;id&gt;</c>.
/// <para>
/// AJ-API-01 (bloco B08): cada item identifica a loja (Cliente) pelo Código de Terceiros (obrigatório, completado com zeros, formato da CLI-01) no
/// objeto <c>loja</c> — o formato antigo, com <c>localidade</c>, é recusado. A loja existente (de qualquer situação) é usada sem alteração (CNPJ ou
/// endereço diferentes geram aviso de divergência; a Inativa é erro); a ausente é criada pelas regras da CLI-01 (Razão Social e CNPJ do item ou, sem
/// eles, os do cliente do cabeçalho — que não é criado nem atualizado) só com <c>clientes</c> – incluir. Sem Vínculo de Cliente vigente com o Projeto
/// (na data da importação), o vínculo sem Contrato é criado com a vigência do Projeto (sem Data de Início, a data da importação), só com
/// <c>vinculos_clientes</c> – incluir, recusado se cruzar outro vínculo da loja com o mesmo Projeto e Contrato (inclusive Encerrado). O Projeto precisa
/// estar Ativo. Os ciclos apontam para a loja. Sem a permissão da ação ou com a trava, o item fica com erro e os outros seguem.
/// </para>
/// </summary>
public sealed class IntegracaoEscopoService(
    IIntegracaoRepository repository,
    IUnitOfWork unitOfWork,
    AuditService audit,
    DirectAuditLog directAudit,
    DomainEventService domainEvents,
    IntegracaoQueryService consultas,
    IEntitySnapshotService snapshots,
    ICicloCodigoGenerator codigos,
    ICurrentUser currentUser,
    ICurrentBusinessUnit currentBusinessUnit,
    IRequestContext request,
    IClock clock,
    ILogger<IntegracaoEscopoService> logger,
    ICurrentOperationalScope currentScope,
    IVinculoClienteRepository vinculos,
    VinculoClienteTrilha trilhaVinculos,
    ProjetoContextoGuard projetoContexto,
    CicloEventos cicloEventos)
{
    private const string Origem = Integracao.FlowType;

    private int BusinessUnitId => currentBusinessUnit.Id ?? throw new InvalidOperationException("Business Unit ativa não validada.");

    private int ActorId => currentUser.Id ?? throw new InvalidOperationException("Usuário não autenticado.");

    // ── Projeto do contexto (AJ-API-02) ────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// AJ-API-02 (bloco B09): o Projeto da importação precisa estar no contexto da sessão (CTX-03, modo Projeto ativo), conferido antes de qualquer
    /// gravação (nem a importação, nem a idempotência, nem o registro em <c>integration_logs</c>): o Projeto existente fora do contexto e, com Projeto ativo,
    /// o Projeto que a importação criaria (não é o Projeto ativo) = 403 <c>projeto-fora-do-contexto</c>, com a negação na trilha. Com "Todos os Projetos",
    /// o Projeto novo continua criado pela importação (e liberado ao solicitante com "Projetos selecionados", como antes). A importação roda na empresa e
    /// no Projeto do acionamento: a empresa já fica fixada na autorização (CTX-06) e o Projeto é o conferido aqui.
    /// </summary>
    public async Task<Error?> VerificarProjetoNoContextoAsync(EscopoPayload payload, CancellationToken cancellationToken = default)
    {
        if (payload.Projeto.CodigoProjeto.Value is not { Length: > 0 } codigo) return null;
        var projeto = await repository.FindProjetoByCodigoAsync(codigo, cancellationToken);
        if (projeto is not null)
            return await projetoContexto.VerificarAsync(projeto.Id, ProjetoContextoModo.ProjetoAtivo, "integration_imports", cancellationToken: cancellationToken);
        return currentScope.ProjetoAtivo() is not null
            ? await projetoContexto.NegarAsync(null, ProjetoContextoModo.ProjetoAtivo, "integration_imports", cancellationToken: cancellationToken)
            : null;
    }

    // ── Recebimento ─────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <c>processarEscopoContratado</c>. Exceção inesperada propaga (o controller grava o log de erro e responde o 500 da rota); a falha de um item
    /// fica no resultado do item.
    /// </summary>
    public async Task<EscopoProcessResult> ProcessarAsync(EscopoPayload payload, ProcessHeaders headers, CancellationToken cancellationToken = default)
    {
        var startedAt = clock.Now;
        var bu = BusinessUnitId;
        var actor = ActorId;
        var externalId = payload.ExternalId.Value;

        // 1. Idempotência: só uma importação PROCESSADO (ou já ignorada) bloqueia o reenvio.
        var prior = await FindPriorImportAsync(payload, headers.IdempotencyKey, cancellationToken);
        if (prior is not null)
        {
            var priorResult = ParseStoredResult(prior.ResultJson) is { } parsed
                ? await RestoreReplayIdentifiersAsync(prior, parsed, cancellationToken)
                : new JsonObject
                {
                    ["importId"] = prior.Id, ["flowType"] = Integracao.FlowType, ["sourceSystem"] = payload.SourceSystem, ["externalId"] = externalId,
                    ["status"] = Integracao.Ignorado, ["totalItems"] = 0, ["processedItems"] = 0, ["failedItems"] = 0, ["items"] = new JsonArray(),
                };
            priorResult["status"] = Integracao.Ignorado;
            return new EscopoProcessResult(priorResult, Integracao.Ignorado);
        }

        // 2. Registro da importação.
        var import = new IntegrationImport
        {
            BusinessUnitId = bu,
            FlowType = Integracao.FlowType,
            SourceSystem = payload.SourceSystem,
            ExternalId = externalId,
            CorrelationId = headers.CorrelationId,
            IdempotencyKey = headers.IdempotencyKey,
            Status = Integracao.Processando,
            Description = payload.Description.Value,
            TotalItems = payload.Itens.Count,
            ProcessedItems = 0,
            FailedItems = 0,
            RequestedBy = actor,
            ReceivedAt = startedAt,
            RawPayloadJson = SensitiveDataMasker.MaskToJson(payload.Raw),
        };
        repository.AddImport(import);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var importId = import.Id;

        // 3. Evento de recebimento.
        await domainEvents.RecordAsync(new DomainEventRequest("integracao.escopo_contratado_recebido", "integration_import", importId)
        {
            BusinessUnitId = bu, ActorUserId = actor, ActorType = "USER", Source = "API", CorrelationId = headers.CorrelationId,
            Payload = new JsonObject
            {
                ["importId"] = importId, ["flowType"] = Integracao.FlowType, ["sourceSystem"] = payload.SourceSystem, ["externalId"] = externalId,
                ["totalItems"] = payload.Itens.Count,
            },
        }, cancellationToken);

        // 4. Itens, um por vez.
        var itemResults = new List<JsonObject>();
        var validados = new List<int?>();
        int processed = 0, failed = 0;
        foreach (var item in payload.Itens)
        {
            try
            {
                var (result, projetoId) = await ProcessItemAsync(importId, payload, item, headers.IdempotencyKey, cancellationToken);
                itemResults.Add(result);
                if (result["status"]!.GetValue<string>() == Integracao.Validado)
                {
                    processed++;
                    validados.Add(projetoId);
                }
                else
                {
                    failed++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A transação do item foi desfeita: as entidades dela não podem ir na próxima gravação.
                repository.DiscardChanges();
                if (ex is not IntegracaoItemException) logger.LogError(ex, "Falha ao processar um item do escopo contratado (importação {ImportId}).", importId);
                itemResults.Add(new JsonObject
                {
                    ["externalItemId"] = item.ExternalItemId.Value,
                    ["status"] = Integracao.Erro,
                    ["action"] = "REJECTED",
                    // Bloco B10 (ABI-14): o evento do item não registrado desfaz o item com a mensagem da operação não registrada.
                    ["errors"] = new JsonArray(ex is IntegracaoItemException or OperationNotRecordedException ? ex.Message : IntegracaoMessages.ItemErroInesperado),
                });
                failed++;
            }
        }

        // 4.5. Acesso por projeto do solicitante com acesso restrito.
        var newProjectIds = validados.OfType<int>().Distinct().ToList();
        if (newProjectIds.Count > 0)
            await GrantProjectAccessAsync(actor, bu, newProjectIds, "grant_project_access_integracao", cancellationToken);

        // 5. Situação final.
        var finalStatus = failed == 0 ? Integracao.Processado : processed == 0 ? Integracao.Erro : Integracao.ProcessadoComErros;
        var finalResult = new JsonObject
        {
            ["importId"] = importId,
            ["flowType"] = Integracao.FlowType,
            ["sourceSystem"] = payload.SourceSystem,
            ["externalId"] = externalId,
            ["status"] = finalStatus,
            ["totalItems"] = payload.Itens.Count,
            ["processedItems"] = processed,
            ["failedItems"] = failed,
            ["items"] = new JsonArray(itemResults.Select(r => (JsonNode)r).ToArray()),
        };
        var stored = await repository.FindImportAsync(importId, cancellationToken)
                     ?? throw new InvalidOperationException($"Importação {importId} não encontrada para finalizar.");
        stored.Status = finalStatus;
        stored.ProcessedItems = processed;
        stored.FailedItems = failed;
        stored.ProcessedAt = clock.Now;
        stored.ResultJson = IntegracaoStoredResult.Build(finalResult).ToJsonString(SensitiveDataMasker.RawJsonOptions);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // 6. Evento de processamento (ERRO também sai como "processado_com_erros", como no Node).
        await domainEvents.RecordAsync(new DomainEventRequest(
            finalStatus == Integracao.Processado ? "integracao.escopo_contratado_processado" : "integracao.escopo_contratado_processado_com_erros",
            "integration_import", importId)
        {
            BusinessUnitId = bu, ActorUserId = actor, ActorType = "USER", Source = "API", CorrelationId = headers.CorrelationId,
            Payload = new JsonObject
            {
                ["importId"] = importId, ["flowType"] = Integracao.FlowType, ["sourceSystem"] = payload.SourceSystem, ["externalId"] = externalId,
                ["totalItems"] = payload.Itens.Count, ["processedItems"] = processed, ["failedItems"] = failed,
            },
        }, cancellationToken);

        // 7. Registro em integration_logs com o mesmo status da resposta (Node de 30/11; antes 200 mesmo respondendo 201/207/422).
        await WriteLogAsync(payload.SourceSystem, headers, Integracao.HttpStatusFor(finalStatus), finalStatus, RequestSummary(payload),
            $"processados={processed} falhas={failed}", null, startedAt, cancellationToken);
        return new EscopoProcessResult(finalResult, finalStatus);
    }

    /// <summary>
    /// Falha inesperada no processamento (o <c>catch</c> do controller do Node): descarta o que ficou pendente e grava o erro em
    /// <c>integration_logs</c> (status ERRO, http 500, a mensagem da exceção mascarada).
    /// </summary>
    public async Task RegisterFailureAsync(EscopoPayload payload, ProcessHeaders headers, Exception exception, DateTime startedAt,
        CancellationToken cancellationToken = default)
    {
        repository.DiscardChanges();
        await WriteLogAsync(payload.SourceSystem, headers, 500, Integracao.Erro, RequestSummary(payload), null, exception.Message, startedAt,
            cancellationToken);
    }

    /// <summary><c>itens=N externalId=X</c> (o <c>requestSummary</c> do Node).</summary>
    public static string RequestSummary(EscopoPayload payload) => $"itens={payload.Itens.Count} externalId={payload.ExternalId.Value ?? "-"}";

    /// <summary>
    /// <c>writeLog</c>: uma linha em <c>integration_logs</c> com o request id da requisição, os resumos e o erro mascarados (o <c>sanitizePayload</c>
    /// de um texto) e a duração; falha ao gravar é ignorada (o <c>.catch(() =&gt; {})</c> do Node).
    /// </summary>
    public async Task WriteLogAsync(string? sourceSystem, ProcessHeaders headers, int? httpStatus, string? status, string? requestSummary,
        string? responseSummary, string? errorMessage, DateTime startedAt, CancellationToken cancellationToken = default)
    {
        try
        {
            var finishedAt = clock.Now;
            repository.AddLog(new IntegrationLog
            {
                BusinessUnitId = currentBusinessUnit.Id,
                FlowType = Integracao.FlowType,
                SourceSystem = sourceSystem,
                Endpoint = Integracao.Endpoint,
                Method = "POST",
                RequestId = request.RequestId,
                CorrelationId = headers.CorrelationId,
                IdempotencyKey = headers.IdempotencyKey,
                HttpStatus = httpStatus,
                Status = status ?? "OK",
                RequestSummary = Mask(requestSummary),
                ResponseSummary = Mask(responseSummary),
                ErrorMessage = Mask(errorMessage),
                StartedAt = startedAt,
                FinishedAt = finishedAt,
                DurationMs = (int)Math.Round((finishedAt - startedAt).TotalMilliseconds),
            });
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            repository.DiscardChanges();
            logger.LogWarning(ex, "Falha ao gravar o registro da integração.");
        }
    }

    private static string? Mask(string? text) =>
        string.IsNullOrEmpty(text) ? null : SensitiveDataMasker.Mask(text) is JsonValue value && value.TryGetValue<string>(out var masked) ? masked : text;

    /// <summary><c>parseStoredResult</c>: o <c>result_json</c> gravado como objeto, ou nulo (vazio, inválido ou que não é objeto).</summary>
    private static JsonObject? ParseStoredResult(string? resultJson)
    {
        if (string.IsNullOrEmpty(resultJson)) return null;
        try
        {
            return JsonNode.Parse(resultJson) as JsonObject;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// <c>restoreReplayIdentifiers</c> (Node de 30/11): o reenvio idempotente responde os identificadores da primeira resposta — das colunas
    /// <c>source_system</c>/<c>external_id</c> da importação e, só se algum id de item ficou mascarado (importação gravada antes da correção), dos
    /// <c>external_item_id</c> dos itens.
    /// </summary>
    private async Task<JsonObject> RestoreReplayIdentifiersAsync(IntegrationImport prior, JsonObject stored, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> itemIds = IntegracaoStoredResult.NeedsItemIds(stored)
            ? await repository.ListImportExternalItemIdsAsync(prior.Id, cancellationToken)
            : [];
        return IntegracaoStoredResult.Restore(stored, prior.SourceSystem, prior.ExternalId, itemIds);
    }

    private async Task<IntegrationImport?> FindPriorImportAsync(EscopoPayload payload, string? idempotencyKey, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(idempotencyKey) && await repository.FindBlockingImportByKeyAsync(idempotencyKey, cancellationToken) is { } byKey)
            return byKey;
        if (payload.ExternalId.Truthy && payload.SourceSystem.Length > 0)
            return await repository.FindBlockingImportByExternalAsync(payload.SourceSystem, payload.ExternalId.Value!, cancellationToken);
        return null;
    }

    // ── Um item ─────────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task<(JsonObject Result, int? ProjetoId)> ProcessItemAsync(int importId, EscopoPayload payload, EscopoItemInput item,
        string? idempotencyKey, CancellationToken cancellationToken)
    {
        var bu = BusinessUnitId;
        var errors = ValidateItem(payload, item);
        if (errors.Count > 0)
        {
            await InsertRejectedItemAsync(importId, item, string.Join("; ", errors), cancellationToken);
            var rejected = new JsonObject { ["importId"] = importId };
            if (item.ExternalItemId.Present) rejected["externalItemId"] = item.ExternalItemId.Value;
            rejected["errors"] = new JsonArray(errors.Select(e => (JsonNode)JsonValue.Create(e)).ToArray());
            await domainEvents.RecordAsync(new DomainEventRequest("integracao.escopo_contratado_item_rejeitado", "escopo_item", importId)
            {
                BusinessUnitId = bu, ActorUserId = ActorId, Source = "API", Payload = rejected,
            }, cancellationToken);
            return (new JsonObject
            {
                ["externalItemId"] = item.ExternalItemId.Value,
                ["status"] = Integracao.Erro,
                ["action"] = "REJECTED",
                ["errors"] = new JsonArray(errors.Select(e => (JsonNode)JsonValue.Create(e)).ToArray()),
            }, null);
        }

        var trail = new ItemTrail();
        var outcome = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var projeto = await UpsertProjetoAsync(trail, payload.Projeto, ct);
            var projetoId = projeto.Id;
            // AJ-API-01: o Projeto precisa estar Ativo (as travas da tela).
            if (ProjetoInclusao.Recusa(projeto.CodigoProjeto, projeto.Status, ProjetoInclusaoTipo.Ciclo) is { } projetoRecusado)
                throw new IntegracaoItemException(projetoRecusado);

            var contratoDoItem = payload.Contrato is { NumeroContrato.Truthy: true } contrato ? await UpsertContratoAsync(trail, contrato, projeto, ct) : null;
            int? contratoId = contratoDoItem?.Id;
            // Bloco B11 (ABI-13): o ciclo fica no Contrato de origem — o Aditivo do escopo vai no campo Aditivo do ciclo, e o vínculo é do Contrato pai.
            // O Aditivo sem Contrato pai deixa o item com erro (o Contrato pai é obrigatório para a integração com o OE).
            int? contratoDoCiclo = contratoId;
            int? aditivoDoCiclo = null;
            if (contratoDoItem is { Tipo: ContratoTipo.Aditivo } aditivoDoEscopo)
            {
                if (aditivoDoEscopo.ContratoPaiId is not { } contratoPai)
                    throw new IntegracaoItemException($"Aditivo {aditivoDoEscopo.NumeroContrato}: {Ciclos.CicloConferenciaOe.AvisoContratoPai}.");
                contratoDoCiclo = contratoPai;
                aditivoDoCiclo = aditivoDoEscopo.Id;
            }
            var (loja, lojaCriada, avisos) = await ResolverLojaAsync(trail, payload.Cliente, item.Loja!, ct);
            var clienteId = loja.Id;
            var vinculoCriado = await GarantirVinculoAsync(trail, loja, projeto, contratoDoCiclo, ct);
            var fabricanteId = await UpsertCadastroAsync<Fabricante>(trail, item.Fabricante!, "criacao_fabricante_integracao", "fabricantes",
                updateCodigo: true, ct);
            int? tecnologiaId = item.Tecnologia is { Nome.Truthy: true } tecnologia
                ? await UpsertCadastroAsync<Tecnologia>(trail, tecnologia, "criacao_tecnologia_integracao", "tecnologias", updateCodigo: false, ct)
                : null;
            var tipoAtivoId = await UpsertCadastroAsync<TipoAtivo>(trail, item.TipoAtivo!, "criacao_tipo_ativo_integracao", "tipos_ativo",
                updateCodigo: false, ct);
            var modeloAtivoId = await UpsertModeloAsync(trail, item.Modelo!, fabricanteId, tipoAtivoId, tecnologiaId, ct);

            // Item já gravado (findExistingItem do Node de 30/11): repetido nesta importação, ou VALIDADO de importação anterior do mesmo lote
            // (reenvio de PROCESSADO_COM_ERROS: atualiza — passando para a importação atual — e cria só a diferença; itens com ERRO são reprocessados).
            var existingItem = item.ExternalItemId.Truthy
                ? await FindExistingItemAsync(importId, payload, idempotencyKey, item.ExternalItemId.Value!, ct)
                : null;
            var quantidade = item.Quantidade!.Value;
            int itemDbId;
            var action = "CREATED";
            if (existingItem is not null)
            {
                // Item de importação anterior do mesmo lote passa para a importação atual (item 107, Node de 30/11): os ativos/ciclos que faltavam
                // vão para ela, e o diagnóstico, o reparo, as contagens e o escopo por projeto da importação nova precisam enxergar o item.
                existingItem.IntegrationImportId = importId;
                existingItem.QuantidadeContratada = quantidade;
                existingItem.QuantidadePendente = quantidade - existingItem.QuantidadeImplantada;
                existingItem.Observacao = item.Observacao.Value ?? existingItem.Observacao;
                existingItem.Status = Integracao.Validado;
                existingItem.ErrorMessage = null;
                await unitOfWork.SaveChangesAsync(ct);
                itemDbId = existingItem.Id;
                action = "UPDATED";
            }
            else
            {
                var novo = new EscopoContratadoItem
                {
                    BusinessUnitId = bu,
                    IntegrationImportId = importId,
                    ExternalItemId = item.ExternalItemId.Value,
                    ClienteId = clienteId,
                    ProjetoId = projetoId,
                    ContratoId = contratoId,
                    FabricanteId = fabricanteId,
                    TecnologiaId = tecnologiaId,
                    TipoAtivoId = tipoAtivoId,
                    ModeloAtivoId = modeloAtivoId,
                    PartNumber = item.Modelo!.PartNumber.Value,
                    CodigoTerceirosModelo = item.Modelo.CodigoTerceiros.Value,
                    QuantidadeContratada = quantidade,
                    QuantidadeImplantada = 0,
                    QuantidadePendente = quantidade,
                    Status = Integracao.Validado,
                    Observacao = item.Observacao.Value,
                    ErrorMessage = null,
                };
                repository.AddItem(novo);
                await unitOfWork.SaveChangesAsync(ct);
                itemDbId = novo.Id;
            }

            var (ativosCreated, ciclosCreated) = await MaterializeAsync(trail, itemDbId, item, quantidade, modeloAtivoId, fabricanteId, tipoAtivoId,
                tecnologiaId, clienteId, loja.CodigoTerceiros, projetoId, contratoDoCiclo, aditivoDoCiclo, importId, ct);

            var eventPayload = new JsonObject { ["importId"] = importId, ["itemId"] = itemDbId };
            if (item.ExternalItemId.Present) eventPayload["externalItemId"] = item.ExternalItemId.Value;
            eventPayload["clienteId"] = clienteId;
            eventPayload["projetoId"] = projetoId;
            eventPayload["modeloAtivoId"] = modeloAtivoId;
            eventPayload["quantidade"] = quantidade;
            eventPayload["ativosCreated"] = ativosCreated;
            eventPayload["ciclosCreated"] = ciclosCreated;
            await EventAsync(trail, new DomainEventRequest(
                action == "CREATED" ? "integracao.escopo_contratado_item_criado" : "integracao.escopo_contratado_item_atualizado", "escopo_item", itemDbId)
            {
                BusinessUnitId = bu, ActorUserId = ActorId, Source = "API", Payload = eventPayload,
            }, ct);
            if (ciclosCreated > 0)
                await EventAsync(trail, new DomainEventRequest("integracao.escopo_contratado_ciclos_pendentes_criados", "escopo_item", itemDbId)
                {
                    BusinessUnitId = bu, ActorUserId = ActorId, Source = "API",
                    Payload = new JsonObject
                    {
                        ["importId"] = importId, ["itemId"] = itemDbId, ["clienteId"] = clienteId, ["projetoId"] = projetoId,
                        ["modeloAtivoId"] = modeloAtivoId, ["ciclosCreated"] = ciclosCreated, ["ativosCreated"] = ativosCreated,
                    },
                }, ct);

            var result = new JsonObject
            {
                ["externalItemId"] = item.ExternalItemId.Value,
                ["status"] = Integracao.Validado,
                ["action"] = action,
                ["clienteId"] = clienteId,
                ["projetoId"] = projetoId,
                ["contratoId"] = contratoId,
                ["lojaId"] = clienteId,
                ["lojaCodigoTerceiros"] = loja.CodigoTerceiros,
                ["lojaCriada"] = lojaCriada,
                ["vinculoCriado"] = vinculoCriado,
                ["avisos"] = new JsonArray(avisos.Select(a => (JsonNode)JsonValue.Create(a)).ToArray()),
                ["modeloAtivoId"] = modeloAtivoId,
                ["quantidadeContratada"] = quantidade,
                ["quantidadeImplantada"] = 0,
                ["quantidadePendente"] = quantidade,
                ["ativosCreated"] = ativosCreated,
                ["ciclosCreated"] = ciclosCreated,
            };
            await FlushTrailAsync(trail, ct);
            return Result.Success((result, (int?)projetoId));
        }, cancellationToken);
        return outcome.Value;
    }

    /// <summary>
    /// <c>findExistingItem</c> do Node (30/11): primeiro na própria importação (id repetido no lote); depois, item VALIDADO de importação anterior do
    /// mesmo lote — mesmo sistema de origem + id externo do lote, ou mesma chave de idempotência. Sem nenhum dos dois, só a importação atual.
    /// </summary>
    private async Task<EscopoContratadoItem?> FindExistingItemAsync(int importId, EscopoPayload payload, string? idempotencyKey, string externalItemId,
        CancellationToken ct)
    {
        if (await repository.FindItemAsync(importId, externalItemId, ct) is { } sameImport) return sameImport;
        var byExternal = payload.SourceSystem.Length > 0 && payload.ExternalId.Truthy;
        if (!byExternal && string.IsNullOrEmpty(idempotencyKey)) return null;
        return await repository.FindPriorBatchItemAsync(importId, externalItemId, byExternal ? payload.SourceSystem : null,
            byExternal ? payload.ExternalId.Value : null, idempotencyKey, ct);
    }

    // ── Trilha e eventos pela transação do item ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Trilha e eventos de um item (ou de um item do reparo), acumulados durante a transação e gravados no fim dela, antes do commit
    /// (<see cref="FlushTrailAsync"/>): o efeito do <c>logWith(trx)</c>/<c>recordEvent(params, trx)</c> do Node — desfeita a transação, nada fica.
    /// </summary>
    private sealed class ItemTrail
    {
        public List<AuditLog> Audits { get; } = [];
        public List<DomainEvent> Events { get; } = [];
    }

    /// <summary>Linha da trilha do item (a do <c>AuditService.buildRow</c>: máscara, BU, ids da requisição), gravada com a transação.</summary>
    private void Audit(ItemTrail trail, string action, string entity, int? recordId, AuditValues? oldValues = null, AuditValues? newValues = null) =>
        trail.Audits.Add(directAudit.Create(action, entity, recordId, 0, oldValues, newValues));

    /// <summary>
    /// Evento do item montado agora (retratos e nomes lidos dentro da transação) e gravado com ela. Bloco B10 (ABI-14): evento que não monta (modo estrito,
    /// falha) = <see cref="OperationNotRecordedException"/> — o item é desfeito, como a operação da tela.
    /// </summary>
    private async Task EventAsync(ItemTrail trail, DomainEventRequest request, CancellationToken ct) =>
        trail.Events.Add(await domainEvents.BuildAsync(request, ct)
                         ?? throw new OperationNotRecordedException(DomainEventMessages.OperacaoNaoRegistrada));

    /// <summary>
    /// Grava a trilha (falha = exceção: desfaz o item, como o <c>logWith</c> que repassa o erro) e depois os eventos — desde o bloco B10 (ABI-14) também
    /// sem melhor esforço: falha na gravação do evento desfaz o item (nenhum erro é ignorado).
    /// </summary>
    private async Task FlushTrailAsync(ItemTrail trail, CancellationToken ct)
    {
        if (trail.Audits.Count > 0)
        {
            foreach (var row in trail.Audits) repository.Add(row);
            await unitOfWork.SaveChangesAsync(ct);
        }
        if (trail.Events.Count == 0) return;
        foreach (var domainEvent in trail.Events) repository.Add(domainEvent);
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or ConcurrencyConflictException or UniqueConstraintViolationException))
        {
            logger.LogError(ex, "Falha ao gravar os eventos de domínio do item da integração.");
            throw new OperationNotRecordedException(DomainEventMessages.OperacaoNaoRegistrada, ex);
        }
    }

    /// <summary>
    /// Validação básica do item (a ordem do <c>processItem</c> do Node). AJ-API-01: o formato antigo (com <c>localidade</c>) é recusado; a loja é
    /// obrigatória, com o Código de Terceiros no formato da CLI-01 (completado com zeros); o cliente do cabeçalho não é mais exigido (só completa a loja).
    /// </summary>
    public static IReadOnlyList<string> ValidateItem(EscopoPayload payload, EscopoItemInput item)
    {
        var errors = new List<string>();
        if (item.Quantidade is not > 0) errors.Add("Quantidade deve ser maior que zero.");
        if (item.FormatoAntigo) errors.Add(IntegracaoMessages.FormatoAntigo);
        else if (item.Loja is null) errors.Add(IntegracaoMessages.LojaObrigatoria);
        else if (!item.Loja.CodigoTerceiros.Truthy || string.IsNullOrWhiteSpace(item.Loja.CodigoTerceiros.Value))
            errors.Add(IntegracaoMessages.LojaCodigoObrigatorio);
        else if (Cliente.CompletarCodigoTerceiros(item.Loja.CodigoTerceiros.Value) is null) errors.Add(IntegracaoMessages.LojaCodigoFormato);
        if (item.Fabricante?.Nome.Truthy != true) errors.Add("Fabricante.nome é obrigatório.");
        if (item.TipoAtivo?.Nome.Truthy != true) errors.Add("TipoAtivo.nome é obrigatório.");
        if (item.Modelo?.Nome.Truthy != true) errors.Add("Modelo.nome é obrigatório.");
        if (!payload.Projeto.CodigoProjeto.Truthy) errors.Add("Projeto.codigoProjeto é obrigatório.");
        if (!payload.Projeto.NomeProjeto.Truthy) errors.Add("Projeto.nomeProjeto é obrigatório.");
        return errors;
    }

    /// <summary><c>insertItemRecord</c> do item recusado (fora da transação; falha ignorada, como o <c>.catch(() =&gt; {})</c> do Node).</summary>
    private async Task InsertRejectedItemAsync(int importId, EscopoItemInput item, string errorMessage, CancellationToken cancellationToken)
    {
        var quantidade = item.Quantidade is > 0 and var q ? q : 0;
        try
        {
            repository.AddItem(new EscopoContratadoItem
            {
                BusinessUnitId = BusinessUnitId,
                IntegrationImportId = importId,
                ExternalItemId = item.ExternalItemId.Value,
                QuantidadeContratada = quantidade,
                QuantidadeImplantada = 0,
                QuantidadePendente = quantidade,
                Status = Integracao.Erro,
                Observacao = item.Observacao.Value,
                ErrorMessage = errorMessage,
            });
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            repository.DiscardChanges();
            logger.LogWarning(ex, "Falha ao gravar o item recusado da importação {ImportId}.", importId);
        }
    }

    // ── Localizar ou criar os cadastros ────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// A loja do item (AJ-API-01) pelo Código de Terceiros completado (também a forma antiga sem os zeros), na empresa, em qualquer situação:
    /// existente = sem alteração (Inativa = erro; CNPJ ou endereço diferentes = aviso de divergência); ausente = criada pelas regras da CLI-01, só com
    /// <c>clientes</c> – incluir, com a Razão Social e o CNPJ do item ou, sem eles, os do cliente do cabeçalho (que não é criado nem atualizado).
    /// </summary>
    private async Task<(Cliente Loja, bool Criada, IReadOnlyList<string> Avisos)> ResolverLojaAsync(ItemTrail trail, EscopoClienteInput cabecalho,
        EscopoLojaInput data, CancellationToken ct)
    {
        var codigo = Cliente.CompletarCodigoTerceiros(data.CodigoTerceiros.Value)!;
        var existente = await repository.FindLojaPorCodigoAsync(Cliente.FormasDoCodigo(codigo), ct);
        if (existente is not null)
        {
            if (existente.Status != ClienteStatus.Ativo)
                throw new IntegracaoItemException(IntegracaoMessages.Formatar(IntegracaoMessages.LojaInativa, existente.CodigoTerceiros ?? codigo));
            var avisos = new List<string>();
            if (data.Cnpj.Truthy && Cnpj.Normalize(data.Cnpj.Value) is { Length: > 0 } cnpjItem
                && !string.Equals(cnpjItem, Cnpj.Normalize(existente.Cnpj), StringComparison.Ordinal))
                avisos.Add(IntegracaoMessages.Formatar(IntegracaoMessages.DivergenciaCnpj, cnpjItem, existente.CodigoTerceiros ?? codigo,
                    Cnpj.Normalize(existente.Cnpj)));
            if (data.Endereco.Truthy || data.Numero.Truthy || data.Complemento.Truthy || data.Cep.Truthy)
            {
                var chaveItem = Cliente.ChaveEndereco(data.Endereco.Value, data.Numero.Value, data.Complemento.Value, data.Cep.Value);
                var chaveLoja = Cliente.ChaveEndereco(existente.Endereco, existente.Numero, existente.Complemento, existente.Cep);
                if (chaveItem != chaveLoja)
                    avisos.Add(IntegracaoMessages.Formatar(IntegracaoMessages.DivergenciaEndereco, existente.CodigoTerceiros ?? codigo));
            }
            return (existente, false, avisos);
        }

        if (!currentScope.Pode("clientes", PermissionAction.Create))
            throw new IntegracaoItemException(IntegracaoMessages.Formatar(IntegracaoMessages.LojaSemPermissao, codigo));
        var input = new CreateClienteInput
        {
            RazaoSocial = data.RazaoSocial.Truthy ? data.RazaoSocial.Value : cabecalho.RazaoSocial.Value,
            NomeFantasia = data.NomeFantasia.Value,
            Cnpj = data.Cnpj.Truthy ? data.Cnpj.Value : cabecalho.Cnpj.Value,
            Endereco = data.Endereco.Value,
            Numero = data.Numero.Value,
            Complemento = data.Complemento.Value,
            Bairro = data.Bairro.Value,
            Cidade = data.Cidade.Value,
            Uf = data.Uf.Value,
            Cep = data.Cep.Value,
            CodigoTerceiros = codigo,
            Tipo = data.Tipo.Value,
            ResponsavelNome = data.ResponsavelNome.Value,
            ResponsavelEmail = data.ResponsavelEmail.Value,
            ResponsavelTelefone = data.ResponsavelTelefone.Value,
        };
        var errors = new List<ErrorDetail>();
        var campos = ClienteService.ConferirCampos(input, errors);
        if (campos is not null)
        {
            var chave = Cliente.ChaveEndereco(campos.Endereco, campos.Numero, campos.Complemento, campos.Cep);
            if ((await repository.ListEnderecosDoCnpjAsync(campos.Cnpj, ct)).Any(e => Cliente.ChaveEndereco(e.Endereco, e.Numero, e.Complemento, e.Cep) == chave))
                errors.Add(ErrorDetail.Field(ClienteCampos.CnpjField, ClienteMessages.CnpjEnderecoRepetido));
        }
        if (campos is null || errors.Count > 0)
            throw new IntegracaoItemException(IntegracaoMessages.Formatar(IntegracaoMessages.LojaInvalida, codigo,
                string.Join(" ", errors.Select(e => (string)e["message"]!))));

        var loja = campos.NovoCliente(BusinessUnitId, ClienteOrigem.Interno); // CLI-08: a importação feita por usuário cria a loja com a origem Interno
        repository.Add(loja);
        await unitOfWork.SaveChangesAsync(ct);
        Audit(trail, "criacao_cliente_integracao", "clientes", loja.Id, newValues: new AuditValues
        {
            ["business_unit_id"] = BusinessUnitId, ["razao_social"] = loja.RazaoSocial, ["nome_fantasia"] = loja.NomeFantasia, ["cnpj"] = loja.Cnpj,
            ["codigo_terceiros"] = loja.CodigoTerceiros, ["status"] = loja.Status,
        });
        return (loja, true, []);
    }

    /// <summary>
    /// O Vínculo de Cliente da loja com o Projeto (AJ-API-01): com vínculo vigente na data da importação para o Projeto e o Contrato do item (sem
    /// Contrato ou com o mesmo), nada; senão cria o vínculo sem Contrato com a vigência do Projeto (sem Data de Início, a data da importação) — só com
    /// <c>vinculos_clientes</c> – incluir e sem cruzar outro vínculo da loja com o mesmo Projeto e Contrato (inclusive Encerrado). A cobertura da loja
    /// fica travada na transação do item (operações simultâneas da CLI-05). Devolve se criou.
    /// </summary>
    private async Task<bool> GarantirVinculoAsync(ItemTrail trail, Cliente loja, Projeto projeto, int? contratoId, CancellationToken ct)
    {
        var hoje = clock.Now.Date;
        var daLoja = await vinculos.ListDaLojaAsync(loja.Id, projeto.Id, somenteAtivos: false, ct);
        if (CoberturaDosCiclos.VigenteNumaData(daLoja.Select(v => v.Vigencia), projeto.Id, contratoId, hoje)) return false;

        var codigo = loja.CodigoTerceiros ?? loja.RazaoSocial;
        if (!currentScope.Pode("vinculos_clientes", PermissionAction.Create))
            throw new IntegracaoItemException(IntegracaoMessages.Formatar(IntegracaoMessages.VinculoSemPermissao, codigo, projeto.CodigoProjeto));
        if (ProjetoInclusao.Recusa(projeto.CodigoProjeto, projeto.Status, ProjetoInclusaoTipo.VinculoCliente) is { } recusa)
            throw new IntegracaoItemException(recusa);
        var inicio = (projeto.DataInicio ?? hoje).Date;
        var fim = projeto.DataFim?.Date;
        if (daLoja.Any(v => v.CruzaCom(loja.Id, projeto.Id, null, inicio, fim)))
            throw new IntegracaoItemException(IntegracaoMessages.Formatar(IntegracaoMessages.VinculoCruzaria, codigo, projeto.CodigoProjeto,
                $"{VinculoClienteMessages.DataTexto(inicio)} a {(fim is { } f ? VinculoClienteMessages.DataTexto(f) : "sem Vigência Final")}"));

        var cobertura = await vinculos.CoberturaAsync(loja.Id, BusinessUnitId, ct);
        await vinculos.TocarCoberturaAsync(cobertura, ct);
        var vinculo = VinculoCliente.Create(BusinessUnitId, loja.Id, projeto.Id, null, inicio, fim, IntegracaoMessages.JustificativaVinculo);
        vinculos.Add(vinculo);
        await unitOfWork.SaveChangesAsync(ct);
        // A trilha e o evento do vínculo vão com os do item (gravados no fim da transação do item: desfeito o item, nada fica).
        var (auditVinculo, eventoVinculo) = await trilhaVinculos.MontarCriacaoAsync(vinculo, ct);
        trail.Audits.Add(auditVinculo);
        if (eventoVinculo is not null) trail.Events.Add(eventoVinculo);
        return true;
    }

    /// <summary>
    /// <c>upsertProjeto</c>: pelo código; existente completa segmento (só da lista), descrição e datas vazios (sem trilha); novo Ativo, origem Interno
    /// (importação feita por usuário), com as regras da PRJ-01 (bloco B03): código até 10 em maiúsculas, nome até 255 e único na empresa, Data de Início
    /// obrigatória e Segmento da lista — fora delas, o item fica com erro.
    /// </summary>
    private async Task<Projeto> UpsertProjetoAsync(ItemTrail trail, EscopoProjetoInput data, CancellationToken ct)
    {
        var existing = await repository.FindProjetoByCodigoAsync(data.CodigoProjeto.Value!, ct);
        if (existing is not null)
        {
            var changed = false;
            if (data.Segmento.Truthy && string.IsNullOrEmpty(existing.Segmento) && ProjetoSegmento.NaLista(data.Segmento.Value) is { } segmentoDaLista)
                (existing.Segmento, changed) = (segmentoDaLista, true);
            if (data.Descricao.Truthy && string.IsNullOrEmpty(existing.Descricao)) (existing.Descricao, changed) = (data.Descricao.Value, true);
            if (data.DataInicio.Truthy && existing.DataInicio is null) (existing.DataInicio, changed) = (DateColumn(data.DataInicio), true);
            if (data.DataFim.Truthy && existing.DataFim is null) (existing.DataFim, changed) = (DateColumn(data.DataFim), true);
            if (changed) await unitOfWork.SaveChangesAsync(ct);
            return existing;
        }

        var codigo = data.CodigoProjeto.Value!.Trim().ToUpperInvariant();
        var nome = data.NomeProjeto.Value!.Trim();
        if (codigo.Length > Projeto.CodigoMaxLength)
            throw new IntegracaoItemException(Projetos.ProjetoMessages.Maximo(Projetos.ProjetoCampos.Codigo, Projeto.CodigoMaxLength));
        if (nome.Length > Projeto.NomeMaxLength)
            throw new IntegracaoItemException(Projetos.ProjetoMessages.Maximo(Projetos.ProjetoCampos.Nome, Projeto.NomeMaxLength));
        var inicio = DateColumn(data.DataInicio)
                     ?? throw new IntegracaoItemException(Projetos.ProjetoMessages.Obrigatorio(Projetos.ProjetoCampos.DataInicio));
        string? segmento = null;
        if (data.Segmento.Truthy)
            segmento = ProjetoSegmento.NaLista(data.Segmento.Value) ?? throw new IntegracaoItemException(Projetos.ProjetoMessages.SegmentoInvalido);
        if (await repository.ProjetoNomeExistsAsync(nome, ct)) throw new IntegracaoItemException(Projetos.ProjetoMessages.NomeRepetido);

        var projeto = new Projeto
        {
            BusinessUnitId = BusinessUnitId,
            CodigoProjeto = codigo,
            NomeProjeto = nome,
            Descricao = data.Descricao.Value,
            Segmento = segmento,
            DataInicio = inicio,
            DataFim = DateColumn(data.DataFim),
            Status = ProjetoStatus.Ativo,
            Origem = ProjetoOrigem.Interno,
        };
        repository.Add(projeto);
        await unitOfWork.SaveChangesAsync(ct);
        Audit(trail, "criacao_projeto_integracao", "projetos", projeto.Id,
            newValues: new AuditValues { ["business_unit_id"] = BusinessUnitId, ["codigo_projeto"] = projeto.CodigoProjeto });
        return projeto;
    }

    /// <summary>
    /// <c>upsertContrato</c>: pelo número no projeto; novo com tipo e situação da lista (senão CONTRATO e ATIVO) — só no Projeto Ativo (verificação
    /// "Projeto aceita inclusão", PRJ-03).
    /// </summary>
    private async Task<Contrato> UpsertContratoAsync(ItemTrail trail, EscopoContratoInput data, Projeto projeto, CancellationToken ct)
    {
        var projetoId = projeto.Id;
        if (await repository.FindContratoAsync(data.NumeroContrato.Value!, projetoId, ct) is { } existing) return existing;
        if (ProjetoInclusao.Recusa(projeto.CodigoProjeto, projeto.Status, ProjetoInclusaoTipo.Contrato) is { } recusa)
            throw new IntegracaoItemException(recusa);
        // Bloco B10 (ABI-12): o Contrato novo segue o limite da tela (até 50); fora dele, o item fica com erro.
        var numero = data.NumeroContrato.Value!.Trim();
        if (numero.Length > Contratos.ContratoMessages.NumeroMaxLength) throw new IntegracaoItemException(Contratos.ContratoMessages.NumeroMaximo);
        var tipo = data.Tipo is { Truthy: true, Value: "CONTRATO" or "ADITIVO" } ? data.Tipo.Value : "CONTRATO";
        // Bloco B11 (ABI-13): o Aditivo nasce com o Contrato pai — a importação não o traz, então não cria Aditivo (o item fica com erro).
        if (tipo == ContratoTipo.Aditivo) throw new IntegracaoItemException(Contratos.ContratoMessages.ContratoPaiObrigatorio);
        var contrato = new Contrato
        {
            BusinessUnitId = BusinessUnitId,
            ProjetoId = projetoId,
            NumeroContrato = numero,
            Tipo = tipo,
            Descricao = data.Descricao.Value,
            DataInicio = DateColumn(data.DataInicio),
            DataFim = DateColumn(data.DataFim),
            Status = data.Status is { Truthy: true, Value: "ATIVO" or "INATIVO" or "ENCERRADO" or "CANCELADO" } ? data.Status.Value : "ATIVO",
        };
        repository.Add(contrato);
        await unitOfWork.SaveChangesAsync(ct);
        Audit(trail, "criacao_contrato_integracao", "contratos", contrato.Id,
            newValues: new AuditValues { ["business_unit_id"] = BusinessUnitId, ["numero_contrato"] = contrato.NumeroContrato });
        return contrato;
    }

    /// <summary>
    /// <c>upsertFabricante</c>/<c>upsertTecnologia</c>/<c>upsertTipoAtivo</c>: pelo código de terceiros, depois pelo nome sem caixa; só o fabricante
    /// existente ganha o código vazio (<paramref name="updateCodigo"/>); novo ATIVO com a trilha <paramref name="auditAction"/>.
    /// </summary>
    private async Task<int> UpsertCadastroAsync<T>(ItemTrail trail, EscopoCadastroInput data, string auditAction, string table, bool updateCodigo,
        CancellationToken ct)
        where T : class, ICadastroSimples, new()
    {
        T? existing = null;
        if (data.CodigoTerceiros.Truthy) existing = await repository.FindCadastroByCodigoTerceirosAsync<T>(data.CodigoTerceiros.Value!, ct);
        existing ??= await repository.FindCadastroByNomeAsync<T>(data.Nome.Value!, ct);
        if (existing is not null)
        {
            if (updateCodigo && data.CodigoTerceiros.Truthy && string.IsNullOrEmpty(existing.CodigoTerceiros))
            {
                existing.CodigoTerceiros = data.CodigoTerceiros.Value;
                await unitOfWork.SaveChangesAsync(ct);
            }
            return existing.Id;
        }

        // Bloco B10 (ABI-12): o cadastro novo segue o limite do nome do catálogo (CAT-01, até 120); fora dele, o item fica com erro.
        if (data.Nome.Value!.Length > CatalogoRegras.NomeMaxLength)
            throw new IntegracaoItemException($"{typeof(T).Name}.nome: {Cadastros.CadastroMessages.Maximo("Nome", CatalogoRegras.NomeMaxLength)}");
        var created = new T { BusinessUnitId = BusinessUnitId, Nome = data.Nome.Value!, CodigoTerceiros = data.CodigoTerceiros.Value, Status = "ATIVO" };
        repository.Add(created);
        await unitOfWork.SaveChangesAsync(ct);
        Audit(trail, auditAction, table, created.Id, newValues: new AuditValues { ["business_unit_id"] = BusinessUnitId, ["nome"] = created.Nome });
        return created.Id;
    }

    /// <summary>
    /// <c>upsertModelo</c>: part number + fabricante, depois código de terceiros, depois nome (sem caixa) + fabricante + tipo. Existente completa part
    /// number, código e tecnologia vazios (sem trilha); novo ATIVO com a trilha <c>criacao_modelo_integracao</c>.
    /// </summary>
    private async Task<int> UpsertModeloAsync(ItemTrail trail, EscopoModeloInput data, int fabricanteId, int tipoAtivoId, int? tecnologiaId,
        CancellationToken ct)
    {
        ModeloAtivo? existing = null;
        if (data.PartNumber.Truthy) existing = await repository.FindModeloByPartNumberAsync(fabricanteId, data.PartNumber.Value!, ct);
        if (existing is null && data.CodigoTerceiros.Truthy) existing = await repository.FindModeloByCodigoTerceirosAsync(data.CodigoTerceiros.Value!, ct);
        existing ??= await repository.FindModeloByNomeAsync(fabricanteId, tipoAtivoId, data.Nome.Value!, ct);
        if (existing is not null)
        {
            var changed = false;
            if (data.PartNumber.Truthy && string.IsNullOrEmpty(existing.PartNumber))
                (existing.PartNumber, changed) = (LimiteModelo(data.PartNumber.Value!, "partNumber", "Part Number", CatalogoRegras.PartNumberMaxLength), true);
            if (data.CodigoTerceiros.Truthy && string.IsNullOrEmpty(existing.CodigoTerceiros))
                (existing.CodigoTerceiros, changed) = (LimiteModelo(data.CodigoTerceiros.Value!, "codigoTerceiros", "Código do Produto",
                    CatalogoRegras.CodigoProdutoMaxLength), true);
            if (tecnologiaId is > 0 && existing.TecnologiaId is null or 0) (existing.TecnologiaId, changed) = (tecnologiaId, true);
            if (changed) await unitOfWork.SaveChangesAsync(ct);
            return existing.Id;
        }

        // Bloco B10 (ABI-12 e AJ-ABI-01): o Modelo novo segue as regras da tela (CAT-02) — Part Number e Código do Produto obrigatórios (o OE encontra o
        // Modelo pelo Part Number e o cria com o Código do Produto) e os limites de 120/60/40; fora delas, o item fica com erro (antes da conversão da
        // CAT-05 o Modelo era criado sem os códigos; depois dela, o banco recusaria com erro técnico).
        if (!data.PartNumber.Truthy || string.IsNullOrWhiteSpace(data.PartNumber.Value)) throw new IntegracaoItemException(IntegracaoMessages.ModeloPartNumberObrigatorio);
        if (!data.CodigoTerceiros.Truthy || string.IsNullOrWhiteSpace(data.CodigoTerceiros.Value))
            throw new IntegracaoItemException(IntegracaoMessages.ModeloCodigoProdutoObrigatorio);
        LimiteModelo(data.Nome.Value!, "nome", "Nome", CatalogoRegras.NomeMaxLength);
        LimiteModelo(data.PartNumber.Value!, "partNumber", "Part Number", CatalogoRegras.PartNumberMaxLength);
        LimiteModelo(data.CodigoTerceiros.Value!, "codigoTerceiros", "Código do Produto", CatalogoRegras.CodigoProdutoMaxLength);
        var modelo = new ModeloAtivo
        {
            BusinessUnitId = BusinessUnitId,
            Nome = data.Nome.Value!,
            FabricanteId = fabricanteId,
            TipoAtivoId = tipoAtivoId,
            TecnologiaId = tecnologiaId,
            PartNumber = data.PartNumber.Value,
            CodigoTerceiros = data.CodigoTerceiros.Value,
            Status = "ATIVO",
        };
        repository.Add(modelo);
        await unitOfWork.SaveChangesAsync(ct);
        Audit(trail, "criacao_modelo_integracao", "modelos_ativo", modelo.Id,
            newValues: new AuditValues { ["business_unit_id"] = BusinessUnitId, ["nome"] = modelo.Nome, ["fabricante_id"] = fabricanteId });
        return modelo.Id;
    }

    /// <summary>Limite de um campo do Modelo vindo da importação (bloco B10, ABI-12): acima dele, o item fica com erro; devolve o valor.</summary>
    private static string LimiteModelo(string valor, string campo, string rotulo, int maximo) =>
        valor.Length > maximo ? throw new IntegracaoItemException($"Modelo.{campo}: {Cadastros.CadastroMessages.Maximo(rotulo, maximo)}") : valor;

    // ── Ativos planejados e ciclos PENDENTES ───────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <c>materializeAtivosECiclos</c>: faltam ativos do item → um ativo planejado e um ciclo PENDENTE por unidade; sobram (reenvio com quantidade
    /// menor) → os mais novos além da quantidade têm o ciclo PENDENTE da integração cancelado e o ativo excluído (<see cref="CancelExcessCicloAsync"/>).
    /// </summary>
    private async Task<(int AtivosCreated, int CiclosCreated)> MaterializeAsync(ItemTrail trail, int escopoItemId, EscopoItemInput item, int targetCount,
        int modeloAtivoId, int fabricanteId, int tipoAtivoId, int? tecnologiaId, int clienteId, string? lojaCodigo, int projetoId, int? contratoId,
        int? aditivoId, int importId, CancellationToken ct)
    {
        var existingAtivos = await repository.ListItemAtivosAsync(escopoItemId, ct);
        var existingCount = existingAtivos.Count;
        int ativosCreated = 0, ciclosCreated = 0;
        if (existingCount < targetCount)
        {
            for (var seq = existingCount + 1; seq <= targetCount; seq++)
            {
                var ativoId = await CreateAtivoPlanejadoAsync(trail, item, lojaCodigo, modeloAtivoId, fabricanteId, tipoAtivoId, tecnologiaId, seq,
                    targetCount, escopoItemId, importId, ct);
                await CreateCicloPendenteAsync(trail, ativoId, clienteId, projetoId, contratoId, aditivoId, escopoItemId, importId, item.ExternalItemId, ct);
                ativosCreated++;
                ciclosCreated++;
            }
        }
        else if (existingCount > targetCount)
        {
            foreach (var ativo in existingAtivos.Skip(targetCount))
            {
                var pendente = await repository.FindPendingIntegrationCicloAsync(ativo.Id, ct);
                if (pendente is not null) await CancelExcessCicloAsync(trail, pendente, ativo, existingCount, targetCount, escopoItemId, importId, ct);
            }
        }
        return (ativosCreated, ciclosCreated);
    }

    /// <summary>
    /// <c>cancelExcessCiclo</c> (Node de 30/11, item 88): cancela o ciclo PENDENTE excedente e exclui o ativo planejado, com a trilha
    /// <c>cancelamento_ciclo</c>, a trilha <c>exclusao_ativo_integracao</c> e o evento <c>ciclo.cancelado</c> (retrato + colunas do ciclo), tudo na
    /// transação do item. Antes o cancelamento não deixava rastro.
    /// </summary>
    private async Task CancelExcessCicloAsync(ItemTrail trail, BaseInstaladaCiclo ciclo, Ativo ativo, int existingCount, int targetCount,
        int escopoItemId, int importId, CancellationToken ct)
    {
        var now = clock.Now;
        var motivo = $"Quantidade reduzida de {existingCount} para {targetCount} por reenvio de integração";
        var (statusAnterior, situacaoAnterior) = (ciclo.Status, ciclo.Situacao);
        ciclo.Status = CicloStatus.Cancelado;
        ciclo.Situacao = CicloSituacao.Encerrado;
        ciclo.DataCancelamento = now.Date;
        ciclo.MotivoCancelamento = motivo;
        ativo.DeletedAt = now;
        // Bloco B11 (ABI-07): o cancelamento passa pela máquina de estados (Pendente → Cancelado) e deixa o histórico de status, como os demais.
        repository.Add(new CicloStatusHistory
        {
            CicloId = ciclo.Id,
            BusinessUnitId = ciclo.BusinessUnitId,
            StatusAnterior = statusAnterior,
            StatusNovo = CicloStatus.Cancelado,
            Motivo = motivo,
            ChangedBy = ActorId,
            ChangedAt = now,
            MetadataJson = new System.Text.Json.Nodes.JsonObject
            {
                ["cicloCodigo"] = ciclo.CicloCodigo,
                ["origem"] = "integracao",
                ["escopoItemId"] = escopoItemId,
                ["importId"] = importId,
            }.ToJsonString(),
        });
        await unitOfWork.SaveChangesAsync(ct);

        Audit(trail, "cancelamento_ciclo", "base_instalada_ciclos", ciclo.Id,
            oldValues: new AuditValues { ["status"] = statusAnterior, ["situacao"] = situacaoAnterior },
            newValues: new AuditValues
            {
                ["status"] = CicloStatus.Cancelado, ["situacao"] = CicloSituacao.Encerrado, ["motivo_cancelamento"] = motivo, ["origem"] = "integracao",
                ["escopo_contratado_item_id"] = escopoItemId, ["integration_import_id"] = importId,
            });
        Audit(trail, "exclusao_ativo_integracao", "ativos", ativo.Id,
            oldValues: new AuditValues { ["deleted_at"] = null },
            newValues: new AuditValues
            {
                ["deleted_at"] = NodeCompat.ToIsoUtc(now, clock.UtcOffset), ["motivo"] = motivo, ["escopo_contratado_item_id"] = escopoItemId,
                ["integration_import_id"] = importId,
            });

        // ABI-14: o evento de ciclo com o estado operacional (a versão já soma 1 na gravação acima).
        await EventAsync(trail, await cicloEventos.PedidoAsync("ciclo.cancelado", ciclo, CicloOperacao.MudancaStatus, data =>
        {
            data["statusAnterior"] = statusAnterior;
            data["motivo"] = motivo;
            data["ativoExcluido"] = true;
            data["escopoItemId"] = escopoItemId;
            data["importId"] = importId;
        }, ActorId, "API", ct), ct);
    }

    /// <summary><c>String(n).padStart(3, '0')</c>.</summary>
    private static string Pad3(int value) => value.ToString(CultureInfo.InvariantCulture).PadLeft(3, '0');

    /// <summary>
    /// <c>createAtivoPlayned</c>: ativo sem número de série, descrição "Ativo pendente - &lt;modelo&gt; - &lt;loja&gt; - NNN/TTT" (AJ-API-01: a loja pelo
    /// Código de Terceiros), trilha e evento.
    /// </summary>
    private async Task<int> CreateAtivoPlanejadoAsync(ItemTrail trail, EscopoItemInput item, string? lojaCodigo, int modeloAtivoId, int fabricanteId,
        int tipoAtivoId, int? tecnologiaId, int seq, int total, int escopoItemId, int importId, CancellationToken ct)
    {
        var localRef = lojaCodigo ?? item.Loja?.NomeFantasia.Value ?? "?";
        var descricao = $"Ativo pendente - {item.Modelo!.Nome.Value} - {localRef} - {Pad3(seq)}/{Pad3(total)}";
        var ativo = NewAtivoPlanejado(descricao, modeloAtivoId, fabricanteId, tipoAtivoId, tecnologiaId, escopoItemId, importId);
        repository.Add(ativo);
        await unitOfWork.SaveChangesAsync(ct);
        Audit(trail, "criacao_ativo_integracao", "ativos", ativo.Id, newValues: new AuditValues
        {
            ["business_unit_id"] = BusinessUnitId, ["descricao"] = descricao, ["modelo_id"] = modeloAtivoId, ["escopo_contratado_item_id"] = escopoItemId,
        });

        var payload = EventPayload.FromSnapshot(await snapshots.AtivoAsync(ativo.Id, cancellationToken: ct));
        payload["escopoItemId"] = escopoItemId;
        payload["importId"] = importId;
        payload["seq"] = seq;
        payload["total"] = total;
        await EventAsync(trail, new DomainEventRequest("ativo.criado_pendente_por_integracao", "ativo", ativo.Id)
        {
            BusinessUnitId = BusinessUnitId, ActorUserId = ActorId, Source = "API", Payload = payload,
        }, ct);
        return ativo.Id;
    }

    private Ativo NewAtivoPlanejado(string descricao, int? modeloAtivoId, int? fabricanteId, int? tipoAtivoId, int? tecnologiaId, int escopoItemId,
        int importId) => new()
    {
        BusinessUnitId = BusinessUnitId,
        Descricao = descricao,
        NumeroSerie = null,
        ModeloId = modeloAtivoId,
        FabricanteId = fabricanteId,
        TipoAtivoId = tipoAtivoId,
        TecnologiaId = tecnologiaId,
        Status = "ATIVO",
        EscopoContratadoItemId = escopoItemId,
        IntegrationImportId = importId,
        OrigemIntegracao = Origem,
    };

    /// <summary>
    /// <c>createCicloPendente</c>: ciclo PENDENTE/ATIVO com início hoje (São Paulo), sem monitoramento e a observação da integração; trilha e evento.
    /// Código pela SEQUENCE (ADR-019) no ano de São Paulo.
    /// </summary>
    private async Task CreateCicloPendenteAsync(ItemTrail trail, int ativoId, int clienteId, int projetoId, int? contratoId, int? aditivoId,
        int escopoItemId, int importId, JsText externalItemId, CancellationToken ct)
    {
        var ciclo = await NewCicloAsync(ativoId, clienteId, projetoId, contratoId, aditivoId, escopoItemId, importId,
            $"Criado por integração. ImportId: {importId}. ExternalItemId: {externalItemId.Value ?? "-"}.", ct);
        Audit(trail, "criacao_ciclo_integracao", "base_instalada_ciclos", ciclo.Id, newValues: new AuditValues
        {
            ["business_unit_id"] = BusinessUnitId, ["ativo_id"] = ativoId, ["status"] = CicloStatus.Pendente, ["escopo_contratado_item_id"] = escopoItemId,
        });

        // ABI-14: o evento de ciclo com o estado operacional.
        await EventAsync(trail, await cicloEventos.PedidoAsync("ciclo.criado_pendente_por_integracao", ciclo, CicloOperacao.Inclusao, data =>
        {
            data["escopoItemId"] = escopoItemId;
            data["importId"] = importId;
        }, ActorId, "API", ct), ct);
    }

    private async Task<BaseInstaladaCiclo> NewCicloAsync(int ativoId, int? clienteId, int? projetoId, int? contratoId, int? aditivoId, int escopoItemId,
        int importId, string observacao, CancellationToken ct)
    {
        // Verificação "Projeto aceita inclusão" (PRJ-03): ciclo novo só no Projeto Ativo (senão o item fica com erro).
        if (projetoId is { } pid && await repository.FindProjetoSituacaoAsync(pid, ct) is { } situacao
            && ProjetoInclusao.Recusa(situacao.Codigo, situacao.Status, ProjetoInclusaoTipo.Ciclo) is { } recusa)
            throw new IntegracaoItemException(recusa);
        var now = clock.Now;
        var ciclo = new BaseInstaladaCiclo
        {
            BusinessUnitId = BusinessUnitId,
            AtivoId = ativoId,
            ClienteId = clienteId,
            ProjetoId = projetoId,
            ContratoId = contratoId,
            AditivoId = aditivoId,
            CicloCodigo = BaseInstaladaCiclo.FormatCodigo(now.Year, await codigos.NextNumberAsync(ct)),
            Status = CicloStatus.Pendente,
            Situacao = CicloSituacao.Ativo,
            DataInicio = now.Date,
            Monitoramento = false,
            Observacao = observacao,
            EscopoContratadoItemId = escopoItemId,
            IntegrationImportId = importId,
            OrigemIntegracao = Origem,
        };
        repository.Add(ciclo);
        await unitOfWork.SaveChangesAsync(ct);
        return ciclo;
    }

    /// <summary>Data da coluna DATE como o MySQL estrito grava o texto do <c>x ?? null</c>: ausente/<c>null</c> = nula; "" ou texto que não é data = erro.</summary>
    private static DateTime? DateColumn(JsText value) =>
        value.Value is null ? null : value.Value.Length == 0 ? throw new FormatException("Data vazia para coluna DATE.") : Comum.NodeDates.ParseForStorage(value.Value);

    // ── Acesso por projeto do solicitante ──────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Bloco 4.5 do processamento e o fim do reparo: se o usuário tem acesso PROJECT_RESTRICTED na BU, os projetos que ainda não estão na lista
    /// entram (uma linha cada, com a trilha <paramref name="auditAction"/>). Devolve quantos foram concedidos.
    /// </summary>
    private async Task<int> GrantProjectAccessAsync(int userId, int bu, IReadOnlyList<int> projetoIds, string auditAction, CancellationToken ct)
    {
        var allowed = await repository.ListRestrictedProjectIdsAsync(userId, bu, ct);
        if (allowed.Count == 0) return 0;
        var granted = 0;
        foreach (var projetoId in projetoIds.Where(p => !allowed.Contains(p)))
        {
            if (await repository.RestrictedAccessExistsAsync(userId, bu, projetoId, ct)) continue;
            repository.AddProjectAccess(new UserProjectAccess
            {
                UserId = userId, BusinessUnitId = bu, ProjetoId = projetoId, AccessType = "PROJECT_RESTRICTED", Ativo = true,
            });
            await unitOfWork.SaveChangesAsync(ct);
            await audit.SuccessAsync(auditAction, "user_project_access", projetoId,
                newValues: new AuditValues { ["user_id"] = userId, ["business_unit_id"] = bu, ["projeto_id"] = projetoId }, cancellationToken: ct);
            granted++;
        }
        return granted;
    }

    // ── Reparo ──────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <c>repararImportacao</c>: importação da BU (404), visível no escopo por projeto do usuário (403 — Node de 30/11), que não foi ignorada por
    /// idempotência (400); para cada item com a loja (cliente), projeto e modelo e com menos ativos que a quantidade, numa transação por item: o
    /// modelo da BU (não excluído; senão "Modelo X não encontrado"), os ativos e ciclos PENDENTES que faltam (descrição "… - reparo - NNN/TTT"), a trilha
    /// com <c>reparo: true</c>, os eventos <c>ativo.criado_pendente_por_integracao</c>/<c>ciclo.criado_pendente_por_integracao</c> e
    /// <c>integracao.escopo_contratado_ciclos_pendentes_criados</c> (com <c>reparo: true</c>) e o item VALIDADO; falha = "Item &lt;externalItemId ou id&gt;:
    /// &lt;motivo&gt;" em <c>erros</c> (técnica = "Erro inesperado no reparo do item."). Com algum item reparado, a situação da importação é recalculada.
    /// Depois, o acesso por projeto do solicitante restrito.
    /// </summary>
    public async Task<Result<ReparoResultDto>> RepararAsync(int importId, CancellationToken cancellationToken = default)
    {
        var record = await repository.FindImportAsync(importId, cancellationToken);
        if (record is null) return Error.NotFound(IntegracaoMessages.ImportacaoNaoEncontrada);
        if (await consultas.AssertImportVisibleAsync(importId, cancellationToken) is { } denied) return denied;
        if (record.Status == Integracao.Ignorado) return Error.Validation(IntegracaoMessages.ReparoIgnorada);
        var requestedBy = record.RequestedBy;
        var bu = BusinessUnitId;

        var itens = await repository.ListImportItemsAsync(importId, cancellationToken);
        var reparados = 0;
        var erros = new List<string>();
        foreach (var itemId in itens.Select(i => i.Id).ToList())
        {
            var item = itens.First(i => i.Id == itemId);
            if (item.ClienteId is null or 0 || item.ProjetoId is null or 0 || item.ModeloAtivoId is null or 0) continue;
            var existingCount = await repository.CountItemAtivosAsync(item.Id, cancellationToken);
            var target = item.QuantidadeContratada;
            if (existingCount >= target) continue;

            try
            {
                var trail = new ItemTrail();
                await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    var modelo = await repository.FindModeloAsync(item.ModeloAtivoId.Value, ct)
                                 ?? throw new IntegracaoItemException($"Modelo {item.ModeloAtivoId} não encontrado");
                    // Bloco B11 (ABI-13): o ciclo fica no Contrato de origem; o Aditivo do item vai no campo Aditivo (sem Contrato pai, o reparo falha).
                    int? contratoDoCiclo = item.ContratoId;
                    int? aditivoDoCiclo = null;
                    if (item.ContratoId is { } contratoDoItem && await repository.FindContratoPorIdAsync(contratoDoItem, ct) is { Tipo: ContratoTipo.Aditivo } aditivo)
                    {
                        contratoDoCiclo = aditivo.ContratoPaiId
                                          ?? throw new IntegracaoItemException($"Aditivo {aditivo.NumeroContrato}: {Ciclos.CicloConferenciaOe.AvisoContratoPai}.");
                        aditivoDoCiclo = aditivo.Id;
                    }
                    var created = 0;
                    for (var seq = existingCount + 1; seq <= target; seq++)
                    {
                        var descricao = $"Ativo pendente - {modelo.Nome} - reparo - {Pad3(seq)}/{Pad3(target)}";
                        var ativo = NewAtivoPlanejado(descricao, item.ModeloAtivoId, item.FabricanteId, item.TipoAtivoId, item.TecnologiaId, item.Id, importId);
                        repository.Add(ativo);
                        await unitOfWork.SaveChangesAsync(ct);
                        var ciclo = await NewCicloAsync(ativo.Id, item.ClienteId, item.ProjetoId, contratoDoCiclo, aditivoDoCiclo, item.Id, importId,
                            $"Criado por reparo. ImportId: {importId}.", ct);
                        Audit(trail, "criacao_ativo_integracao", "ativos", ativo.Id, newValues: new AuditValues { ["descricao"] = descricao, ["reparo"] = true });
                        Audit(trail, "criacao_ciclo_integracao", "base_instalada_ciclos", ciclo.Id,
                            newValues: new AuditValues { ["status"] = CicloStatus.Pendente, ["reparo"] = true });

                        var ativoPayload = EventPayload.FromSnapshot(await snapshots.AtivoAsync(ativo.Id, cancellationToken: ct));
                        ativoPayload["escopoItemId"] = item.Id;
                        ativoPayload["importId"] = importId;
                        ativoPayload["seq"] = seq;
                        ativoPayload["total"] = target;
                        ativoPayload["reparo"] = true;
                        await EventAsync(trail, new DomainEventRequest("ativo.criado_pendente_por_integracao", "ativo", ativo.Id)
                        {
                            BusinessUnitId = bu, ActorUserId = ActorId, Source = "API", Payload = ativoPayload,
                        }, ct);

                        await EventAsync(trail, await cicloEventos.PedidoAsync("ciclo.criado_pendente_por_integracao", ciclo, CicloOperacao.Inclusao, data =>
                        {
                            data["escopoItemId"] = item.Id;
                            data["importId"] = importId;
                            data["reparo"] = true;
                        }, ActorId, "API", ct), ct);
                        created++;
                    }

                    if (created > 0)
                        await EventAsync(trail, new DomainEventRequest("integracao.escopo_contratado_ciclos_pendentes_criados", "escopo_item", item.Id)
                        {
                            BusinessUnitId = bu, ActorUserId = ActorId, Source = "API",
                            Payload = new JsonObject
                            {
                                ["importId"] = importId, ["itemId"] = item.Id, ["clienteId"] = item.ClienteId, ["projetoId"] = item.ProjetoId,
                                ["modeloAtivoId"] = item.ModeloAtivoId, ["ciclosCreated"] = created,
                                ["ativosCreated"] = created, ["reparo"] = true,
                            },
                        }, ct);

                    item.Status = Integracao.Validado;
                    item.ErrorMessage = null;
                    item.QuantidadePendente = target;
                    await unitOfWork.SaveChangesAsync(ct);
                    await FlushTrailAsync(trail, ct);
                    return Result.Success();
                }, cancellationToken);
                reparados++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                repository.DiscardChanges();
                itens = await repository.ListImportItemsAsync(importId, cancellationToken);
                if (ex is not IntegracaoItemException) logger.LogError(ex, "Falha ao reparar o item {ItemId} da importação {ImportId}.", itemId, importId);
                erros.Add($"Item {item.ExternalItemId ?? item.Id.ToString(CultureInfo.InvariantCulture)}: "
                          + (ex is IntegracaoItemException ? ex.Message : IntegracaoMessages.ReparoErroInesperado));
            }
        }

        if (reparados > 0)
        {
            var all = await repository.ListImportItemsAsync(importId, cancellationToken);
            var stillFailed = all.Count(i => i.Status == Integracao.Erro);
            var current = await repository.FindImportAsync(importId, cancellationToken);
            if (current is not null)
            {
                current.Status = stillFailed == 0 ? Integracao.Processado : Integracao.ProcessadoComErros;
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
        }

        var accessGranted = 0;
        if (requestedBy is { } solicitante and not 0)
        {
            var projetos = (await repository.ListImportItemsAsync(importId, cancellationToken))
                .Where(i => i.ProjetoId is not null).Select(i => i.ProjetoId!.Value).Distinct().OrderBy(p => p).ToList();
            accessGranted = await GrantProjectAccessAsync(solicitante, bu, projetos, "grant_project_access_reparo", cancellationToken);
        }
        return new ReparoResultDto(importId, reparados, accessGranted, erros);
    }
}
