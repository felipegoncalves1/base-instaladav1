using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Tests;

internal sealed class FakeTokens : IAuthTokenService
{
    private int _sequence;
    public Dictionary<string, TokenValidation> Refresh { get; } = [];

    public List<int?> AccessTokenSessions { get; } = [];

    public string CreateAccessToken(int userId, string login, int minutes, int? sessionId = null)
    {
        AccessTokenSessions.Add(sessionId);
        return $"access:{userId}:{login}:{minutes}";
    }

    public (string Token, DateTime ExpiresAtUtc) CreateRefreshToken(int userId)
    {
        var token = $"refresh:{userId}:{++_sequence}";
        Refresh[token] = new TokenValidation(TokenStatus.Valid, userId);
        return (token, new DateTime(2026, 12, 3, 13, 30, 0, DateTimeKind.Utc));
    }

    public Task<TokenValidation> ValidateAccessTokenAsync(string token) => Task.FromResult(new TokenValidation(TokenStatus.Invalid, null));

    public Task<TokenValidation> ValidateRefreshTokenAsync(string token) =>
        Task.FromResult(Refresh.TryGetValue(token, out var v) ? v : new TokenValidation(TokenStatus.Invalid, null));

    /// <summary>"refresh:5:1" ou "forjado:5" → userId 5 (sem conferir); qualquer outro texto = sem userId.</summary>
    public UntrustedUserId DecodeUserId(string token)
    {
        var parts = token.Split(':');
        return parts.Length >= 2 && parts[0] is "refresh" or "forjado" && int.TryParse(parts[1], out var id) ? new UntrustedUserId(true, id) : UntrustedUserId.None;
    }
}

internal sealed class FakeHasher : IPasswordHasher
{
    public bool Verify(string text, string? hash) => hash == $"hash:{text}";
    public string Hash(string text, int workFactor) => $"hash:{text}";
}

internal sealed class FakeDirectory : IDirectoryAuthenticator
{
    public Task<(DirectoryUser? User, DirectoryAuthenticationFailure? Failure)> AuthenticateAsync(string login, string password,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<(DirectoryUser?, DirectoryAuthenticationFailure?)>((null, new DirectoryAuthenticationFailure("connect", "LDAP_CONNECTION_ERROR", "sem AD")));
}

internal sealed class FakeAuthRepository : IAuthRepository
{
    public List<User> Users { get; } = [];
    public List<RefreshToken> Tokens { get; } = [];
    public Dictionary<string, string> Configs { get; } = [];
    public IReadOnlyCollection<string>? LastCandidates { get; private set; }

    public Task<User?> FindUserByIdentityAsync(IReadOnlyCollection<string> candidates, CancellationToken cancellationToken = default)
    {
        LastCandidates = candidates;
        return Task.FromResult(Users.Where(u => u.DeletedAt == null && (candidates.Contains(u.Login) || candidates.Contains(u.Email)))
            .OrderBy(u => u.Id).FirstOrDefault());
    }

    public Task<User?> FindUserAsync(int userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Users.FirstOrDefault(u => u.Id == userId && u.DeletedAt == null));

    public Task<User?> FindUserForUpdateAsync(int userId, CancellationToken cancellationToken = default) => FindUserAsync(userId, cancellationToken);

    public Task<RefreshToken?> FindRefreshTokenAsync(int userId, string tokenHash, CancellationToken cancellationToken = default) =>
        Task.FromResult(Tokens.FirstOrDefault(t => t.UserId == userId && t.TokenHash == tokenHash));

    public Task<IReadOnlyList<RefreshToken>> ListRefreshTokensAsync(int userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RefreshToken>>(Tokens.Where(t => t.UserId == userId).ToList());

    public void AddRefreshToken(RefreshToken token) => Tokens.Add(token);
    public void RemoveRefreshToken(RefreshToken token) => Tokens.Remove(token);

    // Sessão do servidor (bloco B04)
    public List<UserSession> Sessions { get; } = [];
    public HashSet<int> UsersWithoutCompany { get; } = [];

    public void AddSession(UserSession session)
    {
        if (session.IsTransient) session.WithId(Sessions.Count == 0 ? 1 : Sessions.Max(s => s.Id) + 1);
        Sessions.Add(session);
    }

    public Task<UserSession?> FindSessionAsync(int sessionId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Sessions.FirstOrDefault(s => s.Id == sessionId));

    public void RemoveSession(UserSession session) => Sessions.Remove(session);

    public Task RemoveEndedSessionsAsync(int userId, CancellationToken cancellationToken = default)
    {
        Sessions.RemoveAll(s => s.UserId == userId && Tokens.All(t => t.SessionId != s.Id));
        return Task.CompletedTask;
    }

    public Task<bool> HasAvailableCompanyAsync(int userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(!UsersWithoutCompany.Contains(userId));

    public Task<string?> GetSystemConfigAsync(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(Configs.GetValueOrDefault(key));

    public List<Techub.BaseInstalada.Domain.Auditoria.AuditLog> AuditLogs { get; } = [];

    public Task<IReadOnlyList<User>> FindActiveUsersByLoginAsync(string login, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<User>>(Users.Where(u => u.DeletedAt == null && string.Equals(u.Login, login, StringComparison.OrdinalIgnoreCase))
            .OrderBy(u => u.Id).Take(2).ToList());

    public Task<IReadOnlyList<User>> FindActiveUsersByEmailAsync(string email, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<User>>(Users.Where(u => u.DeletedAt == null && string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase))
            .OrderBy(u => u.Id).Take(2).ToList());

    // Como o Node de 30/11: contas excluídas contam como ocupadas.
    public Task<bool> EmailTakenByOtherAsync(string email, int? exceptUserId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Users.Any(u => u.Id != exceptUserId && string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)));

    public Task<bool> LoginTakenByOtherAsync(string login, int? exceptUserId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Users.Any(u => u.Id != exceptUserId && string.Equals(u.Login, login, StringComparison.OrdinalIgnoreCase)));

    public void AddAuditLog(Techub.BaseInstalada.Domain.Auditoria.AuditLog log) => AuditLogs.Add(log);

    public void AddUser(User user)
    {
        if (user.IsTransient) user.WithId(Users.Count == 0 ? 100 : Users.Max(u => u.Id) + 1);
        Users.Add(user);
    }
}

/// <summary>Monta o <see cref="AuthService"/> com os dublês (bcrypt de mentira: "hash:&lt;texto&gt;").</summary>
internal static class AuthServices
{
    public static AuthService Create(FakeAuthRepository repository, FakeTokens tokens, FakeAuditTrail audit, FixedClock clock,
        FakeUnitOfWork? unitOfWork = null, AuthOptions? options = null)
    {
        var hasher = new FakeHasher();
        var uow = unitOfWork ?? new FakeUnitOfWork(() => { });
        return new AuthService(repository, tokens, hasher, new FakeDirectory(), new PasswordChangeService(repository, hasher, uow, audit),
            uow, audit, new Auditoria.DirectAuditLog(new FakeCurrentUser(null, null), new BusinessUnitContext(), new FakeRequestContext(), clock),
            clock, new AccessTokenLifetimeCache(),
            Options.Create(options ?? new AuthOptions { AccessTokenExpiresIn = "15m", RefreshTokenExpiresIn = "7d" }));
    }
}

public sealed class AuthServiceTests
{
    private readonly FakeAuthRepository _repository = new();
    private readonly FakeTokens _tokens = new();
    private readonly FakeAuditTrail _audit = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 11, 26, 10, 30, 0));
    private readonly AuthService _service;

    public AuthServiceTests()
    {
        _service = AuthServices.Create(_repository, _tokens, _audit, _clock);
    }

    private User AddUser(string login = "ana", string status = UserStatus.Ativo, string authType = UserAuthType.Local, int id = 5)
    {
        var user = new User { Name = "Ana", Email = $"{login}@techub.com.br", Login = login, Status = status, AuthType = authType, PasswordHash = "hash:Senha@123" }
            .WithId(id);
        _repository.Users.Add(user);
        return user;
    }

    [Theory]
    [InlineData(null, "x")]
    [InlineData("ana", null)]
    [InlineData("", "")]
    public async Task Login_e_senha_obrigatorios(string? login, string? password)
    {
        var outcome = await _service.LoginAsync(login, password, null, null, TestContext.Current.CancellationToken);

        Assert.Equal(ErrorType.Validation, outcome.Error!.Type);
        Assert.Equal("Login e senha são obrigatórios.", outcome.Error.Message);
        Assert.Equal("BAD_REQUEST", outcome.Error.Code);
    }

    [Fact]
    public async Task Usuario_inexistente_e_404_com_userNotFound()
    {
        var outcome = await _service.LoginAsync("ninguem", "x", null, null, TestContext.Current.CancellationToken);

        Assert.Equal(ErrorType.NotFound, outcome.Error!.Type);
        Assert.Equal(AuthService.UserNotRegisteredMessage, outcome.Error.Message);
        Assert.Equal(true, Assert.Single(outcome.Error.DetailsOrEmpty)["userNotFound"]);
        Assert.Equal(["ninguem@techub.local", "ninguem"], _repository.LastCandidates);
    }

    [Fact]
    public async Task Senha_errada_e_credenciais_invalidas_com_trilha()
    {
        AddUser();

        var outcome = await _service.LoginAsync("ana", "errada", "10.0.0.1", "ua", TestContext.Current.CancellationToken);

        Assert.Equal(ErrorType.Unauthorized, outcome.Error!.Type);
        Assert.Equal("Credenciais inválidas.", outcome.Error.Message);
        var audit = Assert.Single(_audit.Entries);
        Assert.Equal("falha_login", audit.Action);
        Assert.Equal("Senha incorreta.", Assert.IsType<Dictionary<string, object?>>(audit.OldValues)["reason"]);
    }

    [Fact]
    public async Task Usuario_nao_ativo_e_credenciais_invalidas()
    {
        AddUser(status: UserStatus.Bloqueado);

        var outcome = await _service.LoginAsync("ana", "Senha@123", null, null, TestContext.Current.CancellationToken);

        Assert.Equal("Credenciais inválidas.", outcome.Error!.Message);
        Assert.Equal("Status invalido: BLOQUEADO", Assert.IsType<Dictionary<string, object?>>(Assert.Single(_audit.Entries).OldValues)["reason"]);
    }

    [Fact]
    public async Task Login_local_emite_sessao_com_a_validade_da_configuracao()
    {
        AddUser();
        _repository.Configs[AuthService.JwtExpirationConfigKey] = "60";

        var outcome = await _service.LoginAsync("ana@techub.com.br", "Senha@123", "10.0.0.1", "ua", TestContext.Current.CancellationToken);

        var session = outcome.Session!;
        Assert.Equal("access:5:ana:60", session.AccessToken);
        Assert.Equal(3600, session.ExpiresIn);
        Assert.Equal("ana", session.User.Login);
        var stored = Assert.Single(_repository.Tokens);
        Assert.Equal(RefreshTokenHash.Compute(session.RefreshToken), stored.TokenHash);
        Assert.Equal(new DateTime(2026, 12, 3, 10, 30, 0), stored.ExpiresAt); // UTC → horário local (−03:00)
        Assert.Equal("login_sucesso", Assert.Single(_audit.Entries).Action);
    }

    [Fact]
    public async Task Usuario_AD_recebe_a_falha_do_diretorio()
    {
        AddUser(authType: UserAuthType.ActiveDirectory);

        var outcome = await _service.LoginAsync("ana", "x", null, null, TestContext.Current.CancellationToken);

        Assert.Equal("LDAP_CONNECTION_ERROR", outcome.DirectoryFailure!.Code);
        Assert.Equal(503, outcome.DirectoryFailure.HttpStatus);
        Assert.Equal("falha_login_ad", Assert.Single(_audit.Entries).Action);
    }

    [Fact]
    public async Task Refresh_rotaciona_o_token()
    {
        AddUser();
        var login = (await _service.LoginAsync("ana", "Senha@123", null, null, TestContext.Current.CancellationToken)).Session!;

        var result = await _service.RefreshAsync(login.RefreshToken, null, null, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.NotEqual(login.RefreshToken, result.Value.RefreshToken);
        Assert.Equal(RefreshTokenHash.Compute(result.Value.RefreshToken), Assert.Single(_repository.Tokens).TokenHash);
        Assert.Equal(900, result.Value.ExpiresIn);
    }

    [Theory]
    [InlineData("", "REFRESH_TOKEN_MISSING", 400, "Refresh token não informado.")]
    [InlineData("lixo", "REFRESH_TOKEN_INVALID", 401, "Refresh token inválido.")]
    public async Task Refresh_recusado(string token, string code, int status, string message)
    {
        var result = await _service.RefreshAsync(token, null, null, TestContext.Current.CancellationToken);

        Assert.Equal(status, result.Error!.Status);
        Assert.Equal(message, result.Error.Message);
        Assert.Equal("BAD_REQUEST", result.Error.Code);
        Assert.Equal(code, Assert.Single(result.Error.DetailsOrEmpty)["code"]);
    }

    [Fact]
    public async Task Refresh_ja_usado_e_revogado_e_expirado_no_banco_e_removido()
    {
        AddUser();
        var session = (await _service.LoginAsync("ana", "Senha@123", null, null, TestContext.Current.CancellationToken)).Session!;
        await _service.RefreshAsync(session.RefreshToken, null, null, TestContext.Current.CancellationToken);

        var reused = await _service.RefreshAsync(session.RefreshToken, null, null, TestContext.Current.CancellationToken);
        Assert.Equal("REFRESH_TOKEN_REVOKED", Assert.Single(reused.Error!.DetailsOrEmpty)["code"]);

        var current = Assert.Single(_repository.Tokens);
        current.ExpiresAt = _clock.Now.AddMinutes(-1);
        var token = _tokens.Refresh.Keys.Last();
        var expired = await _service.RefreshAsync(token, null, null, TestContext.Current.CancellationToken);
        Assert.Equal("REFRESH_TOKEN_EXPIRED", Assert.Single(expired.Error!.DetailsOrEmpty)["code"]);
        Assert.Empty(_repository.Tokens);
    }

    [Theory]
    [InlineData("felipe", new[] { "felipe@techub.local", "felipe" })]
    [InlineData("TECHUB\\felipe", new[] { "TECHUB\\felipe", "felipe", "felipe@techub.local" })]
    [InlineData("felipe@tecnoset.com.br", new[] { "felipe@tecnoset.com.br", "felipe" })]
    public void Candidatos_de_identidade_como_o_Node(string login, string[] expected) =>
        Assert.Equal(expected, AuthService.BuildIdentityCandidates(AuthService.NormalizeLoginInput(login)));
}

public sealed class NodeDurationsTests
{
    [Theory]
    [InlineData("15m", 15)]
    [InlineData("1h", 60)]
    [InlineData("2d", 2880)]
    [InlineData("900", 15)] // número puro = segundos
    [InlineData("30s", 1)]
    [InlineData("abc", null)]
    [InlineData("", null)]
    public void Minutos_do_token_de_acesso(string raw, int? expected) => Assert.Equal(expected, NodeDurations.ParseMinutes(raw));

    [Theory]
    [InlineData(5000d, 1440)]
    [InlineData(0d, 15)]
    [InlineData(30.7d, 30)]
    public void Minutos_normalizados(double value, int expected) => Assert.Equal(expected, NodeDurations.NormalizeAccessTokenMinutes(value));

    [Theory]
    [InlineData("7d", 604800L)]
    [InlineData("1.5h", 5400L)]
    [InlineData("2 days", 172800L)]
    [InlineData("120", 0L)] // jsonwebtoken: texto sem unidade = milissegundos
    [InlineData("nada", null)]
    public void ExpiresIn_do_jsonwebtoken(string raw, long? expected) => Assert.Equal(expected, NodeDurations.ParseJwtExpiresInSeconds(raw));
}
