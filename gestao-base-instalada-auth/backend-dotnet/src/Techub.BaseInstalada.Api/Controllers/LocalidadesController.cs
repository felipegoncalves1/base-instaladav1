using Techub.BaseInstalada.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Historico;
using Techub.BaseInstalada.Application.Localidades;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Localidades da BU ativa (LocalidadesController do Node), permissão do módulo <c>localidades</c>. Ids da rota com
/// <c>Number(...)</c>, como lá (inválido = "não encontrada"); cada rota com a mensagem de erro do Node.
/// </summary>
[Route("api/v1/localidades")]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Localidades.Localidade))]
public sealed class LocalidadesController(LocalidadeService localidades) : ApiControllerBase
{
    private const string Module = "localidades";

    [HttpGet]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao listar localidades.")]
    public async Task<IActionResult> List(
        [FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? search,
        [FromQuery(Name = "cliente_id")] string? clienteId, [FromQuery] string? status, [FromQuery] string? cidade, [FromQuery] string? estado,
        [FromQuery(Name = "codigo_localidade")] string? codigoLocalidade, [FromQuery] string? sort, CancellationToken cancellationToken)
    {
        var query = new LocalidadeListQuery(NodeCompat.ToNumber(page), NodeCompat.ToNumber(pageSize), search, NodeCompat.ToNumber(clienteId),
            status, cidade, estado, codigoLocalidade, sort);
        return Success(await localidades.ListAsync(query, cancellationToken), "Localidades listadas com sucesso.");
    }

    /// <summary>GET /api/v1/localidades/:id/alteracoes: histórico campo a campo (HistoryService genérico do Node).</summary>
    [HttpGet("{id}/alteracoes")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(ChangeHistoryService.FallbackMessage)]
    public async Task<IActionResult> Alteracoes(string id, [FromServices] ChangeHistoryService history, CancellationToken cancellationToken) =>
        FromResult(await history.GetAsync(HistoryResources.Localidades, NodeCompat.ToNumber(id), cancellationToken), ChangeHistoryService.SuccessMessage);

    [HttpGet("{id}")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao carregar localidade.")]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken) =>
        FromResult(await localidades.GetAsync(RouteIds.Number(id), cancellationToken), "Localidade carregada.");

    [HttpPost]
    [RequirePermission(Module, PermissionAction.Create)]
    [ErrorFallback("Erro ao criar localidade.")]
    public async Task<IActionResult> Create([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateLocalidadeInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await localidades.CreateAsync(body ?? new CreateLocalidadeInput(), cancellationToken), "Localidade criada com sucesso.",
            StatusCodes.Status201Created);

    [HttpPut("{id}")]
    [HttpPatch("{id}")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Erro ao atualizar localidade.")]
    public async Task<IActionResult> Update(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] UpdateLocalidadeInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await localidades.UpdateAsync(RouteIds.Number(id), body ?? new UpdateLocalidadeInput(), cancellationToken),
            "Localidade atualizada com sucesso.");

    [HttpDelete("{id}")]
    [RequirePermission(Module, PermissionAction.Delete)]
    [ErrorFallback("Erro ao excluir localidade.")]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken) =>
        FromResult(await localidades.DeleteAsync(RouteIds.Number(id), cancellationToken), "Localidade excluída com sucesso.");
}
