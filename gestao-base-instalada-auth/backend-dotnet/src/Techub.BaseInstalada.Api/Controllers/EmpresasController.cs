using Techub.BaseInstalada.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Empresas;
using Techub.BaseInstalada.Application.Historico;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Empresas (bloco B01 — Épico 1, EMP.1): lista, detalhe com histórico, cadastro, edição, situação, exportação e os relatórios/conversão das
/// Business Units. Tudo só do administrador global (<see cref="RequireGlobalAdminAttribute"/>: sem o privilégio, 403 GLOBAL_ADMIN_REQUIRED com
/// a negação na trilha), sem empresa ativa no cabeçalho. Ids da rota com <c>Number(...)</c> (inválido = "Empresa não encontrada.").
/// </summary>
[Route("api/v1/empresas")]
[RequireGlobalAdmin]
[SemIsolamentoEmpresa("Administração Global: a empresa é a raiz do isolamento (só o administrador global).")]
public sealed class EmpresasController(EmpresaService empresas, EmpresaConversaoService conversao) : ApiControllerBase
{
    /// <summary>GET /api/v1/empresas?search&amp;cnpj&amp;status=ATIVA,INATIVA&amp;sort&amp;order&amp;page&amp;pageSize — <c>{ data, total, page, pageSize }</c>.</summary>
    [HttpGet]
    [ErrorFallback(EmpresaMessages.ListarErro)]
    public async Task<IActionResult> List([FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? search,
        [FromQuery] string? cnpj, [FromQuery] string[]? status, [FromQuery] string? sort, [FromQuery] string? order, CancellationToken cancellationToken) =>
        FromResult(await empresas.ListAsync(Query(page, pageSize, search, cnpj, status, sort, order), cancellationToken), EmpresaMessages.Listadas);

    /// <summary>GET /api/v1/empresas/export — os mesmos filtros da lista, em .xlsx.</summary>
    [HttpGet("export")]
    [ErrorFallback("Não foi possível exportar as empresas.")]
    public async Task<IActionResult> Export([FromQuery] string? search, [FromQuery] string? cnpj, [FromQuery] string[]? status,
        [FromQuery] string? sort, [FromQuery] string? order, [FromServices] EmpresaExportService export, CancellationToken cancellationToken) =>
        FromFile(await export.ExportAsync(Query(null, null, search, cnpj, status, sort, order), cancellationToken));

    /// <summary>GET /api/v1/empresas/relatorios/codigo — relatório de tamanhos e formatos do código (EMP-05) e a situação da conversão.</summary>
    [HttpGet("relatorios/codigo")]
    [ErrorFallback(EmpresaMessages.RelatorioErro)]
    public async Task<IActionResult> RelatorioCodigo(CancellationToken cancellationToken) =>
        Success(await conversao.RelatorioCodigoAsync(cancellationToken), EmpresaMessages.RelatorioCodigo);

    /// <summary>GET /api/v1/empresas/relatorios/pendencias — empresas sem Razão Social ou sem CNPJ (EMP-05).</summary>
    [HttpGet("relatorios/pendencias")]
    [ErrorFallback(EmpresaMessages.RelatorioErro)]
    public async Task<IActionResult> RelatorioPendencias(CancellationToken cancellationToken) =>
        Success(await conversao.RelatorioPendenciasAsync(cancellationToken), EmpresaMessages.RelatorioPendencias);

    /// <summary>POST /api/v1/empresas/conversao — converte as BUs se o relatório de código estiver vazio (senão 409 indicando o relatório).</summary>
    [HttpPost("conversao")]
    [ErrorFallback(EmpresaMessages.ConversaoErro)]
    public async Task<IActionResult> Converter(CancellationToken cancellationToken) =>
        FromResult(await conversao.ConverterAsync(cancellationToken), EmpresaMessages.ConversaoExecutada);

    /// <summary>GET /api/v1/empresas/:id — detalhe (com <c>codigo_editavel</c>, <c>cnpj_editavel</c> e <c>acoes_situacao</c>).</summary>
    [HttpGet("{id}")]
    [ErrorFallback(EmpresaMessages.CarregarErro)]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken) =>
        FromResult(await empresas.GetAsync(RouteIds.Number(id), cancellationToken), EmpresaMessages.Carregada);

    /// <summary>GET /api/v1/empresas/:id/alteracoes — histórico das alterações e das mudanças de situação (com a justificativa).</summary>
    [HttpGet("{id}/alteracoes")]
    [ErrorFallback(ChangeHistoryService.FallbackMessage)]
    public async Task<IActionResult> Alteracoes(string id, [FromServices] ChangeHistoryService history, CancellationToken cancellationToken) =>
        FromResult(await history.GetAsync(HistoryResources.Empresas, NodeCompat.ToNumber(id), cancellationToken), ChangeHistoryService.SuccessMessage);

    /// <summary>POST /api/v1/empresas — cadastro (EMP-01); 201 com a empresa gravada (Ativa).</summary>
    [HttpPost]
    [ErrorFallback(EmpresaMessages.CadastrarErro)]
    public async Task<IActionResult> Create([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EmpresaInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await empresas.CreateAsync(body ?? new EmpresaInput(), cancellationToken), EmpresaMessages.Cadastrada, StatusCodes.Status201Created);

    /// <summary>PUT /api/v1/empresas/:id — edição (EMP-02), com a versão lida.</summary>
    [HttpPut("{id}")]
    [ErrorFallback(EmpresaMessages.AtualizarErro)]
    public async Task<IActionResult> Update(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EmpresaInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await empresas.UpdateAsync(RouteIds.Number(id), body ?? new EmpresaInput(), cancellationToken), EmpresaMessages.Atualizada);

    /// <summary>POST /api/v1/empresas/:id/situacao — <c>{ acao: BLOQUEAR|INATIVAR|REATIVAR|ENCERRAR, justificativa }</c> (EMP-03).</summary>
    [HttpPost("{id}/situacao")]
    [ErrorFallback(EmpresaMessages.SituacaoErro)]
    public async Task<IActionResult> AlterarSituacao(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EmpresaSituacaoInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await empresas.AlterarSituacaoAsync(RouteIds.Number(id), body ?? new EmpresaSituacaoInput(), cancellationToken),
            EmpresaMessages.SituacaoAlterada);

    private static EmpresaListQuery Query(string? page, string? pageSize, string? search, string? cnpj, string[]? status, string? sort, string? order) =>
        new(NodeCompat.ToNumber(page), NodeCompat.ToNumber(pageSize), search, cnpj, status ?? [], sort, order);
}
