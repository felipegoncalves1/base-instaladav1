using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Aprovacoes;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Application.Diretorio;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Configuracoes;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Rotas públicas de conta (etapa 8b), comparadas ao AuthController do Node: cadastro, recuperação e redefinição de senha e check-ad. E-mail e
/// AD pelos dublês do <see cref="ApiFactory"/> (nenhum envio nem conexão de verdade).
/// </summary>
public sealed class ContaPublicaApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;

    public async ValueTask InitializeAsync() => _s = await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(string url, string json)
    {
        var response = await factory.CreateClient().PostAsync(url, Http.Body(json), Ct);
        return (response.StatusCode, await response.JsonAsync());
    }

    private Task SetConfigAsync(params (string Key, string Value)[] values) => factory.WithDbAsync(async db =>
    {
        foreach (var (key, value) in values) db.SystemConfigs.Add(new SystemConfig { ConfigKey = key, ConfigValue = value });
        return await db.SaveChangesAsync(Ct);
    });

    private const string Novo = """{"name":"Maria Nova","email":"maria.nova@empresa.com.br","login":"maria.nova","auth_type":"local","password":"Senha123","position":"Analista","department":null}""";

    // ── Cadastro ───────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Cadastro_grava_usuario_pendente_solicitacao_e_token_e_avisa_os_aprovadores()
    {
        await SetConfigAsync(("APPROVAL_EMAIL", "aprovador@techub.com.br"));
        var (status, body) = await PostAsync("/api/auth/register", Novo);
        Assert.Equal(HttpStatusCode.Created, status);
        var data = body.AssertSuccess("Cadastro solicitado com sucesso.");
        // Sem EXPOSE_APPROVAL_TOKEN, o token de aprovação NÃO volta para quem se cadastrou (ADR-023: no Node ele vinha sempre e permitia
        // ao próprio solicitante se aprovar pela rota pública com o perfil que quisesse).
        Assert.Equal(["userId", "message"], data.Keys());
        Assert.Equal("Cadastro efetuado! Um link de ativação foi encaminhado para aprovação dos administradores.", data.GetProperty("message").GetString());
        var userId = data.GetProperty("userId").GetInt32();

        var (user, request, token) = await factory.WithDbAsync(async db =>
        {
            var u = await db.Users.SingleAsync(x => x.Id == userId, Ct);
            var r = await db.ApprovalRequests.SingleAsync(x => x.UserId == userId, Ct);
            var t = await db.ApprovalTokens.SingleAsync(x => x.RequestId == r.Id, Ct);
            return (u, r, t);
        });
        Assert.Equal(("Maria Nova", "maria.nova", "local", UserStatus.Pendente, "Analista", (string?)null, false),
            (user.Name, user.Login, user.AuthType, user.Status, user.Position, user.Department, user.MustChangePassword));
        Assert.True(factory.Services.GetRequiredService<IPasswordHasher>().Verify("Senha123", user.PasswordHash));
        Assert.StartsWith("$2", user.PasswordHash);
        Assert.Equal("PENDENTE", request.Status);
        Assert.NotNull(request.RequestedAt);
        // Item 1 (Node de 30/11): o banco guarda só o SHA-256 (hex de 64); o texto (crypto.randomUUID()) vai no link do e-mail.
        Assert.Matches("^[0-9a-f]{64}$", token.Token);
        Assert.Equal(TimeSpan.FromHours(48), token.ExpiresAt - request.RequestedAt!.Value);
        Assert.Null(token.UsedAt);

        // E-mail aos aprovadores: link autenticado pelo requestId e o de rejeição pelo token, com o FRONTEND_URL sem a barra final.
        var (connection, message) = Assert.Single(factory.Email.Sent);
        Assert.Equal(("aprovador@techub.com.br", "[Base Instalada] Aprovar cadastro: Maria Nova"), (message.To, message.Subject));
        Assert.Contains($"href=\"https://bi.techub.test/aprovacoes/usuarios?requestId={request.Id}\"", message.Html);
        var rawToken = Uri.UnescapeDataString(Regex.Match(message.Html, "href=\"https://bi\\.techub\\.test/approve/([^\"?]+)\\?action=reject\"").Groups[1].Value);
        Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$", rawToken);
        Assert.Equal(OneTimeTokens.Hash(rawToken), token.Token);
        Assert.Contains("Este link expirará em 48 horas.", message.Html);
        Assert.StartsWith("\n<!DOCTYPE html>", message.Html);
        Assert.DoesNotContain("<", message.Text);
        Assert.True(connection.RejectUnauthorized); // ADR-023: o certificado do SMTP é validado (o Node nunca valida)
        Assert.Equal(("smtp.techub.test", (int?)587), (connection.Host, connection.Port)); // sem SMTP no banco: a reserva do ambiente

        // Item 13 (Node de 30/11): usuário, solicitação + token e a trilha criacao_usuario numa transação; o e-mail aos aprovadores (e a trilha dele)
        // só depois do commit.
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.OrderBy(a => a.Id).ToListAsync(Ct));
        Assert.Equal(["criacao_usuario", "email_aprovacao_enviado"], trilha.Select(a => a.Action));
        Assert.Equal((userId, (int?)null, userId), (trilha[1].ActorUserId!.Value, trilha[1].TargetUserId, trilha[1].RecordId!.Value));
        var criacao = trilha[0];
        Assert.Equal(((int?)null, userId, userId, "users", "SUCCESS", (int?)null),
            (criacao.ActorUserId, criacao.TargetUserId!.Value, criacao.RecordId!.Value, criacao.Entity, criacao.Result, criacao.BusinessUnitId));
        Assert.Equal("""{"endpoint":"/api/auth/register","method":"POST"}""", criacao.OldValues);
        Assert.Equal(["name", "email", "login", "auth_type", "status", "position", "department"],
            JsonDocument.Parse(criacao.NewValues!).RootElement.Keys()); // department: null (enviado), sem senha
        Assert.DoesNotContain("Senha123", criacao.NewValues);
        var log = await factory.WithDbAsync(db => db.EmailLogs.SingleAsync(Ct));
        Assert.Equal(("approval_request", "SUCCESS", "aprovador@techub.com.br"), (log.TemplateName, log.SentStatus, log.Recipient));
    }

    [Fact]
    public async Task Cadastro_com_EXPOSE_APPROVAL_TOKEN_devolve_o_token_e_o_aviso_registra_falhas_sem_derrubar()
    {
        factory.Account.ExposeApprovalToken = true;
        var (status, body) = await PostAsync("/api/auth/register", Novo);
        Assert.Equal(HttpStatusCode.Created, status);
        var data = body.AssertSuccess("Cadastro solicitado com sucesso.");
        Assert.Equal(["userId", "approvalToken", "message"], data.Keys());
        var token = await factory.WithDbAsync(db => db.ApprovalTokens.SingleAsync(Ct));
        Assert.Equal(token.Token, OneTimeTokens.Hash(data.GetProperty("approvalToken").GetString()!)); // o texto volta; o banco tem o hash

        // Sem APPROVAL_EMAIL: nada enviado, trilha email_aprovacao_nao_enviado (autor = o novo usuário).
        Assert.Empty(factory.Email.Sent);
        var naoEnviado = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "email_aprovacao_nao_enviado", Ct));
        Assert.Equal(("ERROR", """{"reason":"APPROVAL_EMAIL não configurado. Configure em Configurações → Segurança."}"""),
            (naoEnviado.Result, naoEnviado.OldValues));

        // Envio recusado: email_aprovacao_falhou com o motivo; o cadastro responde 201 do mesmo jeito.
        await SetConfigAsync(("APPROVAL_EMAIL", "aprovador@techub.com.br"));
        factory.Email.FailWith = "535 Authentication failed";
        var (outro, _) = await PostAsync("/api/auth/register",
            """{"name":"João AD","email":"joao@empresa.com.br","login":"joao.ad","auth_type":"ad","password":"ignorada"}""");
        Assert.Equal(HttpStatusCode.Created, outro);
        var falhou = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "email_aprovacao_falhou", Ct));
        Assert.Equal("""{"reason":"535 Authentication failed"}""", falhou.OldValues);
        var ad = await factory.WithDbAsync(db => db.Users.SingleAsync(u => u.Login == "joao.ad", Ct));
        Assert.Equal(("ad", (string?)null), (ad.AuthType, ad.PasswordHash)); // conta AD: a senha do corpo é ignorada
        Assert.Equal("FAILED", (await factory.WithDbAsync(db => db.EmailLogs.SingleAsync(Ct))).SentStatus);
    }

    [Fact]
    public async Task Cadastro_valida_como_o_Node()
    {
        foreach (var json in new[] { "{}", """{"name":"A","email":"a@x.com","login":"a"}""", """{"name":"","email":"a@x.com","login":"a","auth_type":"local"}""",
                     """{"name":null,"email":"a@x.com","login":"a","auth_type":"local"}""", "[]" })
            Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync("/api/auth/register", json)).Status);
        (await PostAsync("/api/auth/register", "{}")).Body.AssertError("BAD_REQUEST", "Campos obrigatórios ausentes.");

        // E-mail ou login já usados — inclusive por usuário excluído (o Node não filtra deleted_at aqui) — revelam a conta, como lá.
        await factory.WithDbAsync(async db =>
        {
            (await db.Users.SingleAsync(u => u.Login == "bloqueado", Ct)).DeletedAt = new DateTime(2026, 1, 1);
            return await db.SaveChangesAsync(Ct);
        });
        foreach (var json in new[]
                 {
                     """{"name":"X","email":"ana@techub.com.br","login":"outro","auth_type":"local","password":"Senha123"}""",
                     """{"name":"X","email":"novo@x.com","login":"bloqueado","auth_type":"local","password":"Senha123"}""",
                 })
            (await PostAsync("/api/auth/register", json)).Body.AssertError("BAD_REQUEST", "Login ou e-mail já cadastrado.");

        foreach (var password in new[] { "", "1234567", null })
            (await PostAsync("/api/auth/register", JsonSerializer.Serialize(new { name = "X", email = "x@x.com", login = "x", auth_type = "local", password })))
                .Body.AssertError("BAD_REQUEST", "A senha local deve possuir pelo menos 8 caracteres.");

        // O que só o banco recusa no Node: 400 VALIDATION_ERROR com a mensagem da rota.
        foreach (var json in new[]
                 {
                     """{"name":"X","email":"x@x.com","login":"x","auth_type":"saml"}""",
                     $$"""{"name":"X","email":"x@x.com","login":"{{new string('l', 51)}}","auth_type":"ad"}""",
                     $$"""{"name":"{{new string('n', 151)}}","email":"x@x.com","login":"x","auth_type":"ad"}""",
                 })
            (await PostAsync("/api/auth/register", json)).Body.AssertError("VALIDATION_ERROR", "Erro ao solicitar cadastro.");

        // "LOCAL": o MySQL grava o membro do ENUM ("local"), mas a comparação exata do Node não pede senha — conta local sem senha.
        var (status, body) = await PostAsync("/api/auth/register", """{"name":"Caixa","email":"caixa@x.com","login":"caixa","auth_type":"LOCAL"}""");
        Assert.Equal(HttpStatusCode.Created, status);
        var caixa = await factory.WithDbAsync(db => db.Users.SingleAsync(u => u.Id == body.GetProperty("data").GetProperty("userId").GetInt32(), Ct));
        Assert.Equal(("local", (string?)null), (caixa.AuthType, caixa.PasswordHash));

        // Tipo errado no corpo (convenção do ADR-012) e corpo que não é objeto nem lista.
        (await PostAsync("/api/auth/register", """{"name":5,"email":"x@x.com","login":"x","auth_type":"ad"}""")).Body.AssertError("INVALID_JSON", "Payload JSON inválido.");
        (await PostAsync("/api/auth/register", "5")).Body.AssertError("INVALID_JSON", "Payload JSON inválido.");
        Assert.Equal(1, await factory.WithDbAsync(db => db.ApprovalRequests.CountAsync(Ct))); // só o cadastro aceito
    }

    // ── Recuperação e redefinição de senha ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Recuperacao_de_senha_como_o_Node()
    {
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 22, 0, 0, TimeSpan.FromHours(-3)));
        const string generica = "Se o e-mail estiver cadastrado, um link de redefinição será enviado.";

        // E-mail desconhecido: sucesso genérico e trilha com o motivo (não revela).
        var (status, body) = await PostAsync("/api/auth/forgot-password", """{"email":"ninguem@x.com"}""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(JsonValueKind.Null, body.AssertSuccess(generica).ValueKind);
        var desconhecido = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(Ct));
        Assert.Equal(("recuperacao_senha_solicitada", "password_reset_tokens", "SUCCESS", (int?)null), (desconhecido.Action, desconhecido.Entity,
            desconhecido.Result, desconhecido.ActorUserId));
        Assert.Equal("""{"endpoint":"/api/auth/forgot-password","method":"POST","reason":"E-mail não localizado no cadastro."}""", desconhecido.OldValues);

        // Item 6 (Node de 30/11): conta AD responde o mesmo sucesso genérico (antes 400 revelava a conta de rede); a trilha registra ERROR.
        await factory.WithDbAsync(async db =>
        {
            (await db.Users.SingleAsync(u => u.Login == "bloqueado", Ct)).AuthType = "ad";
            return await db.SaveChangesAsync(Ct);
        });
        (status, body) = await PostAsync("/api/auth/forgot-password", """{"email":"bloqueado@techub.com.br"}""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(JsonValueKind.Null, body.AssertSuccess(generica).ValueKind);
        var ad = await factory.WithDbAsync(db => db.AuditLogs.OrderByDescending(a => a.Id).FirstAsync(Ct));
        Assert.Equal(("ERROR", _s.Bloqueado), (ad.Result, ad.ActorUserId!.Value));
        Assert.Contains("Usuário AD deve alterar senha no ambiente corporativo.", ad.OldValues);
        Assert.Equal(0, await factory.WithDbAsync(db => db.PasswordResetTokens.CountAsync(Ct)));
        Assert.Empty(factory.Email.Sent);

        // Conta local (mesmo bloqueada/pendente — o Node não olha a situação): token de 1 h (o hash no banco) e e-mail com o link.
        (status, body) = await PostAsync("/api/auth/forgot-password", """{"email":"ana@techub.com.br"}""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(JsonValueKind.Null, body.AssertSuccess(generica).ValueKind);
        var token = await factory.WithDbAsync(db => db.PasswordResetTokens.SingleAsync(Ct));
        Assert.Equal((_s.Ana, new DateTime(2026, 11, 30, 23, 0, 0), (DateTime?)null), (token.UserId, token.ExpiresAt, token.UsedAt));
        var (_, message) = Assert.Single(factory.Email.Sent);
        Assert.Equal(("ana@techub.com.br", "[Base Instalada] Redefinição de senha"), (message.To, message.Subject));
        var rawToken = Uri.UnescapeDataString(Regex.Match(message.Html, "href=\"https://bi\\.techub\\.test/reset-password\\?token=([^\"]+)\"").Groups[1].Value);
        Assert.Equal(OneTimeTokens.Hash(rawToken), token.Token);
        Assert.Matches("^[0-9a-f]{64}$", token.Token);
        Assert.Contains("Olá, <strong>Usuário ana</strong>!", message.Html);
        Assert.Contains("Este link é válido por 1 hora.", message.Html); // item 12: antes "2 horas"
        var enviado = await factory.WithDbAsync(db => db.AuditLogs.OrderByDescending(a => a.Id).FirstAsync(Ct));
        Assert.Equal(("SUCCESS", (int?)null, _s.Ana), (enviado.Result, enviado.ActorUserId, enviado.TargetUserId!.Value));
        Assert.Equal("""{"emailSent":true,"emailError":null}""", enviado.NewValues);

        // Falha no envio: trilha ERROR com o erro; a resposta é a mesma. Com EXPOSE_PASSWORD_RESET_TOKEN, o token volta.
        factory.Email.FailWith = "Connection refused";
        factory.Account.ExposePasswordResetToken = true;
        (status, body) = await PostAsync("/api/auth/forgot-password", """{"email":"admin@techub.com.br"}""");
        var exposto = body.AssertSuccess(generica);
        Assert.Equal(["dev_reset_token"], exposto.Keys());
        Assert.Equal(await factory.WithDbAsync(db => db.PasswordResetTokens.Where(t => t.UserId == _s.Admin).Select(t => t.Token).SingleAsync(Ct)),
            OneTimeTokens.Hash(exposto.GetProperty("dev_reset_token").GetString()!));
        var falhou = await factory.WithDbAsync(db => db.AuditLogs.OrderByDescending(a => a.Id).FirstAsync(Ct));
        Assert.Equal(("ERROR", """{"emailSent":false,"emailError":"Connection refused"}"""), (falhou.Result, falhou.NewValues));

        foreach (var json in new[] { "{}", """{"email":""}""", """{"email":null}""", """{"email":0}""" })
            (await PostAsync("/api/auth/forgot-password", json)).Body.AssertError("BAD_REQUEST", "E-mail é obrigatório.");
        (await PostAsync("/api/auth/forgot-password", """{"email":5}""")).Body.AssertError("INVALID_JSON", "Payload JSON inválido.");
    }

    [Fact]
    public async Task Redefinicao_de_senha_usa_o_token_uma_vez_e_encerra_as_sessoes()
    {
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(-3)));
        await factory.WithDbAsync(async db =>
        {
            // Item 1: o banco guarda o SHA-256 do token; a linha antiga em texto puro (UUID) continua valendo até expirar.
            db.PasswordResetTokens.AddRange(
                new PasswordResetToken { UserId = _s.Ana, Token = OneTimeTokens.Hash("tok-valido"), ExpiresAt = new DateTime(2026, 11, 30, 10, 30, 0) },
                new PasswordResetToken { UserId = _s.Ana, Token = OneTimeTokens.Hash("tok-vencido"), ExpiresAt = new DateTime(2026, 11, 30, 9, 59, 59) },
                new PasswordResetToken { UserId = _s.Ana, Token = OneTimeTokens.Hash("tok-usado"), ExpiresAt = new DateTime(2026, 11, 30, 11, 0, 0), UsedAt = new DateTime(2026, 11, 30, 9, 0, 0) },
                new PasswordResetToken { UserId = _s.Provisoria, Token = LegacyUuid, ExpiresAt = new DateTime(2026, 11, 30, 10, 30, 0) });
            db.RefreshTokens.Add(new RefreshToken { UserId = _s.Ana, TokenHash = "sha256:x", ExpiresAt = new DateTime(2026, 12, 7) });
            return await db.SaveChangesAsync(Ct);
        });

        foreach (var (token, message, action) in new[]
                 {
                     ("nao-existe", "Token inválido ou já utilizado.", "redefinicao_senha_tentativa_invalida"),
                     (OneTimeTokens.Hash("tok-valido"), "Token inválido ou já utilizado.", "redefinicao_senha_tentativa_invalida"), // o valor do banco não serve de token
                     ("tok-usado", "Token inválido ou já utilizado.", "redefinicao_senha_tentativa_invalida"),
                     ("tok-vencido", "Token expirado.", "redefinicao_senha_tentativa_expirada"),
                 })
        {
            (await PostAsync("/api/auth/reset-password", JsonSerializer.Serialize(new { token, new_password = "Nova@1234" }))).Body.AssertError("BAD_REQUEST", message);
            Assert.Equal(action, (await factory.WithDbAsync(db => db.AuditLogs.OrderByDescending(a => a.Id).FirstAsync(Ct))).Action);
        }

        // Item 4: a política de senha da troca (antes aceitava até "1"): 400 PASSWORD_POLICY no campo "password", nada gravado.
        var (status, body) = await PostAsync("/api/auth/reset-password", """{"token":"tok-valido","new_password":"123"}""");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        var policy = body.AssertError("PASSWORD_POLICY", body.GetProperty("message").GetString()!);
        Assert.StartsWith("A nova senha precisa ter", body.GetProperty("message").GetString());
        Assert.Equal("password", policy.GetProperty("details")[0].GetProperty("field").GetString());
        Assert.Null(await factory.WithDbAsync(db => db.PasswordResetTokens.Where(t => t.Token == OneTimeTokens.Hash("tok-valido")).Select(t => t.UsedAt).SingleAsync(Ct)));

        // Sucesso: token aparado, senha gravada com must_change_password = false, sessões encerradas e a trilha com o número delas.
        await factory.WithDbAsync(async db =>
        {
            (await db.Users.SingleAsync(u => u.Id == _s.Ana, Ct)).MustChangePassword = true;
            return await db.SaveChangesAsync(Ct);
        });
        (status, body) = await PostAsync("/api/auth/reset-password", """{"token":"  tok-valido ","new_password":"Nova@1234"}""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(JsonValueKind.Null, body.AssertSuccess("Senha redefinida com sucesso!").ValueKind);
        var (ana, used, sessions) = await factory.WithDbAsync(async db => (await db.Users.SingleAsync(u => u.Id == _s.Ana, Ct),
            (await db.PasswordResetTokens.SingleAsync(t => t.Token == OneTimeTokens.Hash("tok-valido"), Ct)).UsedAt,
            await db.RefreshTokens.CountAsync(t => t.UserId == _s.Ana, Ct)));
        Assert.True(factory.Services.GetRequiredService<IPasswordHasher>().Verify("Nova@1234", ana.PasswordHash));
        Assert.False(ana.MustChangePassword);
        Assert.Equal((new DateTime(2026, 11, 30, 10, 0, 0), 0), (used, sessions));
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.OrderByDescending(a => a.Id).FirstAsync(Ct));
        Assert.Equal(("redefinicao_senha", "users", _s.Ana, _s.Ana), (trilha.Action, trilha.Entity, trilha.ActorUserId!.Value, trilha.RecordId!.Value));
        Assert.Equal("""{"must_change_password":false,"sessoes_encerradas":1}""", trilha.NewValues);

        (await PostAsync("/api/auth/reset-password", """{"token":"tok-valido","new_password":"Outra@123"}""")).Body.AssertError("BAD_REQUEST", "Token inválido ou já utilizado.");

        // Linha antiga em texto puro (UUID gravado antes da correção): achada pelo próprio texto.
        Assert.Equal(HttpStatusCode.OK, (await PostAsync("/api/auth/reset-password", $$"""{"token":"{{LegacyUuid}}","new_password":"Nova@1234"}""")).Status);

        // Token e senha precisam ser texto (outro tipo = não informado, como o typeof do Node de 30/11).
        foreach (var json in new[] { "{}", """{"token":"x"}""", """{"new_password":"x"}""", """{"token":"","new_password":"x"}""", """{"token":"   ","new_password":"x"}""",
                     """{"token":"tok","new_password":12345678}""", """{"token":5,"new_password":"Nova@1234"}""" })
            (await PostAsync("/api/auth/reset-password", json)).Body.AssertError("BAD_REQUEST", "Token e nova senha são obrigatórios.");
    }

    private const string LegacyUuid = "0f8fad5b-d9cb-469f-a165-70867728950e";

    // ── Check-ad ───────────────────────────────────────────────────────────────────────────────────────────────────

    private Task ConfigureLdapAsync() => SetConfigAsync(("LDAP_URL", "ldaps://dc01.techub.local"), ("LDAP_BASE_DN", "DC=techub,DC=local"),
        ("LDAP_BIND_DN", "CN=svc,OU=Servicos,DC=techub,DC=local"), ("LDAP_BIND_PASSWORD", "segredo-do-bind"), ("LDAP_TIMEOUT_MS", "2500"));

    private static LdapSearchEntry AdUser(string sam, params (string, string)[] extra) => FakeLdapConnector.Entry($"CN={sam},OU=Usuarios,DC=techub,DC=local",
        [("distinguishedName", $"CN={sam},OU=Usuarios,DC=techub,DC=local"), ("sAMAccountName", sam), ("userPrincipalName", $"{sam}@techub.local"),
            ("mail", $"{sam}@tecnoset.com.br"), ("displayName", "Carlos Souza"), ("department", "TI"), ("title", "Analista"), ("userAccountControl", "512"), .. extra]);

    private async Task<(HttpStatusCode Status, string Body)> CheckAdAsync(string json)
    {
        var response = await factory.CreateClient().PostAsync("/api/auth/check-ad", Http.Body(json), Ct);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Check_ad_localiza_o_usuario_no_AD_como_o_Node()
    {
        await ConfigureLdapAsync();
        factory.Ldap.Entries.Add(AdUser("carlos.souza"));
        var (status, raw) = await CheckAdAsync("""{"login":"  TECHUB\\carlos.souza  "}""");
        Assert.Equal(HttpStatusCode.OK, status);
        var data = JsonDocument.Parse(raw).RootElement.AssertSuccess("Usuário localizado no AD.");
        // Item 5 (Node de 30/11, buildCheckAdResponse): só o que o formulário usa — sem UPN, DN, situação nem aliases.
        Assert.Equal("""{"existsInAd":true,"fullName":"Carlos Souza","username":"carlos.souza","email":"carlos.souza@tecnoset.com.br","department":"TI","position":"Analista"}""",
            data.GetRawText());

        // Conexão com a configuração do banco: ldaps (porta 636, nome esperado = host da URL), tempo limite e o bind de serviço (sem
        // LDAP_AUTH_USERNAME gravado: o bind DN). Pesquisa por sAMAccountName/UPN/mail do texto inteiro e da parte depois da "\".
        var connection = Assert.Single(factory.Ldap.Connections);
        Assert.Equal(("dc01.techub.local", 636, true, "dc01.techub.local", 2500, true), (connection.Endpoint.Host, connection.Endpoint.Port,
            connection.Endpoint.Secure, connection.ServerName, connection.TimeoutMs, connection.RejectUnauthorized));
        Assert.Equal([("CN=svc,OU=Servicos,DC=techub,DC=local", "segredo-do-bind")], factory.Ldap.Binds);
        var search = Assert.Single(factory.Ldap.Searches);
        Assert.Equal(("DC=techub,DC=local", 5, 3), (search.BaseDn, search.SizeLimit, search.TimeLimit));
        Assert.Equal("(&(objectClass=user)(|(sAMAccountName=TECHUB\\5ccarlos.souza)(userPrincipalName=TECHUB\\5ccarlos.souza)(mail=TECHUB\\5ccarlos.souza)(sAMAccountName=carlos.souza)(userPrincipalName=carlos.souza)(mail=carlos.souza)))",
            search.Filter);
        Assert.Contains("msDS-User-Account-Control-Computed", search.Attributes);

        // Login numérico: String(login).
        factory.Ldap.Reset();
        factory.Ldap.Entries.Add(AdUser("12345"));
        Assert.Equal(HttpStatusCode.OK, (await CheckAdAsync("""{"login":12345}""")).Status);
        Assert.Contains("(sAMAccountName=12345)", Assert.Single(factory.Ldap.Searches).Filter);
    }

    [Fact]
    public async Task Check_ad_recusa_como_o_Node()
    {
        foreach (var json in new[] { "{}", """{"login":""}""", """{"login":null}""" })
        {
            var (status, raw) = await CheckAdAsync(json);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            JsonDocument.Parse(raw).RootElement.AssertError("BAD_REQUEST", "Login é obrigatório para consulta no Active Directory.");
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await CheckAdAsync("""{"login":{"a":1}}""")).Status);

        // Já cadastrado: o login, o login@techub.local, a parte antes da "@" ou depois da "\" (login ou e-mail de usuário não excluído).
        await factory.WithDbAsync(async db =>
        {
            db.Users.Add(new User { Name = "Pedro", Email = "pedro@techub.local", Login = "pedro.x", Status = "ATIVO", AuthType = "ad" });
            return await db.SaveChangesAsync(Ct);
        });
        foreach (var login in new[] { "ana", "ana@qualquer.com", "DOMINIO\\ana", "pedro", "pedro.x" }) // (o banco compara sem caixa; o InMemory não)
        {
            var (status, raw) = await CheckAdAsync(JsonSerializer.Serialize(new { login }));
            Assert.Equal(HttpStatusCode.BadRequest, status);
            JsonDocument.Parse(raw).RootElement.AssertError("BAD_REQUEST", "Usuário com este login já está cadastrado no sistema.");
        }
        Assert.Empty(factory.Ldap.Connections);

        // AD não configurado (e qualquer falha de conexão/bind/pesquisa): 404 fora do envelope.
        const string naoEncontrado = """{"success":false,"stage":"search","code":"LDAP_USER_NOT_FOUND","message":"Usuário não encontrado no Active Directory."}""";
        Assert.Equal((HttpStatusCode.NotFound, naoEncontrado), await CheckAdAsync("""{"login":"carlos"}"""));
        Assert.Empty(factory.Ldap.Connections);
        await ConfigureLdapAsync();
        Assert.Equal((HttpStatusCode.NotFound, naoEncontrado), await CheckAdAsync("""{"login":"carlos"}""")); // nenhuma entrada
        factory.Ldap.BindFailure = (_, _) => new LdapConnectorException(LdapErrorKind.Other, "Invalid Credentials");
        factory.Ldap.Entries.Add(AdUser("carlos"));
        Assert.Equal((HttpStatusCode.NotFound, naoEncontrado), await CheckAdAsync("""{"login":"carlos"}"""));
        factory.Ldap.BindFailure = (_, _) => null;

        foreach (var (attribute, code, message) in new[]
                 {
                     (("userAccountControl", "514"), "LDAP_USER_DISABLED", "Usuário localizado no Active Directory, porém está desabilitado."),
                     (("lockoutTime", "133500000000000000"), "LDAP_USER_LOCKED", "Usuário localizado no Active Directory, porém está bloqueado."),
                     (("accountExpires", "130000000000000000"), "LDAP_USER_RESTRICTED", "Usuário localizado no Active Directory, porém não está apto para autenticação."),
                     (("msDS-User-Account-Control-Computed", "8388608"), "LDAP_USER_RESTRICTED", "Usuário localizado no Active Directory, porém não está apto para autenticação."),
                 })
        {
            factory.Ldap.Entries.Clear();
            var entry = AdUser("carlos");
            var attributes = entry.Attributes.ToDictionary(a => a.Key, a => a.Value, StringComparer.OrdinalIgnoreCase);
            attributes[attribute.Item1] = [attribute.Item2];
            factory.Ldap.Entries.Add(entry with { Attributes = attributes });
            Assert.Equal((HttpStatusCode.Forbidden, $$"""{"success":false,"stage":"status_check","code":"{{code}}","message":"{{message}}"}"""),
                await CheckAdAsync("""{"login":"carlos"}"""));
        }

        // URL LDAP inválida na configuração (item 16, Node de 30/11 — LdapUrlError): 400 LDAP_URL_INVALID com a mensagem de regra, sem conectar
        // (não é "usuário não encontrado" nem o texto da biblioteca).
        factory.Ldap.Reset();
        await factory.WithDbAsync(async db =>
        {
            (await db.SystemConfigs.SingleAsync(c => c.ConfigKey == "LDAP_URL", Ct)).ConfigValue = "ldap//sem-esquema";
            return await db.SaveChangesAsync(Ct);
        });
        var (invalida, corpo) = await CheckAdAsync("""{"login":"carlos"}""");
        Assert.Equal(HttpStatusCode.BadRequest, invalida);
        JsonDocument.Parse(corpo).RootElement.AssertError("LDAP_URL_INVALID", "URL do servidor LDAP inválida. Use ldap://servidor:389 ou ldaps://servidor:636.");
        Assert.DoesNotContain("invalid LDAP url", corpo);
        Assert.Empty(factory.Ldap.Connections);
    }
}
