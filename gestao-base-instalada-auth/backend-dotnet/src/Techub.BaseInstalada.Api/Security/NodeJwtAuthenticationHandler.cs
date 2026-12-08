using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Api.Security;

/// <summary>
/// Autenticação das rotas protegidas (authenticateToken do Node): <c>Authorization: &lt;esquema&gt; &lt;token&gt;</c>, token
/// de acesso válido, usuário existente, não excluído e ATIVO. Cada recusa tem o status, a mensagem e o código do Node,
/// escritos no envelope de erro pelo desafio. Rotas públicas não consultam o banco (o Node só autentica as protegidas).
/// <para>
/// Bloco B04 (CTX-02): o token precisa trazer a sessão do servidor (<c>sid</c>) e a sessão precisa valer (com refresh token); a cada requisição
/// o contexto dela (empresa e Projeto ativos) é conferido e ajustado pelo <see cref="SessionContextService"/>. Token sem sessão ou sessão
/// encerrada = 401 sessão inválida (a tela renova a sessão ou volta ao login). Sem nenhuma empresa disponível (quem não é administrador global),
/// a sessão é encerrada e a resposta é 401 <c>NO_COMPANY_AVAILABLE</c> com a mensagem da CTX-01. O aviso do contexto ajustado vai no cabeçalho
/// <c>x-context-notice</c> (mensagem, URI-encoded) e <c>x-context-notice-code</c> de qualquer resposta.
/// </para>
/// </summary>
public sealed class NodeJwtAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IAuthTokenService tokens,
    IAccessRepository access,
    SessionContextService sessions,
    ICurrentSessionContext sessionContext)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "NodeJwt";
    public const string UserIdClaim = "userId";
    public const string LoginClaim = "login";
    private const string FailureKey = "Techub.AuthFailure";

    private sealed record Failure(int Status, string Message, string Code);

    private static readonly Failure Missing = new(401, "Token de acesso não fornecido.", "ACCESS_TOKEN_MISSING");
    private static readonly Failure InvalidSession = new(401, "Sessão inválida ou token expirado.", "INVALID_SESSION");
    private static readonly Failure UserNotFound = new(401, "Usuário não cadastrado ou removido.", "USER_NOT_FOUND");
    private static readonly Failure NoCompanyAvailable = new(401, ContextoMessages.SemEmpresaDisponivel, ContextoMessages.NoCompanyAvailableCode);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Context.GetEndpoint()?.Metadata.GetMetadata<IAuthorizeData>() is null) return AuthenticateResult.NoResult();

        // O Node usa o 2º pedaço do cabeçalho, qualquer que seja o esquema ("Bearer x", "Token x").
        var parts = Request.Headers.Authorization.ToString().Split(' ');
        var token = parts.Length > 1 ? parts[1] : null;
        if (string.IsNullOrEmpty(token)) return Fail(Missing);

        try
        {
            var validation = await tokens.ValidateAccessTokenAsync(token);
            if (validation.Status != TokenStatus.Valid || validation.UserId is not { } userId) return Fail(InvalidSession);

            var user = await access.FindUserAsync(userId, Context.RequestAborted);
            if (user is null) return Fail(UserNotFound);
            if (user.Status != UserStatus.Ativo)
                return Fail(new Failure(403, $"Acesso negado. Usuário com status: {user.Status}", "USER_INACTIVE"));

            // CTX-02: o contexto vem só da sessão do servidor, conferido a cada requisição.
            if (validation.SessionId is not { } sessionId) return Fail(InvalidSession);
            switch (await sessions.VerifyAsync(user, sessionId, Context.RequestAborted))
            {
                case SessionVerification.SessionMissing:
                    return Fail(InvalidSession);
                case SessionVerification.NoCompanyAvailable:
                    return Fail(NoCompanyAvailable);
            }
            if (sessionContext.Notice is { } notice)
            {
                Context.Response.OnStarting(() =>
                {
                    Context.Response.Headers[ContextoMessages.NoticeHeader] = Uri.EscapeDataString(notice.Message);
                    Context.Response.Headers[ContextoMessages.NoticeCodeHeader] = $"{notice.Code}:{notice.Target}";
                    return Task.CompletedTask;
                });
            }

            var identity = new ClaimsIdentity(
            [
                new Claim(UserIdClaim, user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                new Claim(LoginClaim, user.Login),
                new Claim(ClaimTypes.Name, user.Name),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim("status", user.Status),
                new Claim("auth_type", user.AuthType),
            ], SchemeName, ClaimTypes.Name, ClaimTypes.Role);
            return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning(ex, "Falha ao validar a sessão.");
            return Fail(InvalidSession); // o try/catch do Node responde sessão inválida
        }
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        var failure = Context.Items.TryGetValue(FailureKey, out var value) && value is Failure f ? f : Missing;
        return ApiResponseWriter.WriteErrorAsync(Context, failure.Status, failure.Message, failure.Code);
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        ApiResponseWriter.WriteErrorAsync(Context, 403, PermissionService.PermissionDeniedMessage, ApiErrorCodes.Forbidden);

    private AuthenticateResult Fail(Failure failure)
    {
        Context.Items[FailureKey] = failure;
        return AuthenticateResult.Fail(failure.Message);
    }
}

/// <summary><see cref="ICurrentUser"/> pelas claims da sessão autenticada.</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public int? Id => IsAuthenticated && int.TryParse(Principal!.FindFirstValue(NodeJwtAuthenticationHandler.UserIdClaim), out var id) ? id : null;

    public string? Login => IsAuthenticated ? Principal!.FindFirstValue(NodeJwtAuthenticationHandler.LoginClaim) : null;

    public string? Name => IsAuthenticated ? Principal!.FindFirstValue(ClaimTypes.Name) : null;

    public string? Email => IsAuthenticated ? Principal!.FindFirstValue(ClaimTypes.Email) : null;
}
