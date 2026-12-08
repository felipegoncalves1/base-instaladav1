using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Diretorio;
using Techub.BaseInstalada.Domain.Configuracoes;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Configurações (etapa 8b), comparadas ao SmtpController, SecurityController e LdapController do Node: leitura (senhas mascaradas), gravação em
/// <c>system_configs</c> (texto puro, como o Node), testes de SMTP e de LDAP pelos dublês e a autorização legada de cada módulo.
/// </summary>
public sealed class ConfiguracoesApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await factory.GrantAdminAsync("smtp", "seguranca", "configuracoes_ldap");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Admin, "admin", _s.Bu1);

    private async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpMethod method, string url, string? json = null)
    {
        using var request = new HttpRequestMessage(method, url) { Content = json is null ? null : Http.Body(json) };
        var response = await Admin().SendAsync(request, Ct);
        return (response.StatusCode, await response.JsonAsync());
    }

    private Task<Dictionary<string, string>> ConfigsAsync() =>
        factory.WithDbAsync(db => db.SystemConfigs.ToDictionaryAsync(c => c.ConfigKey, c => c.ConfigValue, Ct));

    private Task SetConfigAsync(params (string Key, string Value)[] values) => factory.WithDbAsync(async db =>
    {
        foreach (var (key, value) in values) db.SystemConfigs.Add(new SystemConfig { ConfigKey = key, ConfigValue = value });
        return await db.SaveChangesAsync(Ct);
    });

    // ── SMTP ───────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Smtp_le_grava_sem_expor_a_senha_e_o_envio_usa_o_que_foi_gravado()
    {
        var (status, body) = await SendAsync(HttpMethod.Get, "/api/settings/smtp");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("""{"smtp_password":"********"}""", body.AssertSuccess("Configurações de SMTP carregadas.").GetRawText()); // só as chaves gravadas

        foreach (var json in new[] { "{}", """{"smtp_host":"h","smtp_port":587,"smtp_user":"u"}""", """{"smtp_host":"h","smtp_port":0,"smtp_user":"u","smtp_from_email":"f"}""" })
            (await SendAsync(HttpMethod.Put, "/api/settings/smtp", json)).Body.AssertError("BAD_REQUEST", "Campos obrigatórios ausentes.");
        (await SendAsync(HttpMethod.Put, "/api/settings/smtp", """{"smtp_host":{"a":1},"smtp_port":587,"smtp_user":"u","smtp_from_email":"f"}""")).Body
            .AssertError("INVALID_JSON", "Payload JSON inválido.");

        (status, body) = await SendAsync(HttpMethod.Put, "/api/settings/smtp",
            """{"smtp_host":"smtp.office365.com","smtp_port":587,"smtp_user":"envio@tecnoset.com.br","smtp_password":"S3nh@","smtp_from_email":"no-reply@tecnoset.com.br","smtp_from_name":""}""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(JsonValueKind.Null, body.AssertSuccess("Configurações de SMTP atualizadas com sucesso.").ValueKind);
        var configs = await ConfigsAsync();
        Assert.Equal(("smtp.office365.com", "587", "envio@tecnoset.com.br", "S3nh@", "no-reply@tecnoset.com.br", "Techub Gestão"),
            (configs["SMTP_HOST"], configs["SMTP_PORT"], configs["SMTP_USER"], configs["SMTP_PASSWORD"], configs["SMTP_FROM_EMAIL"], configs["SMTP_FROM_NAME"]));
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(Ct));
        Assert.Equal(("alteracao_configuracao_smtp", "system_configs", _s.Admin, (int?)_s.Bu1), (trilha.Action, trilha.Entity, trilha.ActorUserId!.Value, trilha.BusinessUnitId));
        Assert.Equal(["smtp_host", "smtp_port", "smtp_user", "smtp_from_email"], JsonDocument.Parse(trilha.NewValues!).RootElement.Keys());
        Assert.DoesNotContain("S3nh@", trilha.NewValues);

        // A máscara de volta mantém a senha gravada.
        await SendAsync(HttpMethod.Put, "/api/settings/smtp",
            """{"smtp_host":"smtp.office365.com","smtp_port":"465","smtp_user":"envio@tecnoset.com.br","smtp_password":"********","smtp_from_email":"no-reply@tecnoset.com.br","smtp_from_name":"Base"}""");
        configs = await ConfigsAsync();
        Assert.Equal(("S3nh@", "465", "Base"), (configs["SMTP_PASSWORD"], configs["SMTP_PORT"], configs["SMTP_FROM_NAME"]));

        (status, body) = await SendAsync(HttpMethod.Get, "/api/settings/smtp");
        Assert.Equal("""{"smtp_from_email":"no-reply@tecnoset.com.br","smtp_from_name":"Base","smtp_host":"smtp.office365.com","smtp_port":"465","smtp_user":"envio@tecnoset.com.br","smtp_password":"********"}""",
            body.AssertSuccess("Configurações de SMTP carregadas.").GetRawText());

        // O envio usa o banco (prevalece sobre o ambiente): porta 465 = TLS direto, autenticação com a senha gravada, remetente "nome" <e-mail>.
        await factory.CreateClient().PostAsync("/api/auth/forgot-password", Http.Body("""{"email":"ana@techub.com.br"}"""), Ct);
        var (connection, message) = Assert.Single(factory.Email.Sent);
        Assert.Equal(("smtp.office365.com", 465, true, "envio@tecnoset.com.br", "S3nh@", (int?)null), (connection.Host, connection.EffectivePort,
            connection.Secure, connection.User, connection.Password, connection.TimeoutMs));
        Assert.Equal(("Base", "no-reply@tecnoset.com.br"), (message.FromName, message.FromAddress));
    }

    [Fact]
    public async Task Smtp_teste_envia_com_os_dados_da_tela_e_falha_responde_422()
    {
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 22, 5, 9, TimeSpan.FromHours(-3)));
        foreach (var json in new[] { "{}", """{"smtp_host":"h","smtp_port":587,"smtp_from_email":"f"}""" })
            (await SendAsync(HttpMethod.Post, "/api/settings/smtp/test", json)).Body
                .AssertError("BAD_REQUEST", "Campos obrigatórios para teste ausentes (host, porta, fromEmail, destino).");

        var (status, body) = await SendAsync(HttpMethod.Post, "/api/settings/smtp/test",
            """{"smtp_host":"smtp.techub.local","smtp_port":"2525","smtp_user":"u","smtp_password":"********","smtp_from_email":"teste@techub.local","target_email":"destino@techub.local"}""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(JsonValueKind.Null, body.AssertSuccess("Conexão SMTP estabelecida. E-mail de teste enviado com sucesso para destino@techub.local.").ValueKind);
        var (connection, message) = Assert.Single(factory.Email.Sent);
        // Item 14: a máscara (ou vazio) usa a senha gravada — aqui nenhuma no banco nem no ambiente; tempo limite de 5 s.
        Assert.Equal(("smtp.techub.local", 2525, false, "u", "", (int?)5000), (connection.Host, connection.EffectivePort, connection.Secure, connection.User,
            connection.Password, connection.TimeoutMs));
        Assert.Equal(("Teste SMTP", "teste@techub.local", "destino@techub.local", "[Gestão Base Instalada] Teste de configuração SMTP"),
            (message.FromName, message.FromAddress, message.To, message.Subject));
        Assert.Equal("<p>E-mail de teste enviado com sucesso. Configuração SMTP funcionando corretamente.</p><p><small>Enviado em: 30/11/2026, 22:05:09</small></p>",
            message.Html);
        var log = await factory.WithDbAsync(db => db.EmailLogs.SingleAsync(Ct));
        Assert.Equal(("destino@techub.local", "Teste SMTP", "smtp_test", "SUCCESS", new DateTime(2026, 11, 30, 22, 5, 9)),
            (log.Recipient, log.Subject, log.TemplateName, log.SentStatus, log.SentAt!.Value));

        // Com a senha gravada: "********" e vazio testam com ela; a digitada vale como veio (isUsableSubmittedSecret + getStoredPassword).
        await SetConfigAsync(("SMTP_PASSWORD", "gravada"));
        foreach (var (password, expected) in new[] { ("\"********\"", "gravada"), ("\"\"", "gravada"), ("null", "gravada"), ("\"nova\"", "nova") })
            await SendAsync(HttpMethod.Post, "/api/settings/smtp/test",
                $$"""{"smtp_host":"smtp.techub.local","smtp_port":587,"smtp_password":{{password}},"smtp_from_email":"teste@techub.local","target_email":"destino@techub.local"}""");
        Assert.Equal(["gravada", "gravada", "gravada", "nova"], factory.Email.Sent.Skip(1).Select(s => s.Connection.Password));
        await factory.WithDbAsync(async db =>
        {
            db.SystemConfigs.Remove(await db.SystemConfigs.SingleAsync(c => c.ConfigKey == "SMTP_PASSWORD", Ct));
            db.EmailLogs.RemoveRange(await db.EmailLogs.Where(l => l.TemplateName == "smtp_test" && l.Id > log.Id).ToListAsync(Ct));
            return await db.SaveChangesAsync(Ct);
        });

        factory.Email.FailWith = "535: 5.7.3 Authentication unsuccessful";
        (status, body) = await SendAsync(HttpMethod.Post, "/api/settings/smtp/test",
            """{"smtp_host":"smtp.techub.local","smtp_port":587,"smtp_from_email":"teste@techub.local","target_email":"destino@techub.local"}""");
        Assert.Equal((HttpStatusCode)422, status);
        body.AssertError("BAD_REQUEST", "535: 5.7.3 Authentication unsuccessful"); // o sendError do Node com 422 e o código padrão
        Assert.Equal(2, await factory.WithDbAsync(db => db.EmailLogs.CountAsync(l => l.SentStatus == "FAILED" || l.SentStatus == "SUCCESS", Ct)));
        Assert.Empty(await factory.WithDbAsync(db => db.AuditLogs.ToListAsync(Ct))); // o teste não grava trilha
    }

    // ── Segurança ──────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Seguranca_le_os_padroes_e_grava_dentro_dos_limites()
    {
        // O ResetAsync grava SESSION_INACTIVITY_MINUTES = 45.
        var (status, body) = await SendAsync(HttpMethod.Get, "/api/settings/security");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("""{"jwt_expiration_minutes":15,"session_inactivity_minutes":45,"enforce_strong_password":true}""",
            body.AssertSuccess("Parâmetros de segurança carregados.").GetRawText());

        foreach (var (json, message) in new[]
                 {
                     ("{}", "Campos obrigatórios ausentes."),
                     ("""{"jwt_expiration_minutes":15}""", "Campos obrigatórios ausentes."),
                     ("""{"jwt_expiration_minutes":null,"session_inactivity_minutes":30}""", "JWT_EXPIRATION_MINUTES deve ser entre 1 e 1440 minutos."),
                     ("""{"jwt_expiration_minutes":1441,"session_inactivity_minutes":30}""", "JWT_EXPIRATION_MINUTES deve ser entre 1 e 1440 minutos."),
                     ("""{"jwt_expiration_minutes":"abc","session_inactivity_minutes":30}""", "JWT_EXPIRATION_MINUTES deve ser entre 1 e 1440 minutos."),
                     ("""{"jwt_expiration_minutes":60,"session_inactivity_minutes":4}""", "SESSION_INACTIVITY_MINUTES deve ser entre 5 e 480 minutos."),
                     ("""{"jwt_expiration_minutes":60,"session_inactivity_minutes":481}""", "SESSION_INACTIVITY_MINUTES deve ser entre 5 e 480 minutos."),
                 })
            (await SendAsync(HttpMethod.Put, "/api/settings/security", json)).Body.AssertError("BAD_REQUEST", message);

        (status, body) = await SendAsync(HttpMethod.Put, "/api/settings/security",
            """{"jwt_expiration_minutes":60,"session_inactivity_minutes":"30","enforce_strong_password":0}""");
        Assert.Equal(HttpStatusCode.OK, status);
        body.AssertSuccess("Parâmetros de segurança atualizados com sucesso.");
        var configs = await ConfigsAsync();
        Assert.Equal(("60", "30", "false"), (configs["JWT_EXPIRATION_MINUTES"], configs["SESSION_INACTIVITY_MINUTES"], configs["ENFORCE_STRONG_PASSWORD"]));
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(Ct));
        Assert.Equal(("alteracao_configuracao_seguranca", "system_configs"), (trilha.Action, trilha.Entity)); // item 15 (antes alteracao_papel_permissao)
        Assert.Equal("""{"jwt_expiration_minutes":60,"session_inactivity_minutes":"30","enforce_strong_password":0}""", trilha.NewValues);

        // Leitura: parseInt (texto não numérico = null) e a senha forte como a troca de senha lê — só "false" desliga (item 15, Node de 30/11:
        // antes só "true" exato ligava, e "1"/"TRUE" mostravam desligada uma política que estava valendo).
        await factory.WithDbAsync(async db =>
        {
            (await db.SystemConfigs.SingleAsync(c => c.ConfigKey == "JWT_EXPIRATION_MINUTES", Ct)).ConfigValue = "abc";
            (await db.SystemConfigs.SingleAsync(c => c.ConfigKey == "ENFORCE_STRONG_PASSWORD", Ct)).ConfigValue = "TRUE";
            return await db.SaveChangesAsync(Ct);
        });
        Assert.Equal("""{"jwt_expiration_minutes":null,"session_inactivity_minutes":30,"enforce_strong_password":true}""",
            (await SendAsync(HttpMethod.Get, "/api/settings/security")).Body.AssertSuccess("Parâmetros de segurança carregados.").GetRawText());
        foreach (var (valor, esperado) in new[] { ("1", true), ("false", false), ("FALSE", true) })
        {
            await factory.WithDbAsync(async db =>
            {
                (await db.SystemConfigs.SingleAsync(c => c.ConfigKey == "ENFORCE_STRONG_PASSWORD", Ct)).ConfigValue = valor;
                return await db.SaveChangesAsync(Ct);
            });
            Assert.Equal(esperado, (await SendAsync(HttpMethod.Get, "/api/settings/security")).Body.AssertSuccess("Parâmetros de segurança carregados.")
                .GetProperty("enforce_strong_password").GetBoolean());
        }
    }

    // ── LDAP ───────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Ldap_le_com_os_padroes_e_as_senhas_mascaradas()
    {
        var (status, body) = await SendAsync(HttpMethod.Get, "/api/settings/ldap");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("""{"ldap_url":"","ldap_base_dn":"","ldap_bind_dn":"","ldap_bind_password":"********","ldap_auth_username":"","ldap_auth_password":"********","ldap_timeout_ms":5000,"ldap_tls_reject_unauthorized":true,"ldap_tls_use_system_ca":false,"ldap_tls_ca_pem":"","ldap_tls_server_name":"","ldap_tls_skip_hostname_check":false,"ldap_enforce_precheck":true,"ldap_attr_display_name":"displayName","ldap_attr_sam_account_name":"sAMAccountName","ldap_attr_mail":"mail","ldap_attr_enabled":"userAccountControl","ldap_attr_department":"department","ldap_attr_title":"title","ldap_attr_manager":"manager","ldap_attr_last_logon_date":"lastLogonTimestamp"}""",
            body.AssertSuccess("Configuracoes de AD/LDAP carregadas.").GetRawText());

        await SetConfigAsync(("LDAP_URL", "ldaps://dc01"), ("LDAP_BIND_PASSWORD", "segredo"), ("LDAP_TIMEOUT_MS", "abc"),
            ("LDAP_TLS_REJECT_UNAUTHORIZED", "0"), ("LDAP_TLS_USE_SYSTEM_CA", "FALSE"), ("LDAP_TLS_SKIP_HOSTNAME_CHECK", " On "),
            ("LDAP_ENFORCE_PRECHECK", "off"), ("LDAP_ATTR_MAIL", "userPrincipalName"));
        var data = (await SendAsync(HttpMethod.Get, "/api/settings/ldap")).Body.AssertSuccess("Configuracoes de AD/LDAP carregadas.");
        Assert.Equal(("ldaps://dc01", "********", 5000, false, false, true, false, "userPrincipalName"), (data.GetProperty("ldap_url").GetString(),
            data.GetProperty("ldap_bind_password").GetString(), data.GetProperty("ldap_timeout_ms").GetInt32(),
            data.GetProperty("ldap_tls_reject_unauthorized").GetBoolean(), // item 16 (readConfigBoolean): "0" = falso (antes verdadeiro)
            data.GetProperty("ldap_tls_use_system_ca").GetBoolean(), data.GetProperty("ldap_tls_skip_hostname_check").GetBoolean(),
            data.GetProperty("ldap_enforce_precheck").GetBoolean(), data.GetProperty("ldap_attr_mail").GetString()));
        Assert.DoesNotContain("segredo", data.GetRawText());
    }

    [Fact]
    public async Task Ldap_teste_traduz_as_falhas_como_o_Node()
    {
        // Sem senha digitada nem gravada (nem no ambiente): 400 com a mesma mensagem, sem conectar.
        foreach (var json in new[] { "{}", """{"ldap_url":"ldap://dc","ldap_auth_username":"u"}""", """{"ldap_url":"ldap://dc","ldap_auth_username":"u","ldap_auth_password":"********"}""" })
            (await SendAsync(HttpMethod.Post, "/api/settings/ldap/test", json)).Body.AssertError("BAD_REQUEST", "URL, usuario e senha LDAP sao obrigatorios para o teste.");
        Assert.Empty(factory.Ldap.Connections);

        // Item 14: "********" (ou vazio) testa com a senha gravada — LDAP_AUTH_PASSWORD e, sem ela, LDAP_BIND_PASSWORD (antes o texto "********").
        await SetConfigAsync(("LDAP_BIND_PASSWORD", "bind-gravada"));
        await SendAsync(HttpMethod.Post, "/api/settings/ldap/test", """{"ldap_url":"ldap://dc","ldap_auth_username":"u","ldap_auth_password":""}""");
        Assert.Equal([("u", "bind-gravada")], factory.Ldap.Binds);
        factory.Ldap.Reset();
        await SetConfigAsync(("LDAP_AUTH_PASSWORD", "gravada"));

        const string body = """{"ldap_url":"ldap://dc01.techub.local:3389","ldap_auth_username":"svc@techub.local","ldap_auth_password":"********","ldap_timeout_ms":500,"ldap_tls_reject_unauthorized":false,"ldap_tls_ca_pem":"-----BEGIN CERTIFICATE-----\\nAAA\\n-----END CERTIFICATE-----"}""";
        var (status, response) = await SendAsync(HttpMethod.Post, "/api/settings/ldap/test", body);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("""{"success":true}""", response.AssertSuccess("Teste de autenticacao/comunicacao LDAP executado com sucesso.").GetRawText());
        var connection = Assert.Single(factory.Ldap.Connections);
        // Tempo limite limitado a 1–120 s; a senha "********" vira a gravada; PEM com "\n" por extenso normalizado.
        Assert.Equal(("dc01.techub.local", 3389, false, 1000, false, "dc01.techub.local"), (connection.Endpoint.Host, connection.Endpoint.Port,
            connection.Endpoint.Secure, connection.TimeoutMs, connection.RejectUnauthorized, connection.ServerName));
        Assert.Equal("-----BEGIN CERTIFICATE-----\nAAA\n-----END CERTIFICATE-----", connection.CaPem);
        Assert.Equal([("svc@techub.local", "gravada")], factory.Ldap.Binds);

        foreach (var (failure, message) in new[]
                 {
                     (new LdapConnectorException(LdapErrorKind.CertificateUntrusted, "x"), LdapDirectoryService.UntrustedCertificate),
                     (new LdapConnectorException(LdapErrorKind.HostnameMismatch, "x"), LdapDirectoryService.HostnameMismatch),
                     (new LdapConnectorException(LdapErrorKind.Unreachable, "x"), "Não foi possível conectar ao servidor LDAP."),
                     (new LdapConnectorException(LdapErrorKind.Other, "80090308: LdapErr: DSID-0C09044E, comment: AcceptSecurityContext error, data 52e, v4563"),
                         "Falha de autenticação/comunicação LDAP: 80090308: LdapErr: DSID-0C09044E, comment: AcceptSecurityContext error, data 52e, v4563"),
                 })
        {
            factory.Ldap.ConnectFailure = failure;
            (await SendAsync(HttpMethod.Post, "/api/settings/ldap/test", body)).Body.AssertError("BAD_REQUEST", message);
        }

        // URL inválida (item 16, Node de 30/11 — tryCreateClient): o teste falha com a mensagem de regra (antes a mensagem da rota), sem conectar.
        factory.Ldap.ConnectFailure = null;
        var conexoes = factory.Ldap.Connections.Count;
        (await SendAsync(HttpMethod.Post, "/api/settings/ldap/test", """{"ldap_url":"http://dc01","ldap_auth_username":"u","ldap_auth_password":"p"}""")).Body
            .AssertError("BAD_REQUEST", "URL do servidor LDAP inválida. Use ldap://servidor:389 ou ldaps://servidor:636.");
        Assert.Equal(conexoes, factory.Ldap.Connections.Count);
        (await SendAsync(HttpMethod.Post, "/api/settings/ldap/test", """{"ldap_url":"ldaps://dc01","ldap_auth_username":"u","ldap_auth_password":"p","ldap_timeout_ms":999999}""")).Body
            .AssertSuccess("Teste de autenticacao/comunicacao LDAP executado com sucesso.");
        Assert.Equal((636, true, 120000), (factory.Ldap.Connections[^1].Endpoint.Port, factory.Ldap.Connections[^1].Endpoint.Secure, factory.Ldap.Connections[^1].TimeoutMs));
    }

    [Fact]
    public async Task Ldap_grava_so_depois_do_teste_com_os_valores_resolvidos()
    {
        foreach (var json in new[] { "{}", """{"ldap_url":"ldap://dc"}""" })
            (await SendAsync(HttpMethod.Put, "/api/settings/ldap", json)).Body.AssertError("BAD_REQUEST", "Campos obrigatorios ausentes.");
        (await SendAsync(HttpMethod.Put, "/api/settings/ldap", """{"ldap_url":"ldap://dc","ldap_base_dn":"DC=techub","ldap_auth_password":"********"}""")).Body
            .AssertError("BAD_REQUEST", "Usuario e senha LDAP sao obrigatorios para salvar a configuracao.");

        // Senha não reenviada (máscara): o teste usa a gravada; usuário de consulta = o bind DN enviado (nada gravado ainda).
        await SetConfigAsync(("LDAP_AUTH_PASSWORD", "senha-gravada"), ("LDAP_TIMEOUT_MS", "7000"));
        factory.Ldap.BindFailure = (_, _) => new LdapConnectorException(LdapErrorKind.Other, "Invalid Credentials");
        const string body = """{"ldap_url":"ldaps://dc01.techub.local","ldap_base_dn":"DC=techub,DC=local","ldap_bind_dn":"CN=svc,DC=techub,DC=local","ldap_auth_password":"********","ldap_tls_server_name":"dc.techub.local","ldap_tls_ca_pem":"PEM","ldap_attr_mail":"userPrincipalName","ldap_enforce_precheck":false}""";
        (await SendAsync(HttpMethod.Put, "/api/settings/ldap", body)).Body
            .AssertError("BAD_REQUEST", "Nao foi possivel salvar. O teste LDAP falhou: Falha de autenticação/comunicação LDAP: Invalid Credentials");
        Assert.Equal([("CN=svc,DC=techub,DC=local", "senha-gravada")], factory.Ldap.Binds);
        Assert.Equal((7000, "dc.techub.local"), (factory.Ldap.Connections[^1].TimeoutMs, factory.Ldap.Connections[^1].ServerName));
        Assert.False((await ConfigsAsync()).ContainsKey("LDAP_URL"));

        factory.Ldap.BindFailure = (_, _) => null;
        var (status, response) = await SendAsync(HttpMethod.Put, "/api/settings/ldap", body);
        Assert.Equal(HttpStatusCode.OK, status);
        response.AssertSuccess("Configuracoes de AD/LDAP atualizadas com sucesso.");
        var configs = await ConfigsAsync();
        Assert.Equal(("ldaps://dc01.techub.local", "CN=svc,DC=techub,DC=local", "CN=svc,DC=techub,DC=local", "5000", "true", "false", "PEM", "dc.techub.local", "false",
                "userPrincipalName", "displayName", "senha-gravada"),
            (configs["LDAP_URL"], configs["LDAP_BIND_DN"], configs["LDAP_AUTH_USERNAME"], configs["LDAP_TIMEOUT_MS"], configs["LDAP_TLS_REJECT_UNAUTHORIZED"],
                configs["LDAP_TLS_USE_SYSTEM_CA"], configs["LDAP_TLS_CA_PEM"], configs["LDAP_TLS_SERVER_NAME"], configs["LDAP_ENFORCE_PRECHECK"],
                configs["LDAP_ATTR_MAIL"], configs["LDAP_ATTR_DISPLAY_NAME"], configs["LDAP_AUTH_PASSWORD"]));
        Assert.False(configs.ContainsKey("LDAP_BIND_PASSWORD")); // não enviada: não grava
        Assert.Equal(21, configs.Count); // 19 chaves + a senha e o tempo limite gravados antes

        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(Ct));
        Assert.Equal("alteracao_configuracao_ldap", trilha.Action);
        var values = JsonDocument.Parse(trilha.NewValues!).RootElement;
        Assert.Equal(["ldap_url", "ldap_base_dn", "ldap_bind_dn", "ldap_auth_username", "ldap_timeout_ms", "ldap_tls_reject_unauthorized", "ldap_tls_use_system_ca",
            "ldap_tls_ca_pem", "ldap_tls_server_name", "ldap_tls_skip_hostname_check", "ldap_enforce_precheck", "ldap_attr_mail"], values.Keys());
        Assert.Equal(("[INFORMADO]", 5000, false), (values.GetProperty("ldap_tls_ca_pem").GetString(), values.GetProperty("ldap_timeout_ms").GetInt32(),
            values.GetProperty("ldap_enforce_precheck").GetBoolean()));
        Assert.DoesNotContain("senha-gravada", trilha.NewValues);

        // A busca do check-ad passa a usar a configuração gravada (a conta de consulta e a senha resolvidas).
        factory.Ldap.Reset();
        await factory.CreateClient().PostAsync("/api/auth/check-ad", Http.Body("""{"login":"carlos"}"""), Ct);
        Assert.Equal([("CN=svc,DC=techub,DC=local", "senha-gravada")], factory.Ldap.Binds);
    }

    [Fact]
    public async Task Configuracoes_exigem_a_permissao_de_cada_modulo()
    {
        var ana = factory.ClientFor(_s.Ana, "ana", _s.Bu1);
        foreach (var (method, url, module) in new[]
                 {
                     (HttpMethod.Get, "/api/settings/smtp", "smtp"), (HttpMethod.Put, "/api/settings/smtp", "smtp"), (HttpMethod.Post, "/api/settings/smtp/test", "smtp"),
                     (HttpMethod.Get, "/api/settings/security", "seguranca"), (HttpMethod.Put, "/api/settings/security", "seguranca"),
                     (HttpMethod.Get, "/api/settings/ldap", "configuracoes_ldap"), (HttpMethod.Put, "/api/settings/ldap", "configuracoes_ldap"),
                     (HttpMethod.Post, "/api/settings/ldap/test", "configuracoes_ldap"),
                 })
        {
            using var request = new HttpRequestMessage(method, url) { Content = method == HttpMethod.Get ? null : Http.Body("{}") };
            var response = await ana.SendAsync(request, Ct);
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{method} {url}: {response.StatusCode}");
            Assert.Equal("ROLE_PERMISSION_NOT_FOUND", (await response.JsonAsync()).GetProperty("error").GetProperty("code").GetString());
            _ = module;
        }
        // Sem empresa ativa, o perfil Administrador não passa (AJ-USR-01; CTX-02: 403 genérico): só o administrador global.
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientFor(_s.Admin, "admin").GetAsync("/api/settings/security", Ct)).StatusCode);
        await factory.GrantGlobalAdminAsync(_s.Admin);
        Assert.Equal(HttpStatusCode.OK, (await factory.ClientFor(_s.Admin, "admin").GetAsync("/api/settings/security", Ct)).StatusCode);
    }
}
