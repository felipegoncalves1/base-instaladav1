using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;
using Techub.Core.Domain.ValueObjects;

namespace Techub.BaseInstalada.Application.VinculosClientes;

/// <summary>
/// Vínculo de Cliente da empresa ativa (bloco B07):
/// <list type="bullet">
/// <item><b>CLI-04 — cadastro, edição e tela "Vínculos de Clientes":</b> Cliente Ativo, Projeto Ativo entre os permitidos, Contrato Ativo do tipo
/// Contrato do mesmo Projeto (opcional), Vigência Inicial e Final; duplicidade por vigências que se cruzam (inclusive Encerrado); edição só do
/// Contrato e das vigências do vínculo Ativo, recusada se deixar ciclo não encerrado da loja sem vínculo vigente; lista com filtros e "vigente hoje".</item>
/// <item><b>CLI-05 — encerramento:</b> só o Ativo, com data entre as vigências e justificativa; recusado se algum ciclo não encerrado da loja ficar sem
/// cobertura do dia seguinte em diante.</item>
/// </list>
/// Toda operação que depende da cobertura dos ciclos da loja (inclusão, edição e encerramento) trava a cobertura da loja no começo da transação
/// (<see cref="CoberturaConcorrente"/>). AJ-CLI-01 (bloco B09): a lista, as opções de Projeto e de Contrato e a gravação seguem o Projeto ativo
/// (CTX-03, modo <see cref="ProjetoContextoModo.ProjetoAtivo"/>; com "Todos os Projetos", a abrangência do usuário): fora do contexto, 403
/// <c>projeto-fora-do-contexto</c> com a negação na trilha; o filtro de Projeto (ou de Contrato) fora do contexto devolve a lista vazia.
/// </summary>
public sealed class VinculoClienteService(
    IVinculoClienteRepository repository,
    IUnitOfWork unitOfWork,
    VinculoClienteTrilha trilha,
    ICurrentBusinessUnit currentBusinessUnit,
    ICurrentOperationalScope currentScope,
    ProjetoContextoGuard projetoContexto,
    IClock clock)
{
    /// <summary>Quantas opções as listas de escolha devolvem.</summary>
    public const int MaxOpcoes = 50;

    /// <summary>Motivo gravado na trilha do encerramento pela ação "Encerrar".</summary>
    public const string MotivoEncerramento = "encerramento_vinculo";

    public static readonly IReadOnlyList<string> SortableFields =
        ["vigencia_inicial", "vigencia_final", "status", "cliente", "projeto", "contrato", "created_at"];

    private int BusinessUnitId => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Empresa ativa não definida: a rota precisa de [RequirePermission].");

    /// <summary>Hoje, em São Paulo.</summary>
    private DateTime Hoje => clock.Now.Date;

    // ── Consulta (CLI-04) ────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Lista paginada pela Vigência Inicial crescente: só os vínculos do contexto (AJ-CLI-01: o Projeto ativo ou, com "Todos os Projetos", os
    /// permitidos ao usuário); o Projeto (ou o Projeto do Contrato) fora dele devolve a lista vazia.
    /// </summary>
    public async Task<PagedResult<VinculoClienteListItemDto>> ListAsync(VinculoClienteListQuery query, CancellationToken cancellationToken = default)
    {
        var page = Paging.ResolvePage(query.Page);
        var pageSize = Paging.ResolvePageSize(query.PageSize);
        var sort = query.Sort is { } s && SortableFields.Contains(s) ? s : "vigencia_inicial";
        var descending = string.Equals(query.Order, "desc", StringComparison.OrdinalIgnoreCase);
        var projetoId = query.ProjetoId is > 0 or < 0 ? query.ProjetoId : null;
        var contratoId = query.ContratoId is > 0 or < 0 ? query.ContratoId : null;
        var doContexto = currentScope.ProjetosDoContexto();

        if (currentScope.HasNoProjectAccess()) return Empty(page, pageSize);
        if (projetoId is { } projeto && !NoContexto(projeto)) return Empty(page, pageSize);
        if (contratoId is { } contrato && doContexto is not null
            && (await repository.FindContratoAsync(contrato, cancellationToken) is not { } ctr || !NoContexto(ctr.ProjetoId)))
            return Empty(page, pageSize);

        var filter = new VinculoClienteListFilter(
            ClienteId: query.ClienteId is > 0 or < 0 ? query.ClienteId : null,
            Palavras: Palavras(query.Cliente),
            ProjetoId: projetoId,
            ContratoId: contratoId,
            Status: string.IsNullOrWhiteSpace(query.Status) ? null : query.Status.Trim().ToUpperInvariant(),
            PeriodoInicio: VinculoDatas.Ler(query.PeriodoInicio),
            PeriodoFim: VinculoDatas.Ler(query.PeriodoFim),
            RestrictToProjetoIds: doContexto,
            Sort: sort,
            Descending: descending,
            Offset: Paging.Offset(page, pageSize),
            Limit: pageSize) { Busca = Palavras(query.Busca) };
        var (rows, total) = await repository.ListAsync(filter, cancellationToken);
        var hoje = Hoje;
        return new PagedResult<VinculoClienteListItemDto>(rows.Select(r => VinculoClienteListItemDto.From(r, hoje)).ToList(), total, page, pageSize);
    }

    /// <summary>Detalhe: os campos e a indicação "vigente hoje" (o histórico vem de <c>/:id/alteracoes</c>).</summary>
    public async Task<Result<VinculoClienteDetalheDto>> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var row = await repository.GetRowAsync(id, cancellationToken);
        if (row is null) return Error.NotFound(VinculoClienteMessages.NotFound);
        if (await ForaDoContextoAsync(row.ProjetoId, cancellationToken) is { } negado) return negado;
        return VinculoClienteDetalheDto.From(row, Hoje);
    }

    // ── Opções da tela (CLI-04) ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Clientes para escolha: no novo vínculo, só os Ativos (<paramref name="todos"/> falso — o Inativo não aparece, CLI-06); no filtro da lista,
    /// todos. Com <paramref name="id"/>, só esse cliente (a etiqueta "Cliente: ..." do atalho do detalhe do Cliente).
    /// </summary>
    public Task<IReadOnlyList<VinculoClienteOpcaoClienteDto>> OpcoesClientesAsync(string? search, bool todos, int? id, string? pageSize,
        CancellationToken cancellationToken = default) =>
        repository.ListOpcoesClientesAsync(Palavras(search), somenteAtivos: !todos, id is > 0 ? id : null,
            Math.Min(LookupParams.ResolvePageSize(pageSize), MaxOpcoes), cancellationToken);

    /// <summary>
    /// Projetos da empresa do contexto (AJ-CLI-01: o Projeto ativo ou, com "Todos os Projetos", os permitidos ao usuário): no novo vínculo, só os Ativos;
    /// com <paramref name="todos"/> (o filtro da lista), em qualquer situação.
    /// </summary>
    public async Task<IReadOnlyList<VinculoClienteOpcaoProjetoDto>> OpcoesProjetosAsync(string? search, string? pageSize, bool todos = false,
        CancellationToken cancellationToken = default)
    {
        if (currentScope.HasNoProjectAccess()) return [];
        return await repository.ListOpcoesProjetosAsync(LookupParams.ResolveSearch(search), currentScope.ProjetosDoContexto(),
            Math.Min(LookupParams.ResolvePageSize(pageSize), MaxOpcoes), todos, cancellationToken);
    }

    /// <summary>
    /// Contratos do tipo Contrato do Projeto escolhido (os Aditivos não aparecem): no novo vínculo, só os Ativos; com <paramref name="todos"/> (o
    /// filtro da lista), em qualquer situação. Projeto fora do contexto = lista vazia.
    /// </summary>
    public async Task<IReadOnlyList<VinculoClienteOpcaoContratoDto>> OpcoesContratosAsync(int? projetoId, bool todos = false,
        CancellationToken cancellationToken = default)
    {
        if (projetoId is not { } projeto || projeto <= 0 || !NoContexto(projeto)) return [];
        return await repository.ListOpcoesContratosAsync(projeto, todos, cancellationToken);
    }

    // ── Cadastro (CLI-04) ────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<Result<VinculoClienteCreatedDto>> CreateAsync(CreateVinculoClienteInput input, CancellationToken cancellationToken = default)
    {
        // Projeto fora do contexto (AJ-CLI-01: o Projeto ativo ou a abrangência): 403 com a negação na trilha (antes da transação, para a trilha ficar).
        if (input.ProjetoId is > 0 and var projetoId && await repository.FindProjetoAsync(projetoId, cancellationToken) is not null
            && await ForaDoContextoAsync(projetoId, cancellationToken) is { } negado)
            return negado;

        return await CoberturaConcorrente.ExecutarAsync(repository,
            () => unitOfWork.ExecuteInTransactionAsync(ct => CriarAsync(input, ct), cancellationToken));
    }

    private async Task<Result<VinculoClienteCreatedDto>> CriarAsync(CreateVinculoClienteInput input, CancellationToken cancellationToken)
    {
        // A cobertura da loja fica travada antes das conferências (a inativação simultânea do cliente não passa junto).
        if (input.ClienteId is > 0 and var clienteId && await repository.FindClienteAsync(clienteId, cancellationToken) is not null)
            await TravarCoberturaAsync(clienteId, cancellationToken);

        var errors = new List<ErrorDetail>();
        var cliente = await ValidarClienteAsync(input.ClienteId, errors, cancellationToken);
        var projeto = await ValidarProjetoAsync(input.ProjetoId, errors, cancellationToken);
        var contrato = await ValidarContratoAsync(input.ContratoId, projeto, errors, cancellationToken);
        var inicio = ValidarInicio(input.VigenciaInicial, errors);
        var fim = ValidarFim(input.VigenciaFinal, errors, out _);
        if (inicio is not null && fim is not null && fim < inicio)
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.VigenciaFinalField, VinculoClienteMessages.FinalAntesDaInicial));
        var justificativa = ValidarJustificativaOpcional(input.Justificativa, errors);
        if (errors.Count > 0) return ValidationError(errors);

        var vinculos = await repository.ListDaLojaAsync(cliente!.Id, projeto!.Id, somenteAtivos: false, cancellationToken);
        if (vinculos.Any(v => v.CruzaCom(cliente.Id, projeto.Id, contrato?.Id, inicio!.Value, fim)))
            return Duplicado();

        var vinculo = VinculoCliente.Create(BusinessUnitId, cliente.Id, projeto.Id, contrato?.Id, inicio!.Value, fim, justificativa);
        repository.Add(vinculo);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await trilha.CriacaoAsync(vinculo, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new VinculoClienteCreatedDto(vinculo.Id);
    }

    // ── Edição (CLI-04) ──────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// PUT/PATCH: só o Contrato, a Vigência Inicial e a Vigência Final do vínculo Ativo, com as regras do cadastro no valor alterado; o Cliente e o
    /// Projeto não mudam; o Encerrado é somente leitura; a edição que deixaria ciclo não encerrado da loja sem vínculo vigente é recusada com a lista
    /// dos ciclos. Nada mudou = nada gravado.
    /// </summary>
    public async Task<Result<VinculoClienteDetalheDto>> UpdateAsync(int id, UpdateVinculoClienteInput input, CancellationToken cancellationToken = default)
    {
        var row = await repository.GetRowAsync(id, cancellationToken);
        if (row is null) return Error.NotFound(VinculoClienteMessages.NotFound);
        if (await ForaDoContextoAsync(row.ProjetoId, cancellationToken) is { } negado) return negado;

        var saved = await CoberturaConcorrente.ExecutarAsync(repository,
            () => unitOfWork.ExecuteInTransactionAsync(ct => AlterarAsync(id, row.ClienteId, input, ct), cancellationToken));
        if (saved.IsFailure) return saved.Error;
        return await GetAsync(id, cancellationToken);
    }

    private async Task<Result> AlterarAsync(int id, int clienteId, UpdateVinculoClienteInput input, CancellationToken cancellationToken)
    {
        await TravarCoberturaAsync(clienteId, cancellationToken);
        var vinculo = await repository.GetAsync(id, cancellationToken);
        if (vinculo is null) return Error.NotFound(VinculoClienteMessages.NotFound);
        if (!vinculo.IsAtivo) return Error.Validation(VinculoClienteMessages.SomenteLeitura);
        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && vinculo.Version != expectedVersion)
            return ConcurrencyConflictException.ToError();

        var errors = new List<ErrorDetail>();
        if (input.ClienteId.HasValue && input.ClienteId.Value != vinculo.ClienteId)
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.ClienteField, VinculoClienteMessages.ClienteNaoMuda));
        if (input.ProjetoId.HasValue && input.ProjetoId.Value != vinculo.ProjetoId)
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.ProjetoField, VinculoClienteMessages.ProjetoNaoMuda));

        var contratoId = vinculo.ContratoId;
        if (input.ContratoId.HasValue)
        {
            var enviado = input.ContratoId.Value is > 0 or < 0 ? input.ContratoId.Value : null;
            if (enviado != vinculo.ContratoId)
            {
                var projeto = await repository.FindProjetoAsync(vinculo.ProjetoId, cancellationToken);
                contratoId = (await ValidarContratoAsync(enviado, projeto, errors, cancellationToken))?.Id;
            }
        }
        var inicio = vinculo.VigenciaInicial;
        var fim = vinculo.VigenciaFinal;
        var datasValidas = true;
        if (input.VigenciaInicial.HasValue)
        {
            var lida = ValidarInicio(input.VigenciaInicial.Value, errors);
            if (lida is null) datasValidas = false;
            else inicio = lida.Value;
        }
        if (input.VigenciaFinal.HasValue)
        {
            fim = ValidarFim(input.VigenciaFinal.Value, errors, out var fimValido);
            datasValidas &= fimValido;
        }
        if (datasValidas && fim is not null && fim < inicio)
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.VigenciaFinalField, VinculoClienteMessages.FinalAntesDaInicial));
        if (errors.Count > 0) return ValidationError(errors);

        var antes = vinculo.Vigencia;
        var depois = new VinculoVigencia(vinculo.ProjetoId, contratoId, inicio, fim);
        if (antes.ContratoId == depois.ContratoId && antes.Inicio == depois.Inicio && antes.Fim == depois.Fim) return Result.Success();

        var daLoja = await repository.ListDaLojaAsync(vinculo.ClienteId, vinculo.ProjetoId, somenteAtivos: false, cancellationToken);
        var outros = daLoja.Where(v => v.Id != vinculo.Id).ToList();
        if (outros.Any(v => v.CruzaCom(vinculo.ClienteId, vinculo.ProjetoId, contratoId, inicio, fim))) return Duplicado();

        // Ciclo sem vínculo (CLI-05): cada ciclo não encerrado da loja coberto pelo vínculo antes da edição continua coberto, sem lacuna, do primeiro
        // dia que a edição tira em diante — pelo vínculo editado e pelos outros vínculos da loja.
        var cobertura = outros.Select(v => v.Vigencia).Append(depois).ToList();
        var semCobertura = (await repository.ListCiclosNaoEncerradosAsync(vinculo.ClienteId, vinculo.ProjetoId, cancellationToken))
            .Where(c => c.ProjetoId is { } p && CoberturaDosCiclos.PrimeiroDiaPerdido(antes, depois, p, c.ContratoId) is { } desde
                        && !CoberturaDosCiclos.CobreEmDiante(cobertura, p, c.ContratoId, desde))
            .ToList();
        if (semCobertura.Count > 0) return SemCobertura(VinculoClienteMessages.EdicaoSemCobertura, semCobertura);

        var valoresAntes = VinculoClienteTrilha.Valores(vinculo);
        vinculo.ContratoId = contratoId;
        vinculo.VigenciaInicial = inicio;
        vinculo.VigenciaFinal = fim;
        var valoresDepois = VinculoClienteTrilha.Valores(vinculo);
        var mudou = valoresDepois.Where(kv => !Equals(kv.Value, valoresAntes[kv.Key])).Select(kv => kv.Key).ToList();
        await trilha.EdicaoAsync(vinculo, Pick(valoresAntes, mudou), Pick(valoresDepois, mudou), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    // ── Encerramento (CLI-05) ────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// POST /:id/encerrar: só o Ativo; data obrigatória entre a Vigência Inicial e a Final atual; justificativa obrigatória (até 500). Recusado (409,
    /// com a lista dos ciclos) quando algum ciclo não encerrado da loja verificado pelo vínculo (mesmo Projeto; no vínculo por Contrato, mesmo Contrato)
    /// não fica coberto por outros vínculos da loja do dia seguinte ao encerramento em diante, sem lacuna. Aceito: Encerrado, com a data como Vigência
    /// Final, a trilha e o evento <c>vinculo_cliente.encerrado</c>.
    /// </summary>
    public async Task<Result<VinculoClienteDetalheDto>> EncerrarAsync(int id, EncerrarVinculoClienteInput input, CancellationToken cancellationToken = default)
    {
        var row = await repository.GetRowAsync(id, cancellationToken);
        if (row is null) return Error.NotFound(VinculoClienteMessages.NotFound);
        if (await ForaDoContextoAsync(row.ProjetoId, cancellationToken) is { } negado) return negado;

        var saved = await CoberturaConcorrente.ExecutarAsync(repository,
            () => unitOfWork.ExecuteInTransactionAsync(ct => EncerrarNaTransacaoAsync(id, row.ClienteId, input, ct), cancellationToken));
        if (saved.IsFailure) return saved.Error;
        return await GetAsync(id, cancellationToken);
    }

    private async Task<Result> EncerrarNaTransacaoAsync(int id, int clienteId, EncerrarVinculoClienteInput input, CancellationToken cancellationToken)
    {
        await TravarCoberturaAsync(clienteId, cancellationToken);
        var vinculo = await repository.GetAsync(id, cancellationToken);
        if (vinculo is null) return Error.NotFound(VinculoClienteMessages.NotFound);
        if (!vinculo.IsAtivo) return Error.Validation(VinculoClienteMessages.SomenteLeitura);

        var errors = new List<ErrorDetail>();
        var data = ValidarDataEncerramento(input.DataEncerramento, vinculo, errors);
        var justificativa = ValidarJustificativaObrigatoria(input.Justificativa, errors);
        if (errors.Count > 0) return ValidationError(errors);
        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && vinculo.Version != expectedVersion)
            return ConcurrencyConflictException.ToError();

        var outros = (await repository.ListDaLojaAsync(vinculo.ClienteId, vinculo.ProjetoId, somenteAtivos: false, cancellationToken))
            .Where(v => v.Id != vinculo.Id).Select(v => v.Vigencia).ToList();
        var antes = vinculo.Vigencia;
        var desde = data!.Value.AddDays(1);
        var semCobertura = (await repository.ListCiclosNaoEncerradosAsync(vinculo.ClienteId, vinculo.ProjetoId, cancellationToken))
            .Where(c => CoberturaDosCiclos.VerificadoNoEncerramento(antes, c.ProjetoId, c.ContratoId)
                        && !CoberturaDosCiclos.CobreEmDiante(outros, c.ProjetoId!.Value, c.ContratoId, desde))
            .ToList();
        if (semCobertura.Count > 0) return SemCobertura(VinculoClienteMessages.EncerramentoSemCobertura, semCobertura);

        vinculo.Encerrar(data.Value, justificativa!);
        await trilha.EncerramentoAsync(vinculo, antes, MotivoEncerramento, data.Value, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    // ── Conferências ─────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Trava a cobertura dos ciclos da loja nesta transação (ou perde a corrida, e a operação confere de novo).</summary>
    private async Task TravarCoberturaAsync(int clienteId, CancellationToken cancellationToken)
    {
        var cobertura = await repository.CoberturaAsync(clienteId, BusinessUnitId, cancellationToken);
        await repository.TocarCoberturaAsync(cobertura, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<VinculoClienteClienteRef?> ValidarClienteAsync(int? clienteId, List<ErrorDetail> errors, CancellationToken cancellationToken)
    {
        if (clienteId is not > 0)
        {
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.ClienteField, VinculoClienteMessages.Obrigatorio(VinculoClienteCampos.Cliente)));
            return null;
        }
        var cliente = await repository.FindClienteAsync(clienteId.Value, cancellationToken);
        if (cliente is null)
        {
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.ClienteField, VinculoClienteMessages.ClienteNaoEncontrado));
            return null;
        }
        if (cliente.Status != ClienteStatus.Ativo)
        {
            var nome = string.IsNullOrWhiteSpace(cliente.NomeFantasia) ? cliente.RazaoSocial : $"{cliente.RazaoSocial} ({cliente.NomeFantasia})";
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.ClienteField, VinculoClienteMessages.Formatar(VinculoClienteMessages.ClienteInativo, nome)));
            return null;
        }
        return cliente;
    }

    /// <summary>Projeto da empresa e Ativo (verificação "Projeto aceita inclusão" da PRJ-03, com a mensagem dela).</summary>
    private async Task<VinculoClienteProjetoRef?> ValidarProjetoAsync(int? projetoId, List<ErrorDetail> errors, CancellationToken cancellationToken)
    {
        if (projetoId is not > 0)
        {
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.ProjetoField, VinculoClienteMessages.Obrigatorio(VinculoClienteCampos.Projeto)));
            return null;
        }
        var projeto = await repository.FindProjetoAsync(projetoId.Value, cancellationToken);
        if (projeto is null)
        {
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.ProjetoField, VinculoClienteMessages.ProjetoNaoEncontrado));
            return null;
        }
        if (ProjetoInclusao.Recusa(projeto.CodigoProjeto, projeto.Status, ProjetoInclusaoTipo.VinculoCliente) is { } recusa)
        {
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.ProjetoField, recusa));
            return null;
        }
        return projeto;
    }

    /// <summary>
    /// Contrato opcional: da empresa, do Projeto escolhido, do tipo Contrato (o Aditivo não recebe vínculo) e Ativo. Vazio = vínculo no nível do
    /// Projeto. Com o Projeto inválido, só a existência é conferida.
    /// </summary>
    private async Task<VinculoClienteContratoRef?> ValidarContratoAsync(int? contratoId, VinculoClienteProjetoRef? projeto, List<ErrorDetail> errors,
        CancellationToken cancellationToken)
    {
        if (contratoId is not { } id || id == 0) return null;
        var contrato = await repository.FindContratoAsync(id, cancellationToken);
        string? erro = null;
        if (contrato is null) erro = VinculoClienteMessages.ContratoNaoEncontrado;
        else if (projeto is not null && contrato.ProjetoId != projeto.Id)
            erro = VinculoClienteMessages.Formatar(VinculoClienteMessages.ContratoDeOutroProjeto, contrato.NumeroContrato, projeto.CodigoProjeto);
        else if (contrato.Tipo == ContratoTipo.Aditivo) erro = VinculoClienteMessages.AditivoNaoRecebeVinculoDe(contrato.NumeroContratoPai);
        else if (contrato.Status != ContratoStatus.Ativo)
            erro = VinculoClienteMessages.Formatar(VinculoClienteMessages.ContratoNaoAtivo, contrato.NumeroContrato, ContratoStatus.Label(contrato.Status));
        if (erro is null) return contrato;
        errors.Add(ErrorDetail.Field(VinculoClienteCampos.ContratoField, erro));
        return null;
    }

    private static DateTime? ValidarInicio(string? raw, List<ErrorDetail> errors)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.VigenciaInicialField, VinculoClienteMessages.Obrigatorio(VinculoClienteCampos.VigenciaInicial)));
            return null;
        }
        var data = VinculoDatas.Ler(raw);
        if (data is null)
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.VigenciaInicialField, VinculoClienteMessages.Data(VinculoClienteCampos.VigenciaInicial)));
        return data;
    }

    /// <summary>Vigência Final: vazia = indeterminada (válida); informada, data válida.</summary>
    private static DateTime? ValidarFim(string? raw, List<ErrorDetail> errors, out bool valida)
    {
        valida = true;
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var data = VinculoDatas.Ler(raw);
        if (data is null)
        {
            valida = false;
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.VigenciaFinalField, VinculoClienteMessages.Data(VinculoClienteCampos.VigenciaFinal)));
        }
        return data;
    }

    private static string? ValidarJustificativaOpcional(string? raw, List<ErrorDetail> errors)
    {
        var texto = raw?.Trim();
        if (string.IsNullOrEmpty(texto)) return null;
        if (texto.Length > VinculoCliente.JustificativaMaxLength)
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.JustificativaField,
                VinculoClienteMessages.Maximo(VinculoClienteCampos.Justificativa, VinculoCliente.JustificativaMaxLength)));
        return texto;
    }

    private static string? ValidarJustificativaObrigatoria(string? raw, List<ErrorDetail> errors)
    {
        var texto = raw?.Trim();
        if (string.IsNullOrEmpty(texto))
        {
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.JustificativaField, VinculoClienteMessages.JustificativaObrigatoria));
            return null;
        }
        return ValidarJustificativaOpcional(texto, errors);
    }

    /// <summary>Data de encerramento obrigatória, entre a Vigência Inicial e a Vigência Final atual (quando houver).</summary>
    private static DateTime? ValidarDataEncerramento(string? raw, VinculoCliente vinculo, List<ErrorDetail> errors)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.DataEncerramentoField, VinculoClienteMessages.DataEncerramentoObrigatoria));
            return null;
        }
        var data = VinculoDatas.Ler(raw);
        if (data is null)
        {
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.DataEncerramentoField, VinculoClienteMessages.Data(VinculoClienteCampos.DataEncerramento)));
            return null;
        }
        var inicio = vinculo.VigenciaInicial.Date;
        if (vinculo.VigenciaFinal is { } fim && (data < inicio || data > fim.Date))
        {
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.DataEncerramentoField, VinculoClienteMessages.Formatar(
                VinculoClienteMessages.DataEncerramentoForaDaVigencia, VinculoClienteMessages.DataTexto(inicio), VinculoClienteMessages.DataTexto(fim))));
            return null;
        }
        if (data < inicio)
        {
            errors.Add(ErrorDetail.Field(VinculoClienteCampos.DataEncerramentoField, VinculoClienteMessages.Formatar(
                VinculoClienteMessages.DataEncerramentoAntesDoInicio, VinculoClienteMessages.DataTexto(inicio))));
            return null;
        }
        return data;
    }

    // ── Apoio ────────────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task<Error?> ForaDoContextoAsync(int projetoId, CancellationToken cancellationToken) =>
        await projetoContexto.VerificarAsync(projetoId, ProjetoContextoModo.ProjetoAtivo, VinculoClienteTrilha.Entity, cancellationToken: cancellationToken);

    /// <summary>O Projeto está no contexto da sessão (AJ-CLI-01: o Projeto ativo ou, com "Todos os Projetos", a abrangência)?</summary>
    private bool NoContexto(int projetoId) => currentScope.ProjetoNoContexto(projetoId, ProjetoContextoModo.ProjetoAtivo);

    /// <summary>
    /// GET /:id/alteracoes (o histórico genérico não confere o Projeto): o vínculo de Projeto fora do contexto = 403; nulo = no contexto (ou vínculo
    /// inexistente, que a rota responde como antes).
    /// </summary>
    public async Task<Error?> VerificarContextoAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is not { } vinculoId || await repository.GetRowAsync(vinculoId, cancellationToken) is not { } row) return null;
        return await ForaDoContextoAsync(row.ProjetoId, cancellationToken);
    }

    private static Error Duplicado() => new(ErrorType.Conflict, VinculoClienteMessages.Duplicado, "VINCULO_CLIENTE_DUPLICADO");

    /// <summary>Recusa da cobertura: a mensagem da operação com os códigos dos ciclos e um detalhe por ciclo.</summary>
    public static Error SemCobertura(string template, IReadOnlyList<CicloDaLojaRow> ciclos)
    {
        var codigos = ciclos.Select(c => c.CicloCodigo).ToList();
        var details = ciclos.Take(50).Select(c => ErrorDetail.Of(("code", "CICLO_SEM_VINCULO"), ("ciclo_id", c.Id), ("ciclo_codigo", c.CicloCodigo),
            ("status", c.Status), ("projeto_id", c.ProjetoId), ("contrato_id", c.ContratoId))).ToList();
        if (ciclos.Count > 50) details.Add(ErrorDetail.Of(("code", "MAIS_CICLOS"), ("quantidade", ciclos.Count - 50)));
        return new Error(ErrorType.Conflict, VinculoClienteMessages.Formatar(template, VinculoClienteMessages.ListaDeCiclos(codigos)),
            "VINCULO_CLIENTE_SEM_COBERTURA", details);
    }

    private static Error ValidationError(List<ErrorDetail> errors) => new(ErrorType.Validation, (string)errors[0]["message"]!, Details: errors);

    private static AuditValues Pick(AuditValues source, IEnumerable<string> keys) =>
        new(keys.Select(k => new KeyValuePair<string, object?>(k, source[k])));

    /// <summary>Palavras da busca do cliente (separadas por espaço), cada uma com a forma do CNPJ sem máscara.</summary>
    private static IReadOnlyList<VinculoClienteBuscaPalavra> Palavras(string? search) =>
        (search ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        .Select(p => new VinculoClienteBuscaPalavra(p, Cnpj.Normalize(p) is { Length: > 0 } cnpj ? cnpj : null))
        .ToList();

    private static PagedResult<VinculoClienteListItemDto> Empty(int page, int pageSize) => new([], 0, page, pageSize);
}
