using Techub.BaseInstalada.Api.Security;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Aprovacoes;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Aprovação de cadastro (ApprovalController do Node). Rotas do link (<c>/api/approval/...</c>, públicas: o token é a autorização) e rotas
/// administrativas (<c>/api/v1/admin/approval/...</c>) com a autorização legada <c>authorizePermission('aprovacao_usuarios', ...)</c>
/// (ADR-007/ADR-022). Ids pelo <c>Number()</c> do JavaScript e os ids do corpo pelo <c>parseInt</c>; mensagem de erro inesperado de cada rota
/// (400 nas rotas do link, 500 nas administrativas, como o <c>sendServiceError</c> do Node).
/// </summary>
[Route("api")]
[SemIsolamentoEmpresa("Aprovação de usuários: usuários não pertencem a empresa; o vínculo é conferido pela manutenção de usuários.")]
public sealed class ApprovalController(ApprovalService approvals) : ApiControllerBase
{
    private const string Module = "aprovacao_usuarios";

    private IActionResult InvalidJson() => Failure(StatusCodes.Status400BadRequest, StrictJsonBody.InvalidMessage, ApiErrorCodes.InvalidJson);

    private IActionResult BadRequestMessage(string message) => Failure(StatusCodes.Status400BadRequest, message, ApiErrorCodes.BadRequest);

    /// <summary><c>Number(req.params.userId)</c>: 0/NaN = falso (o <c>!userId</c> do Node); número que não é um id inteiro = nulo (nunca casa).</summary>
    private static (bool Truthy, int? Id) UserId(string raw)
    {
        var number = NodeCompat.JsNumber(raw);
        var truthy = !double.IsNaN(number) && number != 0;
        return (truthy, truthy && number is >= int.MinValue and <= int.MaxValue && Math.Floor(number) == number ? (int)number : null);
    }

    // ── Link do e-mail (públicas) ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/approval/validate/:token — <c>{ request, user }</c>.</summary>
    [HttpGet("approval/validate/{token}")]
    [AllowAnonymous]
    [ErrorFallback(ApprovalMessages.TokenInvalidoErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Validate(string token, CancellationToken cancellationToken) =>
        FromResult(await approvals.ValidateAsync(token, cancellationToken), ApprovalMessages.TokenValido);

    /// <summary>POST /api/approval/approve/:token — <c>{ role_id, business_unit_id }</c> (sem autor: a trilha leva <c>via: 'link'</c>, como o Node de 30/11).</summary>
    [HttpPost("approval/approve/{token}")]
    [AllowAnonymous]
    [ErrorFallback(ApprovalMessages.AprovarErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Approve(string token, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        [FromServices] Techub.BaseInstalada.Application.UnidadesNegocio.BusinessUnitService businessUnits, CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        var roleId = NodeCompat.Property(body, "role_id");
        var businessUnitId = NodeCompat.Property(body, "business_unit_id");
        // AJ-USR-02: a lista pública traz só o código e o nome das empresas Ativas; a tela envia o código (business_unit_code), que só casa com
        // empresa Ativa. O business_unit_id continua aceito.
        var businessUnitCode = NodeCompat.StringProperty(body, "business_unit_code")?.Trim();
        if (string.IsNullOrEmpty(token) || !NodeCompat.IsTruthy(roleId) || (!NodeCompat.IsTruthy(businessUnitId) && string.IsNullOrEmpty(businessUnitCode)))
            return BadRequestMessage(ApprovalMessages.ParametrosAusentes);
        var buId = NodeCompat.IsTruthy(businessUnitId)
            ? NodeCompat.ParseInt(businessUnitId)
            : await businessUnits.FindActiveIdByCodeAsync(businessUnitCode!, cancellationToken);
        return FromResult(await approvals.ApproveAsync(token, NodeCompat.ParseInt(roleId), buId, cancellationToken), ApprovalMessages.Aprovado);
    }

    /// <summary>POST /api/approval/reject/:token — <c>{ rejection_reason }</c>.</summary>
    [HttpPost("approval/reject/{token}")]
    [AllowAnonymous]
    [ErrorFallback(ApprovalMessages.RejeitarErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Reject(string token, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        var reason = NodeCompat.Property(body, "rejection_reason");
        if (string.IsNullOrEmpty(token) || !NodeCompat.IsTruthy(reason)) return BadRequestMessage(ApprovalMessages.ParametrosAusentes);
        if (reason!.Value.ValueKind != JsonValueKind.String) return InvalidJson();
        return FromResult(await approvals.RejectAsync(token, reason.Value.GetString()!, cancellationToken), ApprovalMessages.Rejeitado);
    }

    // ── Administração (autorização legada) ──────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/v1/admin/approval/pending — usuários PENDENTES com a solicitação PENDENTE.</summary>
    [HttpGet("v1/admin/approval/pending")]
    [RequirePermission(Module, PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback(ApprovalMessages.PendentesErro)]
    public async Task<IActionResult> ListPending(CancellationToken cancellationToken) =>
        Success(await approvals.ListPendingAsync(cancellationToken), ApprovalMessages.PendentesListados);

    /// <summary>GET /api/v1/admin/approval/pending/:userId — detalhe do cadastro (qualquer situação, não excluído).</summary>
    [HttpGet("v1/admin/approval/pending/{userId}")]
    [RequirePermission(Module, PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback(ApprovalMessages.DetalheErro)]
    public async Task<IActionResult> GetPendingDetail(string userId, CancellationToken cancellationToken) =>
        FromResult(await approvals.GetPendingDetailAsync(UserId(userId).Id, cancellationToken), ApprovalMessages.Detalhe);

    /// <summary>POST /api/v1/admin/approval/:userId/approve — <c>{ role_id, business_unit_id }</c>.</summary>
    [HttpPost("v1/admin/approval/{userId}/approve")]
    [RequirePermission(Module, PermissionAction.Update, Scope = PermissionScope.Administrative)]
    [ErrorFallback(ApprovalMessages.AprovarErro)]
    public async Task<IActionResult> AdminApprove(string userId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        var (truthy, id) = UserId(userId);
        var roleId = NodeCompat.Property(body, "role_id");
        var businessUnitId = NodeCompat.Property(body, "business_unit_id");
        if (!truthy || !NodeCompat.IsTruthy(roleId) || !NodeCompat.IsTruthy(businessUnitId))
            return BadRequestMessage(ApprovalMessages.AdminAprovarObrigatorios);
        return FromResult(await approvals.AdminApproveAsync(id, NodeCompat.ParseInt(roleId), NodeCompat.ParseInt(businessUnitId), cancellationToken),
            ApprovalMessages.AdminAprovado);
    }

    /// <summary>
    /// POST /api/v1/admin/approval/:userId/approve-full — <c>{ businessUnits: [{ businessUnitId, roleId, accessMode, projectIds }], observation }</c>
    /// (o mesmo corpo do PUT de acesso, conferido pelas mesmas regras — 400 no campo; <c>observation</c> é ignorada, como no Node).
    /// </summary>
    [HttpPost("v1/admin/approval/{userId}/approve-full")]
    [RequirePermission(Module, PermissionAction.Update, Scope = PermissionScope.Administrative)]
    [ErrorFallback(ApprovalMessages.AprovarErro)]
    public async Task<IActionResult> ApproveWithFullAccess(string userId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        if (NodeCompat.Property(body, "businessUnits") is not { ValueKind: JsonValueKind.Array } list || list.GetArrayLength() == 0)
            return BadRequestMessage(ApprovalMessages.BusinessUnitObrigatoria);
        return FromResult(await approvals.ApproveWithFullAccessAsync(UserId(userId).Id, list, cancellationToken), ApprovalMessages.AprovadoComAcesso);
    }

    /// <summary>
    /// POST /api/v1/admin/approval/:userId/reject — <c>{ rejection_reason }</c> ou <c>{ reason }</c> (a gaveta de aprovação manda <c>reason</c>; o
    /// <c>rejection_reason ?? reason</c> do Node de 30/11), aparado; vazio, ausente ou que não é texto = 400 com o detalhe no campo
    /// <c>rejection_reason</c> ("Informe o motivo da rejeição.").
    /// </summary>
    [HttpPost("v1/admin/approval/{userId}/reject")]
    [RequirePermission(Module, PermissionAction.Update, Scope = PermissionScope.Administrative)]
    [ErrorFallback(ApprovalMessages.RejeitarErro)]
    public async Task<IActionResult> AdminReject(string userId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        var (truthy, id) = UserId(userId);
        var raw = NodeCompat.Property(body, "rejection_reason") is { ValueKind: not JsonValueKind.Null } primary ? primary : NodeCompat.Property(body, "reason");
        var reason = raw is { ValueKind: JsonValueKind.String } text ? NodeCompat.JsTrim(text.GetString()!) : string.Empty;
        if (!truthy || reason.Length == 0)
            return Failure(StatusCodes.Status400BadRequest, ApprovalMessages.AdminRejeitarObrigatorios, ApiErrorCodes.BadRequest,
                [Techub.Core.Application.Results.ErrorDetail.Field("rejection_reason", ApprovalMessages.MotivoRejeicaoObrigatorio)]);
        return FromResult(await approvals.AdminRejectAsync(id, reason, cancellationToken), ApprovalMessages.AdminRejeitado);
    }
}
