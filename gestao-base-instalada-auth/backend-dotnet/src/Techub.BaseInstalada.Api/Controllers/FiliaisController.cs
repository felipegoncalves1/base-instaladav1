using Techub.BaseInstalada.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Filiais;
using Techub.BaseInstalada.Application.Historico;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Filiais da empresa ativa (bloco B02 — FIL-01), permissão do módulo <c>filiais</c>: consultar (lista, detalhe, histórico), incluir (cadastro),
/// alterar (edição e reativação) e excluir (inativação). Não há exclusão: a rota DELETE saiu. A conversão das filiais atuais (relatório e
/// execução) é só do administrador global. Ids da rota com <c>Number(...)</c> (inválido = "Filial não encontrada.").
/// </summary>
[Route("api/v1/filiais")]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Filiais.Filial))]
public sealed class FiliaisController(FilialService filiais) : ApiControllerBase
{
    private const string Module = "filiais";

    [HttpGet]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao listar filiais.")]
    public async Task<IActionResult> List(
        [FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? search, [FromQuery] string? status,
        [FromQuery] string? cidade, [FromQuery] string? estado, [FromQuery] string? sort, CancellationToken cancellationToken)
    {
        var query = new FilialListQuery(NodeCompat.ToNumber(page), NodeCompat.ToNumber(pageSize), search, status, cidade, estado, sort);
        return FromResult(await filiais.ListAsync(query, cancellationToken), "Filiais listadas com sucesso.");
    }

    /// <summary>GET /api/v1/filiais/conversao — relatório da conversão das filiais atuais (FIL-01), de todas as empresas.</summary>
    [HttpGet("conversao")]
    [RequireGlobalAdmin]
    [ErrorFallback(FilialMessages.RelatorioErro)]
    public async Task<IActionResult> RelatorioConversao([FromServices] FilialConversaoService conversao, CancellationToken cancellationToken) =>
        Success(await conversao.RelatorioAsync(cancellationToken), FilialMessages.RelatorioConversao);

    /// <summary>POST /api/v1/filiais/conversao — converte as filiais se o relatório estiver sem pendência (senão 409 indicando o relatório).</summary>
    [HttpPost("conversao")]
    [RequireGlobalAdmin]
    [ErrorFallback(FilialMessages.ConversaoErro)]
    public async Task<IActionResult> Converter([FromServices] FilialConversaoService conversao, CancellationToken cancellationToken) =>
        FromResult(await conversao.ConverterAsync(cancellationToken), FilialMessages.ConversaoExecutada);

    /// <summary>GET /api/v1/filiais/:id/alteracoes: histórico (inclusão, alteração, inativação e reativação com a justificativa).</summary>
    [HttpGet("{id}/alteracoes")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(ChangeHistoryService.FallbackMessage)]
    public async Task<IActionResult> Alteracoes(string id, [FromServices] ChangeHistoryService history, CancellationToken cancellationToken) =>
        FromResult(await history.GetAsync(HistoryResources.Filiais, NodeCompat.ToNumber(id), cancellationToken), ChangeHistoryService.SuccessMessage);

    [HttpGet("{id}")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao carregar filial.")]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken) =>
        FromResult(await filiais.GetAsync(RouteIds.Number(id), cancellationToken), "Filial carregada.");

    [HttpPost]
    [RequirePermission(Module, PermissionAction.Create)]
    [ErrorFallback("Erro ao criar filial.")]
    public async Task<IActionResult> Create([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateFilialInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await filiais.CreateAsync(body ?? new CreateFilialInput(), cancellationToken), FilialMessages.Criada, StatusCodes.Status201Created);

    [HttpPut("{id}")]
    [HttpPatch("{id}")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Erro ao atualizar filial.")]
    public async Task<IActionResult> Update(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] UpdateFilialInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await filiais.UpdateAsync(RouteIds.Number(id), body ?? new UpdateFilialInput(), cancellationToken), FilialMessages.Atualizada);

    /// <summary>POST /api/v1/filiais/:id/inativar — <c>{ justificativa, version? }</c> (permissão excluir).</summary>
    [HttpPost("{id}/inativar")]
    [RequirePermission(Module, PermissionAction.Delete)]
    [ErrorFallback(FilialMessages.InativarErro)]
    public async Task<IActionResult> Inativar(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] FilialSituacaoInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await filiais.InativarAsync(RouteIds.Number(id), body ?? new FilialSituacaoInput(), cancellationToken), FilialMessages.Inativada);

    /// <summary>POST /api/v1/filiais/:id/reativar — <c>{ justificativa, version? }</c> (permissão alterar).</summary>
    [HttpPost("{id}/reativar")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(FilialMessages.ReativarErro)]
    public async Task<IActionResult> Reativar(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] FilialSituacaoInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await filiais.ReativarAsync(RouteIds.Number(id), body ?? new FilialSituacaoInput(), cancellationToken), FilialMessages.Reativada);
}
