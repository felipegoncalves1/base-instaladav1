using Techub.BaseInstalada.Api.Security;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Net.Http.Headers;
using Techub.BaseInstalada.Application.Anexos;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Api.Export;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Anexos do ciclo (AttachmentsController do Node): upload multipart (campo <c>file</c>, até 10 MB) com <c>base_instalada:update</c>,
/// listagem e download com <c>base_instalada:read</c>, remoção com <c>base_instalada:update</c>. Ids da rota com <c>Number(...)</c>
/// (inválido = "não encontrado"). Os arquivos ficam na pasta <c>UPLOAD_DIR</c> (padrão <c>./uploads</c>), a mesma do Node. Desde o Node de
/// 30/11, as quatro rotas conferem o ciclo da rota (BU ativa e escopo por projeto) e o download/remoção só acham anexo desse ciclo.
/// </summary>
[Route("api/v1/base-instalada/{cicloId}/attachments")]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Ciclos.BaseInstaladaCiclo), "cicloId")]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Anexos.Attachment))]
public sealed class AttachmentsController(AttachmentService attachments) : ApiControllerBase
{
    private const string Module = "base_instalada";

    /// <summary>Limite da requisição de upload: o arquivo (10 MB) + os outros campos do formulário.</summary>
    private const long UploadRequestLimit = 16L * 1024 * 1024;

    /// <summary>
    /// POST — multipart com <c>file</c> e <c>category</c>. Sem arquivo (ou corpo que não é multipart): 400 BAD_REQUEST "Nenhum arquivo
    /// enviado.". Erro do recebimento (o <c>uploadMiddleware</c> do Node de 30/11): 400 VALIDATION_ERROR com <c>details: [{ field: 'file',
    /// message }]</c> — arquivo acima de 10 MB, arquivo em outro campo ou mais de um, ou formulário que não dá para ler.
    /// </summary>
    [HttpPost]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(AttachmentMessages.EnviarErro)]
    [RequestSizeLimit(UploadRequestLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = UploadRequestLimit)]
    [DisableFormValueModelBinding]
    public async Task<IActionResult> Upload(string cicloId, CancellationToken cancellationToken)
    {
        var received = await MulterSingleFile.ReceiveAsync(Request, cancellationToken);
        if (received.Error is { } erro) return Failure(Error.Validation(erro, MulterSingleFile.Field));
        if (received.File is null) return Failure(StatusCodes.Status400BadRequest, AttachmentMessages.NenhumArquivo, ApiErrorCodes.BadRequest);
        return FromResult(await attachments.UploadAsync(RouteIds.Number(cicloId), received.Category, received.File, cancellationToken),
            AttachmentMessages.Enviado, StatusCodes.Status201Created);
    }

    /// <summary>GET — <c>?category=</c> opcional; ciclo inexistente/de outra BU = 404, fora do escopo = 403.</summary>
    [HttpGet]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(AttachmentMessages.ListarErro)]
    public async Task<IActionResult> List(string cicloId, [FromQuery] string? category, CancellationToken cancellationToken) =>
        FromResult(await attachments.ListAsync(RouteIds.Number(cicloId), category, cancellationToken), AttachmentMessages.Carregados);

    /// <summary>
    /// GET /:id/download — o arquivo com <c>Content-Type</c> do anexo e <see cref="ContentDisposition"/> (nome com acento no
    /// <c>filename*</c> e reserva ASCII no <c>filename</c>, como o Node de 30/11).
    /// </summary>
    [HttpGet("{id}/download")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(AttachmentMessages.BaixarErro)]
    public async Task<IActionResult> Download(string cicloId, string id, CancellationToken cancellationToken)
    {
        var result = await attachments.DownloadAsync(RouteIds.Number(cicloId), RouteIds.Number(id), cancellationToken);
        if (result.IsFailure) return Failure(result.Error);
        var file = result.Value;
        Response.Headers.ContentDisposition = ContentDisposition(file.OriginalFileName);
        return new FileStreamResult(file.Content, file.MimeType);
    }

    /// <summary>DELETE /:id — exclusão lógica do anexo e do arquivo.</summary>
    [HttpDelete("{id}")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(AttachmentMessages.RemoverErro)]
    public async Task<IActionResult> Remove(string cicloId, string id, CancellationToken cancellationToken) =>
        FromResult(await attachments.RemoveAsync(RouteIds.Number(cicloId), RouteIds.Number(id), cancellationToken), AttachmentMessages.Removido);

    /// <summary>
    /// <c>contentDisposition</c> do Node (30/11): <c>attachment; filename="&lt;ascii&gt;"; filename*=UTF-8''&lt;encodeURIComponent(nome)&gt;</c>.
    /// A reserva ASCII é o nome em NFD sem os diacríticos (U+0300–U+036F), com o que estiver fora do ASCII imprimível (por unidade UTF-16,
    /// como a expressão sem <c>/u</c> do JavaScript) e as aspas/barra invertida trocados por "_".
    /// </summary>
    internal static string ContentDisposition(string name)
    {
        string decomposed;
        try
        {
            decomposed = name.Normalize(NormalizationForm.FormD);
        }
        catch (ArgumentException)
        {
            decomposed = name; // substituto UTF-16 isolado: o .NET não normaliza (vira "_" logo abaixo)
        }
        var ascii = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (c is >= '̀' and <= 'ͯ') continue;
            ascii.Append(c is < ' ' or > '~' or '"' or '\\' ? '_' : c);
        }
        return $"attachment; filename=\"{ascii}\"; filename*=UTF-8''{ContentDispositionHeader.EncodeUriComponent(name)}";
    }
}

/// <summary>
/// Tira da ação os provedores de valor de formulário do MVC: sem isso o MVC lê o multipart antes da ação (para ligar os parâmetros) e um
/// formulário quebrado vira exceção fora do controller, em vez da resposta do multer (o filtro recomendado pela Microsoft para upload).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class DisableFormValueModelBindingAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var factories = context.ValueProviderFactories;
        factories.RemoveType<FormValueProviderFactory>();
        factories.RemoveType<FormFileValueProviderFactory>();
        factories.RemoveType<JQueryFormValueProviderFactory>();
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}

/// <summary>
/// Recebimento do arquivo como o <c>uploadMiddleware</c> do Node (30/11): <c>multer({ storage: memoryStorage(), limits: { fileSize: 10 MB,
/// files: 1 } }).single('file')</c> (busboy) com os erros traduzidos em 400 — só lê <c>multipart/form-data</c> (outro corpo segue sem
/// arquivo); <c>category</c> do formulário (repetida vira lista = inválida); tipo do arquivo como o busboy lê (<c>tipo/subtipo</c> em
/// minúsculas, sem parâmetros; ausente = <c>text/plain</c>); nome sem pasta e em UTF-8 (<c>originalNameUtf8</c>).
/// </summary>
internal static class MulterSingleFile
{
    /// <summary>Campo dos erros do recebimento (<c>details: [{ field: 'file', message }]</c>).</summary>
    public const string Field = "file";

    /// <summary>LIMIT_FILE_SIZE.</summary>
    public const string TooLarge = "Arquivo excede o tamanho máximo de 10 MB.";

    /// <summary>LIMIT_UNEXPECTED_FILE / LIMIT_FILE_COUNT.</summary>
    public const string SingleFile = "Envie um único arquivo no campo \"file\".";

    /// <summary>Qualquer outro erro do multer/busboy (formulário quebrado, tipo multipart não suportado...).</summary>
    public const string Unreadable = "Não foi possível receber o arquivo.";

    /// <summary>Arquivo recebido (ou nulo), a categoria do formulário e o erro do recebimento (nulo = sem erro).</summary>
    public sealed record Received(AttachmentUpload? File, string? Category, string? Error);

    public static async Task<Received> ReceiveAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var contentType = request.ContentType ?? string.Empty;
        if (!contentType.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase) || !HasBody(request)) return new(null, null, null);
        if (!request.HasFormContentType || !contentType.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase))
            return new(null, null, Unreadable); // busboy: "Unsupported content type"

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(cancellationToken);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return new(null, null, TooLarge); // requisição acima do limite: o multer pararia no arquivo de mais de 10 MB
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or BadHttpRequestException)
        {
            return new(null, null, Unreadable); // "Unexpected end of form", cabeçalhos da parte inválidos...
        }

        if (form.Files.Any(f => f.Name != Field) || form.Files.Count > 1) return new(null, null, SingleFile);
        var file = form.Files.FirstOrDefault();
        if (file is not null && file.Length > AttachmentRules.MaxSizeBytes) return new(null, null, TooLarge);
        var category = form.TryGetValue("category", out var values) && values.Count == 1 ? values[0] : null;
        if (file is null) return new(null, category, null);

        using var buffer = new MemoryStream((int)file.Length);
        await using (var stream = file.OpenReadStream()) await stream.CopyToAsync(buffer, cancellationToken);
        return new(new AttachmentUpload(OriginalName(file), MimeType(file.ContentType), buffer.ToArray()), category, null);
    }

    private static bool HasBody(HttpRequest request) => request.ContentLength > 0 || request.Headers.ContainsKey(HeaderNames.TransferEncoding);

    /// <summary><c>parseContentType</c> do busboy: "tipo/subtipo" em minúsculas; inválido ou ausente = "text/plain".</summary>
    internal static string MimeType(string? header)
    {
        if (string.IsNullOrEmpty(header)) return "text/plain";
        var slash = header.IndexOf('/');
        if (slash <= 0) return "text/plain";
        var end = slash + 1;
        while (end < header.Length && IsToken(header[end])) end++;
        if (end == slash + 1 || !header[..slash].All(IsToken)) return "text/plain";
        var rest = header[end..].TrimStart(' ', '\t');
        if (rest.Length > 0 && rest[0] != ';') return "text/plain";
        return header[..end].ToLowerInvariant();
    }

    private static bool IsToken(char c) => c is > ' ' and < '\u007f' && "()<>@,;:\\\"/[]?={}".IndexOf(c) < 0;

    /// <summary>
    /// Nome do arquivo como o Node grava (<c>originalNameUtf8(req.file.originalname)</c>), sem pasta (busboy). No <c>filename="..."</c> (o que os
    /// navegadores mandam) o resultado é o nome em UTF-8, como o ASP.NET Core já lê. No <c>filename*=UTF-8''...</c> o busboy já decodifica certo e,
    /// desde o ajuste do Node de 30/11, a conversão latin1 → UTF-8 só vale quando dá um nome válido (<see cref="OriginalNameUtf8"/>).
    /// </summary>
    internal static string OriginalName(IFormFile file)
    {
        var star = ContentDispositionHeaderValue.TryParse(file.ContentDisposition, out var disposition) && disposition.FileNameStar.HasValue;
        var name = star ? disposition!.FileNameStar.Value ?? string.Empty : file.FileName;
        var cut = name.LastIndexOfAny(['/', '\\']);
        if (cut >= 0) name = name[(cut + 1)..];
        if (name is "." or "..") return string.Empty;
        return star ? OriginalNameUtf8(name) : name;
    }

    /// <summary>
    /// <c>originalNameUtf8</c> do Node (ajuste de 30/11): nome com caractere acima de U+00FF (não é latin1) fica como veio; senão a conversão
    /// latin1 → UTF-8, salvo quando ela gera U+FFFD (o nome já estava decodificado: "Relatório.pdf" continua "Relatório.pdf").
    /// </summary>
    internal static string OriginalNameUtf8(string name)
    {
        if (name.Any(c => c > '\u00FF')) return name;
        var converted = Latin1BytesAsUtf8(name);
        return converted.Contains('\uFFFD') ? name : converted;
    }

    /// <summary>
    /// <c>Buffer.from(nome, 'latin1').toString('utf8')</c> do Node: o byte baixo de cada unidade UTF-16 lido como UTF-8 (sequência inválida
    /// = U+FFFD).
    /// </summary>
    internal static string Latin1BytesAsUtf8(string name)
    {
        var bytes = new byte[name.Length];
        for (var i = 0; i < name.Length; i++) bytes[i] = (byte)(name[i] & 0xFF);
        return Encoding.UTF8.GetString(bytes);
    }
}
