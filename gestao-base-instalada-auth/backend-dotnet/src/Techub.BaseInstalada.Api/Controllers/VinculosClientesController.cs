using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Api.Security;
using Techub.BaseInstalada.Application.Historico;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Tela "Vínculos de Clientes" (bloco B07 — CLI-04 e CLI-05), permissão do módulo <c>vinculos_clientes</c> (novo no catálogo): consultar (lista,
/// detalhe, histórico e as opções da tela), incluir (novo vínculo) e alterar (edição e encerramento). Não há exclusão de vínculo. Ids da rota com
/// <c>Number(...)</c> (inválido = "Vínculo de Cliente não encontrado.").
/// </summary>
[Route("api/v1/vinculos-clientes")]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Clientes.VinculoCliente))]
public sealed class VinculosClientesController(VinculoClienteService vinculos) : ApiControllerBase
{
    private const string Module = "vinculos_clientes";

    /// <summary>
    /// GET /api/v1/vinculos-clientes?cliente_id=&amp;cliente=&amp;busca=&amp;projeto_id=&amp;contrato_id=&amp;status=&amp;periodo_inicio=&amp;periodo_fim=&amp;sort=&amp;order=&amp;page=&amp;pageSize=
    /// — <c>busca</c>: a busca única do cabeçalho (cliente, Projeto ou Contrato, por palavra).
    /// </summary>
    [HttpGet]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(VinculoClienteMessages.ListarErro)]
    public async Task<IActionResult> List(
        [FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery(Name = "cliente_id")] string? clienteId, [FromQuery] string? cliente,
        [FromQuery(Name = "projeto_id")] string? projetoId, [FromQuery(Name = "contrato_id")] string? contratoId, [FromQuery] string? status,
        [FromQuery(Name = "periodo_inicio")] string? periodoInicio, [FromQuery(Name = "periodo_fim")] string? periodoFim, [FromQuery] string? sort,
        [FromQuery] string? order, [FromQuery] string? busca, CancellationToken cancellationToken)
    {
        var query = new VinculoClienteListQuery(NodeCompat.ToNumber(page), NodeCompat.ToNumber(pageSize), NodeCompat.ToNumber(clienteId), cliente,
            NodeCompat.ToNumber(projetoId), NodeCompat.ToNumber(contratoId), status, periodoInicio, periodoFim, sort, order, busca);
        return Success(await vinculos.ListAsync(query, cancellationToken), VinculoClienteMessages.Listados);
    }

    /// <summary>
    /// GET /api/v1/vinculos-clientes/opcoes/clientes?search=&amp;todos=&amp;id= — clientes para escolha: no novo vínculo só os Ativos; com
    /// <c>todos=true</c> (filtro da lista), também os Inativos; <c>id</c> = a etiqueta do cliente do atalho.
    /// </summary>
    [HttpGet("opcoes/clientes")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(VinculoClienteMessages.OpcoesErro)]
    public async Task<IActionResult> OpcoesClientes([FromQuery] string? search, [FromQuery] string? todos, [FromQuery] string? id,
        [FromQuery] string? pageSize, CancellationToken cancellationToken) =>
        Success(await vinculos.OpcoesClientesAsync(search, string.Equals(todos, "true", StringComparison.OrdinalIgnoreCase), NodeCompat.ToNumber(id),
            pageSize, cancellationToken), VinculoClienteMessages.Opcoes);

    /// <summary>
    /// GET /api/v1/vinculos-clientes/opcoes/projetos?search=&amp;todos= — Projetos entre os permitidos ao usuário: os Ativos (novo vínculo) ou, com
    /// <c>todos=true</c>, em qualquer situação (filtro da lista).
    /// </summary>
    [HttpGet("opcoes/projetos")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(VinculoClienteMessages.OpcoesErro)]
    public async Task<IActionResult> OpcoesProjetos([FromQuery] string? search, [FromQuery] string? pageSize, [FromQuery] string? todos,
        CancellationToken cancellationToken) =>
        Success(await vinculos.OpcoesProjetosAsync(search, pageSize, string.Equals(todos, "true", StringComparison.OrdinalIgnoreCase), cancellationToken),
            VinculoClienteMessages.Opcoes);

    /// <summary>
    /// GET /api/v1/vinculos-clientes/opcoes/contratos?projeto_id=&amp;todos= — Contratos do tipo Contrato do Projeto (sem os Aditivos): os Ativos (novo
    /// vínculo) ou, com <c>todos=true</c>, em qualquer situação (filtro da lista).
    /// </summary>
    [HttpGet("opcoes/contratos")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(VinculoClienteMessages.OpcoesErro)]
    public async Task<IActionResult> OpcoesContratos([FromQuery(Name = "projeto_id")] string? projetoId, [FromQuery] string? todos,
        CancellationToken cancellationToken) =>
        Success(await vinculos.OpcoesContratosAsync(NodeCompat.ToNumber(projetoId), string.Equals(todos, "true", StringComparison.OrdinalIgnoreCase),
            cancellationToken), VinculoClienteMessages.Opcoes);

    /// <summary>
    /// GET /api/v1/vinculos-clientes/:id/alteracoes: histórico (inclusão, edição e encerramento, com a justificativa). Bloco B09 (AJ-CLI-01): vínculo de
    /// Projeto fora do contexto = 403 <c>projeto-fora-do-contexto</c>.
    /// </summary>
    [HttpGet("{id}/alteracoes")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(ChangeHistoryService.FallbackMessage)]
    public async Task<IActionResult> Alteracoes(string id, [FromServices] ChangeHistoryService history, CancellationToken cancellationToken)
    {
        var vinculoId = NodeCompat.ToNumber(id);
        if (await vinculos.VerificarContextoAsync(vinculoId, cancellationToken) is { } negado) return Failure(negado);
        return FromResult(await history.GetAsync(HistoryResources.VinculosClientes, vinculoId, cancellationToken), ChangeHistoryService.SuccessMessage);
    }

    [HttpGet("{id}")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(VinculoClienteMessages.CarregarErro)]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken) =>
        FromResult(await vinculos.GetAsync(RouteIds.Number(id), cancellationToken), VinculoClienteMessages.Encontrado);

    /// <summary>POST /api/v1/vinculos-clientes — <c>{ cliente_id, projeto_id, contrato_id?, vigencia_inicial, vigencia_final?, justificativa? }</c>.</summary>
    [HttpPost]
    [RequirePermission(Module, PermissionAction.Create)]
    [ErrorFallback(VinculoClienteMessages.CriarErro)]
    public async Task<IActionResult> Create([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateVinculoClienteInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await vinculos.CreateAsync(body ?? new CreateVinculoClienteInput(), cancellationToken), VinculoClienteMessages.Criado,
            StatusCodes.Status201Created);

    /// <summary>PUT/PATCH /api/v1/vinculos-clientes/:id — <c>{ contrato_id?, vigencia_inicial?, vigencia_final?, version? }</c>.</summary>
    [HttpPut("{id}")]
    [HttpPatch("{id}")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(VinculoClienteMessages.AtualizarErro)]
    public async Task<IActionResult> Update(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] UpdateVinculoClienteInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await vinculos.UpdateAsync(RouteIds.Number(id), body ?? new UpdateVinculoClienteInput(), cancellationToken),
            VinculoClienteMessages.Atualizado);

    /// <summary>POST /api/v1/vinculos-clientes/:id/encerrar — <c>{ data_encerramento, justificativa, version? }</c> (CLI-05).</summary>
    [HttpPost("{id}/encerrar")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(VinculoClienteMessages.EncerrarErro)]
    public async Task<IActionResult> Encerrar(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EncerrarVinculoClienteInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await vinculos.EncerrarAsync(RouteIds.Number(id), body ?? new EncerrarVinculoClienteInput(), cancellationToken),
            VinculoClienteMessages.Encerrado);
}
