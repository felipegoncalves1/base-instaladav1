using System.Globalization;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;
using Techub.Core.Domain.ValueObjects;

namespace Techub.BaseInstalada.Application.Empresas;

/// <summary>
/// Empresas (Tenant do Novo OE; tabela <c>business_units</c>) — só do administrador global (a rota confere o privilégio):
/// <list type="bullet">
/// <item><b>EMP-01:</b> cadastro com os campos do OE (código até 10 alfanuméricos em maiúsculas, único em qualquer situação; nome até 255;
/// razão social; CNPJ válido — inclusive alfanumérico —, sem máscara e único; descrição até 1000; vigência; administrador só informativo),
/// sempre Ativa, com a trilha <c>criacao_empresa</c>.</item>
/// <item><b>EMP-02:</b> edição com a trava do código (só sem registro vinculado — ou listada no relatório de código antes da conversão, EMP-05),
/// CNPJ fixo depois de gravado (outro CNPJ enviado é ignorado), situação nunca alterada pela edição, Encerrada somente leitura, histórico
/// campo a campo (<c>edicao_empresa</c>) e concorrência pela versão.</item>
/// <item><b>EMP-03:</b> bloquear, inativar, reativar e encerrar, com justificativa e a trava da inativação/encerramento
/// (<c>alteracao_situacao_empresa</c>).</item>
/// <item><b>EMP-04:</b> lista com busca (código ou nome), CNPJ e situações, paginação e ordenação; detalhe.</item>
/// </list>
/// A trilha entra na mesma transação da gravação (<see cref="DirectAuditLog"/>), com a empresa em <c>business_unit_id</c>. Não há exclusão.
/// </summary>
public sealed class EmpresaService(
    IEmpresaRepository repository,
    IUnitOfWork unitOfWork,
    DirectAuditLog direct,
    ICurrentUser currentUser)
{
    public const int MaxPageSize = 100;

    public static readonly IReadOnlyList<string> SortableFields =
        ["code", "name", "razao_social", "cnpj", "data_inicio_vigencia", "data_fim_vigencia", "status", "created_at"];

    public const string SituacaoInvalida = "Situação inválida.";

    // ── Consulta (EMP-04) ────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<Result<PagedResult<EmpresaListItemDto>>> ListAsync(EmpresaListQuery query, CancellationToken cancellationToken = default)
    {
        var page = Paging.ResolvePage(query.Page);
        var pageSize = Paging.ResolvePageSize(query.PageSize, defaultSize: 15, maxSize: MaxPageSize);
        var statuses = (query.Status ?? [])
            .SelectMany(s => s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Select(s => s.ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (statuses.Any(s => !EmpresaStatus.IsValid(s))) return Error.Validation(SituacaoInvalida, "status");

        var sort = query.Sort is { } s && SortableFields.Contains(s) ? s : "name";
        var descending = string.Equals(query.Order, "desc", StringComparison.OrdinalIgnoreCase);
        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        var cnpj = string.IsNullOrWhiteSpace(query.Cnpj) ? null : NullIfEmpty(Cnpj.Normalize(query.Cnpj));
        var (items, total) = await repository.ListAsync(
            new EmpresaListFilter(search, cnpj, statuses, sort, descending, Paging.Offset(page, pageSize), pageSize), cancellationToken);
        return new PagedResult<EmpresaListItemDto>(items, total, page, pageSize);
    }

    public async Task<Result<EmpresaDto>> GetAsync(int id, CancellationToken cancellationToken = default) =>
        await repository.FindAsync(id, cancellationToken) is { } empresa
            ? await ToDtoAsync(empresa, cancellationToken)
            : Error.NotFound(EmpresaMessages.NaoEncontrada);

    // ── Cadastro (EMP-01) ────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<Result<EmpresaDto>> CreateAsync(EmpresaInput input, CancellationToken cancellationToken = default)
    {
        var errors = new List<ErrorDetail>();
        var code = ValidateCode(input.Code, errors);
        var values = await ValidateCommonAsync(input, errors, cnpjRequired: true, cancellationToken);
        if (errors.Count > 0) return ValidationError(errors);

        if (await repository.CodeTakenAsync(code!, null, cancellationToken))
            errors.Add(ErrorDetail.Field(EmpresaCampos.CodigoField, EmpresaMessages.CodigoRepetido));
        if (await repository.CnpjTakenAsync(values.Cnpj!, null, cancellationToken))
            errors.Add(ErrorDetail.Field(EmpresaCampos.CnpjField, EmpresaMessages.CnpjRepetido));
        if (errors.Count > 0) return ValidationError(errors);

        var empresa = new BusinessUnit
        {
            Code = code!,
            Name = values.Name!,
            RazaoSocial = values.RazaoSocial,
            Cnpj = values.Cnpj,
            Descricao = values.Descricao,
            DataInicioVigencia = values.DataInicio,
            DataFimVigencia = values.DataFim,
            AdministradorUserId = values.AdministradorUserId,
            Status = EmpresaStatus.Ativa,
        };

        var saved = await SaveOrDuplicateAsync(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            repository.Add(empresa);
            await unitOfWork.SaveChangesAsync(ct);
            repository.AddAuditLog(Audit("criacao_empresa", empresa.Id, null, Snapshot(empresa)));
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken));
        if (saved.IsFailure) return saved.Error;
        return await ToDtoAsync(empresa, cancellationToken);
    }

    // ── Edição (EMP-02) ──────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<Result<EmpresaDto>> UpdateAsync(int id, EmpresaInput input, CancellationToken cancellationToken = default)
    {
        var empresa = await repository.FindAsync(id, cancellationToken);
        if (empresa is null) return Error.NotFound(EmpresaMessages.NaoEncontrada);
        if (empresa.IsEncerrada) return Error.Validation(EmpresaMessages.EncerradaSomenteLeitura);

        var errors = new List<ErrorDetail>();
        var code = ValidateCode(input.Code, errors);
        // CNPJ: editável só enquanto vazio (empresa convertida); depois de gravado, o enviado é ignorado.
        var cnpjEditavel = string.IsNullOrEmpty(empresa.Cnpj);
        var values = await ValidateCommonAsync(input, errors, cnpjRequired: cnpjEditavel, cancellationToken);
        if (errors.Count > 0) return ValidationError(errors);

        var codeChanged = !string.Equals(code, empresa.Code, StringComparison.Ordinal);
        if (codeChanged && !await CodigoEditavelAsync(empresa, cancellationToken))
            return Error.Validation(EmpresaMessages.CodigoTravado, EmpresaCampos.CodigoField);
        if (codeChanged && await repository.CodeTakenAsync(code!, empresa.Id, cancellationToken))
            errors.Add(ErrorDetail.Field(EmpresaCampos.CodigoField, EmpresaMessages.CodigoRepetido));
        if (cnpjEditavel && await repository.CnpjTakenAsync(values.Cnpj!, empresa.Id, cancellationToken))
            errors.Add(ErrorDetail.Field(EmpresaCampos.CnpjField, EmpresaMessages.CnpjRepetido));
        if (errors.Count > 0) return ValidationError(errors);

        var before = Snapshot(empresa);
        var after = new AuditValues(before)
        {
            ["code"] = code,
            ["name"] = values.Name,
            ["razao_social"] = values.RazaoSocial,
            ["cnpj"] = cnpjEditavel ? values.Cnpj : empresa.Cnpj,
            ["descricao"] = values.Descricao,
            ["data_inicio_vigencia"] = DateText(values.DataInicio),
            ["data_fim_vigencia"] = DateText(values.DataFim),
            ["administrador_user_id"] = values.AdministradorUserId,
        };
        var changedKeys = after.Where(kv => !Equals(kv.Value, before[kv.Key])).Select(kv => kv.Key).ToList();
        if (changedKeys.Count == 0) return await ToDtoAsync(empresa, cancellationToken);

        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && empresa.Version != expectedVersion)
            return ConflitoEdicao;

        empresa.Code = code!;
        empresa.Name = values.Name!;
        empresa.RazaoSocial = values.RazaoSocial;
        if (cnpjEditavel) empresa.Cnpj = values.Cnpj;
        empresa.Descricao = values.Descricao;
        empresa.DataInicioVigencia = values.DataInicio;
        empresa.DataFimVigencia = values.DataFim;
        empresa.AdministradorUserId = values.AdministradorUserId;

        var oldValues = new AuditValues(changedKeys.Select(k => new KeyValuePair<string, object?>(k, before[k])));
        var newValues = new AuditValues(changedKeys.Select(k => new KeyValuePair<string, object?>(k, after[k])));
        repository.AddAuditLog(Audit("edicao_empresa", empresa.Id, oldValues, newValues));
        var saved = await SaveOrDuplicateAsync(async () =>
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
        if (saved.IsFailure) return saved.Error;
        return await ToDtoAsync(empresa, cancellationToken);
    }

    // ── Situação (EMP-03) ────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<Result<EmpresaDto>> AlterarSituacaoAsync(int id, EmpresaSituacaoInput input, CancellationToken cancellationToken = default)
    {
        var empresa = await repository.FindAsync(id, cancellationToken);
        if (empresa is null) return Error.NotFound(EmpresaMessages.NaoEncontrada);

        var acao = input.Acao?.Trim().ToUpperInvariant();
        var destino = acao is not null && EmpresaAcao.IsValid(acao) ? EmpresaAcao.Destino(acao, empresa.Status) : null;
        if (destino is null) return Error.Validation(EmpresaMessages.TransicaoNaoPermitida, EmpresaCampos.AcaoField);

        var justificativa = input.Justificativa?.Trim();
        if (string.IsNullOrEmpty(justificativa))
            return Error.Validation(EmpresaMessages.JustificativaObrigatoria, EmpresaCampos.JustificativaField);
        if (justificativa.Length > BusinessUnit.JustificativaMaxLength)
            return Error.Validation(EmpresaMessages.Maximo(EmpresaCampos.Justificativa, BusinessUnit.JustificativaMaxLength), EmpresaCampos.JustificativaField);

        if (EmpresaAcao.TemTrava(acao!))
        {
            var trava = await repository.CountActiveRecordsAsync(empresa.Id, cancellationToken);
            if (!trava.Vazia)
                return Error.Conflict(string.Format(CultureInfo.InvariantCulture, EmpresaMessages.Trava, EmpresaAcao.Participio(acao!),
                    trava.Clientes, trava.Projetos, trava.Contratos, trava.Ativos, trava.Ciclos));
        }

        var anterior = empresa.Status;
        empresa.Status = destino;
        repository.AddAuditLog(Audit("alteracao_situacao_empresa", empresa.Id,
            new AuditValues { ["status"] = anterior },
            new AuditValues { ["status"] = destino, ["acao"] = acao, ["justificativa"] = justificativa }));
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return ConflitoEdicao;
        }
        return await ToDtoAsync(empresa, cancellationToken);
    }

    // ── Apoio ────────────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Conflito de edição com a mensagem da EMP-02 (código <c>CONCURRENCY_CONFLICT</c>, para a tela oferecer "Recarregar").</summary>
    public static Error ConflitoEdicao => new(ErrorType.Conflict, EmpresaMessages.ConflitoEdicao, ConcurrencyConflictException.Code);

    /// <summary>
    /// O código pode mudar? Só sem registro vinculado; até a conversão das BUs rodar (EMP-05), também a empresa listada no relatório de
    /// tamanhos e formatos do código (Anexo A, item 12). Depois da conversão, a trava volta.
    /// </summary>
    public async Task<bool> CodigoEditavelAsync(BusinessUnit empresa, CancellationToken cancellationToken)
    {
        if (empresa.IsEncerrada) return false;
        if (!await repository.HasLinkedRecordsAsync(empresa.Id, cancellationToken)) return true;
        if (await repository.FindConversaoMarcaAsync(cancellationToken) is not null) return false;
        return CodigoRelatorio.Gerar(await repository.ListCadastroAsync(cancellationToken)).Any(i => i.Id == empresa.Id);
    }

    private async Task<EmpresaDto> ToDtoAsync(BusinessUnit e, CancellationToken cancellationToken)
    {
        var administrador = e.AdministradorUserId is { } adminId ? await repository.FindUserNameAsync(adminId, cancellationToken) : null;
        return new EmpresaDto(e.Id, e.Code, e.Name, e.RazaoSocial, e.Cnpj, e.Descricao, e.DataInicioVigencia, e.DataFimVigencia,
            e.AdministradorUserId, administrador, e.Status, e.CreatedAt, e.UpdatedAt, e.Version,
            await CodigoEditavelAsync(e, cancellationToken),
            !e.IsEncerrada && string.IsNullOrEmpty(e.Cnpj),
            EmpresaAcao.Possiveis(e.Status));
    }

    private sealed record CommonValues(string? Name, string? RazaoSocial, string? Cnpj, string? Descricao, DateTime? DataInicio, DateTime? DataFim,
        int? AdministradorUserId);

    /// <summary>Código: obrigatório, até 10, só letras e números; gravado em maiúsculas.</summary>
    private static string? ValidateCode(string? raw, List<ErrorDetail> errors)
    {
        var code = raw?.Trim();
        if (string.IsNullOrEmpty(code))
        {
            errors.Add(ErrorDetail.Field(EmpresaCampos.CodigoField, EmpresaMessages.Obrigatorio(EmpresaCampos.Codigo)));
            return null;
        }
        if (code.Length > BusinessUnit.CodigoMaxLength)
            errors.Add(ErrorDetail.Field(EmpresaCampos.CodigoField, EmpresaMessages.Maximo(EmpresaCampos.Codigo, BusinessUnit.CodigoMaxLength)));
        else if (!BusinessUnit.CodigoAlfanumerico(code))
            errors.Add(ErrorDetail.Field(EmpresaCampos.CodigoField, EmpresaMessages.CodigoAlfanumerico));
        return BusinessUnit.NormalizarCodigo(code);
    }

    /// <summary>Os demais campos da EMP-01 (todos os erros de uma vez, um por campo).</summary>
    private async Task<CommonValues> ValidateCommonAsync(EmpresaInput input, List<ErrorDetail> errors, bool cnpjRequired,
        CancellationToken cancellationToken)
    {
        var name = Required(input.Name, EmpresaCampos.Nome, EmpresaCampos.NomeField, BusinessUnit.NomeMaxLength, errors);
        var razao = Required(input.RazaoSocial, EmpresaCampos.RazaoSocial, EmpresaCampos.RazaoSocialField, BusinessUnit.RazaoSocialMaxLength, errors);

        string? cnpj = null;
        if (cnpjRequired)
        {
            cnpj = NullIfEmpty(Cnpj.Normalize(input.Cnpj));
            if (cnpj is null) errors.Add(ErrorDetail.Field(EmpresaCampos.CnpjField, EmpresaMessages.Obrigatorio(EmpresaCampos.Cnpj)));
            else if (!Cnpj.IsValid(cnpj)) errors.Add(ErrorDetail.Field(EmpresaCampos.CnpjField, EmpresaMessages.CnpjInvalido));
        }

        var descricao = NullIfEmpty(input.Descricao?.Trim());
        if (descricao is { Length: > BusinessUnit.DescricaoMaxLength })
            errors.Add(ErrorDetail.Field(EmpresaCampos.DescricaoField, EmpresaMessages.Maximo(EmpresaCampos.Descricao, BusinessUnit.DescricaoMaxLength)));

        DateTime? inicio = null;
        if (string.IsNullOrWhiteSpace(input.DataInicioVigencia))
            errors.Add(ErrorDetail.Field(EmpresaCampos.DataInicioField, EmpresaMessages.Obrigatorio(EmpresaCampos.DataInicio)));
        else if ((inicio = ParseDate(input.DataInicioVigencia)) is null)
            errors.Add(ErrorDetail.Field(EmpresaCampos.DataInicioField, string.Format(CultureInfo.InvariantCulture, EmpresaMessages.DataInvalida, EmpresaCampos.DataInicio)));

        DateTime? fim = null;
        if (!string.IsNullOrWhiteSpace(input.DataFimVigencia))
        {
            fim = ParseDate(input.DataFimVigencia);
            if (fim is null)
                errors.Add(ErrorDetail.Field(EmpresaCampos.DataFimField, string.Format(CultureInfo.InvariantCulture, EmpresaMessages.DataInvalida, EmpresaCampos.DataFim)));
            else if (inicio is not null && fim < inicio)
                errors.Add(ErrorDetail.Field(EmpresaCampos.DataFimField, EmpresaMessages.VigenciaInvalida));
        }

        var administrador = input.AdministradorUserId is > 0 ? input.AdministradorUserId : null;
        if (input.AdministradorUserId is { } adminId && (adminId <= 0 || await repository.FindUserNameAsync(adminId, cancellationToken) is null))
            errors.Add(ErrorDetail.Field(EmpresaCampos.AdministradorField, EmpresaMessages.AdministradorNaoEncontrado));

        return new CommonValues(name, razao, cnpj, descricao, inicio, fim, administrador);
    }

    private static string? Required(string? raw, string label, string field, int max, List<ErrorDetail> errors)
    {
        var value = raw?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            errors.Add(ErrorDetail.Field(field, EmpresaMessages.Obrigatorio(label)));
            return null;
        }
        if (value.Length > max) errors.Add(ErrorDetail.Field(field, EmpresaMessages.Maximo(label, max)));
        return value;
    }

    /// <summary>Data da tela: "AAAA-MM-DD" (ou o começo de um ISO "AAAA-MM-DDT..."), data de calendário válida.</summary>
    public static DateTime? ParseDate(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.Length > 10 && text[10] == 'T') text = text[..10];
        return DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    private static string? DateText(DateTime? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Os campos da empresa na trilha (datas DATE como "AAAA-MM-DD").</summary>
    private static AuditValues Snapshot(BusinessUnit e) => new()
    {
        ["code"] = e.Code,
        ["name"] = e.Name,
        ["razao_social"] = e.RazaoSocial,
        ["cnpj"] = e.Cnpj,
        ["descricao"] = e.Descricao,
        ["data_inicio_vigencia"] = DateText(e.DataInicioVigencia),
        ["data_fim_vigencia"] = DateText(e.DataFimVigencia),
        ["administrador_user_id"] = e.AdministradorUserId,
        ["status"] = e.Status,
    };

    private Domain.Auditoria.AuditLog Audit(string action, int empresaId, AuditValues? oldValues, AuditValues? newValues) =>
        direct.FromEntry(new AuditEntry(action, "business_units", AuditResult.Success)
        {
            ActorUserId = currentUser.Id,
            BusinessUnitId = empresaId,
            RecordId = empresaId,
            OldValues = oldValues,
            NewValues = newValues,
        });

    private static Error ValidationError(List<ErrorDetail> errors) =>
        new(ErrorType.Validation, (string)errors[0]["message"]!, Details: errors);

    /// <summary>Corrida com os índices únicos de código/CNPJ = a mensagem da unicidade no campo; concorrência = o conflito da EMP-02.</summary>
    private static async Task<Result> SaveOrDuplicateAsync(Func<Task<Result>> save)
    {
        try
        {
            return await save();
        }
        catch (UniqueConstraintViolationException ex) when (ex.IndexName == "business_units_code_unique")
        {
            return Error.Validation(EmpresaMessages.CodigoRepetido, EmpresaCampos.CodigoField);
        }
        catch (UniqueConstraintViolationException ex) when (ex.IndexName == "business_units_cnpj_unique")
        {
            return Error.Validation(EmpresaMessages.CnpjRepetido, EmpresaCampos.CnpjField);
        }
        catch (ConcurrencyConflictException)
        {
            return ConflitoEdicao;
        }
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
