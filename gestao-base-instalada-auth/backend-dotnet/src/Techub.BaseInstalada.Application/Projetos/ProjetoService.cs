using System.Globalization;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Comum;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Projetos;

/// <summary>
/// Projetos da empresa ativa no modelo do Novo OE (bloco B03 — Épico 2):
/// <list type="bullet">
/// <item><b>PRJ-01:</b> cadastro com código (até 10, em maiúsculas) e nome (até 255) únicos na empresa sem diferenciar maiúsculas entre os não
/// excluídos, descrição (até 1000), Segmento em lista (Corporativo/Governo), Data de Início obrigatória e Data de Fim ≥ início; nasce Ativo, com a
/// origem Interno; todos os erros de uma vez, um por campo.</item>
/// <item><b>PRJ-02:</b> edição conferida no valor alterado (o nome repetido e o código fora da regra já gravados são aceitos até a conversão da
/// PRJ-03); o código não muda na origem Integração nem, na Interno, com relacionamento (salvo o listado no relatório da PRJ-03 antes da
/// conversão); Encerrado e Cancelado somente leitura; situação, origem e empresa ignoradas; histórico campo a campo; concorrência pela versão.</item>
/// <item><b>PRJ-03:</b> as ações Inativar, Bloquear, Reativar, Encerrar e Cancelar, com justificativa, a trava do encerramento e do cancelamento
/// (ciclo não encerrado e Contrato Ativo, com as listas) e o encerramento dos Vínculos de Cliente Ativos do Projeto (CLI-04) na mesma gravação, pela
/// regra da AJ-PRJ-01.</item>
/// <item><b>AJ-PRJ-01 (bloco B08):</b> o formulário não escolhe clientes (os <c>clienteIds</c> enviados são ignorados; os eventos da escolha saíram do
/// catálogo); as lojas do detalhe vêm dos Vínculos de Cliente (com <c>vinculos_clientes</c> consultar), com o Contrato, a vigência e a situação.</item>
/// <item><b>PRJ-04:</b> exclusão lógica só sem relacionamento.</item>
/// <item><b>PRJ-05:</b> lista e detalhe pela abrangência do usuário (fora dela: 403 <c>projeto-fora-do-contexto</c>, com a negação na trilha).</item>
/// </list>
/// Trilha pela transação da gravação (<c>criacao_projeto</c>, <c>edicao_projeto</c>, <c>inativacao_projeto</c>, <c>bloqueio_projeto</c>,
/// <c>reativacao_projeto</c>, <c>encerramento_projeto</c>, <c>cancelamento_projeto</c>, <c>exclusao_projeto</c>); evento <c>projeto.alterado</c>
/// na edição e na mudança de situação.
/// </summary>
public sealed class ProjetoService(
    IProjetoRepository repository,
    IUnitOfWork unitOfWork,
    DirectAuditLog direct,
    DomainEventService domainEvents,
    IEntitySnapshotService snapshots,
    ICurrentBusinessUnit currentBusinessUnit,
    ICurrentOperationalScope currentScope,
    ICurrentUser currentUser,
    IClock clock,
    ProjetoContextoGuard projetoContexto,
    IVinculoClienteRepository vinculosClientes,
    VinculoClienteTrilha trilhaVinculos)
{
    public static readonly IReadOnlyList<string> SortableFields =
        ["nome_projeto", "codigo_projeto", "status", "data_inicio", "data_fim", "created_at", "segmento", "origem"];

    /// <summary>Quantos ciclos a recusa do encerramento lista (o total vem num detalhe à parte).</summary>
    public const int MaxCiclosListados = 50;

    /// <summary>Índices únicos de código e nome (rede de segurança da gravação simultânea).</summary>
    public const string CodigoUniqueIndex = "ux_projetos_bu_codigo_active";
    public const string NomeUniqueIndex = "ux_projetos_bu_nome_active";

    private static readonly string[] ChangeTrackedFields =
        ["codigo_projeto", "nome_projeto", "descricao", "segmento", "data_inicio", "data_fim", "status"];

    private int BusinessUnitId => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Empresa ativa não definida: a rota precisa de [RequirePermission].");

    // ── Consulta (PRJ-05) ────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Lista da empresa ativa pela abrangência do usuário (não segue o Projeto ativo).</summary>
    public async Task<PagedResult<ProjetoListItemDto>> ListAsync(ProjetoListQuery query, CancellationToken cancellationToken = default)
    {
        var page = Paging.ResolvePage(query.Page);
        var pageSize = Paging.ResolvePageSize(query.PageSize);
        var abrangencia = await AbrangenciaAsync(cancellationToken);
        if (abrangencia is { Count: 0 }) return new PagedResult<ProjetoListItemDto>([], 0, page, pageSize);

        var sort = query.Sort is { } s && SortableFields.Contains(s) ? s : "nome_projeto";
        var descending = string.Equals(query.Order, "desc", StringComparison.OrdinalIgnoreCase);
        var segmento = NullIfEmpty(query.Segmento?.Trim());
        var filter = new ProjetoListFilter(NullIfEmpty(query.Search?.Trim()), ParseStatus(query.Status),
            segmento is null ? null : ProjetoSegmento.NaLista(segmento) ?? segmento, NullIfEmpty(query.CodigoProjeto?.Trim()),
            ParseDate(query.PeriodoInicio), ParseDate(query.PeriodoFim), abrangencia, sort, descending, Paging.Offset(page, pageSize), pageSize);
        var (items, total) = await repository.ListAsync(filter, cancellationToken);
        return new PagedResult<ProjetoListItemDto>(items, total, page, pageSize);
    }

    /// <summary>Detalhe: 404 inexistente (ou de outra empresa); 403 <c>projeto-fora-do-contexto</c> fora da abrangência.</summary>
    public async Task<Result<ProjetoDetailDto>> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var projeto = await repository.GetAsync(id, cancellationToken);
        if (projeto is null) return Error.NotFound(ProjetoMessages.NotFound);
        if (await ForaDaAbrangenciaAsync(id, cancellationToken) is { } negado) return negado;
        return await DetailAsync(projeto, cancellationToken);
    }

    /// <summary>A abrangência para as rotas de um projeto que não passam pelo detalhe (histórico): nulo = dentro (ou projeto inexistente).</summary>
    public async Task<Error?> VerificarAbrangenciaAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is not > 0 || await repository.GetAsync(id.Value, cancellationToken) is null) return null;
        return await ForaDaAbrangenciaAsync(id.Value, cancellationToken);
    }

    /// <summary>
    /// GET /api/v1/projetos/:id/clientes (AJ-PRJ-01): as lojas do Projeto pelos Vínculos de Cliente (Ativos e Encerrados), com o Contrato, a vigência e a
    /// situação — só com <c>vinculos_clientes</c> consultar (sem ela, a lista vem vazia).
    /// </summary>
    public async Task<Result<IReadOnlyList<ProjetoLojaDto>>> ListClientesAsync(int id, CancellationToken cancellationToken = default)
    {
        if (await repository.GetAsync(id, cancellationToken) is null) return Error.NotFound(ProjetoMessages.NotFound);
        if (await ForaDaAbrangenciaAsync(id, cancellationToken) is { } negado) return negado;
        if (!currentScope.Pode(VinculosModule, Techub.Core.Application.Authorization.PermissionAction.Read))
            return Result<IReadOnlyList<ProjetoLojaDto>>.Success([]);
        return Result<IReadOnlyList<ProjetoLojaDto>>.Success(await repository.ListLojasAsync(id, cancellationToken));
    }

    /// <summary>Módulo da permissão que mostra as lojas (Vínculos de Cliente) no detalhe do Projeto (AJ-PRJ-01).</summary>
    public const string VinculosModule = "vinculos_clientes";

    /// <summary>
    /// GET /api/v1/lookups/projetos: ATIVO da BU; no acesso restrito, só os permitidos — sem nenhum, lista vazia com a
    /// mensagem "Lookup projetos — sem acesso.".
    /// </summary>
    public async Task<ProjetoLookupResult> LookupAsync(string? search, string? pageSize, int? clienteId, CancellationToken cancellationToken = default)
    {
        if (currentScope.HasNoProjectAccess()) return new ProjetoLookupResult([], SemAcesso: true);
        var items = await repository.LookupAsync(LookupParams.ResolveSearch(search), LookupParams.ResolvePageSize(pageSize),
            clienteId is 0 ? null : clienteId, currentScope.ProjectRestriction(), cancellationToken);
        return new ProjetoLookupResult(items, SemAcesso: false);
    }

    // ── Cadastro (PRJ-01) ────────────────────────────────────────────────────────────────────────────────────────────

    public Task<Result<CreatedDto>> CreateAsync(CreateProjetoInput input, CancellationToken cancellationToken = default) =>
        CriarAsync(input, ProjetoOrigem.Interno, cancellationToken);

    /// <summary>
    /// Bloco B14 (ABI-04): o Projeto que falta, criado na confirmação de uma Solicitação de Conciliação — as mesmas regras e validações da inclusão pela
    /// tela, com a origem Integração (PRJ-01) [proposta].
    /// </summary>
    public Task<Result<CreatedDto>> CreateIntegracaoAsync(CreateProjetoInput input, CancellationToken cancellationToken = default) =>
        CriarAsync(input, ProjetoOrigem.Integracao, cancellationToken);

    /// <summary>
    /// Bloco B14 (ABI-03): as validações da inclusão (campos e unicidades), sem gravar — a prévia dos cadastros que a confirmação vai criar mostra as
    /// mesmas mensagens da tela do Projeto. Lista vazia = os dados bastam.
    /// </summary>
    public async Task<IReadOnlyList<ErrorDetail>> ValidarInclusaoAsync(CreateProjetoInput input, CancellationToken cancellationToken = default) =>
        (await ValidarAsync(input, cancellationToken)).Errors;

    private async Task<(List<ErrorDetail> Errors, string? Codigo, string? Nome, string? Descricao, string? Segmento, DateTime? Inicio, DateTime? Fim)>
        ValidarAsync(CreateProjetoInput input, CancellationToken cancellationToken)
    {
        var errors = new List<ErrorDetail>();
        var codigo = ValidarCodigo(input.CodigoProjeto, errors);
        var nome = Required(input.NomeProjeto, ProjetoCampos.Nome, ProjetoCampos.NomeField, Projeto.NomeMaxLength, errors);
        var descricao = Optional(input.Descricao, ProjetoCampos.Descricao, ProjetoCampos.DescricaoField, Projeto.DescricaoMaxLength, errors);
        var segmento = ValidarSegmento(input.Segmento, errors);
        var inicio = ValidarDataInicio(input.DataInicio, errors);
        var fim = ValidarDataFim(input.DataFim, errors, out var fimValido);
        if (inicio is not null && fimValido && fim is not null && fim < inicio)
            errors.Add(ErrorDetail.Field(ProjetoCampos.DataFimField, ProjetoMessages.FimAntesDoInicio));
        if (codigo is not null && !HasError(errors, ProjetoCampos.CodigoField) && await repository.ExistsCodigoAsync(codigo, null, cancellationToken))
            errors.Add(ErrorDetail.Field(ProjetoCampos.CodigoField, ProjetoMessages.CodigoRepetido));
        if (nome is not null && !HasError(errors, ProjetoCampos.NomeField) && await repository.ExistsNomeAsync(nome, null, cancellationToken))
            errors.Add(ErrorDetail.Field(ProjetoCampos.NomeField, ProjetoMessages.NomeRepetido));
        return (errors, codigo, nome, descricao, segmento, inicio, fim);
    }

    private async Task<Result<CreatedDto>> CriarAsync(CreateProjetoInput input, string origem, CancellationToken cancellationToken)
    {
        var (errors, codigo, nome, descricao, segmento, inicio, fim) = await ValidarAsync(input, cancellationToken);
        if (errors.Count > 0) return ValidationError(errors);

        var businessUnitId = BusinessUnitId;
        var projeto = Projeto.Create(businessUnitId, codigo!, nome!, descricao, segmento, inicio!.Value, fim, origem);

        // AJ-PRJ-01: o formulário não escolhe clientes (os clienteIds enviados são ignorados; o vínculo é feito em "Vínculos de Clientes").
        var saved = await SaveAsync(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            repository.Add(projeto);
            await unitOfWork.SaveChangesAsync(ct);
            repository.AddAuditLog(Audit("criacao_projeto", projeto.Id, null, Snapshot(projeto)));
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken));
        if (saved.IsFailure) return saved.Error;
        return new CreatedDto(projeto.Id);
    }

    // ── Edição (PRJ-02) ──────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>PUT/PATCH: só os campos enviados, conferidos no valor alterado; a situação, a origem e a empresa enviadas são ignoradas.</summary>
    public async Task<Result<ProjetoDetailDto>> UpdateAsync(int id, UpdateProjetoInput input, CancellationToken cancellationToken = default)
    {
        var projeto = await repository.GetAsync(id, cancellationToken);
        if (projeto is null) return Error.NotFound(ProjetoMessages.NotFound);
        if (await ForaDaAbrangenciaAsync(id, cancellationToken) is { } negado) return negado;
        if (projeto.SomenteLeitura) return Error.Validation(ProjetoMessages.SomenteLeitura(projeto.Status));

        var errors = new List<ErrorDetail>();
        var before = Snapshot(projeto);
        var after = new AuditValues(before);

        if (input.CodigoProjeto.HasValue)
        {
            var novo = (input.CodigoProjeto.Value ?? string.Empty).Trim().ToUpperInvariant();
            if (novo.Length == 0)
                errors.Add(ErrorDetail.Field(ProjetoCampos.CodigoField, ProjetoMessages.Obrigatorio(ProjetoCampos.Codigo)));
            else if (Projeto.Chave(novo) != Projeto.Chave(projeto.CodigoProjeto)
                     && await ValidarTrocaDoCodigoAsync(projeto, novo, cancellationToken) is { } codigoInvalido)
                errors.Add(ErrorDetail.Field(ProjetoCampos.CodigoField, codigoInvalido));
            else if (Projeto.Chave(novo) != Projeto.Chave(projeto.CodigoProjeto))
                after["codigo_projeto"] = novo;
        }
        if (input.NomeProjeto.HasValue)
        {
            var nome = (input.NomeProjeto.Value ?? string.Empty).Trim();
            if (nome.Length == 0)
                errors.Add(ErrorDetail.Field(ProjetoCampos.NomeField, ProjetoMessages.Obrigatorio(ProjetoCampos.Nome)));
            else if (!string.Equals(nome, projeto.NomeProjeto, StringComparison.Ordinal))
            {
                // O nome repetido já gravado e não alterado é aceito até a conversão da PRJ-03; o alterado é conferido.
                if (nome.Length > Projeto.NomeMaxLength)
                    errors.Add(ErrorDetail.Field(ProjetoCampos.NomeField, ProjetoMessages.Maximo(ProjetoCampos.Nome, Projeto.NomeMaxLength)));
                else if (await repository.ExistsNomeAsync(nome, id, cancellationToken))
                    errors.Add(ErrorDetail.Field(ProjetoCampos.NomeField, ProjetoMessages.NomeRepetido));
                else after["nome_projeto"] = nome;
            }
        }
        if (input.Descricao.HasValue)
        {
            var descricao = Projeto.TextoOuNulo(input.Descricao.Value);
            if (!string.Equals(descricao, projeto.Descricao, StringComparison.Ordinal))
            {
                if (descricao is { Length: > Projeto.DescricaoMaxLength })
                    errors.Add(ErrorDetail.Field(ProjetoCampos.DescricaoField, ProjetoMessages.Maximo(ProjetoCampos.Descricao, Projeto.DescricaoMaxLength)));
                else after["descricao"] = descricao;
            }
        }
        if (input.Segmento.HasValue)
        {
            // O valor atual fora da lista e não alterado é aceito até a conversão do Segmento (é corrigido na tela).
            var segmento = Projeto.TextoOuNulo(input.Segmento.Value);
            if (!string.Equals(segmento, projeto.Segmento, StringComparison.Ordinal))
            {
                if (segmento is null) after["segmento"] = null;
                else if (ProjetoSegmento.NaLista(segmento) is { } naLista) after["segmento"] = naLista;
                else errors.Add(ErrorDetail.Field(ProjetoCampos.SegmentoField, ProjetoMessages.SegmentoInvalido));
            }
        }

        var inicio = projeto.DataInicio;
        var fim = projeto.DataFim;
        var datasValidas = true;
        if (input.DataInicio.HasValue)
        {
            var parsed = ValidarDataInicio(input.DataInicio.Value, errors);
            if (parsed is null) datasValidas = false;
            else inicio = parsed;
        }
        if (input.DataFim.HasValue)
        {
            var parsed = ValidarDataFim(input.DataFim.Value, errors, out var fimValido);
            if (!fimValido) datasValidas = false;
            else fim = parsed;
        }
        if ((input.DataInicio.HasValue || input.DataFim.HasValue) && datasValidas && inicio is not null && fim is not null && fim < inicio)
        {
            errors.Add(ErrorDetail.Field(ProjetoCampos.DataFimField, ProjetoMessages.FimAntesDoInicio));
            datasValidas = false;
        }
        if (datasValidas)
        {
            after["data_inicio"] = DateText(inicio);
            after["data_fim"] = DateText(fim);
        }
        if (errors.Count > 0) return ValidationError(errors);

        var changedKeys = after.Where(kv => !Equals(kv.Value, before[kv.Key])).Select(kv => kv.Key).ToList();
        // AJ-PRJ-01: os clienteIds enviados são ignorados (o formulário não cria nem altera vínculos).
        if (changedKeys.Count == 0) return await DetailAsync(projeto, cancellationToken);

        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && projeto.Version != expectedVersion)
            return ConflitoEdicao;

        var oldValues = Pick(before, changedKeys);
        var newValues = Pick(after, changedKeys);
        projeto.CodigoProjeto = (string)after["codigo_projeto"]!;
        projeto.NomeProjeto = (string)after["nome_projeto"]!;
        projeto.Descricao = (string?)after["descricao"];
        projeto.Segmento = (string?)after["segmento"];
        projeto.DataInicio = inicio;
        projeto.DataFim = fim;
        repository.AddAuditLog(Audit("edicao_projeto", id, oldValues, newValues));

        var saved = await SaveAsync(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.SaveChangesAsync(ct);
            await RegistrarAlteradoAsync(id, oldValues, newValues, ct); // bloco B10 (ABI-14): o evento na mesma transação
            return Result.Success();
        }, cancellationToken));
        if (saved.IsFailure) return saved.Error;
        return await DetailAsync(projeto, cancellationToken);
    }

    /// <summary>
    /// Trava do código (PRJ-02): na origem Integração, nunca; na Interno, só sem relacionamento — salvo, antes da conversão da PRJ-03, o projeto
    /// listado no relatório dela com código acima de 10 ou repetido. O código novo segue as regras da PRJ-01. Nulo = troca aceita.
    /// </summary>
    private async Task<string?> ValidarTrocaDoCodigoAsync(Projeto projeto, string novo, CancellationToken cancellationToken)
    {
        if (projeto.Origem == ProjetoOrigem.Integracao) return ProjetoMessages.CodigoIntegracao;
        if ((await repository.CountRelacionamentosAsync(projeto.Id, cancellationToken)).Algum
            && !await CodigoForaDaRegraAntesDaConversaoAsync(projeto, cancellationToken))
            return ProjetoMessages.CodigoComVinculos;
        if (novo.Length > Projeto.CodigoMaxLength) return ProjetoMessages.Maximo(ProjetoCampos.Codigo, Projeto.CodigoMaxLength);
        if (await repository.ExistsCodigoAsync(novo, projeto.Id, cancellationToken)) return ProjetoMessages.CodigoRepetido;
        return null;
    }

    /// <summary>O projeto está no relatório da conversão da PRJ-03 com código acima de 10 ou repetido, e a conversão ainda não rodou?</summary>
    private async Task<bool> CodigoForaDaRegraAntesDaConversaoAsync(Projeto projeto, CancellationToken cancellationToken)
    {
        if (await repository.FindMarcaAsync(ProjetoConversaoService.SituacoesMarca, cancellationToken) is not null) return false;
        return projeto.CodigoProjeto.Length > Projeto.CodigoMaxLength || await repository.ExistsCodigoAsync(projeto.CodigoProjeto, projeto.Id, cancellationToken);
    }

    // ── Situação (PRJ-03) ────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// POST /api/v1/projetos/:id/{inativar|bloquear|reativar|encerrar|cancelar}: a ação precisa caber na situação atual (senão 400 "Transição de
    /// situação não permitida para o projeto."), com justificativa; encerrar e cancelar são recusados (409 <c>PROJETO_COM_PENDENCIAS</c>) com ciclo
    /// não encerrado ou Contrato Ativo — as mensagens e as listas nos detalhes — e encerram os Vínculos de Cliente Ativos do Projeto na mesma gravação
    /// (AJ-PRJ-01; as ligações antigas saíram com a CLI-07).
    /// </summary>
    public async Task<Result<ProjetoDetailDto>> MudarSituacaoAsync(int id, string acao, ProjetoSituacaoInput input, CancellationToken cancellationToken = default)
    {
        var projeto = await repository.GetAsync(id, cancellationToken);
        if (projeto is null) return Error.NotFound(ProjetoMessages.NotFound);
        if (await ForaDaAbrangenciaAsync(id, cancellationToken) is { } negado) return negado;
        if (!ProjetoAcao.Possiveis(projeto.Status).Contains(acao)) return Error.Validation(ProjetoMessages.TransicaoNaoPermitida);
        if (ValidarJustificativa(input.Justificativa, out var justificativa) is { } invalida) return invalida;
        if (ConcurrencyConflictException.ParseExpectedVersion(input.Version) is { } expectedVersion && projeto.Version != expectedVersion)
            return ConflitoEdicao;

        if (ProjetoAcao.Final(acao) && await TravaDoEncerramentoAsync(id, cancellationToken) is { } travado) return travado;

        var anterior = projeto.Status;
        projeto.MudarSituacao(acao);
        var now = clock.Now;
        var justificativaVinculo = acao == ProjetoAcao.Encerrar
            ? ProjetoMessages.JustificativaEncerramentoVinculo
            : ProjetoMessages.JustificativaCancelamentoVinculo;
        // Vínculos de Cliente (bloco B07, CLI-04; PRJ-03 "pela regra da AJ-PRJ-01"): os Ativos do Projeto encerrados na mesma gravação — Vigência Final
        // na data do dia; a anterior é mantida; o que ainda não começou fica com a Final igual à Inicial e a marca "Encerrado antes do início".
        var vinculosClientesEncerrados = 0;
        if (ProjetoAcao.Final(acao))
        {
            var motivo = acao == ProjetoAcao.Encerrar ? "encerramento_projeto" : "cancelamento_projeto";
            foreach (var vinculo in await vinculosClientes.ListAtivosDoProjetoAsync(id, cancellationToken))
            {
                var antes = vinculo.Vigencia;
                if (!vinculo.EncerrarPorEfeito(now.Date, justificativaVinculo)) continue;
                vinculosClientesEncerrados++;
                await trilhaVinculos.EncerramentoAsync(vinculo, antes, motivo, null, cancellationToken);
            }
        }
        var oldValues = new AuditValues { ["status"] = anterior };
        var newValues = new AuditValues { ["status"] = projeto.Status, ["justificativa"] = justificativa };
        if (vinculosClientesEncerrados > 0) newValues["vinculos_clientes_encerrados"] = vinculosClientesEncerrados;
        repository.AddAuditLog(Audit(AcaoDaTrilha(acao), id, oldValues, newValues));

        var saved = await SaveAsync(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.SaveChangesAsync(ct);
            await RegistrarAlteradoAsync(id, oldValues, new AuditValues { ["status"] = projeto.Status }, ct); // bloco B10 (ABI-14)
            return Result.Success();
        }, cancellationToken));
        if (saved.IsFailure) return saved.Error;
        return await DetailAsync(projeto, cancellationToken);
    }

    /// <summary>A recusa do encerramento e do cancelamento: as duas travas, com as duas mensagens e as duas listas quando as duas valem.</summary>
    private async Task<Error?> TravaDoEncerramentoAsync(int id, CancellationToken cancellationToken)
    {
        var (totalCiclos, ciclos) = await repository.ListCiclosNaoEncerradosAsync(id, MaxCiclosListados, cancellationToken);
        var contratos = await repository.ListContratosAtivosAsync(id, cancellationToken);
        if (totalCiclos == 0 && contratos.Count == 0) return null;

        var mensagens = new List<string>();
        var details = new List<ErrorDetail>();
        if (totalCiclos > 0)
        {
            mensagens.Add(ProjetoMessages.CiclosNaoEncerrados);
            details.Add(ErrorDetail.Of(("code", "CICLOS_NAO_ENCERRADOS"), ("message", ProjetoMessages.CiclosNaoEncerrados), ("quantidade", totalCiclos)));
            details.AddRange(ciclos.Select(c => ErrorDetail.Of(("code", "CICLO_NAO_ENCERRADO"), ("ciclo_id", c.CicloId), ("ciclo_codigo", c.CicloCodigo),
                ("ativo_id", c.AtivoId), ("ativo", c.AtivoNumeroSerie ?? c.AtivoDescricao), ("status", c.Status))));
            if (totalCiclos > ciclos.Count) details.Add(ErrorDetail.Of(("code", "MAIS_CICLOS"), ("quantidade", totalCiclos - ciclos.Count)));
        }
        if (contratos.Count > 0)
        {
            mensagens.Add(ProjetoMessages.ContratosAtivos);
            details.Add(ErrorDetail.Of(("code", "CONTRATOS_ATIVOS"), ("message", ProjetoMessages.ContratosAtivos), ("quantidade", contratos.Count)));
            details.AddRange(contratos.Select(c => ErrorDetail.Of(("code", "CONTRATO_ATIVO"), ("contrato_id", c.ContratoId),
                ("numero_contrato", c.NumeroContrato))));
        }
        return new Error(ErrorType.Conflict, string.Join(" ", mensagens), "PROJETO_COM_PENDENCIAS", details);
    }

    private static string AcaoDaTrilha(string acao) => acao switch
    {
        ProjetoAcao.Inativar => "inativacao_projeto",
        ProjetoAcao.Bloquear => "bloqueio_projeto",
        ProjetoAcao.Reativar => "reativacao_projeto",
        ProjetoAcao.Encerrar => "encerramento_projeto",
        _ => "cancelamento_projeto",
    };

    // ── Exclusão (PRJ-04) ────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// DELETE /api/v1/projetos/:id: exclusão lógica só sem relacionamento (senão 409 com a mensagem da PRJ-04); o Encerrado e o Cancelado são
    /// somente leitura. O excluído sai das consultas e libera o código e o nome.
    /// </summary>
    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var projeto = await repository.GetAsync(id, cancellationToken);
        if (projeto is null) return Error.NotFound(ProjetoMessages.NotFound);
        if (await ForaDaAbrangenciaAsync(id, cancellationToken) is { } negado) return negado;
        if (projeto.SomenteLeitura) return Error.Validation(ProjetoMessages.SomenteLeitura(projeto.Status));
        if ((await repository.CountRelacionamentosAsync(id, cancellationToken)).Algum)
            return new Error(ErrorType.Conflict, ProjetoMessages.ExclusaoComVinculos, "PROJETO_COM_VINCULOS");

        var oldValues = new AuditValues
        {
            ["codigo_projeto"] = projeto.CodigoProjeto,
            ["nome_projeto"] = projeto.NomeProjeto,
            ["status"] = projeto.Status,
        };
        projeto.Excluir(clock.Now);
        repository.AddAuditLog(Audit("exclusao_projeto", id, oldValues, null));
        return await SaveAsync(async () =>
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }

    // ── Detalhe e abrangência ────────────────────────────────────────────────────────────────────────────────────────

    private async Task<ProjetoDetailDto> DetailAsync(Projeto p, CancellationToken cancellationToken)
    {
        var relacionamentos = await repository.CountRelacionamentosAsync(p.Id, cancellationToken);
        bool codigoEditavel;
        string? motivoCodigo;
        if (p.SomenteLeitura) (codigoEditavel, motivoCodigo) = (false, ProjetoMessages.SomenteLeitura(p.Status));
        else if (p.Origem == ProjetoOrigem.Integracao) (codigoEditavel, motivoCodigo) = (false, ProjetoMessages.CodigoIntegracao);
        else if (relacionamentos.Algum && !await CodigoForaDaRegraAntesDaConversaoAsync(p, cancellationToken))
            (codigoEditavel, motivoCodigo) = (false, ProjetoMessages.CodigoComVinculos);
        else (codigoEditavel, motivoCodigo) = (true, null);

        bool podeExcluir;
        string? motivoExclusao;
        if (p.SomenteLeitura) (podeExcluir, motivoExclusao) = (false, ProjetoMessages.SomenteLeitura(p.Status));
        else if (relacionamentos.Algum) (podeExcluir, motivoExclusao) = (false, ProjetoMessages.ExclusaoComVinculos);
        else (podeExcluir, motivoExclusao) = (true, null);

        // AJ-PRJ-01: as lojas pelos Vínculos de Cliente, só com vinculos_clientes consultar.
        var lojasVisiveis = currentScope.Pode(VinculosModule, Techub.Core.Application.Authorization.PermissionAction.Read);
        return new ProjetoDetailDto(p.Id, p.BusinessUnitId, p.CodigoProjeto, p.NomeProjeto, p.Descricao, p.Segmento, p.DataInicio, p.DataFim, p.Status,
            p.Origem, p.CreatedAt, p.UpdatedAt, p.Version, ProjetoAcao.Possiveis(p.Status),
            p.SomenteLeitura, codigoEditavel, motivoCodigo, podeExcluir, motivoExclusao, relacionamentos,
            await repository.ListContratosAsync(p.Id, cancellationToken), lojasVisiveis ? await repository.ListLojasAsync(p.Id, cancellationToken) : [],
            lojasVisiveis);
    }

    /// <summary>
    /// "Projetos selecionados" do usuário (nulo = todos os Projetos da empresa: "Todos os Projetos" e o administrador global). Desde o bloco B04 é
    /// a abrangência do escopo comum (AJ-USR-02: em qualquer situação; o vínculo sem abrangência = nenhum Projeto).
    /// </summary>
    private Task<IReadOnlyList<int>?> AbrangenciaAsync(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        return Task.FromResult(currentScope.ProjectRestriction() is { } restricted ? (IReadOnlyList<int>?)restricted.ToList() : null);
    }

    /// <summary>
    /// Fora da abrangência: 403 <c>projeto-fora-do-contexto</c>, com a negação registrada na trilha — a verificação "Projeto no contexto" da CTX-03
    /// no modo da abrangência (a lista e o detalhe de Projetos não seguem o Projeto ativo, PRJ-05).
    /// </summary>
    private Task<Error?> ForaDaAbrangenciaAsync(int projetoId, CancellationToken cancellationToken) =>
        projetoContexto.VerificarAsync(projetoId, ProjetoContextoModo.Abrangencia, "projetos", ProjetoMessages.ForaDoContexto, cancellationToken);

    // ── Apoio ────────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Evento <c>projeto.alterado</c> com os campos que mudaram, gravado na transação da operação (bloco B10, ABI-14: falha no evento = a operação é
    /// desfeita).
    /// </summary>
    private async Task RegistrarAlteradoAsync(int id, AuditValues oldValues, AuditValues newValues, CancellationToken cancellationToken)
    {
        var changes = FieldChanges.Compute(oldValues, newValues, ChangeTrackedFields);
        if (changes.Count == 0) return;
        var payload = EventPayload.FromSnapshot(await snapshots.ProjetoAsync(id, cancellationToken));
        payload["camposAlterados"] = FieldChanges.FieldNames(changes);
        payload["changes"] = FieldChanges.ToJson(changes);
        await domainEvents.AddAsync(new DomainEventRequest("projeto.alterado", "projeto", id)
        {
            BusinessUnitId = BusinessUnitId,
            ActorUserId = currentUser.Id,
            Payload = payload,
        }, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Código: obrigatório, sem os espaços das pontas, em maiúsculas, até 10.</summary>
    private static string? ValidarCodigo(string? raw, List<ErrorDetail> errors)
    {
        var value = raw?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(value))
        {
            errors.Add(ErrorDetail.Field(ProjetoCampos.CodigoField, ProjetoMessages.Obrigatorio(ProjetoCampos.Codigo)));
            return null;
        }
        if (value.Length > Projeto.CodigoMaxLength)
            errors.Add(ErrorDetail.Field(ProjetoCampos.CodigoField, ProjetoMessages.Maximo(ProjetoCampos.Codigo, Projeto.CodigoMaxLength)));
        return value;
    }

    private static string? Required(string? raw, string label, string field, int max, List<ErrorDetail> errors)
    {
        var value = raw?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            errors.Add(ErrorDetail.Field(field, ProjetoMessages.Obrigatorio(label)));
            return null;
        }
        if (value.Length > max) errors.Add(ErrorDetail.Field(field, ProjetoMessages.Maximo(label, max)));
        return value;
    }

    private static string? Optional(string? raw, string label, string field, int max, List<ErrorDetail> errors)
    {
        var value = Projeto.TextoOuNulo(raw);
        if (value is not null && value.Length > max) errors.Add(ErrorDetail.Field(field, ProjetoMessages.Maximo(label, max)));
        return value;
    }

    /// <summary>Segmento: vazio = nulo; informado, Corporativo ou Governo (gravado na forma da lista).</summary>
    private static string? ValidarSegmento(string? raw, List<ErrorDetail> errors)
    {
        var value = Projeto.TextoOuNulo(raw);
        if (value is null) return null;
        var naLista = ProjetoSegmento.NaLista(value);
        if (naLista is null) errors.Add(ErrorDetail.Field(ProjetoCampos.SegmentoField, ProjetoMessages.SegmentoInvalido));
        return naLista;
    }

    private static DateTime? ValidarDataInicio(string? raw, List<ErrorDetail> errors)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            errors.Add(ErrorDetail.Field(ProjetoCampos.DataInicioField, ProjetoMessages.Obrigatorio(ProjetoCampos.DataInicio)));
            return null;
        }
        var date = ParseDate(raw);
        if (date is null) errors.Add(ErrorDetail.Field(ProjetoCampos.DataInicioField, ProjetoMessages.Data(ProjetoCampos.DataInicio)));
        return date;
    }

    /// <summary>Data de Fim: vazia = nula (válida); informada, data válida.</summary>
    private static DateTime? ValidarDataFim(string? raw, List<ErrorDetail> errors, out bool valida)
    {
        valida = true;
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var date = ParseDate(raw);
        if (date is null)
        {
            valida = false;
            errors.Add(ErrorDetail.Field(ProjetoCampos.DataFimField, ProjetoMessages.Data(ProjetoCampos.DataFim)));
        }
        return date;
    }

    private static Error? ValidarJustificativa(string? raw, out string? justificativa)
    {
        justificativa = raw?.Trim();
        if (string.IsNullOrEmpty(justificativa))
            return Error.Validation(ProjetoMessages.JustificativaObrigatoria, ProjetoCampos.JustificativaField);
        return justificativa.Length > Projeto.JustificativaMaxLength
            ? Error.Validation(ProjetoMessages.Maximo(ProjetoCampos.Justificativa, Projeto.JustificativaMaxLength), ProjetoCampos.JustificativaField)
            : null;
    }

    /// <summary>Data da tela: "AAAA-MM-DD" (ou o começo de um ISO "AAAA-MM-DDT..."), data de calendário válida.</summary>
    public static DateTime? ParseDate(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.Length > 10 && text[10] == 'T') text = text[..10];
        return DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    /// <summary>Situações do filtro (uma ou várias, separadas por vírgula), em maiúsculas.</summary>
    private static IReadOnlyList<string> ParseStatus(string? raw) =>
        string.IsNullOrWhiteSpace(raw)
            ? []
            : raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => s.ToUpperInvariant()).Distinct().ToList();

    private static string? DateText(DateTime? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static bool HasError(List<ErrorDetail> errors, string field) => errors.Any(e => Equals(e["field"], field));

    /// <summary>Os campos do projeto na trilha (datas DATE como "AAAA-MM-DD").</summary>
    private static AuditValues Snapshot(Projeto p) => new()
    {
        ["codigo_projeto"] = p.CodigoProjeto,
        ["nome_projeto"] = p.NomeProjeto,
        ["descricao"] = p.Descricao,
        ["segmento"] = p.Segmento,
        ["data_inicio"] = DateText(p.DataInicio),
        ["data_fim"] = DateText(p.DataFim),
        ["status"] = p.Status,
        ["origem"] = p.Origem,
    };

    private static AuditValues Pick(AuditValues source, IEnumerable<string> keys) =>
        new(keys.Select(k => new KeyValuePair<string, object?>(k, source[k])));

    private Domain.Auditoria.AuditLog Audit(string action, int projetoId, AuditValues? oldValues, AuditValues? newValues) =>
        direct.FromEntry(new AuditEntry(action, "projetos", AuditResult.Success)
        {
            ActorUserId = currentUser.Id,
            BusinessUnitId = BusinessUnitId,
            RecordId = projetoId,
            OldValues = oldValues,
            NewValues = newValues,
        });

    private static Error ValidationError(List<ErrorDetail> errors) =>
        new(ErrorType.Validation, (string)errors[0]["message"]!, Details: errors);

    /// <summary>Conflito de edição com a mensagem da PRJ-02 (código <c>CONCURRENCY_CONFLICT</c>, para a tela oferecer "Recarregar").</summary>
    public static Error ConflitoEdicao => new(ErrorType.Conflict, ProjetoMessages.ConflitoEdicao, ConcurrencyConflictException.Code);

    /// <summary>Corrida com os índices únicos de código e nome = a mensagem da unicidade no campo; concorrência = o conflito da PRJ-02.</summary>
    private static async Task<Result> SaveAsync(Func<Task<Result>> save)
    {
        try
        {
            return await save();
        }
        catch (UniqueConstraintViolationException ex) when (ex.IndexName == CodigoUniqueIndex)
        {
            return Error.Validation(ProjetoMessages.CodigoRepetido, ProjetoCampos.CodigoField);
        }
        catch (UniqueConstraintViolationException ex) when (ex.IndexName == NomeUniqueIndex)
        {
            return Error.Validation(ProjetoMessages.NomeRepetido, ProjetoCampos.NomeField);
        }
        catch (ConcurrencyConflictException)
        {
            return ConflitoEdicao;
        }
    }

    private static JsonArray Ids(IEnumerable<int> ids) => new(ids.Select(i => (JsonNode?)JsonValue.Create(i)).ToArray());

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
