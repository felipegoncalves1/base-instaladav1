using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Comum;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Localidades;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Localidades;

/// <summary>
/// Localidades (endereços dos clientes) da BU ativa — mesmas regras, mensagens, campos de erro e trilha do LocalidadesService do Node. Bloco B08
/// (CLI-07): a tela existe só até a conversão das Localidades em Clientes (lojas), para corrigir a origem dos impedimentos do relatório; os eventos
/// <c>localidade.criada</c>/<c>localidade.alterada</c> deixaram de ser emitidos (saíram do catálogo), o ciclo não usa mais a Localidade (AJ-BI-01:
/// sem a validação do ciclo e sem o lookup) e, concluída a conversão, a rota <c>/api/v1/localidades</c> responde 404.
/// </summary>
public sealed class LocalidadeService(
    ILocalidadeRepository repository,
    IUnitOfWork unitOfWork,
    AuditService audit,
    ICurrentBusinessUnit currentBusinessUnit,
    ICurrentOperationalScope currentScope,
    IClock clock)
{
    public const int MaxPageSize = 200;

    public static readonly IReadOnlyList<string> SortableFields =
        ["nome", "codigo_localidade", "cidade", "estado", "status", "created_at", "tipo_localidade"];

    private int BusinessUnitId => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Business Unit ativa não definida: a rota precisa de [RequirePermission].");

    // ── Consulta ─────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Listagem; no acesso PROJECT_RESTRICTED, só as localidades de clientes vinculados aos projetos permitidos.</summary>
    public async Task<PagedResult<LocalidadeListItemDto>> ListAsync(LocalidadeListQuery query, CancellationToken cancellationToken = default)
    {
        var page = Paging.ResolvePage(query.Page);
        var pageSize = Paging.ResolvePageSize(query.PageSize, maxSize: MaxPageSize);
        if (currentScope.HasNoProjectAccess()) return new PagedResult<LocalidadeListItemDto>([], 0, page, pageSize);

        var sort = query.Sort is { } s && SortableFields.Contains(s) ? s : "nome";
        var filter = new LocalidadeListFilter(NullIfEmpty(query.Search), query.ClienteId is 0 ? null : query.ClienteId, NullIfEmpty(query.Status),
            NullIfEmpty(query.Cidade), NullIfEmpty(query.Estado), NullIfEmpty(query.CodigoLocalidade), currentScope.ProjectRestriction(), sort,
            Paging.Offset(page, pageSize), pageSize);
        var (items, total) = await repository.ListAsync(filter, cancellationToken);
        return new PagedResult<LocalidadeListItemDto>(items, total, page, pageSize);
    }

    /// <summary>Detalhe (<c>l.*</c> + nome do cliente). O Node não aplica o escopo por projeto aqui; mantido.</summary>
    public async Task<Result<LocalidadeDetailDto>> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var localidade = await repository.GetAsync(id, cancellationToken);
        if (localidade is null) return Error.NotFound(LocalidadeMessages.NotFound);
        var clienteNome = await repository.FindClienteNomeAsync(localidade.ClienteId, cancellationToken);
        return clienteNome is null ? Error.NotFound(LocalidadeMessages.NotFound) : LocalidadeDetailDto.From(localidade, clienteNome);
    }

    // ── Inclusão, alteração e exclusão ───────────────────────────────────────────────────────────────────────────────

    public async Task<Result<CreatedDto>> CreateAsync(CreateLocalidadeInput input, CancellationToken cancellationToken = default)
    {
        // Mesma ordem do Node: nome, cliente (presença e BU), tipo, código único por cliente.
        var nome = input.Nome?.Trim();
        if (string.IsNullOrEmpty(nome)) return Error.Validation(LocalidadeMessages.NomeRequired, "nome");
        if (!NodeCompat.IsTruthy(input.ClienteId)) return Error.Validation(LocalidadeMessages.ClienteRequired, "cliente_id");
        // `where id = payload.cliente_id`: o MySQL converte texto numérico; outro valor nunca casa (o NaN).
        var clienteId = NodeCompat.ToNumber(input.ClienteId);
        if (clienteId is null || !await repository.ClienteExistsAsync(clienteId.Value, cancellationToken))
            return Error.Validation(LocalidadeMessages.ClienteInvalido, "cliente_id");
        if (!string.IsNullOrEmpty(input.TipoLocalidade) && !LocalidadeTipo.IsValid(input.TipoLocalidade))
            return Error.Validation(LocalidadeMessages.TipoInvalido, "tipo_localidade");
        var codigo = Localidade.TextoOuNulo(input.CodigoLocalidade.Value);
        if (codigo is not null && await repository.ExistsCodigoAsync(clienteId.Value, codigo, null, cancellationToken))
            return Error.Conflict(LocalidadeMessages.CodigoDuplicado, "codigo_localidade");

        var businessUnitId = BusinessUnitId;
        var localidade = new Localidade
        {
            BusinessUnitId = businessUnitId,
            ClienteId = clienteId.Value,
            CodigoLocalidade = codigo,
            Nome = nome,
            TipoLocalidade = string.IsNullOrEmpty(input.TipoLocalidade) ? LocalidadeTipo.Unidade : input.TipoLocalidade,
            CnpjUnidade = Localidade.TextoOuNulo(input.CnpjUnidade),
            Endereco = Localidade.TextoOuNulo(input.Endereco),
            Numero = Localidade.TextoOuNulo(input.Numero),
            Complemento = Localidade.TextoOuNulo(input.Complemento),
            Bairro = Localidade.TextoOuNulo(input.Bairro),
            Cidade = Localidade.TextoOuNulo(input.Cidade),
            Estado = Localidade.UfOuNulo(input.Estado),
            Cep = Localidade.DigitosOuNulo(input.Cep),
            ResponsavelNome = Localidade.TextoOuNulo(input.ResponsavelNome),
            ResponsavelEmail = Localidade.TextoOuNulo(input.ResponsavelEmail),
            ResponsavelTelefone = Localidade.DigitosOuNulo(input.ResponsavelTelefone),
            Status = LocalidadeStatus.IsValid(input.Status) ? input.Status! : LocalidadeStatus.Ativo,
        };
        repository.Add(localidade);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // { business_unit_id, cliente_id: payload.cliente_id, nome: payload.nome, codigo_localidade: payload.codigo_localidade }:
        // os valores como vieram (código ausente = sem a chave).
        var newValues = new AuditValues
        {
            ["business_unit_id"] = businessUnitId,
            ["cliente_id"] = input.ClienteId!.Value.Clone(),
            ["nome"] = input.Nome,
        };
        if (input.CodigoLocalidade.HasValue) newValues["codigo_localidade"] = input.CodigoLocalidade.Value;
        await audit.SuccessAsync("criacao_localidade", "localidades", localidade.Id, newValues: newValues, cancellationToken: cancellationToken);
        return new CreatedDto(localidade.Id);
    }

    public async Task<Result> UpdateAsync(int id, UpdateLocalidadeInput input, CancellationToken cancellationToken = default)
    {
        var localidade = await repository.GetAsync(id, cancellationToken);
        if (localidade is null) return Error.NotFound(LocalidadeMessages.NotFound);

        // Mesma ordem do Node (a ordem das chaves de `updates` vai para a trilha).
        var updates = new AuditValues();
        if (input.Nome.HasValue)
        {
            // nome null ou vazio: "Nome é obrigatório." (o Node também, desde a correção; antes quebrava no .trim() com 500).
            var nome = input.Nome.Value?.Trim();
            if (string.IsNullOrEmpty(nome)) return Error.Validation(LocalidadeMessages.NomeRequired, "nome");
            updates["nome"] = nome;
        }
        if (input.TipoLocalidade.HasValue)
        {
            // Mesma regra da inclusão (corrigido no Node: antes o tipo inválido caía no erro do banco, 500); null/"" também são inválidos.
            if (!LocalidadeTipo.IsValid(input.TipoLocalidade.Value)) return Error.Validation(LocalidadeMessages.TipoInvalido, "tipo_localidade");
            updates["tipo_localidade"] = input.TipoLocalidade.Value;
        }
        if (input.CodigoLocalidade.HasValue)
        {
            var codigo = Localidade.TextoOuNulo(input.CodigoLocalidade.Value);
            if (codigo is not null && await repository.ExistsCodigoAsync(localidade.ClienteId, codigo, id, cancellationToken))
                return Error.Conflict(LocalidadeMessages.CodigoDuplicado, "codigo_localidade");
            updates["codigo_localidade"] = codigo;
        }
        if (input.CnpjUnidade.HasValue) updates["cnpj_unidade"] = Localidade.TextoOuNulo(input.CnpjUnidade.Value);
        if (input.Endereco.HasValue) updates["endereco"] = Localidade.TextoOuNulo(input.Endereco.Value);
        if (input.Numero.HasValue) updates["numero"] = Localidade.TextoOuNulo(input.Numero.Value);
        if (input.Complemento.HasValue) updates["complemento"] = Localidade.TextoOuNulo(input.Complemento.Value);
        if (input.Bairro.HasValue) updates["bairro"] = Localidade.TextoOuNulo(input.Bairro.Value);
        if (input.Cidade.HasValue) updates["cidade"] = Localidade.TextoOuNulo(input.Cidade.Value);
        if (input.Estado.HasValue) updates["estado"] = Localidade.UfOuNulo(input.Estado.Value);
        if (input.Cep.HasValue) updates["cep"] = Localidade.DigitosOuNulo(input.Cep.Value);
        if (input.ResponsavelNome.HasValue) updates["responsavel_nome"] = Localidade.TextoOuNulo(input.ResponsavelNome.Value);
        if (input.ResponsavelEmail.HasValue) updates["responsavel_email"] = Localidade.TextoOuNulo(input.ResponsavelEmail.Value);
        if (input.ResponsavelTelefone.HasValue) updates["responsavel_telefone"] = Localidade.DigitosOuNulo(input.ResponsavelTelefone.Value);
        if (input.Status.HasValue)
        {
            if (!LocalidadeStatus.IsValid(input.Status.Value)) return Error.Validation(LocalidadeMessages.StatusInvalido, "status");
            updates["status"] = input.Status.Value;
        }
        if (updates.Count == 0) return Result.Success();

        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && localidade.Version != expectedVersion)
            return ConcurrencyConflictException.ToError();

        // Tipo fora do enum (ou null) só falha no banco, como no Node (MySQL estrito / CHECK do SQL Server): 500 de fallback.
        if (updates.TryGetValue("tipo_localidade", out var tipo) && !LocalidadeTipo.IsValid((string?)tipo))
            throw new InvalidOperationException($"tipo_localidade inválido para a coluna (erro de banco no Node): '{tipo}'.");

        var before = Snapshot(localidade);
        Apply(localidade, updates);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await audit.SuccessAsync("edicao_localidade", "localidades", id,
            new AuditValues { ["nome"] = before["nome"], ["status"] = before["status"] }, updates, cancellationToken);
        return Result.Success();
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var localidade = await repository.GetAsync(id, cancellationToken);
        if (localidade is null) return Error.NotFound(LocalidadeMessages.NotFound);
        if (await repository.HasActiveCicloAsync(id, cancellationToken)) return Error.Conflict(LocalidadeMessages.HasActiveCycles);

        var previous = new AuditValues { ["nome"] = localidade.Nome, ["status"] = localidade.Status };
        localidade.Excluir(clock.Now);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await audit.SuccessAsync("exclusao_localidade", "localidades", id, previous, cancellationToken: cancellationToken);
        return Result.Success();
    }

    // ── Apoio ────────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Valores atuais das colunas comparadas no evento (o <c>existing</c> do Node).</summary>
    private static AuditValues Snapshot(Localidade l) => new()
    {
        ["nome"] = l.Nome,
        ["tipo_localidade"] = l.TipoLocalidade,
        ["codigo_localidade"] = l.CodigoLocalidade,
        ["cnpj_unidade"] = l.CnpjUnidade,
        ["endereco"] = l.Endereco,
        ["numero"] = l.Numero,
        ["complemento"] = l.Complemento,
        ["bairro"] = l.Bairro,
        ["cidade"] = l.Cidade,
        ["estado"] = l.Estado,
        ["cep"] = l.Cep,
        ["responsavel_nome"] = l.ResponsavelNome,
        ["responsavel_email"] = l.ResponsavelEmail,
        ["responsavel_telefone"] = l.ResponsavelTelefone,
        ["status"] = l.Status,
    };

    private static void Apply(Localidade l, IReadOnlyDictionary<string, object?> updates)
    {
        foreach (var (field, value) in updates)
        {
            var text = (string?)value;
            switch (field)
            {
                case "nome": l.Nome = text!; break;
                case "tipo_localidade": l.TipoLocalidade = text!; break;
                case "codigo_localidade": l.CodigoLocalidade = text; break;
                case "cnpj_unidade": l.CnpjUnidade = text; break;
                case "endereco": l.Endereco = text; break;
                case "numero": l.Numero = text; break;
                case "complemento": l.Complemento = text; break;
                case "bairro": l.Bairro = text; break;
                case "cidade": l.Cidade = text; break;
                case "estado": l.Estado = text; break;
                case "cep": l.Cep = text; break;
                case "responsavel_nome": l.ResponsavelNome = text; break;
                case "responsavel_email": l.ResponsavelEmail = text; break;
                case "responsavel_telefone": l.ResponsavelTelefone = text; break;
                case "status": l.Status = text!; break;
            }
        }
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
