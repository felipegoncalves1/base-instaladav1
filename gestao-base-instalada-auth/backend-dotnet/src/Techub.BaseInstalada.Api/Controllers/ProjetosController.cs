using Techub.BaseInstalada.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Historico;
using Techub.BaseInstalada.Application.Projetos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Projetos da empresa ativa (bloco B03 — Épico 2), permissão do módulo <c>projetos</c>: consultar (lista, detalhe, histórico — PRJ-05), incluir
/// (cadastro — PRJ-01), alterar (edição — PRJ-02 — e reativação — PRJ-03) e excluir (inativar, bloquear, encerrar, cancelar — PRJ-03 — e a exclusão
/// lógica — PRJ-04). As conversões dos projetos atuais (relatórios e execução) são só do administrador global. Ids da rota pelo <c>parseId</c>
/// (inválido = 400 "ID inválido."); erro inesperado = "Erro interno.".
/// </summary>
[Route("api/v1/projetos")]
[ErrorFallback("Erro interno.")]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Projetos.Projeto))]
public sealed class ProjetosController(ProjetoService projetos) : ApiControllerBase
{
    private const string Module = "projetos";

    [HttpGet]
    [RequirePermission(Module, PermissionAction.Read)]
    public async Task<IActionResult> List(
        [FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? search, [FromQuery] string? status,
        [FromQuery] string? segmento, [FromQuery(Name = "codigo_projeto")] string? codigoProjeto,
        [FromQuery(Name = "periodo_inicio")] string? periodoInicio, [FromQuery(Name = "periodo_fim")] string? periodoFim,
        [FromQuery] string? sort, [FromQuery] string? order, CancellationToken cancellationToken)
    {
        var query = new ProjetoListQuery(NodeCompat.ParseInt(page), NodeCompat.ParseInt(pageSize), search, status, segmento, codigoProjeto,
            periodoInicio, periodoFim, sort, order);
        return Success(await projetos.ListAsync(query, cancellationToken), "Projetos listados com sucesso.");
    }

    /// <summary>GET /api/v1/projetos/export: a listagem com os mesmos filtros e ordenação, em .xlsx (até 10.000 linhas).</summary>
    [HttpGet("export")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Não foi possível exportar os projetos.")]
    public async Task<IActionResult> Export(
        [FromQuery] string? search, [FromQuery] string? status, [FromQuery] string? segmento,
        [FromQuery(Name = "codigo_projeto")] string? codigoProjeto, [FromQuery(Name = "periodo_inicio")] string? periodoInicio,
        [FromQuery(Name = "periodo_fim")] string? periodoFim, [FromQuery] string? sort, [FromQuery] string? order,
        [FromServices] ProjetoExportService export, CancellationToken cancellationToken)
    {
        var filters = new ProjetoListQuery(null, null, search, status, segmento, codigoProjeto, periodoInicio, periodoFim, sort, order);
        return FromFile(await export.ExportAsync(filters, cancellationToken));
    }

    // ── Conversões dos projetos atuais (administrador global) ────────────────────────────────────────────────────────

    /// <summary>GET /api/v1/projetos/conversao/segmento — relatório da conversão do Segmento (PRJ-01), de todas as empresas.</summary>
    [HttpGet("conversao/segmento")]
    [RequireGlobalAdmin]
    [ErrorFallback("Erro ao carregar o relatório da conversão do Segmento.")]
    public async Task<IActionResult> RelatorioSegmento([FromServices] ProjetoConversaoService conversao, CancellationToken cancellationToken) =>
        Success(await conversao.RelatorioSegmentoAsync(cancellationToken), ProjetoMessages.RelatorioSegmento);

    /// <summary>POST /api/v1/projetos/conversao/segmento — converte se o relatório estiver sem pendência (senão 409 indicando o relatório).</summary>
    [HttpPost("conversao/segmento")]
    [RequireGlobalAdmin]
    [ErrorFallback("Erro ao executar a conversão do Segmento.")]
    public async Task<IActionResult> ConverterSegmento([FromServices] ProjetoConversaoService conversao, CancellationToken cancellationToken) =>
        FromResult(await conversao.ConverterSegmentoAsync(cancellationToken), ProjetoMessages.SegmentoExecutado);

    /// <summary>GET /api/v1/projetos/conversao/situacoes — relatório da conversão das situações (PRJ-03), de todas as empresas.</summary>
    [HttpGet("conversao/situacoes")]
    [RequireGlobalAdmin]
    [ErrorFallback("Erro ao carregar o relatório da conversão das situações.")]
    public async Task<IActionResult> RelatorioSituacoes([FromServices] ProjetoConversaoService conversao, CancellationToken cancellationToken) =>
        Success(await conversao.RelatorioSituacoesAsync(cancellationToken), ProjetoMessages.RelatorioSituacoes);

    /// <summary>POST /api/v1/projetos/conversao/situacoes — converte e aplica as regras no banco, se o relatório estiver sem pendência.</summary>
    [HttpPost("conversao/situacoes")]
    [RequireGlobalAdmin]
    [ErrorFallback("Erro ao executar a conversão das situações.")]
    public async Task<IActionResult> ConverterSituacoes([FromServices] ProjetoConversaoService conversao, CancellationToken cancellationToken) =>
        FromResult(await conversao.ConverterSituacoesAsync(cancellationToken), ProjetoMessages.SituacoesExecutado);

    // ── Consulta ─────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/v1/projetos/:id/alteracoes: histórico das alterações e das mudanças de situação (com a justificativa), pela abrangência.</summary>
    [HttpGet("{id}/alteracoes")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(ChangeHistoryService.FallbackMessage)]
    public async Task<IActionResult> Alteracoes(string id, [FromServices] ChangeHistoryService history, CancellationToken cancellationToken)
    {
        var projetoId = NodeCompat.ToNumber(id);
        if (await projetos.VerificarAbrangenciaAsync(projetoId, cancellationToken) is { } negado) return Failure(negado);
        return FromResult(await history.GetAsync(HistoryResources.Projetos, projetoId, cancellationToken), ChangeHistoryService.SuccessMessage);
    }

    [HttpGet("{id}/clientes")]
    [RequirePermission(Module, PermissionAction.Read)]
    public async Task<IActionResult> ListClientes(string id, CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } projetoId
            ? FromResult(await projetos.ListClientesAsync(projetoId, cancellationToken), "Clientes do projeto carregados.")
            : Failure(RouteIds.InvalidId);

    [HttpGet("{id}")]
    [RequirePermission(Module, PermissionAction.Read)]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } projetoId
            ? FromResult(await projetos.GetAsync(projetoId, cancellationToken), "Projeto carregado.")
            : Failure(RouteIds.InvalidId);

    // ── Cadastro, edição e exclusão ──────────────────────────────────────────────────────────────────────────────────

    [HttpPost]
    [RequirePermission(Module, PermissionAction.Create)]
    public async Task<IActionResult> Create([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateProjetoInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await projetos.CreateAsync(body ?? new CreateProjetoInput(), cancellationToken), ProjetoMessages.Criado,
            StatusCodes.Status201Created);

    [HttpPut("{id}")]
    [HttpPatch("{id}")]
    [RequirePermission(Module, PermissionAction.Update)]
    public async Task<IActionResult> Update(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] UpdateProjetoInput? body,
        CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } projetoId
            ? FromResult(await projetos.UpdateAsync(projetoId, body ?? new UpdateProjetoInput(), cancellationToken), ProjetoMessages.Atualizado)
            : Failure(RouteIds.InvalidId);

    /// <summary>DELETE /api/v1/projetos/:id — exclusão lógica só sem relacionamento (PRJ-04).</summary>
    [HttpDelete("{id}")]
    [RequirePermission(Module, PermissionAction.Delete)]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } projetoId
            ? FromResult(await projetos.DeleteAsync(projetoId, cancellationToken), ProjetoMessages.Excluido)
            : Failure(RouteIds.InvalidId);

    // ── Situação (PRJ-03): { justificativa, version? } ──────────────────────────────────────────────────────────────

    [HttpPost("{id}/inativar")]
    [RequirePermission(Module, PermissionAction.Delete)]
    [ErrorFallback("Erro ao inativar o projeto.")]
    public Task<IActionResult> Inativar(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ProjetoSituacaoInput? body,
        CancellationToken cancellationToken) => SituacaoAsync(id, ProjetoAcao.Inativar, body, cancellationToken);

    [HttpPost("{id}/bloquear")]
    [RequirePermission(Module, PermissionAction.Delete)]
    [ErrorFallback("Erro ao bloquear o projeto.")]
    public Task<IActionResult> Bloquear(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ProjetoSituacaoInput? body,
        CancellationToken cancellationToken) => SituacaoAsync(id, ProjetoAcao.Bloquear, body, cancellationToken);

    [HttpPost("{id}/reativar")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Erro ao reativar o projeto.")]
    public Task<IActionResult> Reativar(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ProjetoSituacaoInput? body,
        CancellationToken cancellationToken) => SituacaoAsync(id, ProjetoAcao.Reativar, body, cancellationToken);

    [HttpPost("{id}/encerrar")]
    [RequirePermission(Module, PermissionAction.Delete)]
    [ErrorFallback("Erro ao encerrar o projeto.")]
    public Task<IActionResult> Encerrar(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ProjetoSituacaoInput? body,
        CancellationToken cancellationToken) => SituacaoAsync(id, ProjetoAcao.Encerrar, body, cancellationToken);

    [HttpPost("{id}/cancelar")]
    [RequirePermission(Module, PermissionAction.Delete)]
    [ErrorFallback("Erro ao cancelar o projeto.")]
    public Task<IActionResult> Cancelar(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ProjetoSituacaoInput? body,
        CancellationToken cancellationToken) => SituacaoAsync(id, ProjetoAcao.Cancelar, body, cancellationToken);

    private async Task<IActionResult> SituacaoAsync(string id, string acao, ProjetoSituacaoInput? body, CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } projetoId
            ? FromResult(await projetos.MudarSituacaoAsync(projetoId, acao, body ?? new ProjetoSituacaoInput(), cancellationToken),
                ProjetoMessages.SituacaoAlterada(acao))
            : Failure(RouteIds.InvalidId);
}
