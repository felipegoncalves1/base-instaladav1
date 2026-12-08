using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Filiais;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;
using Techub.Core.Domain.ValueObjects;

namespace Techub.BaseInstalada.Application.Filiais;

/// <summary>
/// Filiais da empresa ativa no modelo do Novo OE (bloco B02 — FIL-01):
/// <list type="bullet">
/// <item>Código da Filial no ERP (<c>codigo</c>, até 30, sem os espaços das pontas, único na empresa sem diferenciar maiúsculas, inclusive entre
/// inativas), Descrição (<c>nome</c>, até 120), Código de Terceiros (100), CNPJ válido — inclusive alfanumérico —, gravado em maiúsculas e sem
/// máscara, Inscrição Estadual (50), Cidade (100) e UF válida; todos os erros de uma vez, um por campo.</item>
/// <item>A filial nasce Ativa; a situação muda só pela inativação (permissão excluir) e pela reativação (permissão alterar), com justificativa;
/// a inativação é recusada quando a filial é usada por ciclo não encerrado (com a lista dos ciclos). Não há exclusão.</item>
/// <item>Histórico na trilha, na mesma transação da gravação: <c>criacao_filial</c>, <c>edicao_filial</c> (anterior e novo),
/// <c>inativacao_filial</c>/<c>reativacao_filial</c> (situação anterior e nova e a justificativa); evento <c>filial.alterada</c>.</item>
/// </list>
/// <see cref="ValidateForCicloAsync"/> é a conferência da filial nas NFs do ciclo (AJ-BI-03).
/// </summary>
public sealed class FilialService(
    IFilialRepository repository,
    IUnitOfWork unitOfWork,
    DirectAuditLog direct,
    DomainEventService domainEvents,
    IEntitySnapshotService snapshots,
    ICurrentBusinessUnit currentBusinessUnit,
    ICurrentUser currentUser)
{
    public const int MaxPageSize = 200;

    /// <summary>Quantos ciclos a recusa da inativação lista (o total vem num detalhe à parte).</summary>
    public const int MaxCiclosListados = 50;

    /// <summary>Índice único do código na empresa (rede de segurança da gravação simultânea).</summary>
    public const string CodigoUniqueIndex = "ux_filiais_bu_codigo";

    public static readonly IReadOnlyList<string> SortableFields = ["codigo", "nome", "cidade", "estado", "status", "created_at"];

    private static readonly string[] ChangeTrackedFields =
        ["codigo", "nome", "codigo_terceiros", "cnpj", "inscricao_estadual", "cidade", "estado", "status"];

    private int BusinessUnitId => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Empresa ativa não definida: a rota precisa de [RequirePermission].");

    // ── Consulta ─────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Listagem; situação informada e inválida = 400 no campo <c>status</c>.</summary>
    public async Task<Result<PagedResult<FilialDto>>> ListAsync(FilialListQuery query, CancellationToken cancellationToken = default)
    {
        var page = Paging.ResolvePage(query.Page);
        var pageSize = Paging.ResolvePageSize(query.PageSize, maxSize: MaxPageSize);
        var sort = query.Sort is { } s && SortableFields.Contains(s) ? s : "nome";
        if (!string.IsNullOrEmpty(query.Status) && !FilialStatus.IsValid(query.Status)) return Error.Validation(FilialMessages.StatusInvalido, "status");

        var search = NullIfEmpty(query.Search);
        var cnpjSearch = search is null ? null : NullIfEmpty(Cnpj.Normalize(search));
        var filter = new FilialListFilter(search, cnpjSearch, NullIfEmpty(query.Status), NullIfEmpty(query.Cidade),
            NullIfEmpty(query.Estado)?.ToUpperInvariant(), sort, Paging.Offset(page, pageSize), pageSize);
        var (items, total) = await repository.ListAsync(filter, cancellationToken);
        return new PagedResult<FilialDto>(items, total, page, pageSize);
    }

    public async Task<Result<FilialDto>> GetAsync(int id, CancellationToken cancellationToken = default) =>
        await repository.GetAsync(id, cancellationToken) is { } filial ? FilialDto.From(filial) : Error.NotFound(FilialMessages.NotFound);

    /// <summary>GET /api/v1/lookups/filiais: só as Ativas da empresa, rótulo "Código - Descrição" (AJ-BI-03), até 50.</summary>
    public Task<IReadOnlyList<LookupItemDto<FilialLookupMeta>>> LookupAsync(string? search, string? pageSize,
        CancellationToken cancellationToken = default) =>
        repository.LookupAsync(LookupParams.ResolveSearch(search), Math.Min(LookupParams.ResolvePageSize(pageSize), LookupParams.MaxPageSize),
            cancellationToken);

    /// <summary>
    /// Filial numa NF do ciclo (AJ-BI-03): precisa ser da empresa ativa (não excluída) e estar Ativa. Erros 400 no campo da filial
    /// (<c>filial_saida_id</c> ou <c>nf_devolucao_filial_entrada_id</c>); nulo = válida. Quem chama só confere quando o valor muda.
    /// </summary>
    public async Task<Error?> ValidateForCicloAsync(int filialId, FilialUsoCiclo uso = FilialUsoCiclo.Saida, CancellationToken cancellationToken = default)
    {
        var field = CicloField(uso);
        var filial = await repository.GetAsync(filialId, cancellationToken);
        if (filial is null) return Error.Validation(FilialMessages.CicloNaoEncontrada, field);
        if (filial.IsAtiva) return null;
        return Error.Validation(uso == FilialUsoCiclo.Saida ? FilialMessages.CicloSaidaInativa : FilialMessages.CicloEntradaInativa, field);
    }

    /// <summary>Campo do ciclo de cada uso da filial.</summary>
    public static string CicloField(FilialUsoCiclo uso) => uso == FilialUsoCiclo.Saida ? "filial_saida_id" : "nf_devolucao_filial_entrada_id";

    // ── Cadastro e edição ────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<Result<FilialDto>> CreateAsync(CreateFilialInput input, CancellationToken cancellationToken = default)
    {
        var errors = new List<ErrorDetail>();
        var codigo = ValidateCodigo(input.Codigo, errors);
        var nome = ValidateDescricao(input.Nome, errors);
        var codigoTerceiros = ValidateOptional(input.CodigoTerceiros, FilialCampos.CodigoTerceiros, FilialCampos.CodigoTerceirosField,
            Filial.CodigoTerceirosMaxLength, errors);
        var cnpj = ValidateCnpj(input.Cnpj, errors);
        var inscricao = ValidateOptional(input.InscricaoEstadual, FilialCampos.InscricaoEstadual, FilialCampos.InscricaoEstadualField,
            Filial.InscricaoEstadualMaxLength, errors);
        var cidade = ValidateOptional(input.Cidade, FilialCampos.Cidade, FilialCampos.CidadeField, Filial.CidadeMaxLength, errors);
        var uf = ValidateUf(input.Estado, errors);
        if (codigo is not null && !HasError(errors, FilialCampos.CodigoField) && await repository.ExistsCodigoAsync(codigo, null, cancellationToken))
            errors.Add(ErrorDetail.Field(FilialCampos.CodigoField, FilialMessages.CodigoRepetido));
        if (errors.Count > 0) return ValidationError(errors);

        var filial = new Filial
        {
            BusinessUnitId = BusinessUnitId,
            Codigo = codigo!,
            Nome = nome!,
            CodigoTerceiros = codigoTerceiros,
            Cnpj = cnpj,
            InscricaoEstadual = inscricao,
            Cidade = cidade,
            Estado = uf,
            Status = FilialStatus.Ativo,
        };
        var saved = await SaveAsync(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            repository.Add(filial);
            await unitOfWork.SaveChangesAsync(ct);
            repository.AddAuditLog(Audit("criacao_filial", filial.Id, null, Snapshot(filial)));
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken));
        if (saved.IsFailure) return saved.Error;
        return FilialDto.From(filial);
    }

    /// <summary>PUT/PATCH: só os campos enviados (enviado = regras da inclusão); a situação enviada é ignorada; nada mudou = nada gravado.</summary>
    public async Task<Result<FilialDto>> UpdateAsync(int id, UpdateFilialInput input, CancellationToken cancellationToken = default)
    {
        var filial = await repository.GetAsync(id, cancellationToken);
        if (filial is null) return Error.NotFound(FilialMessages.NotFound);

        var errors = new List<ErrorDetail>();
        var before = Snapshot(filial);
        var after = new AuditValues(before);
        if (input.Codigo.HasValue) after["codigo"] = ValidateCodigo(input.Codigo.Value, errors);
        if (input.Nome.HasValue) after["nome"] = ValidateDescricao(input.Nome.Value, errors);
        if (input.CodigoTerceiros.HasValue)
            after["codigo_terceiros"] = ValidateOptional(input.CodigoTerceiros.Value, FilialCampos.CodigoTerceiros, FilialCampos.CodigoTerceirosField,
                Filial.CodigoTerceirosMaxLength, errors);
        if (input.Cnpj.HasValue) after["cnpj"] = ValidateCnpj(input.Cnpj.Value, errors);
        if (input.InscricaoEstadual.HasValue)
            after["inscricao_estadual"] = ValidateOptional(input.InscricaoEstadual.Value, FilialCampos.InscricaoEstadual,
                FilialCampos.InscricaoEstadualField, Filial.InscricaoEstadualMaxLength, errors);
        if (input.Cidade.HasValue) after["cidade"] = ValidateOptional(input.Cidade.Value, FilialCampos.Cidade, FilialCampos.CidadeField, Filial.CidadeMaxLength, errors);
        if (input.Estado.HasValue) after["estado"] = ValidateUf(input.Estado.Value, errors);

        var codigo = (string?)after["codigo"];
        if (codigo is not null && !HasError(errors, FilialCampos.CodigoField) && !string.Equals(codigo, filial.Codigo, StringComparison.Ordinal)
            && await repository.ExistsCodigoAsync(codigo, id, cancellationToken))
            errors.Add(ErrorDetail.Field(FilialCampos.CodigoField, FilialMessages.CodigoRepetido));
        if (errors.Count > 0) return ValidationError(errors);

        var changedKeys = after.Where(kv => !Equals(kv.Value, before[kv.Key])).Select(kv => kv.Key).ToList();
        if (changedKeys.Count == 0) return FilialDto.From(filial);
        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && filial.Version != expectedVersion)
            return ConcurrencyConflictException.ToError();

        filial.Codigo = codigo!;
        filial.Nome = (string)after["nome"]!;
        filial.CodigoTerceiros = (string?)after["codigo_terceiros"];
        filial.Cnpj = (string?)after["cnpj"];
        filial.InscricaoEstadual = (string?)after["inscricao_estadual"];
        filial.Cidade = (string?)after["cidade"];
        filial.Estado = (string?)after["estado"];

        var oldValues = Pick(before, changedKeys);
        var newValues = Pick(after, changedKeys);
        repository.AddAuditLog(Audit("edicao_filial", id, oldValues, newValues));
        var saved = await SaveAsync(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.SaveChangesAsync(ct);
            await RegistrarAlteradaAsync(id, oldValues, newValues, ct); // bloco B10 (ABI-14): o evento na mesma transação
            return Result.Success();
        }, cancellationToken));
        if (saved.IsFailure) return saved.Error;
        return FilialDto.From(filial);
    }

    // ── Inativação e reativação ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// POST /api/v1/filiais/:id/inativar (permissão excluir): só a Ativa (senão "Transição de situação não permitida para a filial."), com
    /// justificativa; recusada (409 <c>FILIAL_EM_USO</c>, os ciclos nos detalhes) quando a filial é a de saída da NF de Envio ou a de entrada
    /// da NF de devolução de algum ciclo não encerrado.
    /// </summary>
    public async Task<Result<FilialDto>> InativarAsync(int id, FilialSituacaoInput input, CancellationToken cancellationToken = default)
    {
        var filial = await repository.GetAsync(id, cancellationToken);
        if (filial is null) return Error.NotFound(FilialMessages.NotFound);
        if (!filial.IsAtiva) return Error.Validation(FilialMessages.TransicaoNaoPermitida);
        if (ValidateJustificativa(input.Justificativa, out var justificativa) is { } invalida) return invalida;
        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && filial.Version != expectedVersion)
            return ConcurrencyConflictException.ToError();

        var (total, ciclos) = await repository.ListCiclosNaoEncerradosAsync(id, MaxCiclosListados, cancellationToken);
        if (total > 0) return EmUso(total, ciclos);

        return await MudarSituacaoAsync(filial, "inativacao_filial", f => f.Inativar(), justificativa!, cancellationToken);
    }

    /// <summary>POST /api/v1/filiais/:id/reativar (permissão alterar): só a Inativa, com justificativa.</summary>
    public async Task<Result<FilialDto>> ReativarAsync(int id, FilialSituacaoInput input, CancellationToken cancellationToken = default)
    {
        var filial = await repository.GetAsync(id, cancellationToken);
        if (filial is null) return Error.NotFound(FilialMessages.NotFound);
        if (filial.Status != FilialStatus.Inativo) return Error.Validation(FilialMessages.TransicaoNaoPermitida);
        if (ValidateJustificativa(input.Justificativa, out var justificativa) is { } invalida) return invalida;
        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && filial.Version != expectedVersion)
            return ConcurrencyConflictException.ToError();

        return await MudarSituacaoAsync(filial, "reativacao_filial", f => f.Reativar(), justificativa!, cancellationToken);
    }

    private async Task<Result<FilialDto>> MudarSituacaoAsync(Filial filial, string action, Func<Filial, bool> transicao, string justificativa,
        CancellationToken cancellationToken)
    {
        var anterior = filial.Status;
        if (!transicao(filial)) return Error.Validation(FilialMessages.TransicaoNaoPermitida);
        var oldValues = new AuditValues { ["status"] = anterior };
        var newValues = new AuditValues { ["status"] = filial.Status, ["justificativa"] = justificativa };
        repository.AddAuditLog(Audit(action, filial.Id, oldValues, newValues));
        var saved = await SaveAsync(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.SaveChangesAsync(ct);
            await RegistrarAlteradaAsync(filial.Id, oldValues, new AuditValues { ["status"] = filial.Status }, ct); // bloco B10 (ABI-14)
            return Result.Success();
        }, cancellationToken));
        if (saved.IsFailure) return saved.Error;
        return FilialDto.From(filial);
    }

    /// <summary>Recusa da inativação: a mensagem da história e os ciclos (código, situação e em qual NF) nos detalhes, até <see cref="MaxCiclosListados"/>.</summary>
    private static Error EmUso(int total, IReadOnlyList<FilialUsoCicloRow> ciclos)
    {
        var details = ciclos.Select(c => ErrorDetail.Of(
            ("code", "CICLO_NAO_ENCERRADO"),
            ("ciclo_id", c.CicloId),
            ("ciclo_codigo", c.CicloCodigo),
            ("status", c.Status),
            ("uso", c.Saida && c.Entrada ? "NF_ENVIO_E_DEVOLUCAO" : c.Saida ? "NF_ENVIO" : "NF_DEVOLUCAO"))).ToList();
        if (total > ciclos.Count) details.Add(ErrorDetail.Of(("code", "MAIS_CICLOS"), ("quantidade", total - ciclos.Count)));
        return new Error(ErrorType.Conflict, FilialMessages.EmUso, "FILIAL_EM_USO", details);
    }

    // ── Apoio ────────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Evento <c>filial.alterada</c> na transação da operação (bloco B10, ABI-14: falha no evento = a operação é desfeita).</summary>
    private async Task RegistrarAlteradaAsync(int id, AuditValues oldValues, AuditValues newValues, CancellationToken cancellationToken)
    {
        var changes = FieldChanges.Compute(oldValues, newValues, ChangeTrackedFields);
        if (changes.Count == 0) return;
        var payload = EventPayload.FromSnapshot(await snapshots.FilialAsync(id, cancellationToken));
        payload["camposAlterados"] = FieldChanges.FieldNames(changes);
        payload["changes"] = FieldChanges.ToJson(changes);
        await domainEvents.AddAsync(new DomainEventRequest("filial.alterada", "filial", id)
        {
            BusinessUnitId = BusinessUnitId,
            ActorUserId = currentUser.Id,
            Payload = payload,
        }, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private static string? ValidateCodigo(string? raw, List<ErrorDetail> errors) =>
        Required(raw, FilialCampos.Codigo, FilialCampos.CodigoField, Filial.CodigoMaxLength, errors);

    private static string? ValidateDescricao(string? raw, List<ErrorDetail> errors) =>
        Required(raw, FilialCampos.Descricao, FilialCampos.DescricaoField, Filial.DescricaoMaxLength, errors);

    private static string? Required(string? raw, string label, string field, int max, List<ErrorDetail> errors)
    {
        var value = raw?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            errors.Add(ErrorDetail.Field(field, FilialMessages.Obrigatorio(label)));
            return null;
        }
        if (value.Length > max) errors.Add(ErrorDetail.Field(field, FilialMessages.Maximo(label, max)));
        return value;
    }

    private static string? ValidateOptional(string? raw, string label, string field, int max, List<ErrorDetail> errors)
    {
        var value = Filial.TextoOuNulo(raw);
        if (value is not null && value.Length > max) errors.Add(ErrorDetail.Field(field, FilialMessages.Maximo(label, max)));
        return value;
    }

    /// <summary>CNPJ: sem máscara e em maiúsculas; informado, precisa ser válido (dígitos verificadores, numérico ou alfanumérico).</summary>
    private static string? ValidateCnpj(string? raw, List<ErrorDetail> errors)
    {
        var value = NullIfEmpty(Cnpj.Normalize(raw));
        if (value is not null && !Cnpj.IsValid(value)) errors.Add(ErrorDetail.Field(FilialCampos.CnpjField, FilialMessages.CnpjInvalido));
        return value;
    }

    private static string? ValidateUf(string? raw, List<ErrorDetail> errors)
    {
        var value = Filial.UfOuNulo(raw);
        if (value is not null && !Filial.UfValida(value)) errors.Add(ErrorDetail.Field(FilialCampos.UfField, FilialMessages.UfInvalida));
        return value;
    }

    private static Error? ValidateJustificativa(string? raw, out string? justificativa)
    {
        justificativa = raw?.Trim();
        if (string.IsNullOrEmpty(justificativa))
            return Error.Validation(FilialMessages.JustificativaObrigatoria, FilialCampos.JustificativaField);
        return justificativa.Length > Filial.JustificativaMaxLength
            ? Error.Validation(FilialMessages.Maximo(FilialCampos.Justificativa, Filial.JustificativaMaxLength), FilialCampos.JustificativaField)
            : null;
    }

    private static bool HasError(List<ErrorDetail> errors, string field) => errors.Any(e => Equals(e["field"], field));

    /// <summary>Os campos da filial na trilha.</summary>
    private static AuditValues Snapshot(Filial f) => new()
    {
        ["codigo"] = f.Codigo,
        ["nome"] = f.Nome,
        ["codigo_terceiros"] = f.CodigoTerceiros,
        ["cnpj"] = f.Cnpj,
        ["inscricao_estadual"] = f.InscricaoEstadual,
        ["cidade"] = f.Cidade,
        ["estado"] = f.Estado,
        ["status"] = f.Status,
    };

    private static AuditValues Pick(AuditValues source, IEnumerable<string> keys) =>
        new(keys.Select(k => new KeyValuePair<string, object?>(k, source[k])));

    private Domain.Auditoria.AuditLog Audit(string action, int filialId, AuditValues? oldValues, AuditValues? newValues) =>
        direct.FromEntry(new AuditEntry(action, "filiais", AuditResult.Success)
        {
            ActorUserId = currentUser.Id,
            BusinessUnitId = BusinessUnitId,
            RecordId = filialId,
            OldValues = oldValues,
            NewValues = newValues,
        });

    private static Error ValidationError(List<ErrorDetail> errors) =>
        new(ErrorType.Validation, (string)errors[0]["message"]!, Details: errors);

    /// <summary>Corrida com o índice único do código = a mensagem da unicidade no campo; concorrência = o conflito de edição.</summary>
    private static async Task<Result> SaveAsync(Func<Task<Result>> save)
    {
        try
        {
            return await save();
        }
        catch (UniqueConstraintViolationException ex) when (ex.IndexName == CodigoUniqueIndex)
        {
            return Error.Validation(FilialMessages.CodigoRepetido, FilialCampos.CodigoField);
        }
        catch (ConcurrencyConflictException)
        {
            return ConcurrencyConflictException.ToError();
        }
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
