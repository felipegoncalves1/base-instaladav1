using Techub.BaseInstalada.Api.Security;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Integracoes;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Integração de escopo contratado (IntegracoesController do Node): recebimento do lote, importações, diagnóstico, reparo e itens. Autorização
/// do Node: BU ativa + <c>integracoes:create</c> (recebimento e reparo) ou <c>integracoes:read</c>. O recebimento responde no envelope de sucesso
/// com o status da situação final (201 processado, 207 com erros, 422 tudo com erro, 200 ignorado por idempotência) — inclusive o 422 com
/// <c>success: true</c>, como o Node. As consultas respondem com a mensagem "Success" (o <c>sendSuccess</c> sem mensagem) e, desde o Node de 30/11,
/// aplicam o escopo por projeto do usuário (o <c>req.operationalScope</c>, aqui o <c>ICurrentOperationalScope</c> preenchido pela autorização), inclusive
/// o reparo.
/// </summary>
[Route("api/v1/integracoes")]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Integracoes.IntegrationImport))]
public sealed class IntegracoesController(IntegracaoEscopoService escopo, IntegracaoQueryService consultas, IRequestContext request, IClock clock)
    : ApiControllerBase
{
    private const string Module = "integracoes";

    private IActionResult BadRequestMessage(string message) => Failure(StatusCodes.Status400BadRequest, message, ApiErrorCodes.BadRequest);

    /// <summary>
    /// POST /api/v1/integracoes/escopo-contratado — validação estrutural na ordem do Node (<c>sourceSystem</c> texto, <c>itens</c> lista não vazia
    /// até 500, <c>cliente</c> e <c>projeto</c> objetos, código e nome do projeto); cabeçalho <c>idempotency-key</c> opcional.
    /// </summary>
    [HttpPost("escopo-contratado")]
    [RequirePermission(Module, PermissionAction.Create)]
    [ErrorFallback(IntegracaoMessages.ProcessarErro, Code = IntegracaoMessages.ProcessarErroCodigo)]
    public async Task<IActionResult> ReceberEscopoContratado([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        var startedAt = clock.Now;
        if (StrictJsonBody.IsRejected(body))
            return Failure(StatusCodes.Status400BadRequest, StrictJsonBody.InvalidMessage, ApiErrorCodes.InvalidJson);

        // Corpo vazio = {} (o express.json()); lista também é "object" no JavaScript e cai na conferência seguinte.
        var root = body ?? JsonDocument.Parse("{}").RootElement;
        if (NodeCompat.Property(root, "sourceSystem") is not { ValueKind: JsonValueKind.String } source || source.GetString()!.Length == 0)
            return BadRequestMessage(IntegracaoMessages.SourceSystemObrigatorio);
        if (NodeCompat.Property(root, "itens") is not { ValueKind: JsonValueKind.Array } itens || itens.GetArrayLength() == 0)
            return BadRequestMessage(IntegracaoMessages.ItensObrigatorios);
        if (itens.GetArrayLength() > IntegracaoMessages.MaxItens) return BadRequestMessage(IntegracaoMessages.LoteExcedido);
        if (NodeCompat.Property(root, "cliente") is not { ValueKind: JsonValueKind.Object or JsonValueKind.Array })
            return BadRequestMessage(IntegracaoMessages.ClienteObrigatorio);
        if (NodeCompat.Property(root, "projeto") is not { ValueKind: JsonValueKind.Object or JsonValueKind.Array } projeto)
            return BadRequestMessage(IntegracaoMessages.ProjetoObrigatorio);
        if (!NodeCompat.IsTruthy(NodeCompat.Property(projeto, "codigoProjeto")) || !NodeCompat.IsTruthy(NodeCompat.Property(projeto, "nomeProjeto")))
            return BadRequestMessage(IntegracaoMessages.ProjetoCamposObrigatorios);

        var reader = new EscopoPayloadReader();
        var payload = reader.Read(root);
        if (reader.Invalid) return Failure(StatusCodes.Status400BadRequest, StrictJsonBody.InvalidMessage, ApiErrorCodes.InvalidJson);

        // AJ-API-02: o Projeto da importação fora do contexto da sessão = 403 projeto-fora-do-contexto, sem gravar nada.
        if (await escopo.VerificarProjetoNoContextoAsync(payload, cancellationToken) is { } foraDoContexto) return Failure(foraDoContexto);

        var idempotencyKey = Request.Headers["idempotency-key"].ToString();
        var headers = new ProcessHeaders(request.CorrelationId, idempotencyKey.Length > 0 ? idempotencyKey : null);
        try
        {
            var result = await escopo.ProcessarAsync(payload, headers, cancellationToken);
            // Mesmo status que o service grava em integration_logs.http_status (httpStatusForImportStatus do Node de 30/11).
            return Success(result.Data, IntegracaoMessages.Processado, Integracao.HttpStatusFor(result.Status));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Como o Node (integrationFailureResponse de 30/11): registra o erro em integration_logs (500, com o detalhe técnico mascarado) e responde
            // 500 INTEGRATION_SCOPE_ERROR com a mensagem padrão da rota, sem o texto nem o código do driver. As recusas de regra (4xx) não chegam aqui:
            // ficam no resultado de cada item.
            await escopo.RegisterFailureAsync(payload, headers, ex, startedAt, CancellationToken.None);
            return Failure(StatusCodes.Status500InternalServerError, IntegracaoMessages.ProcessarErro, IntegracaoMessages.ProcessarErroCodigo);
        }
    }

    /// <summary>
    /// GET /api/v1/integracoes/importacoes?page&amp;pageSize&amp;flow_type&amp;source_system&amp;external_id&amp;status&amp;data_inicio&amp;data_fim&amp;search —
    /// <c>search</c>: a busca única (contém no ID externo, no sistema de origem, no ID de correlação ou na descrição).
    /// </summary>
    [HttpGet("importacoes")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(IntegracaoMessages.ListarErro)]
    public async Task<IActionResult> ListImports([FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery(Name = "flow_type")] string? flowType,
        [FromQuery(Name = "source_system")] string? sourceSystem, [FromQuery(Name = "external_id")] string? externalId, [FromQuery] string? status,
        [FromQuery(Name = "data_inicio")] string? dataInicio, [FromQuery(Name = "data_fim")] string? dataFim, [FromQuery] string? search,
        CancellationToken cancellationToken) =>
        FromResult(await consultas.ListImportsAsync(new ImportListQuery(page, pageSize, flowType, sourceSystem, externalId, status, dataInicio, dataFim, search),
            cancellationToken), IntegracaoMessages.Sucesso);

    /// <summary>GET /api/v1/integracoes/importacoes/:id (<c>parseInt</c>; 0 ou NaN = 400 "ID inválido.").</summary>
    [HttpGet("importacoes/{id}")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(IntegracaoMessages.BuscarErro)]
    public async Task<IActionResult> GetImport(string id, CancellationToken cancellationToken) =>
        NodeCompat.ParseInt(id) is { } importId and not 0
            ? FromResult(await consultas.GetImportAsync(importId, cancellationToken), IntegracaoMessages.Sucesso)
            : BadRequestMessage(IntegracaoMessages.IdInvalido);

    /// <summary>GET /api/v1/integracoes/importacoes/:id/diagnostico.</summary>
    [HttpGet("importacoes/{id}/diagnostico")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(IntegracaoMessages.DiagnosticoErro)]
    public async Task<IActionResult> GetDiagnostico(string id, CancellationToken cancellationToken) =>
        NodeCompat.ParseInt(id) is { } importId and not 0
            ? FromResult(await consultas.GetDiagnosticoAsync(importId, cancellationToken), IntegracaoMessages.Sucesso)
            : BadRequestMessage(IntegracaoMessages.IdInvalido);

    /// <summary>POST /api/v1/integracoes/importacoes/:id/reparar.</summary>
    [HttpPost("importacoes/{id}/reparar")]
    [RequirePermission(Module, PermissionAction.Create)]
    [ErrorFallback(IntegracaoMessages.RepararErro)]
    public async Task<IActionResult> RepararImportacao(string id, CancellationToken cancellationToken) =>
        NodeCompat.ParseInt(id) is { } importId and not 0
            ? FromResult(await escopo.RepararAsync(importId, cancellationToken), IntegracaoMessages.Sucesso)
            : BadRequestMessage(IntegracaoMessages.IdInvalido);

    /// <summary>GET /api/v1/integracoes/escopo-contratado/itens?page&amp;pageSize&amp;import_id&amp;cliente_id&amp;…&amp;status&amp;search.</summary>
    [HttpGet("escopo-contratado/itens")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(IntegracaoMessages.ItensErro)]
    public async Task<IActionResult> ListEscopoItens([FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery(Name = "import_id")] string? importId,
        [FromQuery(Name = "cliente_id")] string? clienteId, [FromQuery(Name = "projeto_id")] string? projetoId,
        [FromQuery(Name = "contrato_id")] string? contratoId, [FromQuery(Name = "modelo_ativo_id")] string? modeloAtivoId, [FromQuery] string? status,
        [FromQuery] string? search, CancellationToken cancellationToken) =>
        FromResult(await consultas.ListEscopoItensAsync(new EscopoItemQuery(page, pageSize, importId, clienteId, projetoId, contratoId,
            modeloAtivoId, status, search), cancellationToken), IntegracaoMessages.Sucesso);
}
