using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;
using Techub.Core.Domain.ValueObjects;

namespace Techub.BaseInstalada.Application.Clientes;

/// <summary>
/// Cliente (loja) da empresa ativa no modelo do Novo OE (bloco B06):
/// <list type="bullet">
/// <item><b>CLI-01 — cadastro:</b> Razão Social, Nome Fantasia, CNPJ (numérico ou alfanumérico, sem máscara, em maiúsculas), o endereço em campos,
/// Código de Terceiros obrigatório no formato <c>CCCCCC/LL</c> (completado com zeros) e único na empresa, Tipo e Responsável opcionais; CNPJ +
/// endereço únicos na empresa (ativos ou inativos). Sem Projetos e Contratos no cadastro. Todos os erros de uma vez, um por campo.</item>
/// <item><b>CLI-02 — edição:</b> as mesmas regras, conferidas no valor enviado; o cliente precisa ficar com os obrigatórios preenchidos; a situação, a
/// origem e a empresa enviadas são ignoradas; trava do Código de Terceiros (primeiro preenchimento liberado; troca só sem vínculo nem ciclo);
/// histórico campo a campo (anterior e novo) e evento <c>cliente.alterado</c> com o endereço em campos.</item>
/// <item><b>CLI-03 — consulta:</b> busca única (todas as palavras), rede, UF, situação, Projeto e Contrato; detalhe com os vínculos e os ciclos dos
/// Projetos permitidos.</item>
/// <item><b>CLI-08 — origem:</b> Interno na inclusão pela tela; Código de Terceiros do cliente de origem Integração nunca muda.</item>
/// <item><b>CLI-06 — inativação e reativação (bloco B07):</b> só pelas ações próprias, com justificativa; a inativação muda só a situação (sem
/// exclusão), é recusada com ciclo não encerrado e encerra todos os Vínculos de Cliente Ativos na mesma gravação; a reativação confere de novo as
/// unicidades.</item>
/// </list>
/// Desde o bloco B07, "vínculo" é o Vínculo de Cliente (CLI-04): filtros de Projeto/Contrato, vínculos do detalhe (com <c>vinculos_clientes</c>
/// consultar) e a trava do código. Bloco B08 (CLI-07): as rotas antigas dos vínculos com projetos e contratos saíram (as ligações antigas ficam
/// preservadas, sem uso); o detalhe traz o "Código da loja na planilha", a Localidade de origem, a observação da conversão e os avisos; a lista ganha o
/// filtro "Sem Código de Terceiros". Bloco B09 (AJ-CLI-01): o Cliente é da empresa — a lista, o detalhe e as gravações valem com ou sem Projeto ativo; os
/// filtros de Projeto/Contrato e as seções de vínculos e ciclos do detalhe seguem o contexto da sessão (o Projeto ativo ou a abrangência).
/// </summary>
public sealed class ClienteService(
    IClienteRepository repository,
    IUnitOfWork unitOfWork,
    DirectAuditLog direct,
    DomainEventService domainEvents,
    IEntitySnapshotService snapshots,
    ICurrentBusinessUnit currentBusinessUnit,
    ICurrentOperationalScope currentScope,
    ICurrentUser currentUser,
    IClock clock,
    IVinculoClienteRepository vinculos,
    VinculoClienteTrilha trilhaVinculos)
{
    /// <summary>Módulo da permissão que mostra os Vínculos de Cliente no detalhe (CLI-03/CLI-04).</summary>
    public const string VinculosModule = "vinculos_clientes";

    /// <summary>Motivo gravado na trilha dos vínculos encerrados pela inativação do cliente (CLI-06).</summary>
    public const string MotivoInativacao = "inativacao_cliente";

    /// <summary>Quantos ciclos a recusa da inativação lista nos detalhes.</summary>
    public const int MaxCiclosListados = 50;

    /// <summary>Quantos ciclos o detalhe lista (o total vem à parte).</summary>
    public const int MaxCiclosNoDetalhe = 200;

    /// <summary>Índices únicos da CLI-01 (rede de segurança da gravação simultânea).</summary>
    public const string CodigoTerceirosUniqueIndex = "ux_clientes_bu_codigo_terceiros";
    public const string CnpjEnderecoUniqueIndex = "ux_clientes_bu_cnpj_endereco";

    public static readonly IReadOnlyList<string> SortableFields =
        ["razao_social", "nome_fantasia", "cnpj", "codigo_terceiros", "cidade", "uf", "status", "origem", "created_at"];

    private static readonly string[] ChangeTrackedFields =
    [
        "razao_social", "nome_fantasia", "cnpj", "endereco", "numero", "complemento", "bairro", "cidade", "uf", "cep", "codigo_terceiros", "tipo",
        "responsavel_nome", "responsavel_email", "responsavel_telefone", "status",
    ];

    private int BusinessUnitId => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Empresa ativa não definida: a rota precisa de [RequirePermission].");

    private int? ActorId => currentUser.Id;

    // ── Consulta (CLI-03) ────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Lista da empresa (ativos e inativos), paginada, pela Razão Social. O cliente é da empresa, não do Projeto: sem filtro de Projeto, a lista vale para
    /// toda a empresa, com ou sem Projeto ativo (AJ-CLI-01); com o Projeto (ou o Contrato) fora do contexto da sessão (o Projeto ativo ou, com "Todos
    /// os Projetos", a abrangência), vem vazia, sem erro.
    /// </summary>
    public async Task<PagedResult<ClienteListItemDto>> ListAsync(ClienteListQuery query, CancellationToken cancellationToken = default)
    {
        var page = Paging.ResolvePage(query.Page);
        var pageSize = Paging.ResolvePageSize(query.PageSize);
        var sort = query.Sort is { } s && SortableFields.Contains(s) ? s : "razao_social";
        var descending = string.Equals(query.Order, "desc", StringComparison.OrdinalIgnoreCase);
        var projetoId = query.ProjetoId is > 0 or < 0 ? query.ProjetoId : null;
        var contratoId = query.ContratoId is > 0 or < 0 ? query.ContratoId : null;

        if (projetoId is { } projeto && !currentScope.ProjetoNoContexto(projeto, ProjetoContextoModo.ProjetoAtivo)) return Empty(page, pageSize);
        int? contratoProjetoId = null;
        if (contratoId is { } contrato)
        {
            if (await repository.FindContratoAsync(contrato, cancellationToken) is not { } ctr
                || !currentScope.ProjetoNoContexto(ctr.ProjetoId, ProjetoContextoModo.ProjetoAtivo))
                return Empty(page, pageSize);
            contratoProjetoId = ctr.ProjetoId;
        }

        var rede = NullIfBlank(query.Rede);
        var redeCodigo = rede is null ? null : Cliente.CodigoDaRede(rede);
        var redeCnpj = rede is null || redeCodigo is not null ? null : Cliente.RaizCnpjDaRede(rede);
        var ufs = (query.Uf ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(u => u.ToUpperInvariant()).Distinct().ToList();

        var filter = new ClienteListFilter(
            Palavras: Palavras(query.Search),
            Status: NullIfBlank(query.Status),
            Cnpj: string.IsNullOrEmpty(query.Cnpj) ? null : Cnpj.Normalize(query.Cnpj),
            CodigoTerceiros: NullIfBlank(query.CodigoTerceiros),
            ProjetoId: projetoId,
            ContratoId: contratoId,
            Sort: sort,
            Offset: Paging.Offset(page, pageSize),
            Limit: pageSize,
            Ufs: ufs.Count == 0 ? null : ufs,
            RedeCodigo: redeCodigo,
            RedeCnpjRaiz: redeCnpj,
            RedeInvalida: rede is not null && redeCodigo is null && redeCnpj is null,
            Descending: descending,
            ContratoProjetoId: contratoProjetoId,
            SemCodigoTerceiros: query.SemCodigoTerceiros);
        var (items, total) = await repository.ListAsync(filter, cancellationToken);
        return new PagedResult<ClienteListItemDto>(items, total, page, pageSize);
    }

    /// <summary>GET /api/v1/lookups/clientes (LookupController.clientes do Node): <c>{ id, label: razao_social, meta }</c>.</summary>
    public Task<IReadOnlyList<LookupItemDto<ClienteLookupMeta>>> LookupAsync(string? search, string? pageSize,
        CancellationToken cancellationToken = default) =>
        repository.LookupAsync(LookupParams.ResolveSearch(search), LookupParams.ResolvePageSize(pageSize), cancellationToken);

    /// <summary>
    /// Detalhe (CLI-03): dados cadastrais e origem para toda a empresa; Vínculos de Cliente (com Vigência Inicial e Final, em ordem cronológica — só com
    /// <c>vinculos_clientes</c> consultar, CLI-04) e ciclos só do contexto da sessão (AJ-CLI-01: o Projeto ativo ou, com "Todos os Projetos", os
    /// permitidos ao usuário); a trava do Código de Terceiros com o motivo (CLI-02/CLI-08).
    /// </summary>
    public async Task<Result<ClienteDetailDto>> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var cliente = await repository.GetAsync(id, cancellationToken);
        if (cliente is null) return Error.NotFound(ClienteMessages.NotFound);

        var vinculosVisiveis = currentScope.Pode(VinculosModule, PermissionAction.Read);
        IReadOnlyList<ClienteVinculoDto> vinculosDoCliente = [];
        IReadOnlyList<ClienteCicloDto> ciclos = [];
        var ciclosTotal = 0;
        if (!currentScope.HasNoProjectAccess())
        {
            var restrict = currentScope.ProjetosDoContexto();
            if (vinculosVisiveis) vinculosDoCliente = await repository.ListVinculosAsync(id, restrict, cancellationToken);
            (ciclosTotal, ciclos) = await repository.ListCiclosAsync(id, restrict, MaxCiclosNoDetalhe, cancellationToken);
        }
        return ClienteDetailDto.From(cliente, await MotivoTravaCodigoAsync(cliente, cancellationToken), vinculosVisiveis, vinculosDoCliente, ciclos,
            ciclosTotal);
    }

    // ── Cadastro (CLI-01) ────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Os campos do Cliente (loja) pelas regras da CLI-01 (obrigatórios, tamanhos, CNPJ, UF, CEP, Código de Terceiros completado, Tipo e e-mail), sem
    /// as unicidades: um erro por campo em <paramref name="errors"/>; nulo quando há erro. Usado pela inclusão da tela e pela importação do escopo
    /// contratado (AJ-API-01, a loja ausente do item).
    /// </summary>
    public static ClienteLojaCampos? ConferirCampos(CreateClienteInput input, List<ErrorDetail> errors)
    {
        var antes = errors.Count;
        var razaoSocial = Required(input.RazaoSocial, ClienteCampos.RazaoSocial, ClienteCampos.RazaoSocialField, Cliente.RazaoSocialMaxLength, errors);
        var nomeFantasia = Optional(input.NomeFantasia, ClienteCampos.NomeFantasia, ClienteCampos.NomeFantasiaField, Cliente.NomeFantasiaMaxLength, errors);
        var cnpj = ValidateCnpj(input.Cnpj, checkDigits: true, errors);
        var endereco = RequiredEndereco(input.Endereco, ClienteCampos.Endereco, ClienteCampos.EnderecoField, Cliente.EnderecoMaxLength, errors);
        var numero = RequiredEndereco(input.Numero, ClienteCampos.Numero, ClienteCampos.NumeroField, Cliente.NumeroMaxLength, errors);
        var complemento = OptionalEndereco(input.Complemento, ClienteCampos.Complemento, ClienteCampos.ComplementoField, Cliente.ComplementoMaxLength, errors);
        var bairro = RequiredEndereco(input.Bairro, ClienteCampos.Bairro, ClienteCampos.BairroField, Cliente.BairroMaxLength, errors);
        var cidade = RequiredEndereco(input.Cidade, ClienteCampos.Cidade, ClienteCampos.CidadeField, Cliente.CidadeMaxLength, errors);
        var uf = ValidateUf(input.Uf, errors);
        var cep = ValidateCep(input.Cep, errors);
        var codigo = ValidateCodigoTerceiros(input.CodigoTerceiros, errors);
        var tipo = ValidateTipo(input.Tipo, errors);
        var responsavelNome = Optional(input.ResponsavelNome, ClienteCampos.ResponsavelNome, ClienteCampos.ResponsavelNomeField,
            Cliente.ResponsavelNomeMaxLength, errors);
        var responsavelEmail = ValidateEmail(input.ResponsavelEmail, errors);
        var responsavelTelefone = Optional(input.ResponsavelTelefone, ClienteCampos.ResponsavelTelefone, ClienteCampos.ResponsavelTelefoneField,
            Cliente.ResponsavelTelefoneMaxLength, errors);
        if (errors.Count > antes) return null;
        return new ClienteLojaCampos(razaoSocial!, nomeFantasia, cnpj!, endereco!, numero!, complemento, bairro!, cidade!, uf!, cep!, codigo!, tipo,
            responsavelNome, responsavelEmail, responsavelTelefone);
    }

    public Task<Result<ClienteCreatedDto>> CreateAsync(CreateClienteInput input, CancellationToken cancellationToken = default) =>
        CriarAsync(input, ClienteOrigem.Interno, cancellationToken);

    /// <summary>
    /// Bloco B14 (ABI-04): a loja que falta, criada na confirmação de uma Solicitação de Conciliação — as mesmas regras e validações da inclusão pela
    /// tela, com a origem Integração (CLI-08) [proposta].
    /// </summary>
    public Task<Result<ClienteCreatedDto>> CreateIntegracaoAsync(CreateClienteInput input, CancellationToken cancellationToken = default) =>
        CriarAsync(input, ClienteOrigem.Integracao, cancellationToken);

    /// <summary>
    /// Bloco B14 (ABI-03): as validações da inclusão (campos da CLI-01 e as unicidades do Código de Terceiros e do CNPJ + endereço), sem gravar — a
    /// prévia dos cadastros que a confirmação vai criar mostra as mesmas mensagens da tela de Clientes. Lista vazia = os dados bastam.
    /// </summary>
    public async Task<IReadOnlyList<ErrorDetail>> ValidarInclusaoAsync(CreateClienteInput input, CancellationToken cancellationToken = default)
    {
        var errors = new List<ErrorDetail>();
        var campos = ConferirCampos(input, errors);
        if (campos is null) return errors;
        if (await CodigoRepetidoAsync(campos.CodigoTerceiros, null, cancellationToken) is { } repetido) errors.Add(repetido);
        if (await CnpjEnderecoRepetidoAsync(campos.Cnpj, campos.Endereco, campos.Numero, campos.Complemento, campos.Cep, null, cancellationToken))
            errors.Add(ErrorDetail.Field(ClienteCampos.CnpjField, ClienteMessages.CnpjEnderecoRepetido));
        return errors;
    }

    private async Task<Result<ClienteCreatedDto>> CriarAsync(CreateClienteInput input, string origem, CancellationToken cancellationToken)
    {
        var errors = new List<ErrorDetail>();
        var razaoSocial = Required(input.RazaoSocial, ClienteCampos.RazaoSocial, ClienteCampos.RazaoSocialField, Cliente.RazaoSocialMaxLength, errors);
        var nomeFantasia = Optional(input.NomeFantasia, ClienteCampos.NomeFantasia, ClienteCampos.NomeFantasiaField, Cliente.NomeFantasiaMaxLength, errors);
        var cnpj = ValidateCnpj(input.Cnpj, checkDigits: true, errors);
        var endereco = RequiredEndereco(input.Endereco, ClienteCampos.Endereco, ClienteCampos.EnderecoField, Cliente.EnderecoMaxLength, errors);
        var numero = RequiredEndereco(input.Numero, ClienteCampos.Numero, ClienteCampos.NumeroField, Cliente.NumeroMaxLength, errors);
        var complemento = OptionalEndereco(input.Complemento, ClienteCampos.Complemento, ClienteCampos.ComplementoField, Cliente.ComplementoMaxLength, errors);
        var bairro = RequiredEndereco(input.Bairro, ClienteCampos.Bairro, ClienteCampos.BairroField, Cliente.BairroMaxLength, errors);
        var cidade = RequiredEndereco(input.Cidade, ClienteCampos.Cidade, ClienteCampos.CidadeField, Cliente.CidadeMaxLength, errors);
        var uf = ValidateUf(input.Uf, errors);
        var cep = ValidateCep(input.Cep, errors);
        var codigo = ValidateCodigoTerceiros(input.CodigoTerceiros, errors);
        var tipo = ValidateTipo(input.Tipo, errors);
        var responsavelNome = Optional(input.ResponsavelNome, ClienteCampos.ResponsavelNome, ClienteCampos.ResponsavelNomeField,
            Cliente.ResponsavelNomeMaxLength, errors);
        var responsavelEmail = ValidateEmail(input.ResponsavelEmail, errors);
        var responsavelTelefone = Optional(input.ResponsavelTelefone, ClienteCampos.ResponsavelTelefone, ClienteCampos.ResponsavelTelefoneField,
            Cliente.ResponsavelTelefoneMaxLength, errors);

        if (codigo is not null && !HasError(errors, ClienteCampos.CodigoTerceirosField)
            && await CodigoRepetidoAsync(codigo, null, cancellationToken) is { } repetido)
            errors.Add(repetido);
        if (cnpj is not null && endereco is not null && numero is not null && cep is not null && !HasAnyError(errors, CnpjEnderecoFields)
            && await CnpjEnderecoRepetidoAsync(cnpj, endereco, numero, complemento, cep, null, cancellationToken))
            errors.Add(ErrorDetail.Field(ClienteCampos.CnpjField, ClienteMessages.CnpjEnderecoRepetido));
        if (errors.Count > 0) return ValidationError(errors);

        var businessUnitId = BusinessUnitId;
        var cliente = new Cliente
        {
            BusinessUnitId = businessUnitId,
            RazaoSocial = razaoSocial!,
            NomeFantasia = nomeFantasia,
            Cnpj = cnpj!,
            Endereco = endereco!,
            Numero = numero,
            Complemento = complemento,
            Bairro = bairro,
            Cidade = cidade,
            Uf = uf,
            Cep = cep,
            CodigoTerceiros = codigo,
            CodigoTerceirosConferido = true,
            Tipo = tipo,
            ResponsavelNome = responsavelNome,
            ResponsavelEmail = responsavelEmail,
            ResponsavelTelefone = responsavelTelefone,
            Status = ClienteStatus.Ativo,
            Origem = origem,
        };
        var saved = await SaveAsync(codigo, () => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            repository.Add(cliente);
            await unitOfWork.SaveChangesAsync(ct);
            // A auditoria da inclusão continua como antes (criacao_cliente com empresa, Razão Social, CNPJ e situação), agora na mesma transação.
            repository.AddAuditLog(Audit("criacao_cliente", cliente.Id, null, new AuditValues
            {
                ["business_unit_id"] = businessUnitId,
                ["razao_social"] = cliente.RazaoSocial,
                ["cnpj"] = cliente.Cnpj,
                ["status"] = cliente.Status,
            }));
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken), cancellationToken);
        if (saved.IsFailure) return saved.Error;
        return new ClienteCreatedDto(cliente.Id);
    }

    // ── Edição (CLI-02 e CLI-08) ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// PUT/PATCH: só os campos enviados mudam, com as regras da inclusão no valor enviado (o valor já gravado e não alterado é aceito, como o CNPJ antigo
    /// com DV fora do padrão); o cliente precisa ficar com os obrigatórios da CLI-01 preenchidos (o cliente com o endereço numa linha só completa o
    /// endereço para gravar). Nada mudou = nada gravado.
    /// </summary>
    public async Task<Result> UpdateAsync(int id, UpdateClienteInput input, CancellationToken cancellationToken = default)
    {
        var cliente = await repository.GetAsync(id, cancellationToken);
        if (cliente is null) return Error.NotFound(ClienteMessages.NotFound);

        var errors = new List<ErrorDetail>();
        var before = Snapshot(cliente);
        var after = new AuditValues(before);
        if (input.RazaoSocial.HasValue)
            after["razao_social"] = Required(input.RazaoSocial.Value, ClienteCampos.RazaoSocial, ClienteCampos.RazaoSocialField, Cliente.RazaoSocialMaxLength, errors);
        if (input.NomeFantasia.HasValue)
            after["nome_fantasia"] = Optional(input.NomeFantasia.Value, ClienteCampos.NomeFantasia, ClienteCampos.NomeFantasiaField,
                Cliente.NomeFantasiaMaxLength, errors);
        if (input.Cnpj.HasValue)
        {
            // Os dígitos verificadores só quando o CNPJ muda: o cadastro antigo com DV fora do padrão continua editável nos outros campos.
            var normalizado = Cnpj.Normalize(input.Cnpj.Value?.Trim());
            after["cnpj"] = ValidateCnpj(input.Cnpj.Value, checkDigits: cliente.CnpjDiffers(normalizado), errors) ?? before["cnpj"];
        }
        if (input.Endereco.HasValue)
            after["endereco"] = RequiredEndereco(input.Endereco.Value, ClienteCampos.Endereco, ClienteCampos.EnderecoField, Cliente.EnderecoMaxLength, errors)
                                ?? before["endereco"];
        if (input.Numero.HasValue)
            after["numero"] = RequiredEndereco(input.Numero.Value, ClienteCampos.Numero, ClienteCampos.NumeroField, Cliente.NumeroMaxLength, errors);
        if (input.Complemento.HasValue)
            after["complemento"] = OptionalEndereco(input.Complemento.Value, ClienteCampos.Complemento, ClienteCampos.ComplementoField,
                Cliente.ComplementoMaxLength, errors);
        if (input.Bairro.HasValue)
            after["bairro"] = RequiredEndereco(input.Bairro.Value, ClienteCampos.Bairro, ClienteCampos.BairroField, Cliente.BairroMaxLength, errors);
        if (input.Cidade.HasValue)
            after["cidade"] = RequiredEndereco(input.Cidade.Value, ClienteCampos.Cidade, ClienteCampos.CidadeField, Cliente.CidadeMaxLength, errors);
        if (input.Uf.HasValue) after["uf"] = ValidateUf(input.Uf.Value, errors);
        if (input.Cep.HasValue) after["cep"] = ValidateCep(input.Cep.Value, errors);
        if (input.Tipo.HasValue) after["tipo"] = ValidateTipo(input.Tipo.Value, errors);
        if (input.ResponsavelNome.HasValue)
            after["responsavel_nome"] = Optional(input.ResponsavelNome.Value, ClienteCampos.ResponsavelNome, ClienteCampos.ResponsavelNomeField,
                Cliente.ResponsavelNomeMaxLength, errors);
        if (input.ResponsavelEmail.HasValue) after["responsavel_email"] = ValidateEmail(input.ResponsavelEmail.Value, errors);
        if (input.ResponsavelTelefone.HasValue)
            after["responsavel_telefone"] = Optional(input.ResponsavelTelefone.Value, ClienteCampos.ResponsavelTelefone,
                ClienteCampos.ResponsavelTelefoneField, Cliente.ResponsavelTelefoneMaxLength, errors);

        var codigoMudou = false;
        if (input.CodigoTerceiros.HasValue)
            (after["codigo_terceiros"], codigoMudou) = await ValidateCodigoNaEdicaoAsync(cliente, input.CodigoTerceiros.Value, errors, cancellationToken);

        // O cliente fica com os obrigatórios da CLI-01 preenchidos (o não enviado e vazio — o cliente anterior à CLI-01 — também é recusado).
        foreach (var (key, label) in Obrigatorios)
            if (after[key] is null or string { Length: 0 } && !HasError(errors, key)) errors.Add(ErrorDetail.Field(key, ClienteMessages.Obrigatorio(label)));

        var codigo = (string?)after["codigo_terceiros"];
        if (codigoMudou && codigo is not null && !HasError(errors, ClienteCampos.CodigoTerceirosField)
            && await CodigoRepetidoAsync(codigo, id, cancellationToken) is { } repetido)
            errors.Add(repetido);

        // CNPJ e endereço: a chave de unicidade é conferida de novo quando muda (ou quando o endereço numa linha só passa a ficar em campos).
        var chaveMudou = CnpjEnderecoFields.Any(k => !Equals(after[k], before[k])) || !cliente.EnderecoEmCampos;
        if (chaveMudou && !HasAnyError(errors, CnpjEnderecoFields) && after["numero"] is string numero
            && await CnpjEnderecoRepetidoAsync((string)after["cnpj"]!, (string)after["endereco"]!, numero, (string?)after["complemento"],
                (string?)after["cep"], id, cancellationToken))
            errors.Add(ErrorDetail.Field(ClienteCampos.CnpjField, ClienteMessages.CnpjEnderecoRepetido));
        if (errors.Count > 0) return ValidationError(errors);

        var changedKeys = after.Where(kv => !Equals(kv.Value, before[kv.Key])).Select(kv => kv.Key).ToList();
        if (changedKeys.Count == 0) return Result.Success();
        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && cliente.Version != expectedVersion)
            return ConcurrencyConflictException.ToError();

        Apply(cliente, after);
        if (codigoMudou) cliente.CodigoTerceirosConferido = true;
        var oldValues = Pick(before, changedKeys);
        var newValues = Pick(after, changedKeys);
        repository.AddAuditLog(Audit("edicao_cliente", id, oldValues, newValues));
        // Bloco B10 (ABI-14): o evento na mesma transação da gravação.
        var saved = await SaveAsync(codigoMudou ? codigo : null, () => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.SaveChangesAsync(ct);
            await RegistrarAlteradoAsync(id, FieldChanges.Compute(oldValues, newValues, ChangeTrackedFields), ct);
            return Result.Success();
        }, cancellationToken), cancellationToken);
        if (saved.IsFailure) return saved.Error;
        return Result.Success();
    }

    /// <summary>
    /// Código de Terceiros na edição: igual ao gravado (inclusive o anterior à CLI-01, devolvido pela tela como está) = sem mudança. Mudança (também o
    /// primeiro preenchimento): origem Integração nunca (CLI-08); código já gravado com vínculo ou ciclo, em qualquer situação, não (CLI-02); senão o
    /// formato da CLI-01 (a unicidade é conferida depois).
    /// </summary>
    private async Task<(string? Codigo, bool Mudou)> ValidateCodigoNaEdicaoAsync(Cliente cliente, string? raw, List<ErrorDetail> errors,
        CancellationToken cancellationToken)
    {
        var texto = raw?.Trim();
        if (string.IsNullOrEmpty(texto)) return (null, cliente.CodigoTerceiros is not null);
        var completo = Cliente.CompletarCodigoTerceiros(texto);
        if (string.Equals(texto, cliente.CodigoTerceiros, StringComparison.Ordinal)
            || (completo is not null && string.Equals(completo, cliente.CodigoTerceiros, StringComparison.Ordinal)))
            return (cliente.CodigoTerceiros, false);

        var motivo = await MotivoTravaCodigoAsync(cliente, cancellationToken);
        if (motivo is not null)
        {
            errors.Add(ErrorDetail.Field(ClienteCampos.CodigoTerceirosField, motivo));
            return (cliente.CodigoTerceiros, true);
        }
        if (completo is null)
        {
            errors.Add(ErrorDetail.Field(ClienteCampos.CodigoTerceirosField, ClienteMessages.CodigoTerceirosFormato));
            return (texto, true);
        }
        return (completo, true);
    }

    /// <summary>
    /// Motivo da trava do Código de Terceiros (nulo = o código pode ser alterado): origem Integração (CLI-08, em qualquer situação); origem Interno com o
    /// código já gravado e vínculo ou ciclo (CLI-02 — o cliente sem código recebe o primeiro preenchimento mesmo com vínculo ou ciclo).
    /// </summary>
    private async Task<string?> MotivoTravaCodigoAsync(Cliente cliente, CancellationToken cancellationToken)
    {
        if (cliente.Origem == ClienteOrigem.Integracao) return ClienteMessages.CodigoTerceirosIntegracao;
        if (cliente.CodigoTerceiros is null) return null;
        return await repository.HasVinculoAsync(cliente.Id, cancellationToken) || await repository.HasCicloAsync(cliente.Id, cancellationToken)
            ? ClienteMessages.CodigoTerceirosTravado
            : null;
    }

    // ── Inativação e reativação (CLI-06) ─────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// POST /api/v1/clientes/:id/inativar (permissão excluir): só o Ativo (senão "Transição de situação não permitida para o cliente."), com
    /// justificativa (até 1000); recusada (409 <c>CLIENTE_COM_CICLOS_NAO_ENCERRADOS</c>, com a lista) quando o cliente tem ciclo não encerrado. Aceita:
    /// a situação passa a Inativo, sem exclusão (o cliente continua na lista e no histórico), e todos os Vínculos de Cliente Ativos são encerrados na
    /// mesma gravação, com a justificativa "Inativação do cliente" — o vigente com a Vigência Final na data; o que ainda não começou com a Final igual
    /// à Inicial e a marca "Encerrado antes do início"; o de Final anterior com ela. A cobertura da loja fica travada na transação (operações
    /// simultâneas, CLI-05).
    /// </summary>
    public async Task<Result<ClienteDetailDto>> InativarAsync(int id, ClienteSituacaoInput input, CancellationToken cancellationToken = default)
    {
        var cliente = await repository.GetAsync(id, cancellationToken);
        if (cliente is null) return Error.NotFound(ClienteMessages.NotFound);
        if (cliente.Status != ClienteStatus.Ativo) return Error.Validation(ClienteMessages.TransicaoNaoPermitida);
        if (ValidarJustificativa(input.Justificativa, out var justificativa) is { } invalida) return invalida;
        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && cliente.Version != expectedVersion)
            return ConcurrencyConflictException.ToError();

        var saved = await CoberturaConcorrente.ExecutarAsync(vinculos,
            () => unitOfWork.ExecuteInTransactionAsync(ct => InativarNaTransacaoAsync(id, justificativa!, ct), cancellationToken));
        if (saved.IsFailure) return saved.Error;
        return await GetAsync(id, cancellationToken);
    }

    private async Task<Result> InativarNaTransacaoAsync(int id, string justificativa, CancellationToken cancellationToken)
    {
        var cobertura = await vinculos.CoberturaAsync(id, BusinessUnitId, cancellationToken);
        await vinculos.TocarCoberturaAsync(cobertura, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var cliente = await repository.GetAsync(id, cancellationToken);
        if (cliente is null) return Error.NotFound(ClienteMessages.NotFound);
        var ciclos = await vinculos.ListCiclosNaoEncerradosAsync(id, null, cancellationToken);
        if (ciclos.Count > 0) return ComCiclosNaoEncerrados(ciclos);
        if (!cliente.Inativar()) return Error.Validation(ClienteMessages.TransicaoNaoPermitida);

        var hoje = clock.Now.Date;
        var encerrados = new List<int>();
        foreach (var vinculo in await vinculos.ListDaLojaAsync(id, null, somenteAtivos: true, cancellationToken))
        {
            var antes = vinculo.Vigencia;
            if (!vinculo.EncerrarPorEfeito(hoje, VinculoClienteMessages.JustificativaInativacaoCliente)) continue;
            encerrados.Add(vinculo.Id);
            await trilhaVinculos.EncerramentoAsync(vinculo, antes, MotivoInativacao, null, cancellationToken);
        }
        repository.AddAuditLog(Audit("inativacao_cliente", id, new AuditValues { ["status"] = ClienteStatus.Ativo }, new AuditValues
        {
            ["status"] = ClienteStatus.Inativo,
            ["justificativa"] = justificativa,
            ["vinculos_encerrados"] = encerrados,
        }));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await RegistrarAlteradoAsync(id, [new FieldChange("status", ClienteStatus.Ativo, ClienteStatus.Inativo)], cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// POST /api/v1/clientes/:id/reativar (permissão alterar): só o Inativo, com justificativa (até 1000); antes, a unicidade de CNPJ e endereço e a do
    /// Código de Terceiros conferidas de novo. Os vínculos encerrados na inativação continuam encerrados (novos vínculos, na CLI-04).
    /// </summary>
    public async Task<Result<ClienteDetailDto>> ReativarAsync(int id, ClienteSituacaoInput input, CancellationToken cancellationToken = default)
    {
        var cliente = await repository.GetAsync(id, cancellationToken);
        if (cliente is null) return Error.NotFound(ClienteMessages.NotFound);
        if (cliente.Status != ClienteStatus.Inativo) return Error.Validation(ClienteMessages.TransicaoNaoPermitida);
        if (ValidarJustificativa(input.Justificativa, out var justificativa) is { } invalida) return invalida;
        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && cliente.Version != expectedVersion)
            return ConcurrencyConflictException.ToError();

        if (cliente.EnderecoEmCampos && cliente.Cep is not null
            && await CnpjEnderecoRepetidoAsync(cliente.Cnpj, cliente.Endereco, cliente.Numero!, cliente.Complemento, cliente.Cep, id, cancellationToken))
            return new Error(ErrorType.Conflict, ClienteMessages.CnpjEnderecoRepetido, "CLIENTE_REATIVACAO_RECUSADA");
        if (cliente.CodigoTerceiros is { } codigo)
        {
            var completo = Cliente.CompletarCodigoTerceiros(codigo);
            var formas = completo is null ? [codigo] : Cliente.FormasDoCodigo(completo);
            if (await repository.FindCodigoTerceirosOwnerAsync(formas, id, cancellationToken) is { } dono)
                return new Error(ErrorType.Conflict, ClienteMessages.CodigoRepetido(completo ?? codigo, dono.RazaoSocial, dono.NomeFantasia),
                    "CLIENTE_REATIVACAO_RECUSADA");
        }

        cliente.Reativar();
        repository.AddAuditLog(Audit("reativacao_cliente", id, new AuditValues { ["status"] = ClienteStatus.Inativo },
            new AuditValues { ["status"] = ClienteStatus.Ativo, ["justificativa"] = justificativa }));
        var saved = await SaveAsync(cliente.CodigoTerceirosConferido ? cliente.CodigoTerceiros : null, () => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.SaveChangesAsync(ct);
            await RegistrarAlteradoAsync(id, [new FieldChange("status", ClienteStatus.Inativo, ClienteStatus.Ativo)], ct);
            return Result.Success();
        }, cancellationToken), cancellationToken);
        if (saved.IsFailure) return saved.Error;
        return await GetAsync(id, cancellationToken);
    }

    /// <summary>Justificativa obrigatória ("Informe a justificativa."), até 1000 caracteres [proposta].</summary>
    private static Error? ValidarJustificativa(string? raw, out string? justificativa)
    {
        justificativa = raw?.Trim();
        if (string.IsNullOrEmpty(justificativa)) return Error.Validation(ClienteMessages.JustificativaObrigatoria, ClienteCampos.JustificativaField);
        return justificativa.Length > Cliente.JustificativaMaxLength
            ? Error.Validation(ClienteMessages.Maximo(ClienteCampos.Justificativa, Cliente.JustificativaMaxLength), ClienteCampos.JustificativaField)
            : null;
    }

    /// <summary>Recusa da inativação: a mensagem da história com os códigos dos ciclos e um detalhe por ciclo (até <see cref="MaxCiclosListados"/>).</summary>
    private static Error ComCiclosNaoEncerrados(IReadOnlyList<CicloDaLojaRow> ciclos)
    {
        var details = ciclos.Take(MaxCiclosListados).Select(c => ErrorDetail.Of(("code", "CICLO_NAO_ENCERRADO"), ("ciclo_id", c.Id),
            ("ciclo_codigo", c.CicloCodigo), ("status", c.Status), ("projeto_id", c.ProjetoId))).ToList();
        if (ciclos.Count > MaxCiclosListados) details.Add(ErrorDetail.Of(("code", "MAIS_CICLOS"), ("quantidade", ciclos.Count - MaxCiclosListados)));
        var lista = VinculoClienteMessages.ListaDeCiclos(ciclos.Select(c => c.CicloCodigo).ToList(), MaxCiclosListados);
        return new Error(ErrorType.Conflict, string.Format(System.Globalization.CultureInfo.InvariantCulture, ClienteMessages.InativacaoComCiclos, lista),
            "CLIENTE_COM_CICLOS_NAO_ENCERRADOS", details);
    }

    // ── Validações dos campos (CLI-01) ───────────────────────────────────────────────────────────────────────────────

    /// <summary>Campos obrigatórios da CLI-01 (chave no JSON → rótulo da mensagem).</summary>
    private static readonly (string Key, string Label)[] Obrigatorios =
    [
        (ClienteCampos.RazaoSocialField, ClienteCampos.RazaoSocial), (ClienteCampos.CnpjField, ClienteCampos.Cnpj),
        (ClienteCampos.EnderecoField, ClienteCampos.Endereco), (ClienteCampos.NumeroField, ClienteCampos.Numero),
        (ClienteCampos.BairroField, ClienteCampos.Bairro), (ClienteCampos.CidadeField, ClienteCampos.Cidade), (ClienteCampos.UfField, ClienteCampos.Uf),
        (ClienteCampos.CepField, ClienteCampos.Cep), (ClienteCampos.CodigoTerceirosField, ClienteCampos.CodigoTerceiros),
    ];

    /// <summary>Os campos da chave de unicidade de CNPJ e endereço.</summary>
    private static readonly string[] CnpjEnderecoFields =
        [ClienteCampos.CnpjField, ClienteCampos.EnderecoField, ClienteCampos.NumeroField, ClienteCampos.ComplementoField, ClienteCampos.CepField];

    private static string? Required(string? raw, string label, string field, int max, List<ErrorDetail> errors)
    {
        var value = raw?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            errors.Add(ErrorDetail.Field(field, ClienteMessages.Obrigatorio(label)));
            return null;
        }
        if (value.Length > max) errors.Add(ErrorDetail.Field(field, ClienteMessages.Maximo(label, max)));
        return value;
    }

    private static string? Optional(string? raw, string label, string field, int max, List<ErrorDetail> errors)
    {
        var value = Cliente.EmptyToNull(raw);
        if (value is not null && value.Length > max) errors.Add(ErrorDetail.Field(field, ClienteMessages.Maximo(label, max)));
        return value;
    }

    /// <summary>Campo do endereço: gravado sem os espaços extras (a unicidade compara assim).</summary>
    private static string? RequiredEndereco(string? raw, string label, string field, int max, List<ErrorDetail> errors) =>
        Required(Cliente.NormalizarTexto(raw), label, field, max, errors);

    private static string? OptionalEndereco(string? raw, string label, string field, int max, List<ErrorDetail> errors) =>
        Optional(Cliente.NormalizarTexto(raw), label, field, max, errors);

    /// <summary>CNPJ obrigatório, sem máscara e em maiúsculas; formato e (<paramref name="checkDigits"/>) dígitos verificadores, numérico ou alfanumérico.</summary>
    private static string? ValidateCnpj(string? raw, bool checkDigits, List<ErrorDetail> errors)
    {
        var value = Cnpj.Normalize(raw?.Trim());
        if (value.Length == 0)
        {
            errors.Add(ErrorDetail.Field(ClienteCampos.CnpjField, ClienteMessages.Obrigatorio(ClienteCampos.Cnpj)));
            return null;
        }
        if (!Cnpj.IsFormatValid(value) || (checkDigits && !Cnpj.IsValid(value)))
            errors.Add(ErrorDetail.Field(ClienteCampos.CnpjField, ClienteMessages.CnpjInvalido));
        return value;
    }

    private static string? ValidateUf(string? raw, List<ErrorDetail> errors)
    {
        var value = Cliente.EmptyToNull(raw)?.ToUpperInvariant();
        if (value is null)
        {
            errors.Add(ErrorDetail.Field(ClienteCampos.UfField, ClienteMessages.Obrigatorio(ClienteCampos.Uf)));
            return null;
        }
        if (!Cliente.UfValida(value)) errors.Add(ErrorDetail.Field(ClienteCampos.UfField, ClienteMessages.UfInvalida));
        return value;
    }

    private static string? ValidateCep(string? raw, List<ErrorDetail> errors)
    {
        var value = Cliente.EmptyToNull(raw);
        if (value is null)
        {
            errors.Add(ErrorDetail.Field(ClienteCampos.CepField, ClienteMessages.Obrigatorio(ClienteCampos.Cep)));
            return null;
        }
        var cep = Cliente.CompletarCep(value);
        if (cep is null) errors.Add(ErrorDetail.Field(ClienteCampos.CepField, ClienteMessages.CepInvalido));
        return cep ?? value;
    }

    /// <summary>Código de Terceiros obrigatório, completado com zeros ("244/4" → "000244/04"); fora do formato, a mensagem da CLI-01.</summary>
    private static string? ValidateCodigoTerceiros(string? raw, List<ErrorDetail> errors)
    {
        var value = Cliente.EmptyToNull(raw);
        if (value is null)
        {
            errors.Add(ErrorDetail.Field(ClienteCampos.CodigoTerceirosField, ClienteMessages.Obrigatorio(ClienteCampos.CodigoTerceiros)));
            return null;
        }
        var completo = Cliente.CompletarCodigoTerceiros(value);
        if (completo is null) errors.Add(ErrorDetail.Field(ClienteCampos.CodigoTerceirosField, ClienteMessages.CodigoTerceirosFormato));
        return completo ?? value;
    }

    private static string? ValidateTipo(string? raw, List<ErrorDetail> errors)
    {
        var value = Cliente.EmptyToNull(raw);
        if (value is null) return null;
        var tipo = ClienteTipo.Normalizar(value);
        if (tipo is null) errors.Add(ErrorDetail.Field(ClienteCampos.TipoField, ClienteMessages.TipoInvalido));
        return tipo ?? value;
    }

    private static string? ValidateEmail(string? raw, List<ErrorDetail> errors)
    {
        var value = Cliente.EmptyToNull(raw);
        if (value is null) return null;
        if (value.Length > Cliente.ResponsavelEmailMaxLength)
            errors.Add(ErrorDetail.Field(ClienteCampos.ResponsavelEmailField, ClienteMessages.Maximo(ClienteCampos.ResponsavelEmail, Cliente.ResponsavelEmailMaxLength)));
        else if (!Cliente.EmailValido(value))
            errors.Add(ErrorDetail.Field(ClienteCampos.ResponsavelEmailField, ClienteMessages.EmailInvalido));
        return value;
    }

    /// <summary>Unicidade do Código de Terceiros na empresa, entre todos os clientes (ativos ou inativos), também contra o código gravado sem os zeros.</summary>
    private async Task<ErrorDetail?> CodigoRepetidoAsync(string codigo, int? exceptId, CancellationToken cancellationToken) =>
        await repository.FindCodigoTerceirosOwnerAsync(Cliente.FormasDoCodigo(codigo), exceptId, cancellationToken) is { } dono
            ? ErrorDetail.Field(ClienteCampos.CodigoTerceirosField, ClienteMessages.CodigoRepetido(codigo, dono.RazaoSocial, dono.NomeFantasia))
            : null;

    /// <summary>Unicidade de CNPJ e endereço na empresa, entre todos os clientes com o endereço em campos (ativos ou inativos).</summary>
    private async Task<bool> CnpjEnderecoRepetidoAsync(string cnpj, string endereco, string numero, string? complemento, string? cep, int? exceptId,
        CancellationToken cancellationToken)
    {
        var chave = Cliente.ChaveEndereco(endereco, numero, complemento, cep);
        return (await repository.ListEnderecosDoCnpjAsync(cnpj, exceptId, cancellationToken))
            .Any(e => Cliente.ChaveEndereco(e.Endereco, e.Numero, e.Complemento, e.Cep) == chave);
    }

    private static bool HasError(List<ErrorDetail> errors, string field) => errors.Any(e => Equals(e["field"], field));

    private static bool HasAnyError(List<ErrorDetail> errors, IEnumerable<string> fields) => fields.Any(f => HasError(errors, f));

    private static Error ValidationError(List<ErrorDetail> errors) =>
        new(ErrorType.Validation, (string)errors[0]["message"]!, Details: errors);

    /// <summary>
    /// Gravação com as redes de segurança dos índices únicos (gravação simultânea): Código de Terceiros e CNPJ + endereço viram a mensagem da unicidade
    /// no campo; a versão diferente vira o conflito de edição.
    /// </summary>
    private async Task<Result> SaveAsync(string? codigo, Func<Task<Result>> save, CancellationToken cancellationToken)
    {
        try
        {
            return await save();
        }
        catch (UniqueConstraintViolationException ex) when (ex.IndexName == CodigoTerceirosUniqueIndex && codigo is not null)
        {
            var dono = await repository.FindCodigoTerceirosOwnerAsync([codigo], null, cancellationToken);
            return Error.Validation(dono is null
                ? ClienteMessages.CodigoRepetido(codigo, "de outro cadastro", null)
                : ClienteMessages.CodigoRepetido(codigo, dono.RazaoSocial, dono.NomeFantasia), ClienteCampos.CodigoTerceirosField);
        }
        catch (UniqueConstraintViolationException ex) when (ex.IndexName == CnpjEnderecoUniqueIndex)
        {
            return Error.Validation(ClienteMessages.CnpjEnderecoRepetido, ClienteCampos.CnpjField);
        }
        catch (ConcurrencyConflictException)
        {
            return ConcurrencyConflictException.ToError();
        }
    }

    // ── Apoio ────────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Os campos editáveis do cliente na trilha e no histórico (sem a empresa, a situação e a origem, que a edição não muda).</summary>
    private static AuditValues Snapshot(Cliente c) => new()
    {
        ["razao_social"] = c.RazaoSocial,
        ["nome_fantasia"] = c.NomeFantasia,
        ["cnpj"] = c.Cnpj,
        ["endereco"] = c.Endereco,
        ["numero"] = c.Numero,
        ["complemento"] = c.Complemento,
        ["bairro"] = c.Bairro,
        ["cidade"] = c.Cidade,
        ["uf"] = c.Uf,
        ["cep"] = c.Cep,
        ["codigo_terceiros"] = c.CodigoTerceiros,
        ["tipo"] = c.Tipo,
        ["responsavel_nome"] = c.ResponsavelNome,
        ["responsavel_email"] = c.ResponsavelEmail,
        ["responsavel_telefone"] = c.ResponsavelTelefone,
    };

    private static void Apply(Cliente cliente, AuditValues values)
    {
        cliente.RazaoSocial = (string)values["razao_social"]!;
        cliente.NomeFantasia = (string?)values["nome_fantasia"];
        cliente.Cnpj = (string)values["cnpj"]!;
        cliente.Endereco = (string)values["endereco"]!;
        cliente.Numero = (string?)values["numero"];
        cliente.Complemento = (string?)values["complemento"];
        cliente.Bairro = (string?)values["bairro"];
        cliente.Cidade = (string?)values["cidade"];
        cliente.Uf = (string?)values["uf"];
        cliente.Cep = (string?)values["cep"];
        cliente.CodigoTerceiros = (string?)values["codigo_terceiros"];
        cliente.Tipo = (string?)values["tipo"];
        cliente.ResponsavelNome = (string?)values["responsavel_nome"];
        cliente.ResponsavelEmail = (string?)values["responsavel_email"];
        cliente.ResponsavelTelefone = (string?)values["responsavel_telefone"];
    }

    private static AuditValues Pick(AuditValues source, IEnumerable<string> keys) =>
        new(keys.Select(k => new KeyValuePair<string, object?>(k, source[k])));

    private Domain.Auditoria.AuditLog Audit(string action, int clienteId, AuditValues? oldValues, AuditValues? newValues) =>
        direct.FromEntry(new AuditEntry(action, "clientes", AuditResult.Success)
        {
            ActorUserId = ActorId,
            BusinessUnitId = BusinessUnitId,
            RecordId = clienteId,
            OldValues = oldValues,
            NewValues = newValues,
        });

    /// <summary>
    /// Evento <c>cliente.alterado</c> gravado na transação da operação (bloco B10, ABI-14): o retrato é lido depois da gravação, dentro da transação;
    /// falha no evento = <see cref="OperationNotRecordedException"/> e a operação é desfeita.
    /// </summary>
    private async Task RegistrarAlteradoAsync(int clienteId, IReadOnlyList<FieldChange> changes, CancellationToken cancellationToken)
    {
        if (changes.Count == 0) return;
        var payload = EventPayload.FromSnapshot(await snapshots.ClienteAsync(clienteId, cancellationToken));
        payload["camposAlterados"] = FieldChanges.FieldNames(changes);
        payload["changes"] = FieldChanges.ToJson(changes);

        await domainEvents.AddAsync(new DomainEventRequest("cliente.alterado", "cliente", clienteId)
        {
            BusinessUnitId = BusinessUnitId,
            ActorUserId = ActorId,
            Payload = payload,
        }, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Palavras da busca única (separadas por espaço), cada uma com a forma do CNPJ sem máscara (com ou sem máscara na busca).</summary>
    private static IReadOnlyList<ClienteBuscaPalavra> Palavras(string? search) =>
        (search ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        .Select(p => new ClienteBuscaPalavra(p, NullIfBlank(Cnpj.Normalize(p))))
        .ToList();

    private static PagedResult<ClienteListItemDto> Empty(int page, int pageSize) => new([], 0, page, pageSize);

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
