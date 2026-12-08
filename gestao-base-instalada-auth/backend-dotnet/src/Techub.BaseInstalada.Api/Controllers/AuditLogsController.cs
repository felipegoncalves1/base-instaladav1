using Microsoft.AspNetCore.Mvc;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>Consulta da trilha de auditoria (AuditController do Node, <c>authorizePermission('auditoria', 'read')</c>).</summary>
[Route("api/audit-logs")]
public sealed class AuditLogsController(AuditLogQueryService auditLogs) : ApiControllerBase
{
    /// <summary>GET /api/audit-logs?user_id&amp;action&amp;date_from&amp;date_to&amp;page&amp;limit — <c>{ data, total, page, limit }</c>.</summary>
    [HttpGet]
    [RequirePermission("auditoria", PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback(AuditLogMessages.ListarErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery(Name = "user_id")] string? userId, [FromQuery] string? action,
        [FromQuery(Name = "date_from")] string? dateFrom, [FromQuery(Name = "date_to")] string? dateTo, [FromQuery] string? page,
        [FromQuery] string? limit, CancellationToken cancellationToken) =>
        FromResult(await auditLogs.ListAsync(new AuditLogQuery(userId, action, dateFrom, dateTo, page, limit), cancellationToken),
            AuditLogMessages.Listados);
}
