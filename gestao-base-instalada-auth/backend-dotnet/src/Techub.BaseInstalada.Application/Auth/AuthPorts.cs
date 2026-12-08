using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Application.Auth;

/// <summary>
/// Configuração da sessão, com os mesmos nomes de variável de ambiente do Node: <c>JWT_EXPIRES_IN</c> (padrão do token de
/// acesso; o <c>system_configs.JWT_EXPIRATION_MINUTES</c> prevalece) e <c>REFRESH_TOKEN_EXPIRES_IN</c>. Os segredos
/// (<c>JWT_SECRET</c>, <c>REFRESH_TOKEN_SECRET</c>) ficam só na Api, que emite e confere os tokens.
/// </summary>
public sealed class AuthOptions
{
    public string AccessTokenExpiresIn { get; set; } = "15m";
    public string RefreshTokenExpiresIn { get; set; } = "7d";
}

/// <summary>Resultado da conferência de um token: válido (com o usuário), expirado ou inválido.</summary>
public enum TokenStatus
{
    Valid,
    Expired,
    Invalid,
}

/// <summary>Conferência de um token JWT: situação e o <c>userId</c> (no expirado/inválido, lido sem confiar).</summary>
public sealed record TokenValidation(TokenStatus Status, int? UserId, string? Login = null)
{
    /// <summary>Sessão do servidor do token de acesso (<c>sid</c>, bloco B04); nula no token sem sessão (emitido antes do B04 ou pelo Node).</summary>
    public int? SessionId { get; init; }
}

/// <summary>
/// <c>userId</c> lido do payload SEM conferir assinatura nem validade (o <c>jwt.decode</c> do Node, usado no logout).
/// <see cref="Present"/> = o valor é "verdadeiro" no JavaScript (o <c>!decoded?.userId</c> do Node); <see cref="Value"/> =
/// o id quando é um inteiro (número ou texto numérico).
/// </summary>
public readonly record struct UntrustedUserId(bool Present, int? Value)
{
    public static UntrustedUserId None => default;
}

/// <summary>Emissão e conferência dos tokens JWT compatíveis com o Node (HS256, claims <c>userId</c>/<c>login</c>/<c>tokenId</c>).</summary>
public interface IAuthTokenService
{
    /// <summary>
    /// Token de acesso: <c>{ userId, login, sid, iat, exp }</c> assinado com <c>JWT_SECRET</c>. <c>sid</c> = a sessão do servidor com o contexto
    /// (bloco B04, CTX-02); o contexto em si nunca vai no token.
    /// </summary>
    string CreateAccessToken(int userId, string login, int minutes, int? sessionId = null);

    /// <summary>Refresh token: <c>{ userId, tokenId, iat, exp }</c> assinado com <c>REFRESH_TOKEN_SECRET</c>; validade de REFRESH_TOKEN_EXPIRES_IN.</summary>
    (string Token, DateTime ExpiresAtUtc) CreateRefreshToken(int userId);

    Task<TokenValidation> ValidateAccessTokenAsync(string token);

    Task<TokenValidation> ValidateRefreshTokenAsync(string token);

    /// <summary><c>userId</c> do payload sem validar o token (jwt.decode); token malformado = <see cref="UntrustedUserId.None"/>.</summary>
    UntrustedUserId DecodeUserId(string token);
}

/// <summary>
/// Hash de senhas (bcrypt, compatível com os hashes gravados pelo Node). Os refresh tokens não usam bcrypt: ver
/// <see cref="RefreshTokenHash"/>.
/// </summary>
public interface IPasswordHasher
{
    /// <summary>Confere o texto contra o hash (hash vazio ou inválido = não confere).</summary>
    bool Verify(string text, string? hash);

    string Hash(string text, int workFactor);
}

/// <summary>Falha da autenticação no AD (LDAP_*), devolvida pelo Node fora do envelope padrão.</summary>
public sealed record DirectoryAuthenticationFailure(
    [property: JsonPropertyName("stage")] string Stage,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message)
{
    /// <summary>Status HTTP por código (statusByCode do AuthController do Node).</summary>
    public int HttpStatus => Code switch
    {
        "LDAP_USER_NOT_FOUND" => 404,
        "LDAP_USER_DISABLED" or "LDAP_USER_LOCKED" or "LDAP_USER_RESTRICTED" => 403,
        "LDAP_INVALID_CREDENTIALS" => 401,
        "LDAP_CONNECTION_ERROR" or "LDAP_SERVICE_BIND_FAILED" => 503,
        "LDAP_OPERATION_ERROR" => 500,
        _ => 400,
    };
}

/// <summary>Dados do usuário vindos do AD (sincronizados no cadastro local após autenticar).</summary>
public sealed record DirectoryUser(string Login, string Name, string? Email, string? Department, string? Title);

/// <summary>
/// Autenticação no Active Directory (LDAP) da conta AD no login: a Api registra o <c>LdapDirectoryAuthenticator</c> (sobre o
/// <c>LdapDirectoryService</c>, etapa 9); o <see cref="AuthService"/> sincroniza o cadastro com os dados devolvidos (<c>upsertAdUser</c>).
/// </summary>
public interface IDirectoryAuthenticator
{
    Task<(DirectoryUser? User, DirectoryAuthenticationFailure? Failure)> AuthenticateAsync(string login, string password,
        CancellationToken cancellationToken = default);
}

/// <summary>Consultas e gravações da autenticação.</summary>
public interface IAuthRepository
{
    /// <summary>Primeiro usuário não excluído cujo login ou e-mail seja um dos candidatos (menor id).</summary>
    Task<User?> FindUserByIdentityAsync(IReadOnlyCollection<string> candidates, CancellationToken cancellationToken = default);

    /// <summary>Usuário não excluído pelo id.</summary>
    Task<User?> FindUserAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Usuário não excluído pelo id, rastreado (para gravar a senha nova).</summary>
    Task<User?> FindUserForUpdateAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Registro do refresh token pelo hash do token inteiro (<c>WHERE user_id = ? AND token_hash = ?</c>, rastreado), ou
    /// nulo. <paramref name="tokenHash"/> vem de <see cref="RefreshTokenHash.Compute"/>.
    /// </summary>
    Task<RefreshToken?> FindRefreshTokenAsync(int userId, string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>Todos os refresh tokens do usuário (rastreados, para encerrar as sessões na troca de senha).</summary>
    Task<IReadOnlyList<RefreshToken>> ListRefreshTokensAsync(int userId, CancellationToken cancellationToken = default);

    void AddRefreshToken(RefreshToken token);

    void RemoveRefreshToken(RefreshToken token);

    // ── Sessão do servidor (bloco B04, CTX-02) ──

    void AddSession(UserSession session);

    /// <summary>Sessão rastreada pelo id.</summary>
    Task<UserSession?> FindSessionAsync(int sessionId, CancellationToken cancellationToken = default);

    void RemoveSession(UserSession session);

    /// <summary>Apaga as sessões do usuário que não têm mais refresh token (encerradas pela troca de senha ou pelo administrador).</summary>
    Task RemoveEndedSessionsAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>AJ-USR-02: o usuário tem vínculo vigente (vínculo, empresa e perfil não excluídos) com ao menos uma empresa Ativa?</summary>
    Task<bool> HasAvailableCompanyAsync(int userId, CancellationToken cancellationToken = default);

    Task<string?> GetSystemConfigAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Até duas contas não excluídas com este login, sem diferenciar maiúsculas (o <c>LOWER(login) = LOWER(?)</c> do Node; no SQL Server, a collation
    /// <c>_CI_AI</c>), pelo id, rastreadas — o <c>upsertAdUser</c> procura primeiro pelo login do AD.
    /// </summary>
    Task<IReadOnlyList<User>> FindActiveUsersByLoginAsync(string login, CancellationToken cancellationToken = default);

    /// <summary>Até duas contas não excluídas com este e-mail, sem diferenciar maiúsculas, pelo id, rastreadas.</summary>
    Task<IReadOnlyList<User>> FindActiveUsersByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>Outra conta (fora <paramref name="exceptUserId"/>), <b>inclusive excluída</b> (o índice único vale para ela), já usa este e-mail?</summary>
    Task<bool> EmailTakenByOtherAsync(string email, int? exceptUserId, CancellationToken cancellationToken = default);

    /// <summary>Outra conta (fora <paramref name="exceptUserId"/>), inclusive excluída, já usa este login?</summary>
    Task<bool> LoginTakenByOtherAsync(string login, int? exceptUserId, CancellationToken cancellationToken = default);

    void AddUser(User user);

    /// <summary>Linha da trilha gravada com a transação da autenticação (o <c>AuditService.logWith(trx)</c> da sincronização do AD).</summary>
    void AddAuditLog(Techub.BaseInstalada.Domain.Auditoria.AuditLog log);
}
