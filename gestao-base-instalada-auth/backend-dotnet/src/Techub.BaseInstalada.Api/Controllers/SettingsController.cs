using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Configuracoes;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Authorization;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Configurações do sistema (SmtpController, SecurityController e LdapController do Node): <c>/api/settings/smtp</c>, <c>/security</c> e
/// <c>/ldap</c>, com a autorização legada <c>authorizePermission</c> (módulos <c>smtp</c>, <c>seguranca</c> e <c>configuracoes_ldap</c> —
/// ADR-007/ADR-022). Corpo livre: cada campo como veio (texto, número, booleano ou null); objeto ou lista num campo = 400 INVALID_JSON
/// (ADR-012). Erro inesperado = a mensagem da rota com 400, como o <c>sendServiceError(..., 400)</c> do Node.
/// </summary>
[Route("api/settings")]
public sealed class SettingsController(SmtpSettingsService smtp, SecuritySettingsService security, LdapSettingsService ldap) : ApiControllerBase
{
    private IActionResult InvalidJson() => Failure(StatusCodes.Status400BadRequest, StrictJsonBody.InvalidMessage, ApiErrorCodes.InvalidJson);

    /// <summary>Campos do corpo (corpo que não é objeto = nenhum campo); <c>null</c> se algum campo é objeto/lista ou o corpo é um valor solto.</summary>
    private static SettingsBody? Read(JsonElement? body)
    {
        if (StrictJsonBody.IsRejected(body)) return null;
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (body is { ValueKind: JsonValueKind.Object } json)
            foreach (var property in json.EnumerateObject())
            {
                if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array) return null;
                fields[property.Name] = property.Value;
            }
        return new SettingsBody(fields);
    }

    /// <summary>GET /api/settings/smtp — as chaves gravadas e <c>smtp_password: "********"</c>.</summary>
    [HttpGet("smtp")]
    [RequirePermission("smtp", PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback(SettingsMessages.SmtpCarregarErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetSmtp(CancellationToken cancellationToken) =>
        Success(await smtp.GetAsync(cancellationToken), SettingsMessages.SmtpCarregado);

    /// <summary>PUT /api/settings/smtp.</summary>
    [HttpPut("smtp")]
    [RequirePermission("smtp", PermissionAction.Update, Scope = PermissionScope.Administrative)]
    [ErrorFallback(SettingsMessages.SmtpAtualizarErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateSmtp([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body, CancellationToken cancellationToken) =>
        Read(body) is { } fields ? FromResult(await smtp.UpdateAsync(fields, cancellationToken), SettingsMessages.SmtpAtualizado) : InvalidJson();

    /// <summary>POST /api/settings/smtp/test — conecta, autentica e envia o e-mail de teste; falha = 422.</summary>
    [HttpPost("smtp/test")]
    [RequirePermission("smtp", PermissionAction.Update, Scope = PermissionScope.Administrative)]
    [ErrorFallback(SettingsMessages.SmtpTesteFalhou, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> TestSmtp([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body, CancellationToken cancellationToken)
    {
        if (Read(body) is not { } fields) return InvalidJson();
        return FromResult(await smtp.TestAsync(fields, cancellationToken), SettingsMessages.SmtpTesteOk(fields.Text("target_email")));
    }

    /// <summary>GET /api/settings/security.</summary>
    [HttpGet("security")]
    [RequirePermission("seguranca", PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback(SettingsMessages.SegurancaCarregarErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetSecurity(CancellationToken cancellationToken) =>
        Success(await security.GetAsync(cancellationToken), SettingsMessages.SegurancaCarregada);

    /// <summary>PUT /api/settings/security.</summary>
    [HttpPut("security")]
    [RequirePermission("seguranca", PermissionAction.Update, Scope = PermissionScope.Administrative)]
    [ErrorFallback(SettingsMessages.SegurancaAtualizarErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateSecurity([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken) =>
        Read(body) is { } fields ? FromResult(await security.UpdateAsync(fields, cancellationToken), SettingsMessages.SegurancaAtualizada) : InvalidJson();

    /// <summary>GET /api/settings/ldap.</summary>
    [HttpGet("ldap")]
    [RequirePermission("configuracoes_ldap", PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback(SettingsMessages.LdapCarregarErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetLdap(CancellationToken cancellationToken) =>
        Success(await ldap.GetAsync(cancellationToken), SettingsMessages.LdapCarregado);

    /// <summary>PUT /api/settings/ldap — testa a conexão antes de gravar.</summary>
    [HttpPut("ldap")]
    [RequirePermission("configuracoes_ldap", PermissionAction.Update, Scope = PermissionScope.Administrative)]
    [ErrorFallback(SettingsMessages.LdapAtualizarErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateLdap([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body, CancellationToken cancellationToken) =>
        Read(body) is { } fields ? FromResult(await ldap.UpdateAsync(fields, cancellationToken), SettingsMessages.LdapAtualizado) : InvalidJson();

    /// <summary>POST /api/settings/ldap/test — <c>{ success: true }</c> no sucesso.</summary>
    [HttpPost("ldap/test")]
    [RequirePermission("configuracoes_ldap", PermissionAction.Update, Scope = PermissionScope.Administrative)]
    [ErrorFallback(SettingsMessages.LdapTesteErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> TestLdap([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body, CancellationToken cancellationToken)
    {
        if (Read(body) is not { } fields) return InvalidJson();
        var result = await ldap.TestAsync(fields, cancellationToken);
        return result.IsSuccess ? Success(new LdapTestOkDto(true), SettingsMessages.LdapTesteOk) : Failure(result.Error!);
    }
}

/// <summary><c>{ success: true }</c> do teste LDAP.</summary>
public sealed record LdapTestOkDto(bool Success);
