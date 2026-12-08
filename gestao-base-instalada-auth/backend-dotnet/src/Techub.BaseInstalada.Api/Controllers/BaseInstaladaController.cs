using Techub.BaseInstalada.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Historico;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Ciclos da Base Instalada (BaseInstaladaController do Node), permissão do módulo <c>base_instalada</c>. Ids da rota com
/// <c>Number(...)</c> (inválido = "não encontrado"); parâmetros numéricos da query com <c>Number(...)</c> (inválido ou 0 = sem
/// filtro). Os literais (<c>projetos-ativos</c>, <c>ciclos-por-ativo</c>, <c>export</c>, <c>encerrar-lote</c>) têm precedência
/// sobre <c>{id}</c>.
/// </summary>
[Route("api/v1/base-instalada")]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Ciclos.BaseInstaladaCiclo))]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Projetos.Projeto), "projectId")]
public sealed partial class BaseInstaladaController(CicloQueryService consultas) : ApiControllerBase
{
    private const string Module = "base_instalada";

    // ── Leitura ──────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/v1/base-instalada/projetos/:projectId/overview (visão do projeto).</summary>
    [HttpGet("projetos/{projectId}/overview")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao carregar overview do projeto.")]
    public async Task<IActionResult> ProjectOverview(string projectId, CancellationToken cancellationToken)
    {
        // `!projectId || isNaN(projectId)` → sendError(..., 400): código BAD_REQUEST, sem detalhes.
        if (NodeCompat.ToNumber(projectId) is not { } id || id == 0)
            return Failure(StatusCodes.Status400BadRequest, CicloMessages.ProjetoIdInvalido, "BAD_REQUEST");
        return FromResult(await consultas.GetProjectOverviewAsync(id, cancellationToken), "Overview do projeto carregado.");
    }

    /// <summary>GET /api/v1/base-instalada/projetos-ativos (grade de projetos com equipamentos).</summary>
    [HttpGet("projetos-ativos")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao listar projetos.")]
    public async Task<IActionResult> ProjetosAtivos(CancellationToken cancellationToken) =>
        Success(await consultas.ListProjetosComAtivosAsync(cancellationToken), "Projetos com equipamentos ativos.");

    /// <summary>GET /api/v1/base-instalada/ciclos-por-ativo (telas Visão geral e Projeto).</summary>
    [HttpGet("ciclos-por-ativo")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao listar ativos com ciclos.")]
    public async Task<IActionResult> CiclosPorAtivo([FromQuery] CicloQueryString query, CancellationToken cancellationToken) =>
        Success(await consultas.ListPorAtivoAsync(query.ToQuery() with { Sort = null }, cancellationToken), "Ativos com ciclos listados com sucesso.");

    /// <summary>GET /api/v1/base-instalada/export: a listagem com os mesmos filtros e ordenação, em .xlsx (até 10.000 linhas).</summary>
    [HttpGet("export")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Não foi possível exportar a base instalada.")]
    public async Task<IActionResult> Export([FromQuery] CicloQueryString query, [FromServices] CicloExportService export,
        CancellationToken cancellationToken) =>
        // O ExportController do Node lê os números com Number(...) e ignora página/tamanho.
        FromFile(await export.ExportAsync(query.ToQuery() with { Page = null, PageSize = null }, cancellationToken));

    /// <summary>
    /// GET /api/v1/base-instalada/conversao/relatorio (bloco B11, administrador global): o relatório da migração da ABI-07 (Inativos convertidos sem data,
    /// excluídos fora de Cancelado) e da ABI-13 (ciclos que ainda apontam para um Aditivo sem Contrato pai), em todas as empresas.
    /// </summary>
    [HttpGet("conversao/relatorio")]
    [RequireGlobalAdmin]
    [ErrorFallback("Erro ao gerar o relatório da conversão dos ciclos.")]
    public async Task<IActionResult> RelatorioConversao([FromServices] CicloConversaoService conversao, CancellationToken cancellationToken) =>
        Success(await conversao.RelatorioAsync(cancellationToken), "Relatório da conversão dos ciclos.");

    /// <summary>GET /api/v1/base-instalada (listagem de ciclos).</summary>
    [HttpGet]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao listar ciclos.")]
    public async Task<IActionResult> List([FromQuery] CicloQueryString query, CancellationToken cancellationToken) =>
        Success(await consultas.ListAsync(query.ToListQuery(), cancellationToken), "Ciclos listados com sucesso.");

    /// <summary>GET /api/v1/base-instalada/:id/timeline.</summary>
    [HttpGet("{id}/timeline")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao obter timeline.")]
    public async Task<IActionResult> Timeline(string id, CancellationToken cancellationToken) =>
        FromResult(await consultas.GetTimelineAsync(RouteIds.Number(id), cancellationToken), "Timeline do ciclo obtida com sucesso.");

    /// <summary>GET /api/v1/base-instalada/:id/historico (trilha do ciclo, paginada). Não confundir com <c>/alteracoes</c>.</summary>
    [HttpGet("{id}/historico")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao obter histórico.")]
    public async Task<IActionResult> Historico(string id, [FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? sort,
        CancellationToken cancellationToken) =>
        FromResult(await consultas.GetHistoricoAsync(RouteIds.Number(id), NodeCompat.ToNumber(page), NodeCompat.ToNumber(pageSize), sort == "asc",
            cancellationToken), "Histórico do ciclo obtido com sucesso.");

    /// <summary>
    /// GET /api/v1/base-instalada/:id/alteracoes: histórico campo a campo (HistoryService genérico do Node). Bloco B09 (AJ-BI-02): ciclo de Projeto fora
    /// do contexto = 403 <c>projeto-fora-do-contexto</c>.
    /// </summary>
    [HttpGet("{id}/alteracoes")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(ChangeHistoryService.FallbackMessage)]
    public async Task<IActionResult> Alteracoes(string id, [FromServices] ChangeHistoryService history, CancellationToken cancellationToken)
    {
        var cicloId = NodeCompat.ToNumber(id);
        if (await consultas.VerificarContextoAsync(cicloId, cancellationToken) is { } negado) return Failure(negado);
        return FromResult(await history.GetAsync(HistoryResources.BaseInstalada, cicloId, cancellationToken), ChangeHistoryService.SuccessMessage);
    }

    /// <summary>GET /api/v1/base-instalada/:id (detalhe com <c>historico</c> e <c>version</c>).</summary>
    [HttpGet("{id}")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao buscar ciclo.")]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken) =>
        FromResult(await consultas.GetAsync(RouteIds.Number(id), cancellationToken), "Ciclo encontrado.");

    /// <summary>
    /// GET /api/v1/base-instalada/:id/conferencia-oe (bloco B11, ABI-10): o painel "Conferência para o OE" do ciclo — informativo, com a mensagem e o
    /// link para corrigir cada ponto. Segue a abrangência do usuário, e não o Projeto ativo (exceção da CTX-03): fora da abrangência, 403
    /// <c>projeto-fora-do-contexto</c>.
    /// </summary>
    [HttpGet("{id}/conferencia-oe")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao montar a conferência para o OE.")]
    public async Task<IActionResult> ConferenciaOe(string id, CancellationToken cancellationToken) =>
        FromResult(await consultas.GetConferenciaOeAsync(RouteIds.Number(id), cancellationToken), "Conferência para o OE do ciclo.");

    /// <summary>
    /// GET /api/v1/base-instalada/:id/solicitacoes-oe (bloco B13, ABI-02): as Solicitações do OE não decididas do ciclo ou do Ativo dele — o aviso "Há
    /// Solicitação do OE em análise para este ciclo: nº {Nº} ({tipo})" na tela do ciclo. Não bloqueia a edição. Segue as regras do detalhe do ciclo
    /// (<c>base_instalada</c> consultar; Projeto ativo).
    /// </summary>
    [HttpGet("{id}/solicitacoes-oe")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(Techub.BaseInstalada.Application.SolicitacoesOe.SolicitacaoOeMessages.DoCicloErro)]
    public async Task<IActionResult> SolicitacoesOe(string id,
        [FromServices] Techub.BaseInstalada.Application.SolicitacoesOe.SolicitacaoOeQueryService solicitacoes, CancellationToken cancellationToken) =>
        FromResult(await solicitacoes.DoCicloAsync(RouteIds.Number(id), cancellationToken), "Solicitações do OE do ciclo.");

    // ── Inclusão e alteração ─────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>POST /api/v1/base-instalada: <c>{ id, ciclo_codigo }</c> (código pela SEQUENCE).</summary>
    [HttpPost]
    [RequirePermission(Module, PermissionAction.Create)]
    [ErrorFallback("Erro ao criar ciclo.")]
    public async Task<IActionResult> Create([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateCicloInput? body,
        [FromServices] CicloService ciclos, [FromServices] IPermissionService permissoes, CancellationToken cancellationToken)
    {
        // Bloco B12 (ABI-17): a inclusão com troca técnica também passa o substituído a Em processo de devolução — exige base_instalada alterar, além de
        // incluir; a negação vai para a trilha.
        if (body is not null && CicloValues.ToBool(body.TrocaTecnica)
            && await permissoes.AuthorizeAsync(new PermissionRequest(Module, PermissionAction.Update, PermissionScope.ActiveBusinessUnit), cancellationToken)
                is { IsFailure: true } negado)
            return Failure(negado.Error!);
        return FromResult(await ciclos.CreateAsync(body ?? new CreateCicloInput(), cancellationToken), "Ciclo criado com sucesso.", StatusCodes.Status201Created);
    }

    // ── Movimentações (bloco B12: ABI-08, ABI-09, ABI-17) ────────────────────────────────────────────────────────────

    /// <summary>
    /// POST /api/v1/base-instalada/:id/troca-endereco (ABI-08): a origem Ativa passa a Em movimentação e nasce o destino na loja informada
    /// (<c>{ cliente_id, data_saida, status_destino?, data_ativacao?, version? }</c>). <c>base_instalada</c> alterar, no Projeto do ciclo.
    /// </summary>
    [HttpPost("{id}/troca-endereco")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Erro ao registrar a Troca de Endereço.")]
    public async Task<IActionResult> TrocaEndereco(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] TrocaEnderecoInput? body,
        [FromServices] CicloService ciclos, CancellationToken cancellationToken) =>
        FromResult(await ciclos.IniciarTrocaEnderecoAsync(RouteIds.Number(id), body ?? new TrocaEnderecoInput(), cancellationToken),
            "Troca de Endereço registrada.");

    /// <summary>POST /api/v1/base-instalada/:id/troca-endereco/concluir (ABI-08): encerra a origem Em movimentação, com o destino Ativo.</summary>
    [HttpPost("{id}/troca-endereco/concluir")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Erro ao concluir a Troca de Endereço.")]
    public async Task<IActionResult> ConcluirTrocaEndereco(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EtapaTrocaEnderecoInput? body,
        [FromServices] CicloService ciclos, CancellationToken cancellationToken) =>
        FromResult(await ciclos.ConcluirTrocaEnderecoAsync(RouteIds.Number(id), body ?? new EtapaTrocaEnderecoInput(), cancellationToken),
            "Troca de Endereço concluída.");

    /// <summary>
    /// POST /api/v1/base-instalada/:id/troca-endereco/desistir (ABI-08; <c>:id</c> = a origem ou o destino): com a justificativa, antes da efetivação.
    /// Exige <c>base_instalada</c> alterar, e não excluir (Q-060 a).
    /// </summary>
    [HttpPost("{id}/troca-endereco/desistir")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Erro ao desistir da Troca de Endereço.")]
    public async Task<IActionResult> DesistirTrocaEndereco(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EtapaTrocaEnderecoInput? body,
        [FromServices] CicloService ciclos, CancellationToken cancellationToken) =>
        FromResult(await ciclos.DesistirTrocaEnderecoAsync(RouteIds.Number(id), body ?? new EtapaTrocaEnderecoInput(), cancellationToken),
            "Desistência da Troca de Endereço registrada.");

    /// <summary>POST /api/v1/base-instalada/:id/troca-endereco/converter-devolucao (ABI-08): a origem Em movimentação passa a Em processo de devolução.</summary>
    [HttpPost("{id}/troca-endereco/converter-devolucao")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Erro ao converter a Troca de Endereço em devolução.")]
    public async Task<IActionResult> ConverterTrocaEnderecoDevolucao(string id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EtapaTrocaEnderecoInput? body, [FromServices] CicloService ciclos,
        CancellationToken cancellationToken) =>
        FromResult(await ciclos.ConverterTrocaEnderecoEmDevolucaoAsync(RouteIds.Number(id), body ?? new EtapaTrocaEnderecoInput(), cancellationToken),
            "Troca de Endereço convertida em devolução.");

    /// <summary>
    /// POST /api/v1/base-instalada/:id/mudar-vinculo (ABI-09): do ciclo Ativo, o Contrato novo ou o Projeto novo e um Contrato dele
    /// (<c>{ projeto_id?, contrato_id, aditivo_id?, data_efetiva, version? }</c>). Os dois Projetos seguem a abrangência, e não o Projeto ativo.
    /// </summary>
    [HttpPost("{id}/mudar-vinculo")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Erro ao mudar o Contrato ou o Projeto do ciclo.")]
    public async Task<IActionResult> MudarVinculo(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] MudarVinculoInput? body,
        [FromServices] CicloService ciclos, CancellationToken cancellationToken) =>
        FromResult(await ciclos.MudarVinculoAsync(RouteIds.Number(id), body ?? new MudarVinculoInput(), cancellationToken),
            "Mudança de Contrato ou Projeto registrada.");

    /// <summary>
    /// POST /api/v1/base-instalada/:id/troca-tecnica (ABI-17; <c>:id</c> = o ciclo Ativo do equipamento substituído): o corpo da inclusão do ciclo novo
    /// (<c>ativo_id</c>, <c>status</c>, <c>data_troca</c>, os campos do status…); a loja, o Projeto, o Contrato e o Aditivo vêm do substituído. Exige
    /// <c>base_instalada</c> incluir e alterar [proposta].
    /// </summary>
    [HttpPost("{id}/troca-tecnica")]
    [RequirePermission(Module, PermissionAction.Create)]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Erro ao registrar a troca técnica.")]
    public async Task<IActionResult> TrocaTecnica(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateCicloInput? body,
        [FromServices] CicloService ciclos, CancellationToken cancellationToken)
    {
        var substituido = RouteIds.Number(id);
        if (substituido == 0) return Failure(Error.NotFound(CicloMessages.NotFound));
        var entrada = (body ?? new CreateCicloInput()) with
        {
            TrocaTecnica = System.Text.Json.JsonSerializer.SerializeToElement(true),
            CicloSubstitutoId = System.Text.Json.JsonSerializer.SerializeToElement(substituido),
        };
        return FromResult(await ciclos.CreateAsync(entrada, cancellationToken), "Troca técnica registrada.", StatusCodes.Status201Created);
    }

    /// <summary>PUT/PATCH /api/v1/base-instalada/:id (concorrência otimista pela <c>version</c>).</summary>
    [HttpPut("{id}")]
    [HttpPatch("{id}")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Erro ao atualizar ciclo.")]
    public async Task<IActionResult> Update(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] UpdateCicloInput? body,
        [FromServices] CicloService ciclos, CancellationToken cancellationToken) =>
        FromResult(await ciclos.UpdateAsync(RouteIds.Number(id), body ?? new UpdateCicloInput(), cancellationToken), "Ciclo atualizado com sucesso.");

    // ── Transições de status (TransicaoController do Node: respostas fora do envelope) ──────────────────────────────

    /// <summary>
    /// POST /api/v1/base-instalada/:id/transicionar-status. Resposta <c>{ success: true, data }</c> ou
    /// <c>{ success: false, message }</c>, sem <c>message</c>/<c>metadata</c> de envelope, como o Node.
    /// </summary>
    [HttpPost("{id}/transicionar-status")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(TransicaoErroMessage)]
    public async Task<IActionResult> TransicionarStatus(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] TransicionarStatusInput? body,
        [FromServices] CicloService ciclos, [FromServices] IPermissionService permissoes, [FromServices] ILogger<BaseInstaladaController> logger,
        CancellationToken cancellationToken)
    {
        if (TransicaoId(id) is not { } cicloId) return RawFailure(StatusCodes.Status400BadRequest, RouteIds.InvalidIdMessage);
        if (string.IsNullOrEmpty(body?.Status)) return RawFailure(StatusCodes.Status400BadRequest, "O campo \"status\" é obrigatório.");
        // Bloco B11 (ABI-07): o cancelamento (passagem para Cancelado) exige base_instalada excluir, também por esta rota; a negação vai para a trilha.
        if (Techub.BaseInstalada.Domain.Ciclos.CicloStateMachine.ExigeExcluir(body.Status)
            && await permissoes.AuthorizeAsync(new PermissionRequest(Module, PermissionAction.Delete, PermissionScope.ActiveBusinessUnit), cancellationToken)
                is { IsFailure: true } negado)
            return RawFailure(negado.Error!.Status, negado.Error.Message);
        try
        {
            return Raw(await ciclos.TransicionarAsync(cicloId, body, cancellationToken));
        }
        catch (OperationNotRecordedException ex)
        {
            // Bloco B10 (ABI-14): o evento não foi registrado — a transição foi desfeita.
            logger.LogError(ex, "[TransicaoController] Evento da transição não registrado.");
            return new ObjectResult(new { success = false, message = ex.Message, code = OperationNotRecordedException.Code })
            {
                StatusCode = StatusCodes.Status503ServiceUnavailable,
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[TransicaoController] Erro ao transicionar status.");
            return RawFailure(StatusCodes.Status500InternalServerError, TransicaoErroMessage);
        }
    }

    /// <summary>GET /api/v1/base-instalada/:id/proximas-transicoes (fora do envelope).</summary>
    [HttpGet("{id}/proximas-transicoes")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(ProximasErroMessage)]
    public async Task<IActionResult> ProximasTransicoes(string id, [FromServices] CicloService ciclos, [FromServices] ILogger<BaseInstaladaController> logger,
        CancellationToken cancellationToken)
    {
        if (TransicaoId(id) is not { } cicloId) return RawFailure(StatusCodes.Status400BadRequest, RouteIds.InvalidIdMessage);
        try
        {
            return Raw(await ciclos.ProximasTransicoesAsync(cicloId, cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[TransicaoController] Erro ao buscar próximas transições.");
            return RawFailure(StatusCodes.Status500InternalServerError, ProximasErroMessage);
        }
    }

    /// <summary>GET /api/v1/base-instalada/:id/status-history (fora do envelope; autor "nome (login)").</summary>
    [HttpGet("{id}/status-history")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(StatusHistoryErroMessage)]
    public async Task<IActionResult> StatusHistory(string id, [FromServices] CicloService ciclos, [FromServices] ILogger<BaseInstaladaController> logger,
        CancellationToken cancellationToken)
    {
        if (TransicaoId(id) is not { } cicloId) return RawFailure(StatusCodes.Status400BadRequest, RouteIds.InvalidIdMessage);
        try
        {
            return Raw(await ciclos.StatusHistoryAsync(cicloId, cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[TransicaoController] Erro ao buscar histórico de status.");
            return RawFailure(StatusCodes.Status500InternalServerError, StatusHistoryErroMessage);
        }
    }

    private const string TransicaoErroMessage = "Erro ao processar a transição de status.";
    private const string ProximasErroMessage = "Erro ao buscar próximas transições.";
    private const string StatusHistoryErroMessage = "Erro ao buscar histórico de status.";

    /// <summary><c>Number(req.params.id)</c> com <c>!id || isNaN(id)</c> = 400 "ID inválido.".</summary>
    private static int? TransicaoId(string raw) => NodeCompat.ToNumber(raw) is { } id && id != 0 ? id : null;

    /// <summary><c>res.json({ success: true, data })</c> ou <c>res.status(err.status).json({ success: false, message })</c>.</summary>
    private static IActionResult Raw<T>(Result<T> result) =>
        result.IsSuccess
            ? new ObjectResult(new { success = true, data = result.Value }) { StatusCode = StatusCodes.Status200OK }
            // Bloco B09 (AJ-BI-02): o ciclo de Projeto fora do contexto leva o código (CTX-03) na resposta fora do envelope; bloco B10 (ABI-14): o ciclo
            // alterado por outro usuário também (CONCURRENCY_CONFLICT, para a tela oferecer "Recarregar").
            : result.Error!.Code is Techub.BaseInstalada.Application.Acesso.ContextoMessages.ProjetoForaDoContextoCode or ConcurrencyConflictException.Code
                ? new ObjectResult(new { success = false, message = result.Error.Message, code = result.Error.Code }) { StatusCode = result.Error.Status }
                : RawFailure(result.Error.Status, result.Error.Message);

    private static IActionResult RawFailure(int status, string message) =>
        new ObjectResult(new { success = false, message }) { StatusCode = status };

    // ── Encerramento e cancelamento ──────────────────────────────────────────────────────────────────────────────────

    /// <summary>POST /api/v1/base-instalada/:id/encerrar.</summary>
    [HttpPost("{id}/encerrar")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Erro ao encerrar ciclo.")]
    public async Task<IActionResult> Encerrar(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EncerrarCicloInput? body,
        [FromServices] CicloService ciclos, CancellationToken cancellationToken) =>
        FromResult(await ciclos.EncerrarAsync(RouteIds.Number(id), body ?? new EncerrarCicloInput(), cancellationToken), "Ciclo encerrado com sucesso.");

    /// <summary>
    /// DELETE /api/v1/base-instalada/:id. Bloco B11 (ABI-07): a passagem para Cancelado (só de Pendente e Em implantação), com o motivo obrigatório —
    /// no corpo (<c>{ motivo, version }</c>) ou na query (<c>?motivo=</c>); sem exclusão lógica. Bloco B10 (ABI-14): <c>?version=</c> (ou
    /// <c>version</c> no corpo) = a versão carregada pela tela.
    /// </summary>
    [HttpDelete("{id}")]
    [RequirePermission(Module, PermissionAction.Delete)]
    [ErrorFallback("Erro ao cancelar ciclo.")]
    public async Task<IActionResult> Cancelar(string id, [FromQuery] string? version, [FromQuery] string? motivo,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CancelarCicloInput? body, [FromServices] CicloService ciclos,
        CancellationToken cancellationToken)
    {
        var entrada = body ?? new CancelarCicloInput();
        if (entrada.Motivo is null && motivo is not null) entrada = entrada with { Motivo = motivo };
        if (entrada.Version is null && !string.IsNullOrEmpty(version)) entrada = entrada with { Version = System.Text.Json.JsonSerializer.SerializeToElement(version) };
        return FromResult(await ciclos.CancelarAsync(RouteIds.Number(id), entrada, cancellationToken), "Ciclo cancelado com sucesso.");
    }

    /// <summary>POST /api/v1/base-instalada/encerrar-lote/previa — <c>{ ids }</c>: o que vai acontecer com cada ciclo (sem gravar).</summary>
    [HttpPost("encerrar-lote/previa")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Não foi possível calcular o resumo do lote.")]
    public async Task<IActionResult> EncerrarLotePrevia([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] System.Text.Json.JsonElement? body,
        [FromServices] CicloLoteService lote, CancellationToken cancellationToken) =>
        FromResult(await lote.PreviaAsync(body, cancellationToken), "Success");

    /// <summary>POST /api/v1/base-instalada/encerrar-lote — encerra um por um pelo encerramento individual.</summary>
    [HttpPost("encerrar-lote")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Não foi possível encerrar os ciclos.")]
    public async Task<IActionResult> EncerrarLote([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] System.Text.Json.JsonElement? body,
        [FromServices] CicloLoteService lote, CancellationToken cancellationToken)
    {
        var result = await lote.ExecutarAsync(body, cancellationToken);
        return result.IsSuccess ? Success(result.Value, $"{result.Value.Encerrados} ciclo(s) encerrado(s).") : Failure(result.Error!);
    }
}

/// <summary>Query string das listagens de ciclos (os mesmos nomes do Node).</summary>
public sealed class CicloQueryString
{
    [FromQuery(Name = "page")] public string? Page { get; init; }
    [FromQuery(Name = "pageSize")] public string? PageSize { get; init; }
    [FromQuery(Name = "search")] public string? Search { get; init; }
    [FromQuery(Name = "status")] public string? Status { get; init; }
    [FromQuery(Name = "situacao")] public string? Situacao { get; init; }
    [FromQuery(Name = "status_operacional")] public string? StatusOperacional { get; init; }
    [FromQuery(Name = "ativo_id")] public string? AtivoId { get; init; }
    [FromQuery(Name = "cliente_id")] public string? ClienteId { get; init; }
    [FromQuery(Name = "projeto_id")] public string? ProjetoId { get; init; }
    [FromQuery(Name = "contrato_id")] public string? ContratoId { get; init; }
    [FromQuery(Name = "numero_serie")] public string? NumeroSerie { get; init; }
    [FromQuery(Name = "patrimonio")] public string? Patrimonio { get; init; }
    [FromQuery(Name = "ciclo_codigo")] public string? CicloCodigo { get; init; }
    [FromQuery(Name = "data_inicio")] public string? DataInicio { get; init; }
    [FromQuery(Name = "data_fim")] public string? DataFim { get; init; }
    [FromQuery(Name = "sort")] public string? Sort { get; init; }
    [FromQuery(Name = "nf_saida")] public string? NfSaida { get; init; }
    [FromQuery(Name = "nf_saida_serie")] public string? NfSaidaSerie { get; init; }
    [FromQuery(Name = "filial_id")] public string? FilialId { get; init; }
    [FromQuery(Name = "chave_acesso")] public string? ChaveAcesso { get; init; }

    /// <summary>Bloco B11 (ABI-10): "Com pendência para o OE" (<c>pendencia_oe=1</c> ou <c>true</c>) — a lista passa a seguir a abrangência.</summary>
    [FromQuery(Name = "pendencia_oe")] public string? PendenciaOe { get; init; }

    /// <summary>
    /// <c>x ? Number(x) : undefined</c> nos números (NaN = sem valor). Sem os filtros fiscais: <c>ciclos-por-ativo</c> e a
    /// exportação do Node não os repassam.
    /// </summary>
    public CicloListQuery ToQuery() => new(
        NodeCompat.ToNumber(Page), NodeCompat.ToNumber(PageSize), Search, Status, Situacao, StatusOperacional,
        NodeCompat.ToNumber(AtivoId), NodeCompat.ToNumber(ClienteId), NodeCompat.ToNumber(ProjetoId), NodeCompat.ToNumber(ContratoId),
        NumeroSerie, Patrimonio, CicloCodigo, DataInicio, DataFim, Sort);

    /// <summary>Listagem <c>GET /base-instalada</c>: também os filtros fiscais (repassados pelo Node desde 29/11).</summary>
    public CicloListQuery ToListQuery() => ToQuery() with
    {
        NfSaida = NfSaida,
        NfSaidaSerie = NfSaidaSerie,
        FilialId = NodeCompat.ToNumber(FilialId),
        ChaveAcesso = ChaveAcesso,
        PendenciaOe = PendenciaOe is "1" or "true" or "SIM",
    };
}
