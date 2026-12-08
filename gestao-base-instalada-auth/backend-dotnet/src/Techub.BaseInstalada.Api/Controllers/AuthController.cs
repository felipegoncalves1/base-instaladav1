using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auth;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>Corpo do POST /api/auth/login.</summary>
public sealed record LoginRequest(string? Login, string? Password);

/// <summary>Corpo do POST /api/auth/refresh (aceita <c>refreshToken</c> ou <c>refresh_token</c>, como o Node).</summary>
public sealed record RefreshRequest(
    [property: JsonPropertyName("refreshToken")] string? RefreshToken,
    [property: JsonPropertyName("refresh_token")] string? RefreshTokenSnakeCase);

/// <summary>Falha do AD no formato próprio do Node: <c>{ success: false, stage, code, message }</c>.</summary>
public sealed record DirectoryFailureResponse(
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("stage")] string Stage,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message);

/// <summary>
/// Autenticação e contexto da sessão (AuthController do Node): login local, renovação, logout, troca de senha, perfil
/// (/auth/me) e seleção da BU ativa. Mesmas rotas, mensagens, status e formatos de resposta.
/// </summary>
[Route("api")]
public sealed class AuthController(AuthService auth, UserContextService userContext, ICurrentUser currentUser,
    IRequestContext request, ICurrentSessionContext session, ILogger<AuthController> logger) : ApiControllerBase
{
    [HttpPost("auth/login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] LoginRequest? body,
        CancellationToken cancellationToken)
    {
        try
        {
            var outcome = await auth.LoginAsync(body?.Login, body?.Password, request.IpAddress, request.UserAgent, cancellationToken);
            if (outcome.Session is { } session) return Success(session, "Login efetuado com sucesso.");
            if (outcome.DirectoryFailure is { } ad)
                return StatusCode(ad.HttpStatus, new DirectoryFailureResponse(false, ad.Stage, ad.Code, ad.Message));
            return Failure(outcome.Error!);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Como o Node: falha de infraestrutura = 503; qualquer outra recusa = credenciais inválidas (nada técnico ao cliente).
            if (IsInfrastructureFailure(ex))
            {
                logger.LogError(ex, "Falha de infraestrutura no login.");
                return Failure(503, "Serviço temporariamente indisponível. Tente novamente em instantes.", "BAD_REQUEST");
            }
            logger.LogWarning(ex, "Erro inesperado no login.");
            return Failure(401, AuthService.InvalidCredentialsMessage, "BAD_REQUEST");
        }
    }

    [HttpPost("auth/refresh")]
    [HttpPost("v1/auth/refresh")]
    [AllowAnonymous]
    public async Task<IActionResult> Refresh([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RefreshRequest? body,
        CancellationToken cancellationToken)
    {
        var token = (body?.RefreshToken is { Length: > 0 } camel ? camel : body?.RefreshTokenSnakeCase ?? string.Empty).Trim();
        try
        {
            return FromResult(await auth.RefreshAsync(token, request.IpAddress, request.UserAgent, cancellationToken),
                "Sessão renovada com sucesso.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Erro ao renovar sessão.");
            return Failure(401, "Erro ao renovar sessão.", "BAD_REQUEST");
        }
    }

    /// <summary>POST /api/auth/logout (pública): revoga o refresh token do corpo (<c>refreshToken</c> ou <c>refresh_token</c>).</summary>
    [HttpPost("auth/logout")]
    [AllowAnonymous]
    [ErrorFallback("Erro ao efetuar logout.", Status = 400)]
    public async Task<IActionResult> Logout([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RefreshRequest? body,
        CancellationToken cancellationToken)
    {
        var token = (body?.RefreshToken is { Length: > 0 } camel ? camel : body?.RefreshTokenSnakeCase ?? string.Empty).Trim();
        return FromResult(await auth.LogoutAsync(token, request.IpAddress, request.UserAgent, cancellationToken), "Sessão encerrada com sucesso.");
    }

    /// <summary>
    /// PUT /api/auth/me/password: troca voluntária da senha da conta local logada. Corpo <c>{ currentPassword, newPassword }</c>;
    /// sucesso devolve <c>{ accessToken, refreshToken, expiresIn }</c> (as outras sessões da conta são encerradas). Erros por
    /// campo em <c>error.details</c>; senha atual errada é 400 (não 401, para não derrubar a sessão no navegador).
    /// </summary>
    [HttpPut("auth/me/password")]
    [AnyAuthenticatedUser]
    [ErrorFallback("Não foi possível alterar a senha.")]
    public async Task<IActionResult> ChangeOwnPassword([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken) =>
        FromResult(await auth.ChangeOwnPasswordAsync(currentUser.Id!.Value, PasswordInput(body), request.IpAddress, request.UserAgent,
            cancellationToken, session.SessionId), "Senha alterada com sucesso.");

    /// <summary>
    /// POST /api/auth/login/change-password (pública): troca obrigatória do primeiro acesso. Corpo
    /// <c>{ login, currentPassword, newPassword }</c>; sucesso devolve a sessão no formato do /auth/login.
    /// </summary>
    [HttpPost("auth/login/change-password")]
    [AllowAnonymous]
    [ErrorFallback("Não foi possível definir a nova senha.")]
    public async Task<IActionResult> CompleteRequiredPasswordChange([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken) =>
        FromResult(await auth.CompleteRequiredPasswordChangeAsync(NodeCompat.StringProperty(body, "login"), PasswordInput(body),
            request.IpAddress, request.UserAgent, cancellationToken), "Nova senha definida. Login efetuado com sucesso.");

    [HttpGet("auth/me")]
    [AnyAuthenticatedUser]
    [ErrorFallback("Erro ao carregar perfil.", Status = 400)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken) =>
        FromResult(await userContext.GetMeAsync(currentUser.Id!.Value, cancellationToken), "Perfil carregado com sucesso.");

    /// <summary>
    /// POST /api/auth/active-business-unit (e /v1): escolha da empresa (CTX-01) com "Todos os Projetos" — a forma da tela "Selecione a empresa".
    /// Corpo <c>{ businessUnitId }</c> (ou <c>business_unit_id</c>). A empresa precisa estar disponível para o usuário; a recusa vai para a trilha.
    /// </summary>
    [HttpPost("auth/active-business-unit")]
    [HttpPost("v1/auth/active-business-unit")]
    [AnyAuthenticatedUser]
    [ErrorFallback("Erro ao definir a empresa ativa.", Status = 400)]
    public async Task<IActionResult> SelectActiveBusinessUnit([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        var businessUnitId = ReadId(body, "businessUnitId", "business_unit_id");
        if (businessUnitId is null or <= 0) return Failure(400, ContextoMessages.EmpresaObrigatoria, "VALIDATION_ERROR");
        var result = await userContext.SetContextAsync(currentUser.Id!.Value, businessUnitId.Value, null, cancellationToken);
        return result.IsSuccess ? Success(result.Value.Details, ContextoMessages.EmpresaAtivaDefinida) : Failure(result.Error!);
    }

    /// <summary>GET /api/auth/context/empresas: empresas disponíveis para a sessão ("CÓDIGO - Nome", com "(somente consulta)"), CTX-01/CTX-04.</summary>
    [HttpGet("auth/context/empresas")]
    [AnyAuthenticatedUser]
    [ErrorFallback("Não foi possível carregar as empresas disponíveis.")]
    public async Task<IActionResult> Empresas(CancellationToken cancellationToken) =>
        FromResult(await userContext.ListEmpresasAsync(currentUser.Id!.Value, cancellationToken), ContextoMessages.EmpresasCarregadas);

    /// <summary>
    /// GET /api/auth/context/projetos?business_unit_id=: Projetos disponíveis (Ativos, da abrangência) da empresa informada — que precisa estar
    /// disponível para o usuário — ou da empresa ativa (CTX-03/CTX-04).
    /// </summary>
    [HttpGet("auth/context/projetos")]
    [AnyAuthenticatedUser]
    [ErrorFallback("Não foi possível carregar os projetos disponíveis.")]
    public async Task<IActionResult> Projetos([FromQuery(Name = "business_unit_id")] string? businessUnitId, CancellationToken cancellationToken) =>
        FromResult(await userContext.ListProjetosAsync(currentUser.Id!.Value, NodeCompat.ParseInt(businessUnitId), cancellationToken),
            ContextoMessages.ProjetosCarregados);

    /// <summary>
    /// PUT /api/auth/context: escolha ou troca da empresa e do Projeto juntos (CTX-03/CTX-04). Corpo <c>{ business_unit_id, projeto_id }</c>
    /// (<c>projeto_id</c> nulo = "Todos os Projetos"). Se um dos dois não estiver disponível, nada muda (403 com o campo); o mesmo contexto não muda
    /// nada nem registra ("Contexto mantido."). Devolve o contexto da sessão (o mesmo formato do /auth/me, sem os dados de sessão da tela).
    /// </summary>
    [HttpPut("auth/context")]
    [AnyAuthenticatedUser]
    [ErrorFallback("Não foi possível definir o contexto.")]
    public async Task<IActionResult> SetContext([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        var businessUnitId = ReadId(body, "business_unit_id", "businessUnitId");
        if (businessUnitId is null or <= 0)
            return Failure(new Techub.Core.Application.Results.Error(Techub.Core.Application.Results.ErrorType.Validation,
                ContextoMessages.EmpresaObrigatoria, Details: [Techub.Core.Application.Results.ErrorDetail.Field("business_unit_id", ContextoMessages.EmpresaObrigatoria)]));
        var projetoId = ReadId(body, "projeto_id", "projetoId");
        if (projetoId is <= 0) projetoId = null;
        var result = await userContext.SetContextAsync(currentUser.Id!.Value, businessUnitId.Value, projetoId, cancellationToken);
        return result.IsSuccess
            ? Success(result.Value.Details, result.Value.Changed ? ContextoMessages.ContextoDefinido : ContextoMessages.ContextoMantido)
            : Failure(result.Error!);
    }

    /// <summary>Senhas do corpo: só texto conta (o <c>typeof === 'string'</c> do Node); a atual também como <c>String(...)</c>.</summary>
    private static PasswordChangeInput PasswordInput(JsonElement? body) =>
        new(NodeCompat.StringProperty(body, "currentPassword"), NodeCompat.StringProperty(body, "newPassword"))
        {
            CurrentPasswordAsText = NodeCompat.ToJsString(NodeCompat.Property(body, "currentPassword")),
        };

    /// <summary><c>Number.parseInt(String(body.a ?? body.b))</c>: o primeiro nome presente e não nulo.</summary>
    private static int? ReadId(JsonElement? body, params string[] names)
    {
        if (body is not { ValueKind: JsonValueKind.Object } json) return null;
        foreach (var name in names)
        {
            if (!json.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) continue;
            return NodeCompat.ParseInt(value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null,
            });
        }
        return null;
    }

    private static bool IsInfrastructureFailure(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
            if (current is Microsoft.Data.SqlClient.SqlException or TimeoutException or System.Net.Sockets.SocketException) return true;
        return false;
    }
}
