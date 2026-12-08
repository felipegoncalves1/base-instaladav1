using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// /api/auth/logout, PUT /api/auth/me/password e POST /api/auth/login/change-password comparados ao Node, e o hash
/// SHA-256 do refresh token (registro antigo em bcrypt não casa).
/// </summary>
public sealed class AuthSessionApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string NovaSenha = "Nova@Senha2026";

    private SeedData _seed = null!;

    public async ValueTask InitializeAsync() => _seed = await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<JsonElement> LoginAsync(string login, string password = NodeFixtures.Password)
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/auth/login", new { login, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.JsonAsync()).GetProperty("data");
    }

    private Task<List<string>> ActionsAsync() => factory.WithDbAsync(db => db.AuditLogs.OrderBy(a => a.Id).Select(a => a.Action).ToListAsync(Ct));

    [Fact]
    public async Task Logout_revoga_o_refresh_token()
    {
        var session = await LoginAsync("ana");
        var refreshToken = session.GetProperty("refreshToken").GetString()!;

        var response = await factory.CreateClient().PostJsonAsync("/api/auth/logout", new { refreshToken });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.JsonAsync();
        Assert.Equal(JsonValueKind.Null, json.AssertSuccess("Sessão encerrada com sucesso.").ValueKind);
        Assert.Equal(0, await factory.WithDbAsync(db => db.RefreshTokens.CountAsync(t => t.UserId == _seed.Ana, Ct)));
        Assert.Contains("logout", await ActionsAsync());

        var refresh = await factory.CreateClient().PostJsonAsync("/api/auth/refresh", new { refreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);

        var again = await factory.CreateClient().PostJsonAsync("/api/auth/logout", new { refresh_token = refreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, again.StatusCode);
        var error = (await again.JsonAsync()).AssertError("BAD_REQUEST", "Refresh token inválido ou já revogado.");
        Assert.Equal("LOGOUT_TOKEN_NOT_FOUND", error.GetProperty("details")[0].GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("{}", 400, "Refresh token não informado.", "LOGOUT_TOKEN_MISSING")]
    [InlineData("""{"refreshToken":"nao-e-jwt"}""", 401, "Refresh token inválido.", "LOGOUT_TOKEN_INVALID")]
    public async Task Logout_recusado(string body, int status, string message, string code)
    {
        var response = await factory.CreateClient().PostAsync("/api/auth/logout", Http.Body(body), Ct);

        Assert.Equal(status, (int)response.StatusCode);
        var error = (await response.JsonAsync()).AssertError("BAD_REQUEST", message);
        Assert.Equal([code], error.GetProperty("details").EnumerateArray().Select(d => d.GetProperty("code").GetString()));
        Assert.Contains("logout_token_invalido", await ActionsAsync());
    }

    [Fact]
    public async Task Refresh_token_antigo_em_bcrypt_nao_casa_e_pede_novo_login()
    {
        await factory.WithDbAsync(async db =>
        {
            db.RefreshTokens.Add(new RefreshToken
            {
                UserId = 42, TokenHash = NodeFixtures.LegacyBcryptRefreshTokenHash, ExpiresAt = new DateTime(2036, 1, 1), CreatedAt = new DateTime(2026, 11, 1),
            });
            return await db.SaveChangesAsync(Ct);
        });

        var response = await factory.CreateClient().PostJsonAsync("/api/auth/refresh", new { refreshToken = NodeFixtures.RefreshToken });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var error = (await response.JsonAsync()).AssertError("BAD_REQUEST", "Refresh token revogado ou já utilizado.");
        Assert.Equal("REFRESH_TOKEN_REVOKED", error.GetProperty("details")[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task Troca_voluntaria_encerra_as_outras_sessoes_e_devolve_par_novo()
    {
        var first = await LoginAsync("ana");
        var second = await LoginAsync("ana");
        // A troca é feita na primeira sessão (B04: o token de acesso leva a sessão do servidor); as duas sessões do login são encerradas.
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", first.GetProperty("accessToken").GetString());

        var response = await client.PutAsync("/api/auth/me/password",
            Http.Body($$"""{"currentPassword":"{{NodeFixtures.Password}}","newPassword":"{{NovaSenha}}"}"""), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.JsonAsync()).AssertSuccess("Senha alterada com sucesso.");
        Assert.Equal(["accessToken", "refreshToken", "expiresIn"], data.Keys());
        foreach (var old in new[] { first, second })
        {
            var refresh = await factory.CreateClient().PostJsonAsync("/api/auth/refresh", new { refreshToken = old.GetProperty("refreshToken").GetString() });
            Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        }
        var renewed = await factory.CreateClient().PostJsonAsync("/api/auth/refresh", new { refreshToken = data.GetProperty("refreshToken").GetString() });
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);

        var oldPassword = await factory.CreateClient().PostJsonAsync("/api/auth/login", new { login = "ana", password = NodeFixtures.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
        await LoginAsync("ana", NovaSenha);

        var user = await factory.WithDbAsync(db => db.Users.SingleAsync(u => u.Id == _seed.Ana, Ct));
        Assert.StartsWith("$2b$12$", user.PasswordHash); // bcrypt 12, conferível pelo Node
        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "troca_senha", Ct));
        Assert.Equal("""{"origem":"voluntaria","troca_obrigatoria":false,"sessoes_encerradas":2}""", audit.NewValues);
    }

    [Fact]
    public async Task Troca_voluntaria_com_erros_por_campo_sempre_400()
    {
        var client = factory.ClientFor(_seed.Ana, "ana");

        var wrong = await client.PutAsync("/api/auth/me/password", Http.Body($$"""{"currentPassword":"errada","newPassword":"{{NovaSenha}}"}"""), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode); // nunca 401: não derruba a sessão no navegador
        var error = (await wrong.JsonAsync()).AssertError("CURRENT_PASSWORD_INVALID", "A senha atual está incorreta.");
        var detail = error.GetProperty("details")[0];
        Assert.Equal(["field", "message"], detail.Keys());
        Assert.Equal("currentPassword", detail.GetProperty("field").GetString());

        var weak = await client.PutAsync("/api/auth/me/password",
            Http.Body($$"""{"currentPassword":"{{NodeFixtures.Password}}","newPassword":"fraca"}"""), Ct);
        (await weak.JsonAsync()).AssertError("PASSWORD_POLICY",
            "A nova senha precisa ter pelo menos 8 caracteres, uma letra maiúscula, um número e um caractere especial (ex.: ! @ # $ %).");

        var numeric = await client.PutAsync("/api/auth/me/password", Http.Body("""{"currentPassword":12345678,"newPassword":"x"}"""), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, numeric.StatusCode); // número não é texto: "Informe a senha atual."
        (await numeric.JsonAsync()).AssertError("VALIDATION_ERROR", "Informe a senha atual.");

        var anonymous = await factory.CreateClient().PutAsync("/api/auth/me/password", Http.Body("{}"), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task Troca_obrigatoria_do_primeiro_acesso_abre_a_sessao()
    {
        await LinkProvisoriaAsync(); // AJ-USR-02: só entra quem tem empresa disponível
        var response = await factory.CreateClient().PostJsonAsync("/api/auth/login/change-password",
            new { login = "provisoria", currentPassword = NodeFixtures.Password, newPassword = NovaSenha });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.JsonAsync()).AssertSuccess("Nova senha definida. Login efetuado com sucesso.");
        Assert.Equal(["accessToken", "refreshToken", "expiresIn", "user"], data.Keys());
        Assert.Equal(["id", "name", "email", "login", "auth_type"], data.GetProperty("user").Keys());
        var user = await factory.WithDbAsync(db => db.Users.SingleAsync(u => u.Id == _seed.Provisoria, Ct));
        Assert.False(user.MustChangePassword);
        Assert.Equal(["troca_senha", "login_sucesso"], (await ActionsAsync()).TakeLast(2));

        var me = await factory.ClientFor(_seed.Provisoria, "provisoria").GetAsync("/api/auth/me", Ct);
        Assert.False((await me.JsonAsync()).GetProperty("data").GetProperty("mustChangePassword").GetBoolean());
    }

    [Fact]
    public async Task Troca_obrigatoria_sem_empresa_disponivel_nao_abre_a_sessao_nem_grava_a_senha()
    {
        // AJ-USR-02: a conta provisória sem vínculo com empresa Ativa recebe a mensagem genérica e nada é gravado.
        var response = await factory.CreateClient().PostJsonAsync("/api/auth/login/change-password",
            new { login = "provisoria", currentPassword = NodeFixtures.Password, newPassword = NovaSenha });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        (await response.JsonAsync()).AssertError("LOGIN_NOT_ALLOWED", "Não foi possível concluir a autenticação. Entre em contato com o administrador.");
        Assert.True((await factory.WithDbAsync(db => db.Users.SingleAsync(u => u.Id == _seed.Provisoria, Ct))).MustChangePassword);
        Assert.Equal(0, await factory.WithDbAsync(db => db.RefreshTokens.CountAsync(t => t.UserId == _seed.Provisoria, Ct)));
    }

    private Task LinkProvisoriaAsync() => factory.WithDbAsync(async db =>
    {
        db.UserBusinessUnits.Add(new Domain.Acesso.UserBusinessUnit { UserId = _seed.Provisoria, BusinessUnitId = _seed.Bu1, RoleId = 2 });
        db.UserProjectAccesses.Add(new Domain.Acesso.UserProjectAccess { UserId = _seed.Provisoria, BusinessUnitId = _seed.Bu1, AccessType = "GLOBAL_BU" });
        return await db.SaveChangesAsync(Ct);
    });

    [Fact]
    public async Task Troca_obrigatoria_recusada_como_o_Node()
    {
        var client = factory.CreateClient();

        var noLogin = await client.PostJsonAsync("/api/auth/login/change-password", new { currentPassword = "x", newPassword = "y" });
        Assert.Equal(HttpStatusCode.BadRequest, noLogin.StatusCode);
        var error = (await noLogin.JsonAsync()).AssertError("VALIDATION_ERROR", "Informe o login.");
        Assert.Equal("login", error.GetProperty("details")[0].GetProperty("field").GetString());

        var unknown = await client.PostJsonAsync("/api/auth/login/change-password", new { login = "ninguem", currentPassword = "x", newPassword = "y" });
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        (await unknown.JsonAsync()).AssertError("INVALID_CREDENTIALS", "Credenciais inválidas.");

        var blocked = await client.PostJsonAsync("/api/auth/login/change-password", new { login = "bloqueado", currentPassword = "x", newPassword = "y" });
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        (await blocked.JsonAsync()).AssertError("USER_INACTIVE", "Acesso negado. Usuário com status: BLOQUEADO");

        var notRequired = await client.PostJsonAsync("/api/auth/login/change-password",
            new { login = "ana", currentPassword = NodeFixtures.Password, newPassword = NovaSenha });
        Assert.Equal(HttpStatusCode.Conflict, notRequired.StatusCode);
        (await notRequired.JsonAsync()).AssertError("PASSWORD_CHANGE_NOT_REQUIRED", "Esta conta não precisa trocar a senha agora. Entre com a sua senha.");

        var wrongProvisional = await client.PostJsonAsync("/api/auth/login/change-password",
            new { login = "provisoria", currentPassword = "errada", newPassword = NovaSenha });
        Assert.Equal(HttpStatusCode.BadRequest, wrongProvisional.StatusCode);
        (await wrongProvisional.JsonAsync()).AssertError("CURRENT_PASSWORD_INVALID", "A senha atual está incorreta.");
        Assert.Contains("troca_senha_falha", await ActionsAsync());
    }
}
