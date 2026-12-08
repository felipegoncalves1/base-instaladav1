using Techub.BaseInstalada.Api.Security;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Perfil;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// <c>express.json()</c> do Node (modo estrito): o corpo JSON precisa ser objeto ou lista; texto, número ou booleano soltos são
/// recusados pelo body-parser antes do controller (400 INVALID_JSON "Payload JSON inválido.").
/// </summary>
internal static class StrictJsonBody
{
    public const string InvalidMessage = "Payload JSON inválido.";

    public static bool IsRejected(JsonElement? body) =>
        body is { ValueKind: JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False };
}

/// <summary>
/// Personalização da própria conta (ProfileController do Node, <c>/api/auth/me/...</c>): preferências de interface, foto do perfil,
/// preferências de tabela e filtros salvos. Só autenticação (sem BU); o usuário vem do token, nunca do corpo. Erros das regras com
/// o status e os <c>details</c> do Node (400 VALIDATION_ERROR por campo, 404 NOT_FOUND, 409 CONFLICT); erro inesperado = 500
/// INTERNAL_ERROR com a mensagem da rota.
/// </summary>
[Route("api/auth/me")]
[SemIsolamentoEmpresa("Preferências e filtros salvos são da conta do usuário logado.")]
public sealed class ProfileController(PerfilService perfil, ListPreferencesService listas, ICurrentUser currentUser) : ApiControllerBase
{
    private int UserId => currentUser.Id!.Value;

    private IActionResult InvalidJson() => Failure(StatusCodes.Status400BadRequest, StrictJsonBody.InvalidMessage, ApiErrorCodes.InvalidJson);

    // ── Preferências de interface ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>PUT /api/auth/me/preferences — grava só os campos informados (<c>menuLayout</c>, <c>theme</c>, <c>menuColor</c>).</summary>
    [HttpPut("preferences")]
    [AnyAuthenticatedUser]
    [ErrorFallback(PerfilMessages.PreferenciasErro)]
    public async Task<IActionResult> UpdatePreferences([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken) =>
        StrictJsonBody.IsRejected(body)
            ? InvalidJson()
            : FromResult(await perfil.UpdatePreferencesAsync(UserId, body, cancellationToken), PerfilMessages.PreferenciasSalvas);

    // ── Foto do perfil ───────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// GET /api/auth/me/photo — a imagem (o endereço leva <c>?v=versão</c>; pode ficar no cache do navegador): Content-Type da foto,
    /// <c>Cache-Control: private, max-age=31536000, immutable</c> e <c>ETag</c> com a versão. Sem foto: 404 "Sem foto do perfil.".
    /// </summary>
    [HttpGet("photo")]
    [AnyAuthenticatedUser]
    [ErrorFallback(PerfilMessages.FotoCarregarErro)]
    public async Task<IActionResult> GetPhoto(CancellationToken cancellationToken)
    {
        var photo = await perfil.GetPhotoAsync(UserId, cancellationToken);
        if (photo is null) return Failure(StatusCodes.Status404NotFound, PerfilMessages.SemFoto, ApiErrorCodes.NotFound);
        Response.Headers.CacheControl = "private, max-age=31536000, immutable";
        Response.Headers.ETag = $"\"{photo.Version}\"";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(photo.Content, photo.MimeType);
    }

    /// <summary>PUT /api/auth/me/photo — corpo <c>{ image: "data:image/webp;base64,..." }</c>; devolve <c>{ version }</c>.</summary>
    [HttpPut("photo")]
    [AnyAuthenticatedUser]
    [ErrorFallback(PerfilMessages.FotoSalvarErro)]
    public async Task<IActionResult> UploadPhoto([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken) =>
        StrictJsonBody.IsRejected(body)
            ? InvalidJson()
            : FromResult(await perfil.SavePhotoAsync(UserId, Techub.Core.Application.Json.NodeCompat.Property(body, "image"), cancellationToken),
                PerfilMessages.FotoSalva);

    /// <summary>DELETE /api/auth/me/photo (sem foto: sucesso mesmo assim).</summary>
    [HttpDelete("photo")]
    [AnyAuthenticatedUser]
    [ErrorFallback(PerfilMessages.FotoRemoverErro)]
    public async Task<IActionResult> RemovePhoto(CancellationToken cancellationToken)
    {
        await perfil.RemovePhotoAsync(UserId, cancellationToken);
        return Success(null, PerfilMessages.FotoRemovida);
    }

    // ── Preferências de tabela ───────────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/auth/me/table-preferences — <c>{ [tableKey]: { hiddenColumns, density } }</c>.</summary>
    [HttpGet("table-preferences")]
    [AnyAuthenticatedUser]
    [ErrorFallback(PerfilMessages.TabelasCarregarErro)]
    public async Task<IActionResult> GetTablePreferences(CancellationToken cancellationToken) =>
        Success(await listas.GetTablePreferencesAsync(UserId, cancellationToken));

    /// <summary>PUT /api/auth/me/table-preferences/:tableKey — corpo <c>{ hiddenColumns: string[], density }</c>.</summary>
    [HttpPut("table-preferences/{tableKey}")]
    [AnyAuthenticatedUser]
    [ErrorFallback(PerfilMessages.TabelaSalvarErro)]
    public async Task<IActionResult> SaveTablePreference(string tableKey, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken) =>
        StrictJsonBody.IsRejected(body)
            ? InvalidJson()
            : FromResult(await listas.SaveTablePreferenceAsync(UserId, tableKey, body, cancellationToken), PerfilMessages.TabelaSalva);

    // ── Filtros salvos ───────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/auth/me/saved-filters?screen=chave (sem <c>screen</c>, ou vazio: de todas as telas).</summary>
    [HttpGet("saved-filters")]
    [AnyAuthenticatedUser]
    [ErrorFallback(PerfilMessages.FiltrosCarregarErro)]
    public async Task<IActionResult> ListSavedFilters(CancellationToken cancellationToken)
    {
        // `req.query.screen ? parseKey(req.query.screen, 'screen') : undefined`: repetido (lista) não é texto → 400.
        var values = Request.Query["screen"];
        string? screen = null;
        if (values.Count > 1 || (values.Count == 1 && !string.IsNullOrEmpty(values[0])))
        {
            var key = ListPreferences.ParseKey(values.Count == 1 ? values[0] : null, "screen");
            if (key.IsFailure) return Failure(key.Error!);
            screen = key.Value;
        }
        return Success(await listas.ListSavedFiltersAsync(UserId, screen, cancellationToken));
    }

    /// <summary>POST /api/auth/me/saved-filters — corpo <c>{ screen, name, query, isDefault? }</c> (201).</summary>
    [HttpPost("saved-filters")]
    [AnyAuthenticatedUser]
    [ErrorFallback(PerfilMessages.FiltroSalvarErro)]
    public async Task<IActionResult> CreateSavedFilter([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken) =>
        StrictJsonBody.IsRejected(body)
            ? InvalidJson()
            : FromResult(await listas.CreateSavedFilterAsync(UserId, body, cancellationToken), PerfilMessages.FiltroSalvo, StatusCodes.Status201Created);

    /// <summary>PUT /api/auth/me/saved-filters/:id — renomear, trocar a consulta ou marcar como padrão.</summary>
    [HttpPut("saved-filters/{id}")]
    [AnyAuthenticatedUser]
    [ErrorFallback(PerfilMessages.FiltroAtualizarErro)]
    public async Task<IActionResult> UpdateSavedFilter(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson(); // o body-parser recusa antes do controller
        // `Number(id)`: não inteiro ou ≤ 0 = 404 (o service confere de novo).
        return FromResult(await listas.UpdateSavedFilterAsync(UserId, RouteIds.Number(id), body, cancellationToken), PerfilMessages.FiltroAtualizado);
    }

    /// <summary>DELETE /api/auth/me/saved-filters/:id.</summary>
    [HttpDelete("saved-filters/{id}")]
    [AnyAuthenticatedUser]
    [ErrorFallback(PerfilMessages.FiltroExcluirErro)]
    public async Task<IActionResult> DeleteSavedFilter(string id, CancellationToken cancellationToken) =>
        FromResult(await listas.DeleteSavedFilterAsync(UserId, RouteIds.Number(id), cancellationToken), PerfilMessages.FiltroExcluido);
}
