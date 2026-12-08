using Techub.BaseInstalada.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Ativos;
using Techub.BaseInstalada.Application.Ativos.Importacao;
using Techub.BaseInstalada.Application.Historico;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Ativos da BU ativa (AtivosController, ExportController.ativos e ImportAtivosController do Node), permissão do módulo
/// <c>ativos</c>. Ids da rota pelo <c>parseId</c> do Node (inválido = 400 "ID inválido."); erro inesperado = "Erro interno.".
/// </summary>
[Route("api/v1/ativos")]
[ErrorFallback("Erro interno.")]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Ativos.Ativo))]
public sealed class AtivosController(AtivoService ativos) : ApiControllerBase
{
    private const string Module = "ativos";

    /// <summary>Limite da requisição de importação: o arquivo (5 MB) + os outros campos do formulário.</summary>
    private const long ImportRequestLimit = 16L * 1024 * 1024;

    [HttpGet]
    [RequirePermission(Module, PermissionAction.Read)]
    public async Task<IActionResult> List(
        [FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? search, [FromQuery] string? status, [FromQuery] string? sort,
        [FromQuery(Name = "fabricante_id")] string? fabricanteId, [FromQuery(Name = "tecnologia_id")] string? tecnologiaId,
        [FromQuery(Name = "modelo_id")] string? modeloId, [FromQuery(Name = "tipo_ativo_id")] string? tipoAtivoId,
        [FromQuery(Name = "numero_serie")] string? numeroSerie, [FromQuery] string? patrimonio,
        [FromQuery(Name = "codigo_terceiros")] string? codigoTerceiros, CancellationToken cancellationToken)
    {
        // parseOptionalInt do controller do Node (parseInt; vazio ou NaN = sem valor).
        var query = new AtivoListQuery(NodeCompat.ParseInt(page), NodeCompat.ParseInt(pageSize), search, status, sort,
            NodeCompat.ParseInt(fabricanteId), NodeCompat.ParseInt(tecnologiaId), NodeCompat.ParseInt(modeloId), NodeCompat.ParseInt(tipoAtivoId),
            numeroSerie, patrimonio, codigoTerceiros);
        return Success(await ativos.ListAsync(query, cancellationToken), "Ativos listados com sucesso.");
    }

    /// <summary>GET /api/v1/ativos/export: a listagem com os mesmos filtros e ordenação, em .xlsx (até 10.000 linhas).</summary>
    [HttpGet("export")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback("Não foi possível exportar os ativos.")]
    public async Task<IActionResult> Export(
        [FromQuery] string? search, [FromQuery] string? status, [FromQuery] string? sort,
        [FromQuery(Name = "fabricante_id")] string? fabricanteId, [FromQuery(Name = "tecnologia_id")] string? tecnologiaId,
        [FromQuery(Name = "modelo_id")] string? modeloId, [FromQuery(Name = "tipo_ativo_id")] string? tipoAtivoId,
        [FromQuery(Name = "numero_serie")] string? numeroSerie, [FromQuery] string? patrimonio,
        [FromQuery(Name = "codigo_terceiros")] string? codigoTerceiros, [FromServices] AtivoExportService export, CancellationToken cancellationToken)
    {
        // O ExportController do Node lê os ids com Number(...).
        var filters = new AtivoListQuery(null, null, search, status, sort, NodeCompat.ToNumber(fabricanteId), NodeCompat.ToNumber(tecnologiaId),
            NodeCompat.ToNumber(modeloId), NodeCompat.ToNumber(tipoAtivoId), numeroSerie, patrimonio, codigoTerceiros);
        return FromFile(await export.ExportAsync(filters, cancellationToken));
    }

    /// <summary>POST /api/v1/ativos/importar/previa (multipart, campo <c>file</c>): prévia classificada, sem gravar.</summary>
    [HttpPost("importar/previa")]
    [RequirePermission(Module, PermissionAction.Create)]
    [ErrorFallback("Não foi possível ler a planilha.")]
    [RequestSizeLimit(ImportRequestLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ImportAtivosLimits.MaxBytes + 1)]
    public async Task<IActionResult> ImportarPrevia([FromServices] ImportAtivosService import, CancellationToken cancellationToken)
    {
        var upload = await ImportUpload.ReceiveAsync(Request, cancellationToken);
        if (upload.Error is { } error) return Failure(error);
        return FromResult(await import.PreviaAsync(upload.Content!, upload.FileName!, cancellationToken), "Success");
    }

    /// <summary>
    /// POST /api/v1/ativos/importar (multipart: <c>file</c> e <c>justificativa</c>): grava só as linhas válidas. Exige
    /// <c>ativos:create</c> e <c>ativos:update</c>, nessa ordem, como o Node.
    /// </summary>
    [HttpPost("importar")]
    [RequirePermission(Module, PermissionAction.Create)]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback("Não foi possível importar a planilha.")]
    [RequestSizeLimit(ImportRequestLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ImportAtivosLimits.MaxBytes + 1)]
    public async Task<IActionResult> Importar([FromServices] ImportAtivosService import, CancellationToken cancellationToken)
    {
        var upload = await ImportUpload.ReceiveAsync(Request, cancellationToken);
        if (upload.Error is { } error) return Failure(error);
        return FromResult(await import.ImportarAsync(upload.Content!, upload.FileName!, upload.Justificativa, cancellationToken),
            "Importação concluída.");
    }

    /// <summary>GET /api/v1/ativos/:id/alteracoes: histórico campo a campo (HistoryService genérico do Node).</summary>
    [HttpGet("{id}/alteracoes")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(ChangeHistoryService.FallbackMessage)]
    public async Task<IActionResult> Alteracoes(string id, [FromServices] ChangeHistoryService history, CancellationToken cancellationToken) =>
        FromResult(await history.GetAsync(HistoryResources.Ativos, NodeCompat.ToNumber(id), cancellationToken), ChangeHistoryService.SuccessMessage);

    [HttpGet("{id}")]
    [RequirePermission(Module, PermissionAction.Read)]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } ativoId
            ? FromResult(await ativos.GetAsync(ativoId, cancellationToken), "Ativo carregado.")
            : Failure(RouteIds.InvalidId);

    [HttpPost]
    [RequirePermission(Module, PermissionAction.Create)]
    public async Task<IActionResult> Create([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateAtivoInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await ativos.CreateAsync(body ?? new CreateAtivoInput(), cancellationToken), "Ativo criado com sucesso.",
            StatusCodes.Status201Created);

    [HttpPut("{id}")]
    [HttpPatch("{id}")]
    [RequirePermission(Module, PermissionAction.Update)]
    public async Task<IActionResult> Update(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] UpdateAtivoInput? body,
        CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } ativoId
            ? FromResult(await ativos.UpdateAsync(ativoId, body ?? new UpdateAtivoInput(), cancellationToken), "Ativo atualizado com sucesso.")
            : Failure(RouteIds.InvalidId);

    /// <summary>
    /// GET /api/v1/ativos/conversao (bloco B10, ABI-12) — relatório de verificação, de todas as empresas: número do Contrato acima de 50 ou repetido no
    /// Projeto e número de série acima de 100 ou repetido na empresa depois da normalização (empresa, cadastro, identificador, campo e valor).
    /// </summary>
    [HttpGet("conversao")]
    [RequireGlobalAdmin]
    [ErrorFallback(AtivoConversaoService.RelatorioErro)]
    public async Task<IActionResult> RelatorioConversao([FromServices] AtivoConversaoService conversao, CancellationToken cancellationToken) =>
        Success(await conversao.RelatorioAsync(cancellationToken), AtivoConversaoService.RelatorioCarregado);

    /// <summary>POST /api/v1/ativos/conversao — converte se o relatório estiver vazio (senão 409 indicando o relatório; nada é truncado).</summary>
    [HttpPost("conversao")]
    [RequireGlobalAdmin]
    [ErrorFallback(AtivoConversaoService.ConversaoErro)]
    public async Task<IActionResult> Converter([FromServices] AtivoConversaoService conversao, CancellationToken cancellationToken) =>
        FromResult(await conversao.ConverterAsync(cancellationToken), AtivoConversaoService.ConversaoExecutadaMensagem);

    /// <summary>Baixa do ativo (bloco B10, ABI-12): só a situação passa a Baixado; recusada com ciclo não encerrado.</summary>
    [HttpDelete("{id}")]
    [RequirePermission(Module, PermissionAction.Delete)]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } ativoId
            ? FromResult(await ativos.DeleteAsync(ativoId, cancellationToken), "Ativo baixado com sucesso.")
            : Failure(RouteIds.InvalidId);

    /// <summary>
    /// POST /api/v1/ativos/:id/reverter-baixa (bloco B10, ABI-12 [proposta]): o Ativo Baixado volta a Ativo, com justificativa — só com a permissão
    /// <c>ativos_reversao_baixa</c> alterar (sem ela: 403 com a negação na trilha).
    /// </summary>
    [HttpPost("{id}/reverter-baixa")]
    [RequirePermission(ModuleReversao, PermissionAction.Update)]
    [ErrorFallback("Não foi possível reverter a baixa do ativo.")]
    public async Task<IActionResult> ReverterBaixa(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AtivoReversaoBaixaInput? body,
        CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } ativoId
            ? FromResult(await ativos.ReverterBaixaAsync(ativoId, body ?? new AtivoReversaoBaixaInput(), cancellationToken), "Baixa do ativo revertida.")
            : Failure(RouteIds.InvalidId);

    /// <summary>Módulo da reversão da baixa (bloco B10, ABI-12): permissão própria, só alterar.</summary>
    public const string ModuleReversao = "ativos_reversao_baixa";
}

/// <summary>
/// Recebimento da planilha como o <c>importUpload</c> (multer) do Node: só multipart; campo <c>file</c>; uma planilha
/// .xlsx/.csv de até 5 MB. Erros do recebimento = 400 VALIDATION_ERROR no campo <c>file</c>; sem arquivo = "Escolha a
/// planilha para importar." (sem campo).
/// </summary>
internal static class ImportUpload
{
    public sealed record Upload(byte[]? Content, string? FileName, string? Justificativa, Error? Error);

    public static async Task<Upload> ReceiveAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        // O multer só lê multipart; outro corpo segue sem arquivo.
        if (!request.HasFormContentType || !(request.ContentType ?? string.Empty).StartsWith("multipart/", StringComparison.OrdinalIgnoreCase))
            return Fail(Error.Validation(ImportAtivosMessages.EscolhaArquivo));

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(cancellationToken);
        }
        catch (InvalidDataException ex) when (ex.Message.Contains("length limit", StringComparison.OrdinalIgnoreCase))
        {
            return Fail(FileError(ImportAtivosMessages.ArquivoGrande));
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return Fail(FileError(ImportAtivosMessages.ArquivoGrande));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or BadHttpRequestException)
        {
            return Fail(FileError("Não foi possível receber o arquivo."));
        }

        if (form.Files.Count == 0) return Fail(Error.Validation(ImportAtivosMessages.EscolhaArquivo));
        var file = form.Files[0];
        if (file.Name != "file") return Fail(FileError("Unexpected field")); // MulterError LIMIT_UNEXPECTED_FILE
        if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) && !file.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            return Fail(FileError(ImportAtivosMessages.TipoInvalido));
        if (form.Files.Count > 1) return Fail(FileError("Too many files")); // MulterError LIMIT_FILE_COUNT
        if (file.Length > ImportAtivosLimits.MaxBytes) return Fail(FileError(ImportAtivosMessages.ArquivoGrande));

        using var buffer = new MemoryStream((int)file.Length);
        await using (var stream = file.OpenReadStream()) await stream.CopyToAsync(buffer, cancellationToken);
        // `typeof req.body.justificativa === 'string'`: um valor só (campo repetido vira lista no multer).
        var justificativa = form.TryGetValue("justificativa", out var values) && values.Count == 1 ? values[0] : null;
        return new Upload(buffer.ToArray(), file.FileName, justificativa, null);
    }

    private static Upload Fail(Error error) => new(null, null, null, error);

    private static Error FileError(string message) => Error.Validation(message, "file");
}
