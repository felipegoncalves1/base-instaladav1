using Techub.BaseInstalada.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Application.Historico;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Cliente (loja) da empresa ativa (bloco B06 — CLI-01 a CLI-03 e CLI-08; bloco B07 — CLI-06, inativação e reativação; bloco B08 — CLI-07,
/// conversão das Localidades). Toda rota exige a empresa ativa da sessão e a permissão do módulo <c>clientes</c> (incluir, alterar e reativar,
/// consultar; a inativação, excluir), salvo o relatório e a execução da conversão (só do administrador global). As rotas antigas dos vínculos com
/// projetos e contratos saíram (POST/DELETE na CLI-07; GET na AJ-BI-01): 404 "Rota não encontrada.". Ids inválidos na rota se comportam como no Node
/// (<c>Number(...)</c> = NaN → não encontrado).
/// </summary>
[Route("api/v1/clientes")]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Clientes.Cliente))]
public sealed class ClientesController(ClienteService clientes) : ApiControllerBase
{
    private const string Module = "clientes";

    [HttpGet]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao listar clientes.")]
    public async Task<IActionResult> List(
        [FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? search, [FromQuery] string? status,
        [FromQuery] string? cnpj, [FromQuery(Name = "codigo_terceiros")] string? codigoTerceiros,
        [FromQuery(Name = "projeto_id")] string? projetoId, [FromQuery(Name = "contrato_id")] string? contratoId,
        [FromQuery] string? sort, [FromQuery] string? order, [FromQuery] string? uf, [FromQuery] string? rede,
        [FromQuery(Name = "sem_codigo_terceiros")] string? semCodigoTerceiros, CancellationToken cancellationToken)
    {
        var query = new ClienteListQuery(NodeCompat.ToNumber(page), NodeCompat.ToNumber(pageSize), search, status, cnpj,
            codigoTerceiros, NodeCompat.ToNumber(projetoId), NodeCompat.ToNumber(contratoId), sort, uf, rede, order, Sim(semCodigoTerceiros));
        return Success(await clientes.ListAsync(query, cancellationToken), "Clientes listados com sucesso.");
    }

    /// <summary>GET /api/v1/clientes/conversao-localidades — relatório de verificação da conversão das Localidades (CLI-07), de todas as empresas.</summary>
    [HttpGet("conversao-localidades")]
    [RequireGlobalAdmin]
    [ErrorFallback(LocalidadeConversaoMessages.RelatorioErro)]
    public async Task<IActionResult> RelatorioConversao([FromServices] LocalidadeConversaoService conversao, CancellationToken cancellationToken) =>
        Success(await conversao.RelatorioAsync(cancellationToken), LocalidadeConversaoMessages.Relatorio);

    /// <summary>
    /// POST /api/v1/clientes/conversao-localidades — converte as Localidades e os vínculos atuais numa só transação, se o relatório estiver sem
    /// impedimento (senão 409 indicando o relatório); devolve o resumo (clientes criados, ciclos repontados e vínculos criados).
    /// </summary>
    [HttpPost("conversao-localidades")]
    [RequireGlobalAdmin]
    [ErrorFallback(LocalidadeConversaoMessages.Erro)]
    public async Task<IActionResult> Converter([FromServices] LocalidadeConversaoService conversao, CancellationToken cancellationToken) =>
        FromResult(await conversao.ConverterAsync(cancellationToken), LocalidadeConversaoMessages.Executada);

    /// <summary>
    /// GET /api/v1/clientes/export: a listagem com os mesmos filtros e ordenação, em .xlsx (até 10.000 linhas; acima, 400
    /// EXPORT_TOO_LARGE). Rota literal: tem precedência sobre <c>{id}</c>, como o registro antes de <c>/:id</c> no Node.
    /// </summary>
    [HttpGet("export")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Não foi possível exportar os clientes.")]
    public async Task<IActionResult> Export(
        [FromQuery] string? search, [FromQuery] string? status, [FromQuery] string? cnpj,
        [FromQuery(Name = "codigo_terceiros")] string? codigoTerceiros, [FromQuery(Name = "projeto_id")] string? projetoId,
        [FromQuery(Name = "contrato_id")] string? contratoId, [FromQuery] string? sort, [FromQuery] string? order, [FromQuery] string? uf,
        [FromQuery] string? rede, [FromQuery(Name = "sem_codigo_terceiros")] string? semCodigoTerceiros, [FromServices] ClienteExportService export,
        CancellationToken cancellationToken)
    {
        var filters = new ClienteListQuery(null, null, search, status, cnpj, codigoTerceiros, NodeCompat.ToNumber(projetoId),
            NodeCompat.ToNumber(contratoId), sort, uf, rede, order, Sim(semCodigoTerceiros));
        return FromFile(await export.ExportAsync(filters, cancellationToken));
    }

    /// <summary>GET /api/v1/clientes/:id/alteracoes: histórico campo a campo (HistoryService genérico do Node).</summary>
    [HttpGet("{id}/alteracoes")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(ChangeHistoryService.FallbackMessage)]
    public async Task<IActionResult> Alteracoes(string id, [FromServices] ChangeHistoryService history, CancellationToken cancellationToken) =>
        FromResult(await history.GetAsync(HistoryResources.Clientes, NodeCompat.ToNumber(id), cancellationToken), ChangeHistoryService.SuccessMessage);

    [HttpGet("{id}")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Erro ao buscar cliente.")]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken) =>
        FromResult(await clientes.GetAsync(Id(id), cancellationToken), "Cliente encontrado.");

    [HttpPost]
    [RequirePermission(Module, PermissionAction.Create)]
    [ErrorFallback("Erro ao criar cliente.")]
    public async Task<IActionResult> Create([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateClienteInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await clientes.CreateAsync(body ?? new CreateClienteInput(), cancellationToken), "Cliente criado com sucesso.", StatusCodes.Status201Created);

    [HttpPut("{id}")]
    [HttpPatch("{id}")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Erro ao atualizar cliente.")]
    public async Task<IActionResult> Update(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] UpdateClienteInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await clientes.UpdateAsync(Id(id), body ?? new UpdateClienteInput(), cancellationToken), "Cliente atualizado com sucesso.");

    /// <summary>
    /// POST /api/v1/clientes/:id/inativar — <c>{ justificativa, version? }</c> (permissão excluir, a mesma da antiga rota de inativação): CLI-06. A rota
    /// <c>DELETE /:id</c> (inativação com exclusão lógica) saiu.
    /// </summary>
    [HttpPost("{id}/inativar")]
    [RequirePermission(Module, PermissionAction.Delete)]
    [ErrorFallback(ClienteMessages.InativarErro)]
    public async Task<IActionResult> Inativar(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ClienteSituacaoInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await clientes.InativarAsync(Id(id), body ?? new ClienteSituacaoInput(), cancellationToken), ClienteMessages.Inativado);

    /// <summary>POST /api/v1/clientes/:id/reativar — <c>{ justificativa, version? }</c> (permissão alterar): CLI-06.</summary>
    [HttpPost("{id}/reativar")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(ClienteMessages.ReativarErro)]
    public async Task<IActionResult> Reativar(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ClienteSituacaoInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await clientes.ReativarAsync(Id(id), body ?? new ClienteSituacaoInput(), cancellationToken), ClienteMessages.Reativado);

    /// <summary>Id da rota: <c>Number(texto)</c>; inválido vira 0 (nunca existe → "não encontrado", como o NaN do Node).</summary>
    private static int Id(string value) => NodeCompat.ToNumber(value) ?? 0;

    /// <summary>Filtro ligado na query string ("true", "1", "sim").</summary>
    private static bool Sim(string? value) => value is not null && (value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1"
                                                                     || value.Equals("sim", StringComparison.OrdinalIgnoreCase));
}
