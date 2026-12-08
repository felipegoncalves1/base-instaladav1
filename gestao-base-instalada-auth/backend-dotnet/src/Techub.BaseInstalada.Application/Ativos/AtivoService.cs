using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Comum;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Ativos;

/// <summary>
/// Ativos (equipamentos) da BU ativa — mesmas regras, mensagens, campos de erro, trilha e eventos do AtivosService do Node:
/// fabricante, tecnologia e tipo derivados do modelo; número de série e patrimônio únicos na BU; situação válida; localidade
/// atual pelo ciclo ATIVO. A tela grava também o número de série lógico e a edição confere a <c>version</c> (o
/// AtivosController do Node passou a repassá-los em 27/11). <see cref="ValidateForCicloAsync"/> é a validação do ativo que o
/// ciclo da Base Instalada usa (etapa 5).
/// <para>
/// Bloco B10: ABI-12 — situações só Ativo e Baixado; a baixa muda só a situação (o ativo continua na lista) e é recusada com ciclo não encerrado; o
/// Ativo Baixado só volta a Ativo pela operação "Reverter baixa" (permissão <c>ativos_reversao_baixa</c> alterar, com justificativa); o número de série
/// é gravado normalizado (sem espaços nas pontas, em maiúsculas e com espaços simples), até 100 caracteres e único na empresa nessa forma. ABI-14 — os
/// eventos vão na mesma transação da gravação (falha no evento = nada fica).
/// </para>
/// </summary>
public sealed class AtivoService(
    IAtivoRepository repository,
    IUnitOfWork unitOfWork,
    AuditService audit,
    DomainEventService domainEvents,
    IEntitySnapshotService snapshots,
    ICurrentBusinessUnit currentBusinessUnit,
    ICurrentUser currentUser)
{
    public static readonly IReadOnlyList<string> SortableFields =
        ["descricao", "status", "created_at", "numero_serie", "patrimonio", "codigo_terceiros"];

    private int BusinessUnitId => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Business Unit ativa não definida: a rota precisa de [RequirePermission].");

    // ── Consulta ─────────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<PagedResult<AtivoListItemDto>> ListAsync(AtivoListQuery query, CancellationToken cancellationToken = default)
    {
        var page = Paging.ResolvePage(query.Page);
        var pageSize = Paging.ResolvePageSize(query.PageSize);
        var sort = query.Sort is { } s && SortableFields.Contains(s) ? s : "descricao";
        var filter = new AtivoListFilter(NullIfEmpty(query.Search), NullIfEmpty(query.Status), NonZero(query.FabricanteId),
            NonZero(query.TecnologiaId), NonZero(query.ModeloId), NonZero(query.TipoAtivoId), NullIfEmpty(query.NumeroSerie),
            NullIfEmpty(query.Patrimonio), NullIfEmpty(query.CodigoTerceiros), sort, Paging.Offset(page, pageSize), pageSize);
        var (items, total) = await repository.ListAsync(filter, cancellationToken);
        return new PagedResult<AtivoListItemDto>(items, total, page, pageSize);
    }

    public async Task<Result<AtivoDetailDto>> GetAsync(int id, CancellationToken cancellationToken = default) =>
        await repository.GetDetailAsync(id, cancellationToken) is { } ativo ? ativo : Error.NotFound(AtivoMessages.NotFound);

    /// <summary>
    /// GET /api/v1/lookups/ativos: ativos da BU na situação pedida (padrão ATIVO), rótulo "Descrição — SN: série", até 50.
    /// </summary>
    public Task<IReadOnlyList<LookupItemDto<AtivoLookupMeta>>> LookupAsync(string? search, string? pageSize, string? status,
        CancellationToken cancellationToken = default) =>
        repository.LookupAsync(new AtivoLookupFilter(LookupParams.ResolveSearch(search), LookupParams.ResolvePageSize(pageSize),
            string.IsNullOrEmpty(status) ? AtivoStatus.Ativo : status), cancellationToken);

    /// <summary>
    /// Validação do ativo no ciclo (createCiclo do Node, Base Instalada, etapa 5): o ativo precisa ser da BU ativa, não
    /// excluído e ATIVO. Erros 400 no campo <c>ativo_id</c>; nulo = válido.
    /// </summary>
    public async Task<Error?> ValidateForCicloAsync(int ativoId, CancellationToken cancellationToken = default)
    {
        var ativo = await repository.GetAsync(ativoId, cancellationToken);
        if (ativo is null) return Error.Validation(AtivoMessages.CicloNaoEncontrado, "ativo_id");
        return ativo.Status != AtivoStatus.Ativo ? Error.Validation(AtivoMessages.CicloInativo, "ativo_id") : null;
    }

    // ── Inclusão, alteração e baixa ──────────────────────────────────────────────────────────────────────────────────

    public async Task<Result<CreatedDto>> CreateAsync(CreateAtivoInput input, CancellationToken cancellationToken = default)
    {
        var descricao = (input.Descricao ?? string.Empty).Trim();
        if (descricao.Length == 0) return Error.Validation(AtivoMessages.DescricaoRequired, "descricao");
        var modeloId = NodeCompat.ParseInt(input.ModeloId);
        if (modeloId is null or 0) return Error.Validation(AtivoMessages.ModeloRequired, "modelo_id");
        var modelo = await repository.FindModeloAtivoAsync(modeloId.Value, cancellationToken);
        if (modelo is null) return Error.Validation(AtivoMessages.ModeloInvalido);

        var status = AtivoStatus.IsValid(input.Status) ? input.Status! : AtivoStatus.Ativo;
        // ABI-12: o número de série normalizado, até 100, único na empresa nessa forma.
        var numeroSerie = Ativo.NormalizarNumeroSerie(input.NumeroSerie);
        if (numeroSerie is { Length: > Ativo.NumeroSerieMaxLength }) return Error.Validation(AtivoMessages.NumeroSerieMaximo, "numero_serie");
        if (numeroSerie is not null && await repository.FindNumeroSerieDonoAsync(numeroSerie, null, cancellationToken) is not null)
            return Error.Validation(AtivoMessages.NumeroSerieDuplicado, "numero_serie");
        if (!string.IsNullOrEmpty(input.Patrimonio) && await repository.ExistsPatrimonioAsync(input.Patrimonio, null, cancellationToken))
            return Error.Validation(AtivoMessages.PatrimonioDuplicado, "patrimonio");

        var businessUnitId = BusinessUnitId;
        var ativo = new Ativo
        {
            BusinessUnitId = businessUnitId,
            Descricao = descricao,
            CodigoTerceiros = Ativo.TextoOuNulo(input.CodigoTerceiros),
            NumeroSerie = numeroSerie,
            NumeroSerieLogico = Ativo.TextoOuNulo(input.NumeroSerieLogico),
            Patrimonio = Ativo.TextoOuNulo(input.Patrimonio),
            Status = status,
        };
        ativo.AplicarModelo(modelo.Id, modelo.FabricanteId, modelo.TecnologiaId, modelo.TipoAtivoId);
        // ABI-14: a inclusão e o evento ativo.criado na mesma transação.
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            repository.Add(ativo);
            await unitOfWork.SaveChangesAsync(ct);
            await domainEvents.AddAsync(new DomainEventRequest("ativo.criado", "ativo", ativo.Id)
            {
                BusinessUnitId = businessUnitId,
                AtivoId = ativo.Id,
                ActorUserId = currentUser.Id,
                Payload = EventPayload.FromSnapshot(await snapshots.AtivoAsync(ativo.Id, cancellationToken: ct)),
            }, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);

        await audit.SuccessAsync("criacao_ativo", "ativos", ativo.Id, newValues: new AuditValues
        {
            ["business_unit_id"] = businessUnitId,
            ["descricao"] = descricao,
            ["status"] = status,
            ["modelo_id"] = modelo.Id,
        }, cancellationToken: cancellationToken);
        return new CreatedDto(ativo.Id);
    }

    public async Task<Result> UpdateAsync(int id, UpdateAtivoInput input, CancellationToken cancellationToken = default)
    {
        var ativo = await repository.GetAsync(id, cancellationToken);
        if (ativo is null) return Error.NotFound(AtivoMessages.NotFound);

        // Mesma ordem do Node (a ordem das chaves de `updates` vai para a trilha).
        var updates = new AuditValues();
        if (input.Descricao.HasValue)
        {
            var descricao = (input.Descricao.Value ?? string.Empty).Trim();
            if (descricao.Length == 0) return Error.Validation(AtivoMessages.DescricaoRequired, "descricao");
            updates["descricao"] = descricao;
        }
        if (input.CodigoTerceiros.HasValue) updates["codigo_terceiros"] = Ativo.TextoOuNulo(input.CodigoTerceiros.Value);
        if (input.NumeroSerie.HasValue)
        {
            // ABI-12: normalizado; o mesmo número na forma normalizada não é mudança (o antigo, ainda não convertido, volta da tela e é aceito).
            var serie = Ativo.NormalizarNumeroSerie(input.NumeroSerie.Value);
            if (!string.Equals(serie, Ativo.NormalizarNumeroSerie(ativo.NumeroSerie), StringComparison.Ordinal))
            {
                if (serie is { Length: > Ativo.NumeroSerieMaxLength }) return Error.Validation(AtivoMessages.NumeroSerieMaximo, "numero_serie");
                if (serie is not null && await repository.FindNumeroSerieDonoAsync(serie, id, cancellationToken) is not null)
                    return Error.Validation(AtivoMessages.NumeroSerieDuplicado, "numero_serie");
                updates["numero_serie"] = serie;
            }
        }
        if (input.NumeroSerieLogico.HasValue) updates["numero_serie_logico"] = Ativo.TextoOuNulo(input.NumeroSerieLogico.Value);
        if (input.Patrimonio.HasValue)
        {
            var patrimonio = Ativo.TextoOuNulo(input.Patrimonio.Value);
            if (patrimonio is not null && !string.Equals(patrimonio, ativo.Patrimonio, StringComparison.Ordinal)
                && await repository.ExistsPatrimonioAsync(patrimonio, id, cancellationToken))
                return Error.Validation(AtivoMessages.PatrimonioDuplicado, "patrimonio");
            updates["patrimonio"] = patrimonio;
        }
        // Bloco B05 (CAT-01/CAT-02): o Modelo Inativo sai das opções do Ativo, mas o já gravado continua — o mesmo modelo enviado de volta não é
        // conferido de novo (senão o Ativo de um Modelo inativado não poderia mais ser editado).
        var modeloEnviado = input.ModeloId.HasValue ? NodeCompat.ParseInt(input.ModeloId.Value) : null;
        if (input.ModeloId.HasValue && (modeloEnviado is null || modeloEnviado != ativo.ModeloId))
        {
            // parseInt do controller: null/texto sem número = NaN, que não casa com nenhum modelo.
            var modelo = NodeCompat.ParseInt(input.ModeloId.Value) is { } modeloId
                ? await repository.FindModeloAtivoAsync(modeloId, cancellationToken)
                : null;
            if (modelo is null) return Error.Validation(AtivoMessages.ModeloInvalido);
            updates["modelo_id"] = modelo.Id;
            updates["fabricante_id"] = modelo.FabricanteId;
            updates["tecnologia_id"] = modelo.TecnologiaId;
            updates["tipo_ativo_id"] = modelo.TipoAtivoId;
        }
        var baixar = false;
        if (input.Status.HasValue && input.Status.Value != ativo.Status)
        {
            // ABI-12: o Ativo Baixado não volta a Ativo pela edição; a baixa pela edição segue a regra da baixa (recusada com ciclo não encerrado).
            if (ativo.Status == AtivoStatus.Baixado) return Error.Validation(AtivoMessages.BaixadoSoPelaReversao, "status");
            if (!AtivoStatus.IsValid(input.Status.Value)) return Error.Validation(AtivoMessages.StatusInvalido, "status");
            if (input.Status.Value == AtivoStatus.Baixado)
            {
                if (await CiclosNaoEncerradosAsync(ativo, cancellationToken) is { } comCiclo) return comCiclo;
                baixar = true;
            }
            updates["status"] = input.Status.Value;
        }
        if (updates.Count == 0) return Result.Success();

        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && ativo.Version != expectedVersion)
            return ConcurrencyConflictException.ToError();

        var before = new AuditValues
        {
            ["descricao"] = ativo.Descricao,
            ["codigo_terceiros"] = ativo.CodigoTerceiros,
            ["numero_serie"] = ativo.NumeroSerie,
            ["numero_serie_logico"] = ativo.NumeroSerieLogico,
            ["patrimonio"] = ativo.Patrimonio,
            ["modelo_id"] = ativo.ModeloId,
            ["status"] = ativo.Status,
        };
        Apply(ativo, updates);
        // ABI-14: a gravação e os eventos na mesma transação (falha no evento = nada fica).
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.SaveChangesAsync(ct);
            await RegistrarEventosDaEdicaoAsync(id, before, updates, baixar, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);

        await audit.SuccessAsync("edicao_ativo", "ativos", id, new AuditValues
        {
            ["descricao"] = before["descricao"],
            ["status"] = before["status"],
            ["modelo_id"] = before["modelo_id"],
        }, updates, cancellationToken);
        return Result.Success();
    }

    /// <summary>Eventos da edição, na ordem do Node, com o retrato do ativo e do ciclo atual (lido dentro da transação, já com a alteração).</summary>
    private async Task RegistrarEventosDaEdicaoAsync(int id, AuditValues before, AuditValues updates, bool baixar, CancellationToken cancellationToken)
    {
        var snapshot = await snapshots.AtivoAsync(id, includeCicloAtual: true, cancellationToken);
        var modeloAnterior = (int?)before["modelo_id"];
        if (updates.TryGetValue("modelo_id", out var novoModelo) && (int)novoModelo! != modeloAnterior)
        {
            var payload = EventPayload.FromSnapshot(snapshot);
            payload["modeloAnteriorId"] = modeloAnterior;
            payload["modeloNovoId"] = (int)novoModelo;
            payload["fabricanteNovoId"] = (int)updates["fabricante_id"]!;
            payload["tipoAtivoNovoId"] = (int)updates["tipo_ativo_id"]!;
            payload["tecnologiaNovaId"] = (int?)updates["tecnologia_id"];
            payload["changes"] = FieldChanges.ToJson([new FieldChange("modelo_id", modeloAnterior, novoModelo)]);
            await RecordAsync("ativo.modelo_alterado", id, payload, cancellationToken);
        }

        var codigoAnterior = (string?)before["codigo_terceiros"];
        if (updates.TryGetValue("codigo_terceiros", out var novoCodigo) && !string.Equals((string?)novoCodigo, codigoAnterior, StringComparison.Ordinal))
        {
            var payload = EventPayload.FromSnapshot(snapshot);
            payload["codigoTerceirosAnterior"] = codigoAnterior;
            payload["codigoTerceirosNovo"] = (string?)novoCodigo;
            payload["changes"] = FieldChanges.ToJson([new FieldChange("codigo_terceiros", codigoAnterior, novoCodigo)]);
            await RecordAsync("ativo.codigo_terceiros_alterado", id, payload, cancellationToken);
        }

        var numeroSerie = FieldChanges.Compute(before, updates, ["numero_serie"]);
        if (numeroSerie.Count > 0)
        {
            var payload = EventPayload.FromSnapshot(snapshot);
            payload["numeroSerieAnterior"] = FieldChanges.ToNode(numeroSerie[0].OldValue);
            payload["numeroSerieNovo"] = FieldChanges.ToNode(numeroSerie[0].NewValue);
            payload["changes"] = FieldChanges.ToJson(numeroSerie);
            await RecordAsync("ativo.numero_serie_alterado", id, payload, cancellationToken);
        }

        var numeroSerieLogico = FieldChanges.Compute(before, updates, ["numero_serie_logico"]);
        if (numeroSerieLogico.Count > 0)
        {
            var payload = EventPayload.FromSnapshot(snapshot);
            payload["numeroSerieLogicoAnterior"] = FieldChanges.ToNode(numeroSerieLogico[0].OldValue);
            payload["numeroSerieLogicoNovo"] = FieldChanges.ToNode(numeroSerieLogico[0].NewValue);
            payload["changes"] = FieldChanges.ToJson(numeroSerieLogico);
            await RecordAsync("ativo.numero_serie_logico_alterado", id, payload, cancellationToken);
        }

        // Os demais campos sem evento próprio (descrição, patrimônio, situação) — a baixa pela edição sai como ativo.baixado (ABI-12).
        var generic = FieldChanges.Compute(before, updates, ["descricao", "patrimonio", "status"]);
        if (baixar) generic = generic.Where(c => c.Field != "status").ToList();
        if (generic.Count > 0)
        {
            var payload = EventPayload.FromSnapshot(snapshot);
            payload["changes"] = FieldChanges.ToJson(generic);
            await RecordAsync("ativo.alterado", id, payload, cancellationToken);
        }
        if (baixar)
        {
            var payload = EventPayload.FromSnapshot(snapshot);
            payload["statusAnterior"] = FieldChanges.ToNode(before["status"]);
            payload["changes"] = FieldChanges.ToJson([new FieldChange("status", before["status"], AtivoStatus.Baixado)]);
            await RecordAsync("ativo.baixado", id, payload, cancellationToken);
        }
    }

    /// <summary>
    /// DELETE /api/v1/ativos/:id = a baixa (ABI-12): só a situação passa a Baixado, sem exclusão lógica (o ativo continua na lista); recusada com ciclo não
    /// encerrado (409 com os ciclos). Trilha <c>baixa_ativo</c> e evento <c>ativo.baixado</c>, na mesma transação.
    /// </summary>
    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var ativo = await repository.GetAsync(id, cancellationToken);
        if (ativo is null) return Error.NotFound(AtivoMessages.NotFound);
        if (ativo.Status == AtivoStatus.Baixado) return Error.Validation(AtivoMessages.JaBaixado);
        if (await CiclosNaoEncerradosAsync(ativo, cancellationToken) is { } comCiclo) return comCiclo;

        var previous = new AuditValues { ["descricao"] = ativo.Descricao, ["status"] = ativo.Status };
        var statusAnterior = ativo.Status;
        ativo.Baixar();
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.SaveChangesAsync(ct);
            var payload = EventPayload.FromSnapshot(await snapshots.AtivoAsync(id, includeCicloAtual: true, ct));
            payload["statusAnterior"] = statusAnterior;
            payload["changes"] = FieldChanges.ToJson([new FieldChange("status", statusAnterior, AtivoStatus.Baixado)]);
            await RecordAsync("ativo.baixado", id, payload, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);

        await audit.SuccessAsync("baixa_ativo", "ativos", id, previous, new AuditValues { ["status"] = AtivoStatus.Baixado }, cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// POST /api/v1/ativos/:id/reverter-baixa (ABI-12 [proposta], permissão <c>ativos_reversao_baixa</c> alterar): operação administrativa para corrigir a
    /// baixa indevida. Só o Ativo Baixado; justificativa obrigatória (até 1000); sem ciclo não encerrado ("O Ativo {série} tem o ciclo {código} não
    /// encerrado.") e com o número de série ainda único na empresa ("O número de série {série} já pertence ao Ativo {id}."). O Ativo volta a Ativo; a
    /// trilha <c>reversao_baixa_ativo</c> registra o usuário, a data e a hora, a justificativa e a situação anterior; evento <c>ativo.alterado</c>.
    /// </summary>
    public async Task<Result<AtivoDetailDto>> ReverterBaixaAsync(int id, AtivoReversaoBaixaInput input, CancellationToken cancellationToken = default)
    {
        var ativo = await repository.GetAsync(id, cancellationToken);
        if (ativo is null) return Error.NotFound(AtivoMessages.NotFound);
        if (ativo.Status != AtivoStatus.Baixado) return Error.Validation(AtivoMessages.SoBaixadoReverte);
        var justificativa = input.Justificativa?.Trim();
        if (string.IsNullOrEmpty(justificativa)) return Error.Validation(AtivoMessages.JustificativaObrigatoria, "justificativa");
        if (justificativa.Length > AtivoMessages.JustificativaMax) return Error.Validation(AtivoMessages.JustificativaLonga, "justificativa");
        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && ativo.Version != expectedVersion)
            return ConcurrencyConflictException.ToError();
        if (await CiclosNaoEncerradosAsync(ativo, cancellationToken) is { } comCiclo) return comCiclo;
        if (Ativo.NormalizarNumeroSerie(ativo.NumeroSerie) is { } serie && await repository.FindNumeroSerieDonoAsync(serie, id, cancellationToken) is { } dono)
            return new Error(ErrorType.Conflict, AtivoMessages.NumeroSerieDeOutro(ativo.NumeroSerie!, dono), "ATIVO_NUMERO_SERIE_EM_USO");

        ativo.ReverterBaixa();
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.SaveChangesAsync(ct);
            var payload = EventPayload.FromSnapshot(await snapshots.AtivoAsync(id, includeCicloAtual: true, ct));
            payload["changes"] = FieldChanges.ToJson([new FieldChange("status", AtivoStatus.Baixado, AtivoStatus.Ativo)]);
            payload["reversaoBaixa"] = true;
            payload["justificativa"] = justificativa;
            await RecordAsync("ativo.alterado", id, payload, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);

        await audit.SuccessAsync("reversao_baixa_ativo", "ativos", id, new AuditValues { ["status"] = AtivoStatus.Baixado },
            new AuditValues { ["status"] = AtivoStatus.Ativo, ["justificativa"] = justificativa }, cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    /// <summary>
    /// Ciclo não encerrado do ativo (ABI-12, a definição da aplicação: não excluído, situação diferente de Encerrado e Cancelado): 409
    /// <c>ATIVO_COM_CICLO_NAO_ENCERRADO</c> com a mensagem e os ciclos nos detalhes; nulo = nenhum.
    /// </summary>
    private async Task<Error?> CiclosNaoEncerradosAsync(Ativo ativo, CancellationToken cancellationToken)
    {
        var ciclos = await repository.ListCiclosNaoEncerradosAsync(ativo.Id, cancellationToken);
        if (ciclos.Count == 0) return null;
        var details = ciclos.Select(c => ErrorDetail.Of(("code", "CICLO_NAO_ENCERRADO"), ("ciclo_id", c.Id), ("ciclo_codigo", c.CicloCodigo),
            ("status", c.Status))).ToList();
        return new Error(ErrorType.Conflict, AtivoMessages.CicloNaoEncerrado(ativo.NumeroSerie ?? ativo.Descricao, ciclos.Select(c => c.CicloCodigo).ToList()),
            "ATIVO_COM_CICLO_NAO_ENCERRADO", details);
    }

    // ── Apoio ────────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>ABI-14: o evento entra no contexto da operação (vai para o banco no próximo <c>SaveChanges</c>, na mesma transação).</summary>
    private Task RecordAsync(string eventType, int id, JsonObject payload, CancellationToken cancellationToken) =>
        domainEvents.AddAsync(new DomainEventRequest(eventType, "ativo", id)
        {
            BusinessUnitId = BusinessUnitId,
            ActorUserId = currentUser.Id,
            Payload = payload,
        }, cancellationToken);

    private static void Apply(Ativo ativo, IReadOnlyDictionary<string, object?> updates)
    {
        foreach (var (field, value) in updates)
        {
            switch (field)
            {
                case "descricao": ativo.Descricao = (string)value!; break;
                case "codigo_terceiros": ativo.CodigoTerceiros = (string?)value; break;
                case "numero_serie": ativo.NumeroSerie = (string?)value; break;
                case "numero_serie_logico": ativo.NumeroSerieLogico = (string?)value; break;
                case "patrimonio": ativo.Patrimonio = (string?)value; break;
                case "modelo_id": ativo.ModeloId = (int)value!; break;
                case "fabricante_id": ativo.FabricanteId = (int)value!; break;
                case "tecnologia_id": ativo.TecnologiaId = (int?)value; break;
                case "tipo_ativo_id": ativo.TipoAtivoId = (int)value!; break;
                case "status": ativo.Status = (string)value!; break;
            }
        }
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    /// <summary>0 é falso no JavaScript (<c>if (params.x)</c>): sem filtro.</summary>
    private static int? NonZero(int? value) => value is 0 ? null : value;
}
