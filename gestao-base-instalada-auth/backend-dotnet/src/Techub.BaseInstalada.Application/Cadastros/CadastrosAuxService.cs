using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Comum;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Cadastros;

/// <summary>
/// Catálogo de equipamentos da empresa ativa (Épico 3):
/// <list type="bullet">
/// <item><b>CAT-01</b> — Fabricante, Tecnologia de Equipamento e Tipo de Ativo: nome até 120, único na empresa pela forma normalizada, inclusive
/// entre os Inativos; Código de Terceiros até 120; nasce Ativo; a situação muda só pela inativação (permissão excluir) e pela reativação (permissão
/// alterar), com justificativa; não há exclusão.</item>
/// <item><b>CAT-02</b> — Modelo: Fabricante, Tecnologia e Tipo de Ativo Ativos da empresa na inclusão e na troca; nome até 120 (pode repetir); Part
/// Number até 60, único na empresa e imutável depois de gravado; Código do Produto até 40, único na empresa, que muda só enquanto o Modelo não está em
/// uso (o mesmo vale para Fabricante, Tecnologia e Tipo de Ativo); Descrição até 500; inativação e reativação.</item>
/// <item><b>Até a conversão (CAT-05)</b>: as regras de unicidade e de tamanho valem para o valor incluído ou alterado — o já gravado e não alterado é
/// aceito; o Part Number e o Código do Produto listados no relatório de verificação podem ser corrigidos (este, mesmo no Modelo em uso).</item>
/// </list>
/// Erros todos de uma vez, um por campo. Trilha pela transação da gravação (<c>criacao_*</c>, <c>edicao_*</c> com anterior e novo,
/// <c>inativacao_*</c>/<c>reativacao_*</c> com a justificativa), que o histórico genérico mostra.
/// </summary>
public sealed class CadastrosAuxService(
    ICadastroRepository repository,
    IUnitOfWork unitOfWork,
    DirectAuditLog direct,
    DomainEventService domainEvents,
    IEntitySnapshotService snapshots,
    CatalogoReplicaService replica,
    ICurrentBusinessUnit currentBusinessUnit,
    ICurrentUser currentUser)
{
    public static readonly IReadOnlyList<string> SortableFields = ["nome", "status", "created_at", "codigo_terceiros"];
    public static readonly IReadOnlyList<string> ModeloSortableFields =
        ["nome", "status", "created_at", "fabricante_id", "tecnologia_id", "tipo_ativo_id", "part_number", "codigo_produto"];

    private static readonly string[] ModeloGenericFields = ["fabricante_id", "tecnologia_id", "tipo_ativo_id", "nome", "descricao"];

    private int BusinessUnitId => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Empresa ativa não definida: a rota precisa de [RequirePermission].");

    // ── Fabricantes, tecnologias e tipos de ativo (CAT-01) ───────────────────────────────────────────────────────────

    public async Task<PagedResult<CadastroSimplesListItemDto>> ListAsync(CadastroTipo tipo, CadastroListQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = Paging.ResolvePage(query.Page);
        var pageSize = Paging.ResolvePageSize(query.PageSize);
        var sort = query.Sort is { } s && SortableFields.Contains(s) ? s : "nome";
        var filter = new CadastroListFilter(NullIfEmpty(query.Search), NullIfEmpty(query.Status), sort, Paging.Offset(page, pageSize), pageSize);
        var (items, total) = await repository.ListAsync(tipo, filter, cancellationToken);
        return new PagedResult<CadastroSimplesListItemDto>(items, total, page, pageSize);
    }

    public async Task<Result<CadastroSimplesListItemDto>> GetAsync(CadastroTipo tipo, int id, CancellationToken cancellationToken = default) =>
        await repository.GetAsync(tipo, id, cancellationToken) is { } cadastro
            ? CadastroSimplesListItemDto.From(cadastro)
            : Error.NotFound(CadastroMessages.NotFound);

    /// <summary>POST: nasce Ativo; com "Replicar também para" (<see cref="CadastroSimplesCreateInput.ReplicarPara"/>), a réplica roda depois da origem gravada.</summary>
    public async Task<Result<CadastroCriadoDto>> CreateAsync(CadastroTipo tipo, CadastroSimplesCreateInput input,
        CancellationToken cancellationToken = default)
    {
        var errors = new List<ErrorDetail>();
        var nome = Required(input.Nome, CadastroMessages.Nome, CadastroCampos.Nome, CatalogoRegras.NomeMaxLength, errors);
        var codigo = Optional(input.CodigoTerceiros, CadastroMessages.CodigoTerceiros, CadastroCampos.CodigoTerceiros,
            CatalogoRegras.CodigoTerceirosMaxLength, errors);
        if (nome is not null && !HasError(errors, CadastroCampos.Nome) && await NomeRepetidoAsync(tipo, nome, null, cancellationToken))
            errors.Add(ErrorDetail.Field(CadastroCampos.Nome, tipo.NomeRepetido));
        if (errors.Count > 0) return ValidationError(errors);

        var businessUnitId = BusinessUnitId;
        var cadastro = tipo.Novo().Preencher(businessUnitId, nome!, codigo);
        var saved = await SaveAsync(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            repository.Add(cadastro);
            await unitOfWork.SaveChangesAsync(ct);
            repository.AddAuditLog(Audit($"criacao_{tipo.Table}", tipo.Table, cadastro.Id, null, new AuditValues
            {
                ["business_unit_id"] = businessUnitId,
                ["nome"] = cadastro.Nome,
                ["codigo_terceiros"] = cadastro.CodigoTerceiros,
                ["status"] = CadastroStatus.Ativo,
            }));
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken), tipo);
        if (saved.IsFailure) return saved.Error;

        if (input.ReplicarPara is not { Count: > 0 } destinos) return new CadastroCriadoDto(cadastro.Id);
        var replicado = await replica.ReplicarSimplesAsync(tipo, cadastro.Id, destinos, cancellationToken);
        return new CadastroCriadoDto(cadastro.Id, replicado.IsSuccess ? replicado.Value : []);
    }

    /// <summary>PUT/PATCH: só os campos enviados; cada um conferido no valor alterado; a situação enviada é ignorada; nada mudou = nada gravado.</summary>
    public async Task<Result<CadastroSimplesListItemDto>> UpdateAsync(CadastroTipo tipo, int id, CadastroSimplesUpdateInput input,
        CancellationToken cancellationToken = default)
    {
        var cadastro = await repository.GetAsync(tipo, id, cancellationToken);
        if (cadastro is null) return Error.NotFound(CadastroMessages.NotFound);

        var errors = new List<ErrorDetail>();
        var before = new AuditValues { ["nome"] = cadastro.Nome, ["codigo_terceiros"] = cadastro.CodigoTerceiros };
        var after = new AuditValues(before);
        if (input.Nome.HasValue && !string.Equals(input.Nome.Value?.Trim(), cadastro.Nome, StringComparison.Ordinal))
        {
            var nome = Required(input.Nome.Value, CadastroMessages.Nome, CadastroCampos.Nome, CatalogoRegras.NomeMaxLength, errors);
            if (nome is not null && !HasError(errors, CadastroCampos.Nome) && await NomeRepetidoAsync(tipo, nome, id, cancellationToken))
                errors.Add(ErrorDetail.Field(CadastroCampos.Nome, tipo.NomeRepetido));
            after["nome"] = nome;
        }
        if (input.CodigoTerceiros.HasValue && !string.Equals(CatalogoRegras.TextoOuNulo(input.CodigoTerceiros.Value), cadastro.CodigoTerceiros,
                StringComparison.Ordinal))
            after["codigo_terceiros"] = Optional(input.CodigoTerceiros.Value, CadastroMessages.CodigoTerceiros, CadastroCampos.CodigoTerceiros,
                CatalogoRegras.CodigoTerceirosMaxLength, errors);
        if (errors.Count > 0) return ValidationError(errors);

        var changed = after.Where(kv => !Equals(kv.Value, before[kv.Key])).Select(kv => kv.Key).ToList();
        if (changed.Count == 0) return CadastroSimplesListItemDto.From(cadastro);

        cadastro.Nome = (string)after["nome"]!;
        cadastro.CodigoTerceiros = (string?)after["codigo_terceiros"];
        repository.AddAuditLog(Audit($"edicao_{tipo.Table}", tipo.Table, id, Pick(before, changed), Pick(after, changed)));
        // Bloco B10 (ABI-14): o evento na mesma transação da gravação (falha no evento = nada fica).
        var saved = await SaveAsync(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.SaveChangesAsync(ct);
            // Evento só para o código de terceiros (como antes: nome e situação destes cadastros não têm evento).
            if (changed.Contains("codigo_terceiros"))
            {
                var anterior = (string?)before["codigo_terceiros"];
                var novo = cadastro.CodigoTerceiros;
                var payload = EventPayload.FromSnapshot(await SnapshotAsync(tipo, id, ct));
                payload["codigoTerceirosAnterior"] = anterior;
                payload["codigoTerceirosNovo"] = novo;
                payload["changes"] = FieldChanges.ToJson([new FieldChange("codigo_terceiros", anterior, novo)]);
                await RegistrarAsync($"{tipo.Aggregate}.codigo_terceiros_alterado", tipo.Aggregate, id, payload, ct);
                await unitOfWork.SaveChangesAsync(ct);
            }
            return Result.Success();
        }, cancellationToken), tipo);
        if (saved.IsFailure) return saved.Error;
        return CadastroSimplesListItemDto.From(cadastro);
    }

    /// <summary>POST .../:id/inativar (permissão excluir): só o Ativo, com justificativa; o cadastro continua nas consultas (sai das opções).</summary>
    public Task<Result<CadastroSimplesListItemDto>> InativarAsync(CadastroTipo tipo, int id, CatalogoSituacaoInput input,
        CancellationToken cancellationToken = default) =>
        MudarSituacaoSimplesAsync(tipo, id, input, $"inativacao_{tipo.Table}", c => c.Inativar(), cancellationToken);

    /// <summary>POST .../:id/reativar (permissão alterar): só o Inativo, com justificativa.</summary>
    public Task<Result<CadastroSimplesListItemDto>> ReativarAsync(CadastroTipo tipo, int id, CatalogoSituacaoInput input,
        CancellationToken cancellationToken = default) =>
        MudarSituacaoSimplesAsync(tipo, id, input, $"reativacao_{tipo.Table}", c => c.Reativar(), cancellationToken);

    private async Task<Result<CadastroSimplesListItemDto>> MudarSituacaoSimplesAsync(CadastroTipo tipo, int id, CatalogoSituacaoInput input,
        string action, Func<ICadastroSimples, bool> transicao, CancellationToken cancellationToken)
    {
        var cadastro = await repository.GetAsync(tipo, id, cancellationToken);
        if (cadastro is null) return Error.NotFound(CadastroMessages.NotFound);
        var anterior = cadastro.Status;
        if (!transicao(cadastro)) return Error.Validation(tipo.TransicaoNaoPermitida);
        if (ValidateJustificativa(input.Justificativa, out var justificativa) is { } invalida)
        {
            cadastro.Status = anterior;
            return invalida;
        }

        repository.AddAuditLog(Audit(action, tipo.Table, id, new AuditValues { ["status"] = anterior },
            new AuditValues { ["status"] = cadastro.Status, ["justificativa"] = justificativa }));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return CadastroSimplesListItemDto.From(cadastro);
    }

    /// <summary>GET /api/v1/lookups/{fabricantes,tecnologias,tipos-ativo}: só os Ativos, <c>{ id, label: nome, meta: { codigo_terceiros } }</c>.</summary>
    public Task<IReadOnlyList<LookupItemDto<CadastroLookupMeta>>> LookupAsync(CadastroTipo tipo, string? search, string? pageSize,
        CancellationToken cancellationToken = default) =>
        repository.LookupAsync(tipo, LookupParams.ResolveSearch(search), LookupParams.ResolvePageSize(pageSize), cancellationToken);

    // ── Modelos de ativo (CAT-02) ────────────────────────────────────────────────────────────────────────────────────

    public async Task<PagedResult<ModeloAtivoDto>> ListModelosAsync(ModeloAtivoListQuery query, CancellationToken cancellationToken = default)
    {
        var page = Paging.ResolvePage(query.Page);
        var pageSize = Paging.ResolvePageSize(query.PageSize);
        var sort = query.Sort is { } s && ModeloSortableFields.Contains(s) ? s : "nome";
        var filter = new ModeloAtivoListFilter(NullIfEmpty(query.Search), NullIfEmpty(query.Status), NonZero(query.FabricanteId),
            NonZero(query.TecnologiaId), NonZero(query.TipoAtivoId), sort, Paging.Offset(page, pageSize), pageSize);
        var (items, total) = await repository.ListModelosAsync(filter, cancellationToken);
        return new PagedResult<ModeloAtivoDto>(items, total, page, pageSize);
    }

    /// <summary>Detalhe com "em uso" e as travas da edição (Part Number, Código do Produto e as relações), com o motivo.</summary>
    public async Task<Result<ModeloAtivoDetailDto>> GetModeloAsync(int id, CancellationToken cancellationToken = default)
    {
        if (await repository.GetModeloDetailAsync(id, cancellationToken) is not { } modelo) return Error.NotFound(CadastroMessages.ModeloNotFound);
        var emUso = await repository.ModeloEmUsoAsync(id, cancellationToken);
        var excecao = modelo.PartNumber is not null || emUso ? await ExcecaoDoRelatorioAsync(id, cancellationToken) : ExcecaoRelatorio.Nenhuma;
        var travas = new ModeloTravasDto(
            modelo.PartNumber is not null && !excecao.PartNumber ? CadastroMessages.PartNumberImutavel : null,
            emUso && !excecao.CodigoProduto ? CadastroMessages.CodigoProdutoEmUso : null,
            emUso ? CadastroMessages.ModeloEmUso : null);
        return ModeloAtivoDetailDto.From(modelo, emUso, travas);
    }

    /// <summary>
    /// Bloco B14 (ABI-03): as validações da inclusão do Modelo sem gravar (a prévia dos cadastros que a confirmação de uma Solicitação de Conciliação
    /// vai criar), com as mesmas mensagens da tela do catálogo (CAT-02). Lista vazia = os dados bastam.
    /// </summary>
    public async Task<IReadOnlyList<ErrorDetail>> ValidarModeloAsync(ModeloAtivoCreateInput input, CancellationToken cancellationToken = default) =>
        (await ConferirModeloAsync(input, cancellationToken)).Errors;

    private async Task<(List<ErrorDetail> Errors, int? FabricanteId, int? TecnologiaId, int? TipoAtivoId, string? Nome, string? PartNumber,
        string? CodigoProduto, string? Descricao)> ConferirModeloAsync(ModeloAtivoCreateInput input, CancellationToken cancellationToken)
    {
        var errors = new List<ErrorDetail>();
        var fabricanteId = await RelacaoAsync(CadastroTipo.Fabricantes, input.FabricanteId, CadastroCampos.FabricanteId, CadastroMessages.Fabricante,
            CadastroMessages.FabricanteInvalido, errors, cancellationToken);
        var tecnologiaId = await RelacaoAsync(CadastroTipo.Tecnologias, input.TecnologiaId, CadastroCampos.TecnologiaId, CadastroMessages.Tecnologia,
            CadastroMessages.TecnologiaInvalida, errors, cancellationToken);
        var tipoAtivoId = await RelacaoAsync(CadastroTipo.TiposAtivo, input.TipoAtivoId, CadastroCampos.TipoAtivoId, CadastroMessages.TipoAtivo,
            CadastroMessages.TipoAtivoInvalido, errors, cancellationToken);
        var nome = Required(input.Nome, CadastroMessages.Nome, CadastroCampos.Nome, CatalogoRegras.NomeMaxLength, errors);
        var partNumber = RequiredCodigo(input.PartNumber, CadastroMessages.PartNumberObrigatorio, CadastroMessages.PartNumber, CadastroCampos.PartNumber,
            CatalogoRegras.PartNumberMaxLength, errors);
        var codigoProduto = RequiredCodigo(input.CodigoProduto, CadastroMessages.CodigoProdutoObrigatorio, CadastroMessages.CodigoProduto,
            CadastroCampos.CodigoProduto, CatalogoRegras.CodigoProdutoMaxLength, errors);
        var descricao = Optional(input.Descricao, CadastroMessages.Descricao, CadastroCampos.Descricao, CatalogoRegras.DescricaoMaxLength, errors);
        await ConferirUnicidadeModeloAsync(null, partNumber, codigoProduto, errors, cancellationToken);
        return (errors, fabricanteId, tecnologiaId, tipoAtivoId, nome, partNumber, codigoProduto, descricao);
    }

    public async Task<Result<CreatedDto>> CreateModeloAsync(ModeloAtivoCreateInput input, CancellationToken cancellationToken = default)
    {
        var (errors, fabricanteId, tecnologiaId, tipoAtivoId, nome, partNumber, codigoProduto, descricao) = await ConferirModeloAsync(input, cancellationToken);
        if (errors.Count > 0) return ValidationError(errors);

        var businessUnitId = BusinessUnitId;
        var modelo = ModeloAtivo.Create(businessUnitId, fabricanteId!.Value, tecnologiaId, tipoAtivoId!.Value, nome!, partNumber, codigoProduto, descricao);
        var saved = await SaveAsync(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            repository.Add(modelo);
            await unitOfWork.SaveChangesAsync(ct);
            repository.AddAuditLog(Audit("criacao_modelos_ativo", "modelos_ativo", modelo.Id, null, new AuditValues
            {
                ["business_unit_id"] = businessUnitId,
                ["fabricante_id"] = modelo.FabricanteId,
                ["tecnologia_id"] = modelo.TecnologiaId,
                ["tipo_ativo_id"] = modelo.TipoAtivoId,
                ["nome"] = modelo.Nome,
                ["part_number"] = modelo.PartNumber,
                ["codigo_produto"] = modelo.CodigoTerceiros,
                ["descricao"] = modelo.Descricao,
                ["status"] = CadastroStatus.Ativo,
            }));
            await unitOfWork.SaveChangesAsync(ct);
            // Bloco B10 (ABI-14): o evento na mesma transação.
            await RegistrarAsync("modelo_ativo.criado", "modelo_ativo", modelo.Id,
                EventPayload.FromSnapshot(await snapshots.ModeloAtivoAsync(modelo.Id, ct)), ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken), null);
        if (saved.IsFailure) return saved.Error;
        return new CreatedDto(modelo.Id);
    }

    /// <summary>
    /// PUT/PATCH: só os campos enviados, cada um conferido no valor alterado; a situação enviada é ignorada. Modelo em uso: sem troca de Fabricante,
    /// Tecnologia, Tipo de Ativo e (fora da exceção do relatório) Código do Produto; Part Number gravado não muda (fora da exceção do relatório).
    /// </summary>
    public async Task<Result> UpdateModeloAsync(int id, ModeloAtivoUpdateInput input, CancellationToken cancellationToken = default)
    {
        var modelo = await repository.GetModeloAsync(id, cancellationToken);
        if (modelo is null) return Error.NotFound(CadastroMessages.ModeloNotFound);

        var emUso = await repository.ModeloEmUsoAsync(id, cancellationToken);
        var errors = new List<ErrorDetail>();
        var before = SnapshotModelo(modelo);
        var after = new AuditValues(before);

        var relacoes = new (CadastroTipo Tipo, Optional<System.Text.Json.JsonElement?> Valor, string Campo, string Rotulo, string Invalido, int? Atual)[]
        {
            (CadastroTipo.Fabricantes, input.FabricanteId, CadastroCampos.FabricanteId, CadastroMessages.Fabricante, CadastroMessages.FabricanteInvalido,
                modelo.FabricanteId),
            (CadastroTipo.Tecnologias, input.TecnologiaId, CadastroCampos.TecnologiaId, CadastroMessages.Tecnologia, CadastroMessages.TecnologiaInvalida,
                modelo.TecnologiaId),
            (CadastroTipo.TiposAtivo, input.TipoAtivoId, CadastroCampos.TipoAtivoId, CadastroMessages.TipoAtivo, CadastroMessages.TipoAtivoInvalido,
                modelo.TipoAtivoId),
        };
        var emUsoReportado = false;
        foreach (var r in relacoes)
        {
            if (!r.Valor.HasValue) continue;
            var novo = NonZero(NodeCompat.ParseInt(r.Valor.Value));
            if (novo == r.Atual) continue; // o valor gravado e não alterado é aceito, mesmo Inativo
            if (emUso)
            {
                if (!emUsoReportado) errors.Add(ErrorDetail.Field(r.Campo, CadastroMessages.ModeloEmUso));
                emUsoReportado = true;
                continue;
            }
            after[r.Campo] = await RelacaoAsync(r.Tipo, r.Valor.Value, r.Campo, r.Rotulo, r.Invalido, errors, cancellationToken);
        }

        if (input.Nome.HasValue && !string.Equals(input.Nome.Value?.Trim(), modelo.Nome, StringComparison.Ordinal))
            after["nome"] = Required(input.Nome.Value, CadastroMessages.Nome, CadastroCampos.Nome, CatalogoRegras.NomeMaxLength, errors);

        ExcecaoRelatorio? excecao = null;
        string? partNumber = modelo.PartNumber;
        var partNumberMudou = false;
        if (input.PartNumber.HasValue && !string.Equals(CatalogoRegras.TextoOuNulo(input.PartNumber.Value), modelo.PartNumber, StringComparison.Ordinal))
        {
            excecao ??= await ExcecaoDoRelatorioAsync(id, cancellationToken);
            if (modelo.PartNumber is not null && !excecao.PartNumber)
                errors.Add(ErrorDetail.Field(CadastroCampos.PartNumber, CadastroMessages.PartNumberImutavel));
            else
            {
                partNumber = RequiredCodigo(input.PartNumber.Value, CadastroMessages.PartNumberObrigatorio, CadastroMessages.PartNumber,
                    CadastroCampos.PartNumber, CatalogoRegras.PartNumberMaxLength, errors);
                after["part_number"] = partNumber;
                partNumberMudou = true;
            }
        }

        string? codigoProduto = modelo.CodigoTerceiros;
        var codigoMudou = false;
        if (input.CodigoProduto.HasValue
            && !string.Equals(CatalogoRegras.TextoOuNulo(input.CodigoProduto.Value), modelo.CodigoTerceiros, StringComparison.Ordinal))
        {
            if (emUso) excecao ??= await ExcecaoDoRelatorioAsync(id, cancellationToken);
            if (emUso && !excecao!.CodigoProduto)
                errors.Add(ErrorDetail.Field(CadastroCampos.CodigoProduto, CadastroMessages.CodigoProdutoEmUso));
            else
            {
                codigoProduto = RequiredCodigo(input.CodigoProduto.Value, CadastroMessages.CodigoProdutoObrigatorio, CadastroMessages.CodigoProduto,
                    CadastroCampos.CodigoProduto, CatalogoRegras.CodigoProdutoMaxLength, errors);
                after["codigo_produto"] = codigoProduto;
                codigoMudou = true;
            }
        }

        if (input.Descricao.HasValue && !string.Equals(CatalogoRegras.TextoOuNulo(input.Descricao.Value), modelo.Descricao, StringComparison.Ordinal))
            after["descricao"] = Optional(input.Descricao.Value, CadastroMessages.Descricao, CadastroCampos.Descricao, CatalogoRegras.DescricaoMaxLength,
                errors);

        await ConferirUnicidadeModeloAsync(id, partNumberMudou ? partNumber : null, codigoMudou ? codigoProduto : null, errors, cancellationToken);
        if (errors.Count > 0) return ValidationError(errors);

        var changed = after.Where(kv => !Equals(kv.Value, before[kv.Key])).Select(kv => kv.Key).ToList();
        if (changed.Count == 0) return Result.Success();

        modelo.FabricanteId = (int)after["fabricante_id"]!;
        modelo.TecnologiaId = (int?)after["tecnologia_id"];
        modelo.TipoAtivoId = (int)after["tipo_ativo_id"]!;
        modelo.Nome = (string)after["nome"]!;
        modelo.PartNumber = (string?)after["part_number"];
        modelo.CodigoTerceiros = (string?)after["codigo_produto"];
        modelo.Descricao = (string?)after["descricao"];
        var oldValues = Pick(before, changed);
        var newValues = Pick(after, changed);
        repository.AddAuditLog(Audit("edicao_modelos_ativo", "modelos_ativo", id, oldValues, newValues));
        // Bloco B10 (ABI-14): os eventos na mesma transação da gravação.
        var saved = await SaveAsync(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.SaveChangesAsync(ct);
            await RecordModeloAlteradoAsync(id, before, after, changed, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken), null);
        if (saved.IsFailure) return saved.Error;
        return Result.Success();
    }

    /// <summary>POST .../modelos-ativo/:id/inativar (permissão excluir): só o Ativo, com justificativa; sai das opções do Ativo.</summary>
    public Task<Result<ModeloAtivoDetailDto>> InativarModeloAsync(int id, CatalogoSituacaoInput input, CancellationToken cancellationToken = default) =>
        MudarSituacaoModeloAsync(id, input, "inativacao_modelos_ativo", m => m.Inativar(), cancellationToken);

    /// <summary>POST .../modelos-ativo/:id/reativar (permissão alterar): só o Inativo, com justificativa.</summary>
    public Task<Result<ModeloAtivoDetailDto>> ReativarModeloAsync(int id, CatalogoSituacaoInput input, CancellationToken cancellationToken = default) =>
        MudarSituacaoModeloAsync(id, input, "reativacao_modelos_ativo", m => m.Reativar(), cancellationToken);

    private async Task<Result<ModeloAtivoDetailDto>> MudarSituacaoModeloAsync(int id, CatalogoSituacaoInput input, string action,
        Func<ModeloAtivo, bool> transicao, CancellationToken cancellationToken)
    {
        var modelo = await repository.GetModeloAsync(id, cancellationToken);
        if (modelo is null) return Error.NotFound(CadastroMessages.ModeloNotFound);
        var anterior = modelo.Status;
        if (!transicao(modelo)) return Error.Validation(CadastroMessages.ModeloTransicaoNaoPermitida);
        if (ValidateJustificativa(input.Justificativa, out var justificativa) is { } invalida)
        {
            modelo.Status = anterior;
            return invalida;
        }

        repository.AddAuditLog(Audit(action, "modelos_ativo", id, new AuditValues { ["status"] = anterior },
            new AuditValues { ["status"] = modelo.Status, ["justificativa"] = justificativa }));
        // Bloco B10 (ABI-14): o evento na mesma transação da gravação.
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.SaveChangesAsync(ct);
            var payload = EventPayload.FromSnapshot(await snapshots.ModeloAtivoAsync(id, ct));
            payload["alteracoes"] = new JsonObject { ["status"] = modelo.Status };
            payload["changes"] = FieldChanges.ToJson([new FieldChange("status", anterior, modelo.Status)]);
            await RegistrarAsync("modelo_ativo.alterado", "modelo_ativo", id, payload, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
        return await GetModeloAsync(id, cancellationToken);
    }

    /// <summary>GET /api/v1/lookups/modelos-ativo: rótulo "Nome [PN] (Fabricante)" e os dados de fabricante/tecnologia/tipo; só os Ativos.</summary>
    public Task<IReadOnlyList<LookupItemDto<ModeloAtivoLookupMeta>>> LookupModelosAsync(string? search, string? pageSize, int? fabricanteId,
        int? tecnologiaId, int? tipoAtivoId, CancellationToken cancellationToken = default) =>
        repository.LookupModelosAsync(new ModeloAtivoLookupFilter(LookupParams.ResolveSearch(search), LookupParams.ResolvePageSize(pageSize),
            NonZero(fabricanteId), NonZero(tecnologiaId), NonZero(tipoAtivoId)), cancellationToken);

    // ── Apoio ────────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>O Modelo listado no relatório da CAT-05 (antes da conversão) pode corrigir o Part Number e o Código do Produto.</summary>
    private sealed record ExcecaoRelatorio(bool PartNumber, bool CodigoProduto)
    {
        public static readonly ExcecaoRelatorio Nenhuma = new(false, false);
    }

    private async Task<ExcecaoRelatorio> ExcecaoDoRelatorioAsync(int modeloId, CancellationToken cancellationToken)
    {
        if (await repository.FindMarcaConversaoAsync(cancellationToken) is not null) return ExcecaoRelatorio.Nenhuma;
        var (simples, modelos) = await repository.ListConversaoAsync(cancellationToken);
        var item = CatalogoConversaoRelatorio.Gerar(simples, modelos).Pendencias
            .FirstOrDefault(p => p.Cadastro == CatalogoConversaoRelatorio.Modelos && p.Id == modeloId);
        if (item is null) return ExcecaoRelatorio.Nenhuma;
        return new ExcecaoRelatorio(item.Motivos.Any(CatalogoConversaoMotivo.DoPartNumber.Contains),
            item.Motivos.Any(CatalogoConversaoMotivo.DoCodigoProduto.Contains));
    }

    private async Task<bool> NomeRepetidoAsync(CadastroTipo tipo, string nome, int? exceptId, CancellationToken cancellationToken)
    {
        var chave = CatalogoRegras.ChaveNome(nome);
        return (await repository.ListNomesAsync(tipo, cancellationToken)).Any(r => r.Id != exceptId && CatalogoRegras.ChaveNome(r.Nome) == chave);
    }

    private async Task ConferirUnicidadeModeloAsync(int? exceptId, string? partNumber, string? codigoProduto, List<ErrorDetail> errors,
        CancellationToken cancellationToken)
    {
        var conferePn = partNumber is not null && !HasError(errors, CadastroCampos.PartNumber);
        var confereCodigo = codigoProduto is not null && !HasError(errors, CadastroCampos.CodigoProduto);
        if (!conferePn && !confereCodigo) return;
        var chaves = (await repository.ListChavesModelosAsync(cancellationToken)).Where(m => m.Id != exceptId).ToList();
        if (conferePn && chaves.Any(m => CatalogoRegras.ChaveCodigo(m.PartNumber) == CatalogoRegras.ChaveCodigo(partNumber)))
            errors.Add(ErrorDetail.Field(CadastroCampos.PartNumber, CadastroMessages.PartNumberRepetido));
        if (confereCodigo && chaves.Any(m => CatalogoRegras.ChaveCodigo(m.CodigoProduto) == CatalogoRegras.ChaveCodigo(codigoProduto)))
            errors.Add(ErrorDetail.Field(CadastroCampos.CodigoProduto, CadastroMessages.CodigoProdutoRepetido));
    }

    /// <summary>Fabricante, Tecnologia ou Tipo de Ativo informado: obrigatório e Ativo da empresa (erros no campo). Devolve o id ou nulo.</summary>
    private async Task<int?> RelacaoAsync(CadastroTipo tipo, System.Text.Json.JsonElement? valor, string campo, string rotulo, string invalido,
        List<ErrorDetail> errors, CancellationToken cancellationToken)
    {
        var id = NonZero(NodeCompat.ParseInt(valor));
        if (id is null)
        {
            errors.Add(ErrorDetail.Field(campo, CadastroMessages.Obrigatorio(rotulo)));
            return null;
        }
        if (!await repository.ExistsAtivoAsync(tipo, id, cancellationToken))
        {
            errors.Add(ErrorDetail.Field(campo, invalido));
            return null;
        }
        return id;
    }

    private async Task RecordModeloAlteradoAsync(int id, AuditValues before, AuditValues after, IReadOnlyList<string> changed,
        CancellationToken cancellationToken)
    {
        var snapshot = await snapshots.ModeloAtivoAsync(id, cancellationToken);
        if (changed.Contains("part_number"))
        {
            var payload = EventPayload.FromSnapshot(snapshot);
            payload["partNumberAnterior"] = FieldChanges.ToNode(before["part_number"]);
            payload["partNumberNovo"] = FieldChanges.ToNode(after["part_number"]);
            payload["changes"] = FieldChanges.ToJson([new FieldChange("part_number", before["part_number"], after["part_number"])]);
            await RegistrarAsync("modelo_ativo.part_number_alterado", "modelo_ativo", id, payload, cancellationToken);
        }
        if (changed.Contains("codigo_produto"))
        {
            // O tipo do evento continua o do catálogo (o Código do Produto é a coluna codigo_terceiros).
            var payload = EventPayload.FromSnapshot(snapshot);
            payload["codigoTerceirosAnterior"] = FieldChanges.ToNode(before["codigo_produto"]);
            payload["codigoTerceirosNovo"] = FieldChanges.ToNode(after["codigo_produto"]);
            payload["changes"] = FieldChanges.ToJson([new FieldChange("codigo_terceiros", before["codigo_produto"], after["codigo_produto"])]);
            await RegistrarAsync("modelo_ativo.codigo_terceiros_alterado", "modelo_ativo", id, payload, cancellationToken);
        }
        var generic = changed.Where(ModeloGenericFields.Contains).ToList();
        if (generic.Count > 0)
        {
            var payload = EventPayload.FromSnapshot(snapshot);
            payload["alteracoes"] = new JsonObject(generic.Select(f => KeyValuePair.Create(f, FieldChanges.ToNode(after[f]))));
            payload["changes"] = FieldChanges.ToJson(generic.Select(f => new FieldChange(f, before[f], after[f])).ToList());
            await RegistrarAsync("modelo_ativo.alterado", "modelo_ativo", id, payload, cancellationToken);
        }
    }

    private static AuditValues SnapshotModelo(ModeloAtivo m) => new()
    {
        ["fabricante_id"] = m.FabricanteId,
        ["tecnologia_id"] = m.TecnologiaId,
        ["tipo_ativo_id"] = m.TipoAtivoId,
        ["nome"] = m.Nome,
        ["part_number"] = m.PartNumber,
        ["codigo_produto"] = m.CodigoTerceiros,
        ["descricao"] = m.Descricao,
    };

    private static string? Required(string? raw, string label, string field, int max, List<ErrorDetail> errors)
    {
        var value = raw?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            errors.Add(ErrorDetail.Field(field, CadastroMessages.Obrigatorio(label)));
            return null;
        }
        if (value.Length > max) errors.Add(ErrorDetail.Field(field, CadastroMessages.Maximo(label, max)));
        return value;
    }

    private static string? RequiredCodigo(string? raw, string obrigatorio, string label, string field, int max, List<ErrorDetail> errors)
    {
        var value = raw?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            errors.Add(ErrorDetail.Field(field, obrigatorio));
            return null;
        }
        if (value.Length > max) errors.Add(ErrorDetail.Field(field, CadastroMessages.Maximo(label, max)));
        return value;
    }

    private static string? Optional(string? raw, string label, string field, int max, List<ErrorDetail> errors)
    {
        var value = CatalogoRegras.TextoOuNulo(raw);
        if (value is not null && value.Length > max) errors.Add(ErrorDetail.Field(field, CadastroMessages.Maximo(label, max)));
        return value;
    }

    private static Error? ValidateJustificativa(string? raw, out string? justificativa)
    {
        justificativa = raw?.Trim();
        if (string.IsNullOrEmpty(justificativa))
            return Error.Validation(CadastroMessages.JustificativaObrigatoria, CadastroCampos.Justificativa);
        return justificativa.Length > CatalogoRegras.JustificativaMaxLength
            ? Error.Validation(CadastroMessages.Maximo(CadastroMessages.Justificativa, CatalogoRegras.JustificativaMaxLength), CadastroCampos.Justificativa)
            : null;
    }

    private static bool HasError(List<ErrorDetail> errors, string field) => errors.Any(e => Equals(e["field"], field));

    private static Error ValidationError(List<ErrorDetail> errors) => new(ErrorType.Validation, (string)errors[0]["message"]!, Details: errors);

    private static AuditValues Pick(AuditValues source, IEnumerable<string> keys) =>
        new(keys.Select(k => new KeyValuePair<string, object?>(k, source[k])));

    private Domain.Auditoria.AuditLog Audit(string action, string table, int recordId, AuditValues? oldValues, AuditValues? newValues) =>
        direct.FromEntry(new AuditEntry(action, table, AuditResult.Success)
        {
            ActorUserId = currentUser.Id,
            BusinessUnitId = BusinessUnitId,
            RecordId = recordId,
            OldValues = oldValues,
            NewValues = newValues,
        });

    /// <summary>
    /// Corrida com os índices únicos (depois da conversão) = a mensagem da unicidade no campo. Os índices: o do nome normalizado de cada cadastro
    /// simples e os do Part Number e do Código do Produto do Modelo.
    /// </summary>
    private static async Task<Result> SaveAsync(Func<Task<Result>> save, CadastroTipo? tipo)
    {
        try
        {
            return await save();
        }
        catch (UniqueConstraintViolationException ex) when (tipo is not null && ex.IndexName == CatalogoIndices.NomeNormalizado(tipo.Table))
        {
            return Error.Validation(tipo.NomeRepetido, CadastroCampos.Nome);
        }
        catch (UniqueConstraintViolationException ex) when (ex.IndexName == CatalogoIndices.ModeloPartNumber)
        {
            return Error.Validation(CadastroMessages.PartNumberRepetido, CadastroCampos.PartNumber);
        }
        catch (UniqueConstraintViolationException ex) when (ex.IndexName == CatalogoIndices.ModeloCodigoProduto)
        {
            return Error.Validation(CadastroMessages.CodigoProdutoRepetido, CadastroCampos.CodigoProduto);
        }
    }

    private Task<JsonObject?> SnapshotAsync(CadastroTipo tipo, int id, CancellationToken cancellationToken) => tipo.Table switch
    {
        "fabricantes" => snapshots.FabricanteAsync(id, cancellationToken),
        "tecnologias" => snapshots.TecnologiaAsync(id, cancellationToken),
        _ => snapshots.TipoAtivoAsync(id, cancellationToken),
    };

    /// <summary>
    /// Bloco B10 (ABI-14): o evento entra no contexto da operação e vai para o banco no próximo <c>SaveChanges</c> dela, na mesma transação (falha =
    /// <see cref="OperationNotRecordedException"/>, a operação é desfeita).
    /// </summary>
    private Task RegistrarAsync(string eventType, string aggregateType, int id, JsonObject payload, CancellationToken cancellationToken) =>
        domainEvents.AddAsync(new DomainEventRequest(eventType, aggregateType, id)
        {
            BusinessUnitId = BusinessUnitId,
            ActorUserId = currentUser.Id,
            Payload = payload,
        }, cancellationToken);

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    /// <summary>0 é falso no JavaScript (<c>if (params.x)</c>): sem filtro.</summary>
    private static int? NonZero(int? value) => value is 0 ? null : value;
}

/// <summary>Nomes dos índices únicos do catálogo criados pela conversão da CAT-05 (os mesmos da migração).</summary>
public static class CatalogoIndices
{
    public const string ModeloPartNumber = "ux_modelos_ativo_bu_part_number";
    public const string ModeloCodigoProduto = "ux_modelos_ativo_bu_codigo_produto";

    public static string NomeNormalizado(string tabela) => $"ux_{tabela}_bu_nome_normalizado";
}
