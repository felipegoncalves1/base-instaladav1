using Techub.BaseInstalada.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Contratos;
using Techub.BaseInstalada.Application.Historico;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Contratos da BU ativa (ContratosController do Node), permissão do módulo <c>contratos</c>, com o escopo por projeto. Ids
/// da rota com <c>Number(...)</c>, como lá (inválido = "não encontrado"); cada rota com a mensagem de erro do Node.
/// </summary>
[Route("api/v1/contratos")]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Contratos.Contrato))]
public sealed class ContratosController(ContratoService contratos) : ApiControllerBase
{
    private const string Module = "contratos";

    [HttpGet]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao listar contratos.")]
    public async Task<IActionResult> List(
        [FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? search, [FromQuery] string? status,
        [FromQuery] string? tipo, [FromQuery(Name = "projeto_id")] string? projetoId, [FromQuery(Name = "numero_contrato")] string? numeroContrato,
        [FromQuery(Name = "data_inicio")] string? dataInicio, [FromQuery(Name = "data_fim")] string? dataFim, [FromQuery] string? sort,
        [FromQuery(Name = "sem_contrato_pai")] string? semContratoPai, CancellationToken cancellationToken)
    {
        // Bloco B11 (ABI-13): o filtro "Aditivo sem Contrato pai" (`sem_contrato_pai=1`).
        var query = new ContratoListQuery(NodeCompat.ToNumber(page), NodeCompat.ToNumber(pageSize), search, status, tipo,
            NodeCompat.ToNumber(projetoId), numeroContrato, dataInicio, dataFim, sort, SemContratoPai: semContratoPai is "1" or "true");
        return Success(await contratos.ListAsync(query, cancellationToken), "Contratos listados com sucesso.");
    }

    /// <summary>
    /// GET /api/v1/contratos/opcoes-contrato-pai?projeto_id=&amp;excluir_id= (bloco B11, ABI-13): as opções de Contrato pai do Aditivo — Contratos do tipo
    /// Contrato do Projeto, não Cancelados (sem o próprio registro).
    /// </summary>
    [HttpGet("opcoes-contrato-pai")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao listar as opções de Contrato pai.")]
    public async Task<IActionResult> OpcoesContratoPai([FromQuery(Name = "projeto_id")] string? projetoId, [FromQuery(Name = "excluir_id")] string? excluirId,
        CancellationToken cancellationToken) =>
        Success(await contratos.OpcoesContratoPaiAsync(NodeCompat.ToNumber(projetoId), NodeCompat.ToNumber(excluirId), cancellationToken),
            "Opções de Contrato pai.");

    /// <summary>GET /api/v1/contratos/export: a listagem com os mesmos filtros, escopo e ordenação, em .xlsx.</summary>
    [HttpGet("export")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Não foi possível exportar os contratos.")]
    public async Task<IActionResult> Export(
        [FromQuery] string? search, [FromQuery] string? status, [FromQuery] string? tipo, [FromQuery(Name = "projeto_id")] string? projetoId,
        [FromQuery(Name = "numero_contrato")] string? numeroContrato, [FromQuery(Name = "data_inicio")] string? dataInicio,
        [FromQuery(Name = "data_fim")] string? dataFim, [FromQuery] string? sort, [FromQuery(Name = "sem_contrato_pai")] string? semContratoPai,
        [FromServices] ContratoExportService export, CancellationToken cancellationToken)
    {
        var filters = new ContratoListQuery(null, null, search, status, tipo, NodeCompat.ToNumber(projetoId), numeroContrato, dataInicio,
            dataFim, sort, SemContratoPai: semContratoPai is "1" or "true");
        return FromFile(await export.ExportAsync(filters, cancellationToken));
    }

    /// <summary>
    /// GET /api/v1/contratos/:id/alteracoes: histórico campo a campo (HistoryService genérico do Node). Bloco B09 (AJ-CTR-02): Contrato de Projeto fora do
    /// contexto = 403 <c>projeto-fora-do-contexto</c>.
    /// </summary>
    [HttpGet("{id}/alteracoes")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(ChangeHistoryService.FallbackMessage)]
    public async Task<IActionResult> Alteracoes(string id, [FromServices] ChangeHistoryService history, CancellationToken cancellationToken)
    {
        var contratoId = NodeCompat.ToNumber(id);
        if (await contratos.VerificarContextoAsync(contratoId, cancellationToken) is { } negado) return Failure(negado);
        return FromResult(await history.GetAsync(HistoryResources.Contratos, contratoId, cancellationToken), ChangeHistoryService.SuccessMessage);
    }

    [HttpGet("{id}")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao buscar contrato.")]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken) =>
        FromResult(await contratos.GetAsync(RouteIds.Number(id), cancellationToken), "Contrato encontrado.");

    [HttpPost]
    [RequirePermission(Module, PermissionAction.Create)]
    [ErrorFallback("Erro ao criar contrato.")]
    public async Task<IActionResult> Create([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateContratoInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await contratos.CreateAsync(body ?? new CreateContratoInput(), cancellationToken), "Contrato criado com sucesso.",
            StatusCodes.Status201Created);

    [HttpPut("{id}")]
    [HttpPatch("{id}")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Erro ao atualizar contrato.")]
    public async Task<IActionResult> Update(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] UpdateContratoInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await contratos.UpdateAsync(RouteIds.Number(id), body ?? new UpdateContratoInput(), cancellationToken), "Contrato atualizado com sucesso.");

    [HttpDelete("{id}")]
    [RequirePermission(Module, PermissionAction.Delete)]
    [ErrorFallback("Erro ao cancelar contrato.")]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken) =>
        FromResult(await contratos.DeleteAsync(RouteIds.Number(id), cancellationToken), "Contrato cancelado com sucesso.");
}
