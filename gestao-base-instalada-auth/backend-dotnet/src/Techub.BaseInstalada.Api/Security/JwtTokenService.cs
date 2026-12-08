using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Techub.BaseInstalada.Application.Auth;

namespace Techub.BaseInstalada.Api.Security;

/// <summary>
/// Segredos e validades dos tokens, lidos das MESMAS variáveis de ambiente do Node (<c>JWT_SECRET</c>,
/// <c>JWT_EXPIRES_IN</c>, <c>REFRESH_TOKEN_SECRET</c>, <c>REFRESH_TOKEN_EXPIRES_IN</c>): com os mesmos valores, os dois
/// backends aceitam os tokens um do outro.
/// </summary>
public sealed record JwtSettings(string Secret, string ExpiresIn, string RefreshSecret, string RefreshExpiresIn)
{
    /// <summary>HS256 exige chave de pelo menos 256 bits (mesmo mínimo que o Node impõe em produção).</summary>
    public const int MinimumSecretBytes = 32;

    public static JwtSettings FromConfiguration(IConfiguration configuration)
    {
        string Required(string name) => configuration[name] is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Erro de configuracao: {name} e obrigatorio.");

        var settings = new JwtSettings(Required("JWT_SECRET"), Required("JWT_EXPIRES_IN"),
            Required("REFRESH_TOKEN_SECRET"), Required("REFRESH_TOKEN_EXPIRES_IN"));
        foreach (var (name, value) in new[] { ("JWT_SECRET", settings.Secret), ("REFRESH_TOKEN_SECRET", settings.RefreshSecret) })
        {
            if (Encoding.UTF8.GetByteCount(value) < MinimumSecretBytes)
                throw new InvalidOperationException(
                    $"Erro de configuracao: {name} deve possuir no minimo {MinimumSecretBytes} caracteres (HS256). Use o mesmo valor nos dois backends.");
        }
        return settings;
    }
}

/// <summary>
/// Tokens JWT idênticos aos do <c>jsonwebtoken</c> do Node: cabeçalho <c>{"alg":"HS256","typ":"JWT"}</c>, segredo em UTF-8,
/// payload <c>{ userId, login, iat, exp }</c> (acesso) e <c>{ userId, tokenId, iat, exp }</c> (refresh), sem nbf, sem emissor.
/// </summary>
public sealed class JwtTokenService(JwtSettings settings, TimeProvider time) : IAuthTokenService
{
    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false, MapInboundClaims = false };
    private readonly SymmetricSecurityKey _accessKey = new(Encoding.UTF8.GetBytes(settings.Secret));
    private readonly SymmetricSecurityKey _refreshKey = new(Encoding.UTF8.GetBytes(settings.RefreshSecret));

    public string CreateAccessToken(int userId, string login, int minutes, int? sessionId = null)
    {
        var now = time.GetUtcNow().ToUnixTimeSeconds();
        var claims = new Dictionary<string, object> { ["userId"] = userId, ["login"] = login };
        if (sessionId is { } sid) claims["sid"] = sid; // sessão do servidor (bloco B04)
        claims["iat"] = now;
        claims["exp"] = now + minutes * 60L;
        return Create(_accessKey, claims);
    }

    public (string Token, DateTime ExpiresAtUtc) CreateRefreshToken(int userId)
    {
        var now = time.GetUtcNow().ToUnixTimeSeconds();
        var lifetime = NodeDurations.ParseJwtExpiresInSeconds(settings.RefreshExpiresIn)
                       ?? throw new InvalidOperationException("REFRESH_TOKEN_EXPIRES_IN inválido (use o formato do jsonwebtoken, ex.: 7d).");
        var exp = now + lifetime;
        var token = Create(_refreshKey, new Dictionary<string, object>
        {
            ["userId"] = userId,
            ["tokenId"] = Guid.NewGuid().ToString(),
            ["iat"] = now,
            ["exp"] = exp,
        });
        return (token, DateTimeOffset.FromUnixTimeSeconds(exp).UtcDateTime);
    }

    public Task<TokenValidation> ValidateAccessTokenAsync(string token) => ValidateAsync(token, _accessKey);

    public Task<TokenValidation> ValidateRefreshTokenAsync(string token) => ValidateAsync(token, _refreshKey);

    /// <summary>
    /// <c>jwt.decode(token)</c> do Node: lê o payload sem conferir assinatura nem validade. Formato JWS (três partes
    /// base64url, a terceira pode ser vazia) com cabeçalho e payload JSON; senão, nada. <c>userId</c> "verdadeiro" no
    /// JavaScript (número diferente de zero, texto não vazio, true, objeto ou lista) = presente; o id só quando é inteiro.
    /// </summary>
    public UntrustedUserId DecodeUserId(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 3 || !IsBase64Url(parts[0], allowEmpty: false) || !IsBase64Url(parts[1], allowEmpty: false)
            || !IsBase64Url(parts[2], allowEmpty: true))
            return UntrustedUserId.None;
        try
        {
            using var header = System.Text.Json.JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(parts[0]));
            using var payload = System.Text.Json.JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(parts[1]));
            if (header.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object
                || payload.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object
                || !payload.RootElement.TryGetProperty("userId", out var userId))
                return UntrustedUserId.None;
            return userId.ValueKind switch
            {
                System.Text.Json.JsonValueKind.Number when userId.GetDouble() is var n && n != 0 && !double.IsNaN(n) =>
                    new UntrustedUserId(true, n == Math.Floor(n) && n is >= int.MinValue and <= int.MaxValue ? (int)n : null),
                System.Text.Json.JsonValueKind.String when userId.GetString() is { Length: > 0 } text =>
                    new UntrustedUserId(true, Techub.Core.Application.Json.NodeCompat.ToNumber(text)),
                System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Array =>
                    new UntrustedUserId(true, null),
                _ => UntrustedUserId.None,
            };
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException or ArgumentException)
        {
            return UntrustedUserId.None;
        }
    }

    private static bool IsBase64Url(string value, bool allowEmpty) =>
        (allowEmpty || value.Length > 0) && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private string Create(SecurityKey key, Dictionary<string, object> claims) =>
        _handler.CreateToken(new SecurityTokenDescriptor
        {
            Claims = claims,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        });

    private async Task<TokenValidation> ValidateAsync(string token, SecurityKey key)
    {
        var result = await _handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            IssuerSigningKey = key,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            RequireExpirationTime = false,
            ClockSkew = TimeSpan.Zero,
            LifetimeValidator = (notBefore, expires, _, _) =>
            {
                // Regras do jsonwebtoken: expirado quando agora >= exp; nbf (se houver) no futuro = ainda não vale.
                var now = time.GetUtcNow().UtcDateTime;
                return (expires is null || now < expires.Value) && (notBefore is null || now >= notBefore.Value);
            },
        });

        if (result.IsValid && result.SecurityToken is JsonWebToken valid && ReadUserId(valid) is { } userId)
            return new TokenValidation(TokenStatus.Valid, userId, ReadString(valid, "login"))
            {
                SessionId = valid.TryGetPayloadValue<long>("sid", out var sid) && sid is > 0 and <= int.MaxValue ? (int)sid : null,
            };

        var untrusted = TryRead(token);
        var expired = result.Exception is SecurityTokenExpiredException or SecurityTokenInvalidLifetimeException
                      && untrusted is not null && IsExpired(untrusted);
        return new TokenValidation(expired ? TokenStatus.Expired : TokenStatus.Invalid, untrusted is null ? null : ReadUserId(untrusted));
    }

    private bool IsExpired(JsonWebToken token) =>
        token.TryGetPayloadValue<long>("exp", out var exp) && time.GetUtcNow().ToUnixTimeSeconds() >= exp;

    private static JsonWebToken? TryRead(string token)
    {
        try { return new JsonWebToken(token); }
        catch (ArgumentException) { return null; }
    }

    private static int? ReadUserId(JsonWebToken token)
    {
        if (token.TryGetPayloadValue<long>("userId", out var number) && number is > 0 and <= int.MaxValue) return (int)number;
        return token.TryGetPayloadValue<string>("userId", out var text) && int.TryParse(text, out var parsed) && parsed > 0 ? parsed : null;
    }

    private static string? ReadString(JsonWebToken token, string claim) =>
        token.TryGetPayloadValue<string>(claim, out var value) ? value : null;
}

/// <summary>
/// Senhas em bcrypt, compatível com o pacote <c>bcrypt</c> do Node ($2b$; só os 72 primeiros bytes contam, como lá — por
/// isso a política limita a senha a 72 bytes). Os refresh tokens usam SHA-256 do token inteiro (<c>RefreshTokenHash</c>).
/// </summary>
public sealed class BcryptPasswordHasher : IPasswordHasher
{
    public bool Verify(string text, string? hash)
    {
        if (string.IsNullOrEmpty(hash)) return false;
        try
        {
            return BCrypt.Net.BCrypt.Verify(text, hash);
        }
        catch (Exception ex) when (ex is BCrypt.Net.SaltParseException or ArgumentException or FormatException)
        {
            return false;
        }
    }

    public string Hash(string text, int workFactor) =>
        BCrypt.Net.BCrypt.HashPassword(text, BCrypt.Net.BCrypt.GenerateSalt(workFactor, 'b'));
}
