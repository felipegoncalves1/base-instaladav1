using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Configuracoes;
using Techub.BaseInstalada.Application.Conta;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Rotas públicas de conta do AuthController do Node (sem token): cadastro, recuperação e redefinição de senha e a consulta ao AD do
/// formulário de cadastro. Corpo lido livre (<c>JsonElement</c>): campo ausente = não enviado, a verdade do JavaScript decide os obrigatórios e
/// tipo errado = 400 INVALID_JSON (convenção do ADR-012). Erro inesperado = a mensagem da rota com 400 (o <c>sendServiceError(..., 400)</c>).
/// </summary>
[Route("api/auth")]
[AllowAnonymous]
public sealed class AccountController(ContaPublicaService conta) : ApiControllerBase
{
    private IActionResult InvalidJson() => Failure(StatusCodes.Status400BadRequest, StrictJsonBody.InvalidMessage, ApiErrorCodes.InvalidJson);

    private IActionResult BadRequestMessage(string message) => Failure(StatusCodes.Status400BadRequest, message, ApiErrorCodes.BadRequest);

    /// <summary>POST /api/auth/register — 201 <c>{ userId, message }</c> (o <c>approvalToken</c> só com <c>EXPOSE_APPROVAL_TOKEN</c> — ADR-023).</summary>
    [HttpPost("register")]
    [ErrorFallback(ContaMessages.CadastroErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body, CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        var fields = new JsonBodyReader(body);
        var input = new RegisterInput(fields.Text("name"), fields.Text("email"), fields.Text("login"), fields.Text("auth_type"), fields.Text("password"),
            fields.Text("position"), fields.Text("department"));
        if (fields.Invalid) return InvalidJson();
        return FromResult(await conta.RegisterAsync(input, cancellationToken), ContaMessages.CadastroSolicitado, StatusCodes.Status201Created);
    }

    /// <summary>POST /api/auth/forgot-password — sempre a mensagem genérica (e-mail inexistente, conta AD ou local); <c>data: null</c> (ou <c>{ dev_reset_token }</c>).</summary>
    [HttpPost("forgot-password")]
    [ErrorFallback(ContaMessages.RecuperacaoErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ForgotPassword([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        var email = NodeCompat.Property(body, "email");
        if (!NodeCompat.IsTruthy(email)) return BadRequestMessage(ContaMessages.EmailObrigatorio);
        if (email!.Value.ValueKind != JsonValueKind.String) return InvalidJson();
        return FromResult(await conta.ForgotPasswordAsync(email.Value.GetString()!, cancellationToken), ContaMessages.RecuperacaoGenerica);
    }

    /// <summary>
    /// POST /api/auth/reset-password — <c>{ token, new_password }</c>. Como o Node de 30/11: token aparado e senha só valem se forem texto (outro tipo
    /// = não informado: 400 "Token e nova senha são obrigatórios.").
    /// </summary>
    [HttpPost("reset-password")]
    [ErrorFallback(ContaMessages.RedefinicaoErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        var token = NodeCompat.StringProperty(body, "token") is { } rawToken ? NodeCompat.JsTrim(rawToken) : string.Empty;
        var password = NodeCompat.StringProperty(body, "new_password") ?? string.Empty;
        if (token.Length == 0 || password.Length == 0) return BadRequestMessage(ContaMessages.TokenESenhaObrigatorios);
        return FromResult(await conta.ResetPasswordAsync(token, password, cancellationToken), ContaMessages.SenhaRedefinida);
    }

    /// <summary>
    /// POST /api/auth/check-ad — <c>{ login }</c> (texto ou número: <c>String(login)</c>). Recusa do AD fora do envelope
    /// (<c>{ success: false, stage, code, message }</c>, 404/403), como o Node.
    /// </summary>
    [HttpPost("check-ad")]
    [ErrorFallback(ContaMessages.ConsultaAdErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CheckAd([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body, CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        var login = NodeCompat.Property(body, "login");
        if (!NodeCompat.IsTruthy(login)) return BadRequestMessage(ContaMessages.LoginObrigatorioAd);
        if (JsValues.ToJsString(login!.Value) is not { } text) return InvalidJson();

        var outcome = await conta.CheckAdAsync(text, cancellationToken);
        if (outcome.User is { } user) return Success(user, ContaMessages.LocalizadoNoAd);
        if (outcome.Failure is { } ad) return StatusCode(ad.Status, new DirectoryFailureResponse(false, ad.Stage, ad.Code, ad.Message));
        return Failure(outcome.Error!);
    }
}
