using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.EstadoDiario;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Estado diário dos ciclos e carga inicial para o Novo OE (bloco B15 — ABI-15), na empresa ativa da sessão: o histórico das execuções
/// (<c>integracoes</c> consultar), "Executar agora", a verificação dos dados e a carga inicial (<c>integracoes</c> alterar). A rotina diária roda no
/// Worker, no horário da configuração da integração (ABI-01).
/// </summary>
[Route("api/v1/integracoes/oe/estado-diario")]
public sealed class EstadoDiarioController(EstadoDiarioService estadoDiario) : ApiControllerBase
{
    private const string Module = EstadoDiarioMessages.Module;

    /// <summary>GET /api/v1/integracoes/oe/estado-diario?page&amp;pageSize — o histórico das execuções (mais recente primeiro).</summary>
    [HttpGet]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(EstadoDiarioMessages.HistoricoErro)]
    public async Task<IActionResult> Historico([FromQuery(Name = "page")] int? page, [FromQuery(Name = "pageSize")] int? pageSize,
        CancellationToken cancellationToken) =>
        Success(await estadoDiario.HistoricoAsync(page ?? 1, pageSize ?? 20, cancellationToken), EstadoDiarioMessages.Historico);

    /// <summary>POST /api/v1/integracoes/oe/estado-diario/executar — "Executar agora" (409 <c>EXECUCAO_EM_ANDAMENTO</c> "Já há execução em andamento").</summary>
    [HttpPost("executar")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(EstadoDiarioMessages.ExecutarErro)]
    public async Task<IActionResult> Executar(CancellationToken cancellationToken) =>
        FromResult(await estadoDiario.ExecutarAgoraAsync(cancellationToken), EstadoDiarioMessages.Executada);

    /// <summary>
    /// GET /api/v1/integracoes/oe/estado-diario/carga-inicial/verificacao?encerrados_desde=AAAA-MM-DD — os ciclos e lotes da carga e, por verificação
    /// do painel "Conferência para o OE", o número de ciclos.
    /// </summary>
    [HttpGet("carga-inicial/verificacao")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(EstadoDiarioMessages.VerificacaoErro)]
    public async Task<IActionResult> Verificacao([FromQuery(Name = "encerrados_desde")] string? encerradosDesde, CancellationToken cancellationToken) =>
        FromResult(await estadoDiario.VerificacaoCargaAsync(new EstadoDiarioCargaInput { EncerradosDesde = encerradosDesde }, cancellationToken),
            EstadoDiarioMessages.Verificacao);

    /// <summary>GET /api/v1/integracoes/oe/estado-diario/carga-inicial/verificacao/export?encerrados_desde= — a lista das pendências em CSV.</summary>
    [HttpGet("carga-inicial/verificacao/export")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(EstadoDiarioMessages.VerificacaoErro)]
    public async Task<IActionResult> VerificacaoCsv([FromQuery(Name = "encerrados_desde")] string? encerradosDesde, CancellationToken cancellationToken) =>
        FromFile(await estadoDiario.VerificacaoCsvAsync(new EstadoDiarioCargaInput { EncerradosDesde = encerradosDesde }, cancellationToken));

    /// <summary>POST /api/v1/integracoes/oe/estado-diario/carga-inicial <c>{ encerrados_desde }</c> — a carga inicial (pode ser repetida).</summary>
    [HttpPost("carga-inicial")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(EstadoDiarioMessages.ExecutarErro)]
    public async Task<IActionResult> CargaInicial([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EstadoDiarioCargaInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await estadoDiario.CargaInicialAsync(body ?? new EstadoDiarioCargaInput(), cancellationToken), EstadoDiarioMessages.CargaExecutada);
}
