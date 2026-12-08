using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Api.Security;
using Techub.BaseInstalada.Application.PendenciasIntegracao;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>Os filtros das abas na query (snake_case, como a tela envia).</summary>
public sealed class PendenciasQueryString
{
    [FromQuery(Name = "de")] public string? De { get; set; }
    [FromQuery(Name = "ate")] public string? Ate { get; set; }
    [FromQuery(Name = "tipo_evento")] public string? TipoEvento { get; set; }
    [FromQuery(Name = "projeto_id")] public string? ProjetoId { get; set; }
    [FromQuery(Name = "ciclo")] public string? Ciclo { get; set; }
    [FromQuery(Name = "ativo")] public string? Ativo { get; set; }
    [FromQuery(Name = "busca")] public string? Busca { get; set; }
    [FromQuery(Name = "com_ciencia")] public string? ComCiencia { get; set; }
    [FromQuery(Name = "page")] public string? Page { get; set; }
    [FromQuery(Name = "pageSize")] public string? PageSize { get; set; }

    public PendenciasQuery ToQuery() => new()
    {
        De = De, Ate = Ate, TipoEvento = TipoEvento, ProjetoId = ProjetoId, Ciclo = Ciclo, Ativo = Ativo, Busca = Busca, ComCiencia = ComCiencia, Page = Page,
        PageSize = PageSize,
    };
}

/// <summary>
/// Pendências de integração da aplicação (bloco B15 — ABI-16), menu Integrações: as quatro abas com as permissões que já existem (Entregas com falha —
/// <c>webhook_events</c>; Eventos com erro — <c>eventos_dominio</c>; Importações com erro e Solicitações do OE recusadas no recebimento —
/// <c>integracoes</c>), o resumo do topo (contadores sem ciência e o estado da integração) e o registro de ciência (entregas e eventos:
/// <c>webhook_events</c> alterar; recusas no recebimento: <c>integracoes</c> alterar). Reenviar e Cancelar a entrega usam as rotas dos webhooks. Segue a
/// abrangência do usuário, não o Projeto ativo.
/// </summary>
[Route("api/v1/integracoes/pendencias")]
public sealed class PendenciasIntegracaoController(PendenciasIntegracaoService pendencias) : ApiControllerBase
{
    /// <summary>GET /api/v1/integracoes/pendencias/resumo — os contadores das abas que o usuário vê e o resumo da integração (sem nenhuma aba: 403).</summary>
    [HttpGet("resumo")]
    [RequireActiveBusinessUnit]
    [ErrorFallback(PendenciasIntegracaoMessages.ListarErro)]
    public async Task<IActionResult> Resumo(CancellationToken cancellationToken) =>
        FromResult(await pendencias.ResumoAsync(cancellationToken), PendenciasIntegracaoMessages.Resumo);

    /// <summary>GET /api/v1/integracoes/pendencias/entregas — entregas de webhook em falha ou esgotadas.</summary>
    [HttpGet("entregas")]
    [RequirePermission(PendenciasIntegracaoMessages.ModuloEntregas, PermissionAction.Read)]
    [ErrorFallback(PendenciasIntegracaoMessages.ListarErro)]
    public async Task<IActionResult> Entregas([FromQuery] PendenciasQueryString query, CancellationToken cancellationToken) =>
        Success(await pendencias.EntregasAsync(query.ToQuery(), cancellationToken), PendenciasIntegracaoMessages.Listadas);

    /// <summary>GET /api/v1/integracoes/pendencias/eventos — eventos de domínio com erro ou ignorados.</summary>
    [HttpGet("eventos")]
    [RequirePermission(PendenciasIntegracaoMessages.ModuloEventos, PermissionAction.Read)]
    [ErrorFallback(PendenciasIntegracaoMessages.ListarErro)]
    public async Task<IActionResult> Eventos([FromQuery] PendenciasQueryString query, CancellationToken cancellationToken) =>
        Success(await pendencias.EventosAsync(query.ToQuery(), cancellationToken), PendenciasIntegracaoMessages.Listadas);

    /// <summary>GET /api/v1/integracoes/pendencias/importacoes — itens da importação do escopo contratado com erro.</summary>
    [HttpGet("importacoes")]
    [RequirePermission(PendenciasIntegracaoMessages.ModuloIntegracoes, PermissionAction.Read)]
    [ErrorFallback(PendenciasIntegracaoMessages.ListarErro)]
    public async Task<IActionResult> Importacoes([FromQuery] PendenciasQueryString query, CancellationToken cancellationToken) =>
        Success(await pendencias.ImportacoesAsync(query.ToQuery(), cancellationToken), PendenciasIntegracaoMessages.Listadas);

    /// <summary>GET /api/v1/integracoes/pendencias/recebimentos — as Solicitações do OE recusadas no recebimento.</summary>
    [HttpGet("recebimentos")]
    [RequirePermission(PendenciasIntegracaoMessages.ModuloIntegracoes, PermissionAction.Read)]
    [ErrorFallback(PendenciasIntegracaoMessages.ListarErro)]
    public async Task<IActionResult> Recebimentos([FromQuery] PendenciasQueryString query, CancellationToken cancellationToken) =>
        Success(await pendencias.RecebimentosAsync(query.ToQuery(), cancellationToken), PendenciasIntegracaoMessages.Listadas);

    /// <summary>POST /api/v1/integracoes/pendencias/entregas/:id/ciencia <c>{ observacao }</c>.</summary>
    [HttpPost("entregas/{id:int}/ciencia")]
    [RequirePermission(PendenciasIntegracaoMessages.ModuloEntregas, PermissionAction.Update)]
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Webhooks.WebhookDelivery))]
    [ErrorFallback(PendenciasIntegracaoMessages.CienciaErro)]
    public Task<IActionResult> CienciaEntrega(int id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RegistrarCienciaInput? body,
        CancellationToken cancellationToken) =>
        CienciaAsync(IntegracaoPendenciaOrigem.Entrega, id, body, cancellationToken);

    /// <summary>POST /api/v1/integracoes/pendencias/eventos/:id/ciencia <c>{ observacao }</c> — a ciência de evento exige <c>webhook_events</c> alterar.</summary>
    [HttpPost("eventos/{id:int}/ciencia")]
    [RequirePermission(PendenciasIntegracaoMessages.ModuloEntregas, PermissionAction.Update)]
    [SemIsolamentoEmpresa("O evento de domínio não tem o filtro global da empresa: o serviço procura o evento só na empresa ativa (404 fora dela).")]
    [ErrorFallback(PendenciasIntegracaoMessages.CienciaErro)]
    public Task<IActionResult> CienciaEvento(int id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RegistrarCienciaInput? body,
        CancellationToken cancellationToken) =>
        CienciaAsync(IntegracaoPendenciaOrigem.Evento, id, body, cancellationToken);

    /// <summary>POST /api/v1/integracoes/pendencias/recebimentos/:id/ciencia <c>{ observacao }</c> — <c>integracoes</c> alterar.</summary>
    [HttpPost("recebimentos/{id:int}/ciencia")]
    [RequirePermission(PendenciasIntegracaoMessages.ModuloIntegracoes, PermissionAction.Update)]
    [SemIsolamentoEmpresa("O registro do recebimento (integration_logs) não tem o filtro global da empresa: o serviço procura só na empresa ativa (404 fora dela).")]
    [ErrorFallback(PendenciasIntegracaoMessages.CienciaErro)]
    public Task<IActionResult> CienciaRecebimento(int id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RegistrarCienciaInput? body,
        CancellationToken cancellationToken) =>
        CienciaAsync(IntegracaoPendenciaOrigem.RecebimentoOe, id, body, cancellationToken);

    private async Task<IActionResult> CienciaAsync(string origem, int id, RegistrarCienciaInput? body, CancellationToken cancellationToken) =>
        FromResult(await pendencias.RegistrarCienciaAsync(origem, id, body ?? new RegistrarCienciaInput(), cancellationToken),
            PendenciasIntegracaoMessages.CienciaRegistrada);
}
