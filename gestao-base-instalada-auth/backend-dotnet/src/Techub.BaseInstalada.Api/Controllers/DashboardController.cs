using Microsoft.AspNetCore.Mvc;
using Techub.BaseInstalada.Application.Dashboard;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>Dashboard da Base Instalada (DashboardController do Node): BU ativa + <c>dashboard:read</c>.</summary>
[Route("api/v1/dashboard")]
public sealed class DashboardController(DashboardService dashboard) : ApiControllerBase
{
    /// <summary>GET /api/v1/dashboard/base-instalada — indicadores, distribuições, alertas, recentes e os filtros aplicados.</summary>
    [HttpGet("base-instalada")]
    [RequirePermission("dashboard", PermissionAction.Read)]
    [ErrorFallback(DashboardService.Erro)]
    public async Task<IActionResult> Get(
        [FromQuery(Name = "data_inicio")] string? dataInicio, [FromQuery(Name = "data_fim")] string? dataFim,
        [FromQuery(Name = "cliente_id")] string? clienteId, [FromQuery(Name = "projeto_id")] string? projetoId,
        [FromQuery(Name = "contrato_id")] string? contratoId, [FromQuery(Name = "ativo_id")] string? ativoId,
        [FromQuery(Name = "status_ciclo")] string? statusCiclo, [FromQuery(Name = "situacao")] string? situacao,
        [FromQuery(Name = "status_operacional")] string? statusOperacional, [FromQuery(Name = "tipo_ativo_id")] string? tipoAtivoId,
        [FromQuery(Name = "fabricante_id")] string? fabricanteId, [FromQuery(Name = "modelo_id")] string? modeloId,
        CancellationToken cancellationToken) =>
        Success(await dashboard.GetAsync(new DashboardQuery(dataInicio, dataFim, clienteId, projetoId, contratoId, ativoId, statusCiclo, situacao,
            statusOperacional, tipoAtivoId, fabricanteId, modeloId), cancellationToken), DashboardService.Carregado);
}
