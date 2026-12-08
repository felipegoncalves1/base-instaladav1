using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Api.Hosting;
using Techub.Core.Api.Controllers;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>GET /api/health e /api/v1/health: <c>{ status: "ok", environment }</c> (app.ts do Node).</summary>
public sealed class HealthController(IOptions<RuntimeEnvironment> environment) : ApiControllerBase
{
    [HttpGet("/api/health")]
    [HttpGet("/api/v1/health")]
    [AllowAnonymous]
    public IActionResult Get() => Success(new { status = "ok", environment = environment.Value.Name }, "Health check");
}
