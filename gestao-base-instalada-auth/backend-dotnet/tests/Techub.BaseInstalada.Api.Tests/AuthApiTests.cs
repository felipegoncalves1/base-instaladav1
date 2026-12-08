using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>Contrato de /api/auth/login, /refresh, /me e /active-business-unit comparado ao do Node.</summary>
public sealed class AuthApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _seed = null!;

    public async ValueTask InitializeAsync() => _seed = await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Login_local_devolve_a_sessao_no_envelope_do_Node()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("x-request-id", "req-teste-1");

        var response = await client.PostJsonAsync("/api/auth/login", new { login = "ana", password = NodeFixtures.Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("req-teste-1", response.Headers.GetValues("x-request-id").Single());
        Assert.Equal("req-teste-1", response.Headers.GetValues("x-correlation-id").Single());
        var json = await response.JsonAsync();
        var data = json.AssertSuccess("Login efetuado com sucesso.");
        Assert.Equal("req-teste-1", json.GetProperty("metadata").GetProperty("requestId").GetString());
        Assert.Equal(["accessToken", "refreshToken", "expiresIn", "user"], data.Keys());
        Assert.Equal(900, data.GetProperty("expiresIn").GetInt32());
        Assert.Equal(["id", "name", "email", "login", "auth_type"], data.GetProperty("user").Keys());
        Assert.Equal("local", data.GetProperty("user").GetProperty("auth_type").GetString());

        // Token no formato do jsonwebtoken: cabeçalho HS256/JWT e payload { userId, login, sid, iat, exp } — sid = a sessão do servidor (B04, CTX-02).
        var parts = data.GetProperty("accessToken").GetString()!.Split('.');
        Assert.Equal("""{"alg":"HS256","typ":"JWT"}""", Base64UrlDecode(parts[0]));
        var payload = JsonDocument.Parse(Base64UrlDecode(parts[1])).RootElement;
        Assert.Equal(["userId", "login", "sid", "iat", "exp"], payload.Keys());
        var sid = payload.GetProperty("sid").GetInt32();
        var sessao = await factory.WithDbAsync(db => db.UserSessions.SingleAsync(s => s.Id == sid, Ct));
        Assert.Equal(_seed.Ana, sessao.UserId);
        Assert.Null(sessao.BusinessUnitId); // a escolha da empresa vem depois do login (CTX-01)
        Assert.Equal(sid, await factory.WithDbAsync(db => db.RefreshTokens.Where(t => t.UserId == _seed.Ana).Select(t => t.SessionId).SingleAsync(Ct)));
        Assert.Equal(_seed.Ana, payload.GetProperty("userId").GetInt32());
        Assert.Equal(900, payload.GetProperty("exp").GetInt64() - payload.GetProperty("iat").GetInt64());

        var audit = await factory.WithDbAsync(db => db.AuditLogs.Select(a => a.Action).ToListAsync(Ct));
        Assert.Contains("login_sucesso", audit);
    }

    [Theory]
    [InlineData("""{"login":"ana","password":"errada"}""", 401, "Credenciais inválidas.")]
    [InlineData("""{"login":"bloqueado","password":"Senha@Forte123"}""", 401, "Credenciais inválidas.")]
    [InlineData("""{"login":"ana"}""", 400, "Login e senha são obrigatórios.")]
    [InlineData("", 400, "Login e senha são obrigatórios.")]
    public async Task Login_recusado_com_o_mesmo_status_e_mensagem(string body, int status, string message)
    {
        var response = await factory.CreateClient().PostAsync("/api/auth/login", Http.Body(body), Ct);

        Assert.Equal(status, (int)response.StatusCode);
        var error = (await response.JsonAsync()).AssertError("BAD_REQUEST", message);
        Assert.Empty(error.GetProperty("details").EnumerateArray());
    }

    [Fact]
    public async Task Login_de_usuario_inexistente_e_404_com_userNotFound()
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/auth/login", new { login = "ninguem", password = "x" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = (await response.JsonAsync()).AssertError("BAD_REQUEST",
            "Usuário não cadastrado. Corrija o login informado ou solicite criação de usuário em Solicitar Cadastro.");
        Assert.True(error.GetProperty("details")[0].GetProperty("userNotFound").GetBoolean());
    }

    [Fact]
    public async Task Senha_provisoria_e_409_sem_tokens_com_a_politica()
    {
        await factory.WithDbAsync(async db =>
        {
            db.UserBusinessUnits.Add(new UserBusinessUnit { UserId = _seed.Provisoria, BusinessUnitId = _seed.Bu1, RoleId = 2 });
            return await db.SaveChangesAsync(Ct);
        });
        var response = await factory.CreateClient().PostJsonAsync("/api/auth/login", new { login = "provisoria", password = NodeFixtures.Password });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = (await response.JsonAsync()).AssertError("PASSWORD_CHANGE_REQUIRED", "Antes de entrar, defina uma nova senha. A senha atual é provisória.");
        var detail = error.GetProperty("details")[0];
        Assert.Equal(["code", "passwordPolicy"], detail.Keys());
        Assert.Equal(["strong", "minLength", "maxLength"], detail.GetProperty("passwordPolicy").Keys());
    }

    [Fact]
    public async Task AJ_USR_02_login_sem_empresa_disponivel_e_recusado_com_a_mensagem_generica_e_o_administrador_global_entra()
    {
        // Usuário Ativo, senha correta, vínculo só com uma empresa Bloqueada.
        var bloqueada = await factory.WithDbAsync(async db =>
        {
            var bu = new BusinessUnit { Name = "Empresa Bloqueada", Code = "BLQ", Status = EmpresaStatus.Bloqueada };
            db.BusinessUnits.Add(bu);
            await db.SaveChangesAsync(Ct);
            db.UserBusinessUnits.RemoveRange(db.UserBusinessUnits.Where(u => u.UserId == _seed.Ana));
            db.UserBusinessUnits.Add(new UserBusinessUnit { UserId = _seed.Ana, BusinessUnitId = bu.Id, RoleId = 2 });
            await db.SaveChangesAsync(Ct);
            return bu.Id;
        });

        var recusado = await factory.CreateClient().PostJsonAsync("/api/auth/login", new { login = "ana", password = NodeFixtures.Password });
        Assert.Equal(HttpStatusCode.Forbidden, recusado.StatusCode);
        (await recusado.JsonAsync()).AssertError("LOGIN_NOT_ALLOWED", "Não foi possível concluir a autenticação. Entre em contato com o administrador.");
        var falha = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == "falha_login" && a.ActorUserId == _seed.Ana).SingleAsync(Ct));
        Assert.Contains("sem empresa disponível", falha.OldValues);
        Assert.Equal(0, await factory.WithDbAsync(db => db.RefreshTokens.CountAsync(t => t.UserId == _seed.Ana, Ct)));
        Assert.True(bloqueada > 0);

        // Administrador global sem vínculo: o login é aceito.
        await factory.WithDbAsync(async db =>
        {
            db.UserBusinessUnits.RemoveRange(db.UserBusinessUnits.Where(u => u.UserId == _seed.Ana));
            return await db.SaveChangesAsync(Ct);
        });
        await factory.GrantGlobalAdminAsync(_seed.Ana);
        var aceito = await factory.CreateClient().PostJsonAsync("/api/auth/login", new { login = "ana", password = NodeFixtures.Password });
        Assert.Equal(HttpStatusCode.OK, aceito.StatusCode);
    }

    [Fact]
    public async Task Token_sem_sessao_do_servidor_e_recusado_e_o_expirado_tambem()
    {
        // CTX-02: o contexto vem só da sessão do servidor — o token sem sessão (emitido pelo Node ou antes do B04) é sessão inválida; a tela
        // renova a sessão (o refresh token antigo ganha uma sessão nova).
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", NodeFixtures.AccessToken);
        var me = await client.GetAsync("/api/auth/me", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        (await me.JsonAsync()).AssertError("INVALID_SESSION", "Sessão inválida ou token expirado.");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", NodeFixtures.ExpiredAccessToken);
        var expired = await client.GetAsync("/api/auth/me", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        (await expired.JsonAsync()).AssertError("INVALID_SESSION", "Sessão inválida ou token expirado.");
    }

    [Fact]
    public async Task Rota_protegida_sem_token_e_com_usuario_inativo()
    {
        var anonymous = await factory.CreateClient().GetAsync("/api/auth/me", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        (await anonymous.JsonAsync()).AssertError("ACCESS_TOKEN_MISSING", "Token de acesso não fornecido.");

        var inactive = await factory.ClientFor(_seed.Bloqueado, "bloqueado").GetAsync("/api/auth/me", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, inactive.StatusCode);
        (await inactive.JsonAsync()).AssertError("USER_INACTIVE", "Acesso negado. Usuário com status: BLOQUEADO");
    }

    [Fact]
    public async Task Refresh_token_gravado_pelo_Node_renova_e_rotaciona()
    {
        await factory.WithDbAsync(async db =>
        {
            db.RefreshTokens.Add(new RefreshToken { UserId = 42, TokenHash = NodeFixtures.RefreshTokenHash, ExpiresAt = new DateTime(2036, 1, 1), CreatedAt = new DateTime(2026, 11, 1) });
            return await db.SaveChangesAsync(Ct);
        });

        var response = await factory.CreateClient().PostJsonAsync("/api/auth/refresh", new { refresh_token = NodeFixtures.RefreshToken });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.JsonAsync()).AssertSuccess("Sessão renovada com sucesso.");
        Assert.Equal(["accessToken", "refreshToken", "expiresIn"], data.Keys());
        var stored = await factory.WithDbAsync(db => db.RefreshTokens.Where(t => t.UserId == 42).Select(t => t.TokenHash).ToListAsync(Ct));
        var hash = Assert.Single(stored);
        Assert.NotEqual(NodeFixtures.RefreshTokenHash, hash);
        Assert.Matches("^sha256:[0-9a-f]{64}$", hash); // o mesmo formato que o Node grava e confere
        // B04: o refresh token anterior, sem sessão do servidor, ganha uma sessão nova (sem contexto) — o token de acesso novo a leva.
        var novaSessao = await factory.WithDbAsync(db => db.RefreshTokens.Where(t => t.UserId == 42).Select(t => t.SessionId).SingleAsync(Ct));
        Assert.NotNull(novaSessao);
        var renovado = factory.CreateClient();
        renovado.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", data.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await renovado.GetAsync("/api/auth/me", Ct)).StatusCode);

        var reused = await factory.CreateClient().PostJsonAsync("/api/v1/auth/refresh", new { refreshToken = NodeFixtures.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);
        var error = (await reused.JsonAsync()).AssertError("BAD_REQUEST", "Refresh token revogado ou já utilizado.");
        Assert.Equal("REFRESH_TOKEN_REVOKED", error.GetProperty("details")[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task Refresh_sem_token_400()
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/auth/refresh", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = (await response.JsonAsync()).AssertError("BAD_REQUEST", "Refresh token não informado.");
        Assert.Equal("REFRESH_TOKEN_MISSING", error.GetProperty("details")[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task Me_com_uma_BU_seleciona_automaticamente_no_formato_do_Node()
    {
        var response = await factory.ClientFor(_seed.Ana, "ana").GetAsync("/api/auth/me", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.JsonAsync()).AssertSuccess("Perfil carregado com sucesso.");
        Assert.Equal(
        [
            "id", "name", "email", "login", "auth_type", "status", "department", "position", "created_at", "updated_at",
            "businessUnits", "activeBusinessUnit", "activeBusinessUnitId", "role", "permissions", "projects", "accessMode",
            "allowedProjectIds", "requiresBusinessUnitSelection", "selectionMode", "preferences", "photo", "isLocalAccount",
            "mustChangePassword", "isGlobalAdmin", "sessionInactivityMinutes", "passwordPolicy", "activeProject", "somenteConsulta", "contextNotice",
        ], data.Keys());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("activeProject").ValueKind); // "Todos os Projetos"
        Assert.False(data.GetProperty("somenteConsulta").GetBoolean());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("contextNotice").ValueKind);
        Assert.Equal(["strong", "minLength", "maxLength"], data.GetProperty("passwordPolicy").Keys());
        Assert.True(data.GetProperty("passwordPolicy").GetProperty("strong").GetBoolean());
        Assert.Equal("automatic", data.GetProperty("selectionMode").GetString());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("position").ValueKind); // "" vira null
        Assert.Equal(["business_unit_id", "business_unit_name", "business_unit_code", "role_id", "role_name"],
            data.GetProperty("activeBusinessUnit").Keys());
        Assert.Equal("GLOBAL_BU", data.GetProperty("accessMode").GetString());
        Assert.Equal(45, data.GetProperty("sessionInactivityMinutes").GetInt32());
        Assert.Equal(["menuLayout", "theme", "menuColor"], data.GetProperty("preferences").Keys());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("photo").ValueKind);
        data.GetProperty("created_at").AssertIsoUtc();
        var permissions = data.GetProperty("permissions").EnumerateArray().ToList();
        Assert.Equal(["module_name", "description", "can_create", "can_read", "can_update", "can_delete"], permissions[0].Keys());
        Assert.Equal(["clientes", "projetos"], permissions.Select(p => p.GetProperty("module_name").GetString()));
        Assert.True(permissions[0].GetProperty("can_read").GetBoolean());
        Assert.False(permissions[0].GetProperty("can_create").GetBoolean());
        Assert.Equal(JsonValueKind.Null, permissions[1].GetProperty("description").ValueKind); // "" vira null

        // CTX-05: a escolha automática é um registro "contexto_alterado" (substitui business_unit_ativa_definida_automaticamente).
        var escolha = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == "contexto_alterado").SingleAsync(Ct));
        Assert.Contains("\"origem\":\"automatica\"", escolha.NewValues);
        Assert.Contains("\"codigo\":\"BU1\"", escolha.NewValues);
        Assert.Contains("\"projeto\":\"Todos os Projetos\"", escolha.NewValues);
    }

    [Fact]
    public async Task Me_com_varias_empresas_pede_a_escolha_e_ignora_o_cabecalho()
    {
        var semContexto = (await (await factory.ClientFor(_seed.Admin, "admin").GetAsync("/api/auth/me", Ct)).JsonAsync()).GetProperty("data");
        Assert.True(semContexto.GetProperty("requiresBusinessUnitSelection").GetBoolean());
        Assert.Equal(JsonValueKind.Null, semContexto.GetProperty("selectionMode").ValueKind);
        Assert.Equal(2, semContexto.GetProperty("businessUnits").GetArrayLength());

        // CTX-02: o cabeçalho x-business-unit-id não é mais lido — a empresa vem da sessão.
        var comCabecalho = factory.ClientFor(_seed.Admin, "admin");
        comCabecalho.DefaultRequestHeaders.Add("x-business-unit-id", _seed.Bu2.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var data = (await (await comCabecalho.GetAsync("/api/auth/me", Ct)).JsonAsync()).GetProperty("data");
        Assert.True(data.GetProperty("requiresBusinessUnitSelection").GetBoolean());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("activeBusinessUnitId").ValueKind);

        var naSessao = (await (await factory.ClientFor(_seed.Admin, "admin", _seed.Bu2).GetAsync("/api/auth/me", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal("manual", naSessao.GetProperty("selectionMode").GetString());
        Assert.Equal(_seed.Bu2, naSessao.GetProperty("activeBusinessUnitId").GetInt32());
    }

    [Fact]
    public async Task Escolha_da_empresa_ativa_conferida_pelo_servidor()
    {
        var client = factory.ClientFor(_seed.Admin, "admin");

        var missing = await client.PostJsonAsync("/api/auth/active-business-unit", new { });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        (await missing.JsonAsync()).AssertError("VALIDATION_ERROR", "Empresa é obrigatória.");

        var excluded = await client.PostJsonAsync("/api/auth/active-business-unit", new { businessUnitId = _seed.BuExcluida });
        Assert.Equal(HttpStatusCode.Forbidden, excluded.StatusCode);
        var error = (await excluded.JsonAsync()).AssertError("CONTEXT_NOT_AVAILABLE", "A empresa selecionada não está disponível para você.");
        Assert.Equal("EMPRESA_INDISPONIVEL", error.GetProperty("details")[0].GetProperty("code").GetString());
        Assert.Equal("business_unit_id", error.GetProperty("details")[0].GetProperty("field").GetString());

        var notLinked = await factory.ClientFor(_seed.Ana, "ana").PostJsonAsync("/api/v1/auth/active-business-unit", new { business_unit_id = _seed.Bu2.ToString() });
        Assert.Equal(HttpStatusCode.Forbidden, notLinked.StatusCode);
        (await notLinked.JsonAsync()).AssertError("CONTEXT_NOT_AVAILABLE", "A empresa selecionada não está disponível para você.");

        var ok = await client.PostJsonAsync("/api/auth/active-business-unit", new { businessUnitId = _seed.Bu2 });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var data = (await ok.JsonAsync()).AssertSuccess("Empresa ativa definida com sucesso.");
        Assert.Equal(_seed.Bu2, data.GetProperty("activeBusinessUnitId").GetInt32());
        Assert.False(data.TryGetProperty("sessionInactivityMinutes", out _)); // só no /me
        Assert.False(data.TryGetProperty("passwordPolicy", out _));
        var negadas = await factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "contexto_selecao_negada", Ct));
        Assert.Equal(2, negadas);
    }

    [Fact]
    public async Task Health_e_rota_inexistente()
    {
        var client = factory.CreateClient();
        var health = (await (await client.GetAsync("/api/health", Ct)).JsonAsync()).AssertSuccess("Health check");
        Assert.Equal("ok", health.GetProperty("status").GetString());
        Assert.Equal("test", health.GetProperty("environment").GetString());

        var missing = await client.GetAsync("/api/nao-existe", Ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        (await missing.JsonAsync()).AssertError("ROUTE_NOT_FOUND", "Rota não encontrada.");

        var wrongMethod = await client.GetAsync("/api/auth/login", Ct); // só POST: no Express também é 404
        Assert.Equal(HttpStatusCode.NotFound, wrongMethod.StatusCode);
    }

    [Fact]
    public async Task Corpo_invalido_e_content_type_errado()
    {
        var client = factory.CreateClient();
        var invalid = await client.PostAsync("/api/auth/login", Http.Body("{ login: "), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        (await invalid.JsonAsync()).AssertError("INVALID_JSON", "Payload JSON inválido.");

        var text = await client.PostAsync("/api/auth/login", new StringContent("login=ana", Encoding.UTF8, "text/plain"), Ct);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, text.StatusCode);
        (await text.JsonAsync()).AssertError("UNSUPPORTED_MEDIA_TYPE", "Content-Type inválido. Utilize application/json nesta operação.");
    }

    private static string Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - padded.Length % 4) % 4);
        return Encoding.UTF8.GetString(Convert.FromBase64String(padded));
    }
}
