using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Diretorio;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Configuracoes;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Login de conta AD (etapa 9), comparado ao <c>AuthService.login</c> + <c>LdapService.authenticateAdUser</c> + <c>upsertAdUser</c> do Node: bind de
/// serviço, pesquisa, situação da conta, bind do usuário com o DN real, recusas fora do envelope com o estágio/código/mensagem do Node e a
/// sincronização do cadastro. Só o dublê de LDAP (<see cref="FakeLdapConnector"/>): nenhuma conexão real.
/// </summary>
public sealed class LoginAdApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string UserDn = "CN=Joao Silva,OU=Usuarios,DC=techub,DC=local";
    private const string ServiceDn = "CN=svc,OU=Servicos,DC=techub,DC=local";
    private int _joao;

    public async ValueTask InitializeAsync()
    {
        _seed = await factory.ResetAsync();
        _joao = await factory.WithDbAsync(async db =>
        {
            var user = new User
            {
                Name = "João (local)", Email = "joao@techub.com.br", Login = "joao", AuthType = UserAuthType.ActiveDirectory, Status = UserStatus.Ativo,
                Department = "Antigo", Position = "Antigo",
            };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            return user.Id;
        });
        await LinkAsync(_joao); // AJ-USR-02: o login só abre a sessão com empresa disponível
    }

    private SeedData _seed = null!;

    private Task LinkAsync(int userId) => factory.WithDbAsync(async db =>
    {
        db.UserBusinessUnits.Add(new UserBusinessUnit { UserId = userId, BusinessUnitId = _seed.Bu1, RoleId = 2 });
        return await db.SaveChangesAsync(Ct);
    });

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task ConfigureLdapAsync(params (string Key, string Value)[] overrides) => factory.WithDbAsync(async db =>
    {
        var values = new Dictionary<string, string>
        {
            ["LDAP_URL"] = "ldaps://dc01.techub.local", ["LDAP_BASE_DN"] = "DC=techub,DC=local", ["LDAP_BIND_DN"] = ServiceDn,
            ["LDAP_BIND_PASSWORD"] = "segredo-do-bind", ["LDAP_TIMEOUT_MS"] = "2500",
        };
        foreach (var (key, value) in overrides) values[key] = value;
        foreach (var (key, value) in values) db.SystemConfigs.Add(new SystemConfig { ConfigKey = key, ConfigValue = value });
        return await db.SaveChangesAsync(Ct);
    });

    /// <summary>Entrada do AD; os atributos de <paramref name="extra"/> substituem os padrões.</summary>
    private static LdapSearchEntry AdEntry(string sam = "joao", params (string Name, string Value)[] extra)
    {
        (string Name, string Value)[] defaults =
        [
            ("distinguishedName", UserDn), ("sAMAccountName", sam), ("userPrincipalName", $"{sam}@techub.local"), ("mail", "joao.silva@tecnoset.com.br"),
            ("displayName", "João Silva"), ("department", "Engenharia"), ("title", "Analista"), ("userAccountControl", "512"),
        ];
        return FakeLdapConnector.Entry(UserDn, [.. defaults.Where(d => extra.All(e => e.Name != d.Name)), .. extra]);
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> LoginAsync(string login = "joao", string password = "Segredo#1")
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/auth/login", new { login, password });
        return (response.StatusCode, await response.JsonAsync());
    }

    private Task<List<AuditLog>> AuditAsync(params string[] actions) =>
        factory.WithDbAsync(db => db.AuditLogs.Where(a => actions.Contains(a.Action)).OrderBy(a => a.Id).ToListAsync(Ct));

    private Task<User> UserAsync(int id) => factory.WithDbAsync(db => db.Users.SingleAsync(u => u.Id == id, Ct));

    [Fact]
    public async Task Conta_AD_autentica_no_AD_sincroniza_o_cadastro_e_abre_a_sessao()
    {
        await ConfigureLdapAsync();
        factory.Ldap.Entries.Add(AdEntry());

        var (status, body) = await LoginAsync();
        Assert.Equal(HttpStatusCode.OK, status);
        var data = body.AssertSuccess("Login efetuado com sucesso.");
        Assert.Equal(["accessToken", "refreshToken", "expiresIn", "user"], data.Keys());
        Assert.Equal($$"""{"id":{{_joao}},"name":"João Silva","email":"joao.silva@tecnoset.com.br","login":"joao","auth_type":"ad"}""",
            data.GetProperty("user").GetRawText());

        // Etapas do Node: bind de serviço (conta de consulta), pesquisa pelo login normalizado ("joao@techub.local" e "joao") e bind do usuário
        // com o DN real e a senha digitada.
        Assert.Equal([(ServiceDn, "segredo-do-bind"), (UserDn, "Segredo#1")], factory.Ldap.Binds);
        var search = Assert.Single(factory.Ldap.Searches);
        Assert.Equal(("DC=techub,DC=local", 5, 3), (search.BaseDn, search.SizeLimit, search.TimeLimit));
        Assert.Equal("(&(objectClass=user)(|(sAMAccountName=joao@techub.local)(userPrincipalName=joao@techub.local)(mail=joao@techub.local)(sAMAccountName=joao)(userPrincipalName=joao)(mail=joao)))",
            search.Filter);

        // upsertAdUser (Node de 30/11): conta achada pelo login do AD — nome, cargo e departamento do AD e o e-mail do AD (livre).
        var user = await UserAsync(_joao);
        Assert.Equal(("João Silva", "joao.silva@tecnoset.com.br", "joao", "Engenharia", "Analista", UserStatus.Ativo),
            (user.Name, user.Email, user.Login, user.Department, user.Position, user.Status));
        var sync = Assert.Single(await AuditAsync("atualizacao_usuario_ad_sync"));
        Assert.Equal((_joao, _joao, _joao), (sync.ActorUserId!.Value, sync.TargetUserId!.Value, sync.RecordId!.Value));
        Assert.Equal("""{"name":"João Silva","auth_type":"ad","position":"Analista","department":"Engenharia","email":"jo***@t***.com.br","ad_login":"joao","ad_email":"jo***@t***.com.br","matched_by":"login"}""",
            sync.NewValues);
        Assert.Equal("""{"name":"João (local)","email":"jo***@t***.com.br","login":"joao","position":"Antigo","department":"Antigo"}""", sync.OldValues);
        Assert.Single(await AuditAsync("login_sucesso"));
        Assert.Equal(1, await factory.WithDbAsync(db => db.RefreshTokens.CountAsync(t => t.UserId == _joao, Ct)));
    }

    [Fact]
    public async Task E_mail_e_login_do_AD_so_gravam_se_ninguem_mais_usar()
    {
        await ConfigureLdapAsync();
        await factory.WithDbAsync(async db =>
        {
            db.Users.Add(new User { Name = "Outra", Email = "joao.silva@tecnoset.com.br", Login = "outra", Status = UserStatus.Ativo });
            return await db.SaveChangesAsync(Ct);
        });
        factory.Ldap.Entries.Add(AdEntry());

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync()).Status);
        var user = await UserAsync(_joao);
        Assert.Equal(("João Silva", "joao@techub.com.br"), (user.Name, user.Email)); // e-mail do AD em uso por outro: fica o atual
        // A trilha leva o e-mail do AD em ad_email mesmo sem gravá-lo (Node de 30/11); "email" só entra quando é gravado.
        var newValues = Assert.Single(await AuditAsync("atualizacao_usuario_ad_sync")).NewValues!;
        Assert.DoesNotContain("\"email\":", newValues);
        Assert.Contains("\"ad_email\":\"jo***@t***.com.br\"", newValues);
    }

    [Fact]
    public async Task E_mail_de_conta_excluida_conta_como_ocupado()
    {
        await ConfigureLdapAsync();
        await factory.WithDbAsync(async db =>
        {
            db.Users.Add(new User { Name = "Excluída", Email = "joao.silva@tecnoset.com.br", Login = "antiga", Status = UserStatus.Inativo, DeletedAt = new DateTime(2026, 1, 1) });
            return await db.SaveChangesAsync(Ct);
        });
        factory.Ldap.Entries.Add(AdEntry());
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync()).Status);
        Assert.Equal("joao@techub.com.br", (await UserAsync(_joao)).Email); // o índice único vale também para a conta excluída
    }

    [Fact]
    public async Task Login_do_AD_diferente_do_cadastro_sincroniza_a_propria_conta_sem_criar_pendente()
    {
        // Item 91 (Node de 30/11): o cadastro local "jsilva" autentica no AD, mas o AD devolve outro login e outro e-mail — antes o upsertAdUser
        // não achava o cadastro e criava uma conta AD PENDENTE ("Credenciais inválidas."); agora sincroniza a própria conta do login, sem trocar login
        // nem e-mail (são o que a pessoa digita para entrar).
        await ConfigureLdapAsync();
        var jsilva = await factory.WithDbAsync(async db =>
        {
            var u = new User { Name = "J", Email = "jsilva@techub.com.br", Login = "jsilva", AuthType = UserAuthType.ActiveDirectory, Status = UserStatus.Ativo };
            db.Users.Add(u);
            await db.SaveChangesAsync(Ct);
            return u.Id;
        });
        await LinkAsync(jsilva);
        factory.Ldap.Entries.Add(FakeLdapConnector.Entry(UserDn, ("distinguishedName", UserDn), ("sAMAccountName", "joao.novo"),
            ("userPrincipalName", "joao.novo@techub.local"), ("displayName", "João Silva"), ("userAccountControl", "512"))); // sem e-mail no AD

        var (status, body) = await LoginAsync("jsilva");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(jsilva, body.GetProperty("data").GetProperty("user").GetProperty("id").GetInt32());
        Assert.False(await factory.WithDbAsync(db => db.Users.IgnoreQueryFilters().AnyAsync(u => u.Login == "joao.novo", Ct)));
        var user = await UserAsync(jsilva);
        Assert.Equal(("João Silva", "jsilva", "jsilva@techub.com.br"), (user.Name, user.Login, user.Email));
        var sync = Assert.Single(await AuditAsync("atualizacao_usuario_ad_sync"));
        Assert.Equal("""{"name":"João Silva","auth_type":"ad","position":null,"department":null,"ad_login":"joao.novo","ad_email":null,"matched_by":"local"}""",
            sync.NewValues);
        Assert.Empty(await AuditAsync("criacao_usuario_ad_auto"));
        Assert.Single(await AuditAsync("login_sucesso"));
    }

    [Fact]
    public async Task Login_do_AD_que_aponta_para_outra_conta_responde_409_AD_ACCOUNT_AMBIGUOUS_sem_gravar()
    {
        // O login do AD ("joao.silva") é de OUTRA conta (ex.: a PENDENTE duplicada que o Node antigo criava): dois cadastros possíveis — recusa clara.
        await ConfigureLdapAsync();
        var (jsilva, duplicada) = await factory.WithDbAsync(async db =>
        {
            var u = new User { Name = "J", Email = "jsilva@techub.com.br", Login = "jsilva", AuthType = UserAuthType.ActiveDirectory, Status = UserStatus.Ativo };
            var d = new User { Name = "Dup", Email = "dup@techub.local", Login = "joao.silva", AuthType = UserAuthType.ActiveDirectory, Status = UserStatus.Pendente };
            db.Users.AddRange(u, d);
            await db.SaveChangesAsync(Ct);
            return (u.Id, d.Id);
        });
        factory.Ldap.Entries.Add(AdEntry("joao.silva"));

        var (status, body) = await LoginAsync("jsilva");
        Assert.Equal(HttpStatusCode.Conflict, status);
        var error = body.AssertError("AD_ACCOUNT_AMBIGUOUS",
            "Há mais de um cadastro possível para este usuário do AD (o login e o e-mail do AD apontam para contas diferentes). Procure o administrador para corrigir o cadastro.");
        Assert.Equal(0, error.GetProperty("details").GetArrayLength());
        Assert.Equal("J", (await UserAsync(jsilva)).Name); // nada sincronizado
        Assert.Empty(await AuditAsync("atualizacao_usuario_ad_sync"));
        Assert.Equal(0, await factory.WithDbAsync(db => db.RefreshTokens.CountAsync(t => t.UserId == jsilva, Ct)));
        var falha = Assert.Single(await AuditAsync("falha_login_ad"));
        Assert.Equal(jsilva, falha.ActorUserId!.Value);
        Assert.Contains($$"""
            "code":"AD_ACCOUNT_AMBIGUOUS","reason":"Login e e-mail do AD apontam para cadastros diferentes.","adLogin":"joao.silva"
            """.Trim(), falha.OldValues);
        Assert.EndsWith($$"""
            "candidateUserIds":[{{jsilva}},{{duplicada}}]}
            """.Trim(), falha.OldValues);
    }

    public static TheoryData<string, int, string, string, string> Recusas => new()
    {
        { "senha", 401, "user_bind", "LDAP_INVALID_CREDENTIALS", "Usuário ou senha inválidos." },
        { "nao-encontrado", 404, "search", "LDAP_USER_NOT_FOUND", "Usuário não encontrado no Active Directory." },
        { "desabilitado", 403, "status_check", "LDAP_USER_DISABLED", "Usuário localizado no Active Directory, porém está desabilitado." },
        { "bloqueado", 403, "status_check", "LDAP_USER_LOCKED", "Usuário localizado no Active Directory, porém está bloqueado." },
        { "expirado", 403, "status_check", "LDAP_USER_RESTRICTED", "Usuário localizado no Active Directory, porém não está apto para autenticação." },
        { "conta-de-consulta", 503, "service_bind", "LDAP_SERVICE_BIND_FAILED", "Falha na autenticação da conta de consulta LDAP." },
        { "inacessivel", 503, "connect", "LDAP_CONNECTION_ERROR", "Não foi possível conectar ao servidor LDAP." },
        { "certificado", 503, "connect", "LDAP_CONNECTION_ERROR", LdapDirectoryService.UntrustedCertificate },
        { "pesquisa", 500, "search", "LDAP_OPERATION_ERROR", "Falha ao pesquisar usuário no Active Directory." },
        { "bind-usuario", 500, "user_bind", "LDAP_OPERATION_ERROR", "Falha ao validar credenciais do usuário no Active Directory." },
    };

    [Theory]
    [MemberData(nameof(Recusas))]
    public async Task Recusas_do_AD_fora_do_envelope_com_o_estagio_codigo_e_status_do_Node(string caso, int status, string stage, string code, string message)
    {
        await ConfigureLdapAsync();
        factory.Ldap.Entries.Add(caso switch
        {
            "desabilitado" => AdEntry(extra: ("userAccountControl", "514")),
            "bloqueado" => AdEntry(extra: ("lockoutTime", "133500000000000000")),
            "expirado" => AdEntry(extra: ("msDS-User-Account-Control-Computed", "8388608")),
            _ => AdEntry(),
        });
        switch (caso)
        {
            case "senha":
                factory.Ldap.BindFailure = (dn, _) => dn == UserDn
                    ? new LdapConnectorException(LdapErrorKind.Other, "80090308: LdapErr: DSID-0C09042A, comment: AcceptSecurityContext error, data 52e, v3839", null, 49)
                    : null;
                break;
            case "nao-encontrado": factory.Ldap.Entries.Clear(); break;
            case "conta-de-consulta": factory.Ldap.BindFailure = (dn, _) => dn == ServiceDn ? new LdapConnectorException(LdapErrorKind.Other, "acesso negado") : null; break;
            case "inacessivel": factory.Ldap.ConnectFailure = new LdapConnectorException(LdapErrorKind.Unreachable, "connect ECONNREFUSED"); break;
            case "certificado": factory.Ldap.ConnectFailure = new LdapConnectorException(LdapErrorKind.CertificateUntrusted, "falha no TLS"); break;
            case "pesquisa": factory.Ldap.SearchFailure = new LdapConnectorException(LdapErrorKind.Other, "Size Limit Exceeded"); break;
            case "bind-usuario": factory.Ldap.BindFailure = (dn, _) => dn == UserDn ? new LdapConnectorException(LdapErrorKind.Other, "Busy", null, 51) : null; break;
        }

        var response = await factory.CreateClient().PostJsonAsync("/api/auth/login", new { login = "joao", password = "Segredo#1" });
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal($$"""{"success":false,"stage":"{{stage}}","code":"{{code}}","message":{{JsonSerializer.Serialize(message, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })}}}""",
            await response.Content.ReadAsStringAsync(Ct));

        // Trilha falha_login_ad com o login digitado, o estágio, o código e o motivo; cadastro intocado e sem sessão.
        var trilha = Assert.Single(await AuditAsync("falha_login_ad"));
        Assert.Equal(("users", "ERROR", _joao), (trilha.Entity, trilha.Result, trilha.ActorUserId!.Value));
        Assert.StartsWith($$"""{"attemptedLogin":"joao","stage":"{{stage}}","code":"{{code}}","reason":""", trilha.OldValues);
        Assert.Equal("João (local)", (await UserAsync(_joao)).Name);
        Assert.Equal(0, await factory.WithDbAsync(db => db.RefreshTokens.CountAsync(t => t.UserId == _joao, Ct)));
    }

    [Fact]
    public async Task Configuracao_incompleta_e_URL_invalida()
    {
        // Sem URL: connect; sem base DN ou conta de consulta: service_bind — sem abrir conexão.
        var (status, body) = await LoginAsync();
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "LDAP_CONNECTION_ERROR", "connect"),
            (status, body.GetProperty("code").GetString(), body.GetProperty("stage").GetString()));
        await ConfigureLdapAsync(("LDAP_BASE_DN", ""));
        (status, body) = await LoginAsync();
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "LDAP_SERVICE_BIND_FAILED", "service_bind"),
            (status, body.GetProperty("code").GetString(), body.GetProperty("stage").GetString()));
        Assert.Empty(factory.Ldap.Connections);
        Assert.Equal(2, (await AuditAsync("falha_login_ad")).Count);

        // URL inválida (item 16, Node de 30/11 — tryCreateClient): falha "connect" LDAP_CONNECTION_ERROR com a mensagem de regra e a trilha de AD
        // (antes o erro do ldapjs chegava ao controller: 401 genérico, sem trilha).
        await factory.WithDbAsync(async db =>
        {
            (await db.SystemConfigs.SingleAsync(c => c.ConfigKey == "LDAP_URL", Ct)).ConfigValue = "http://dc01";
            (await db.SystemConfigs.SingleAsync(c => c.ConfigKey == "LDAP_BASE_DN", Ct)).ConfigValue = "DC=techub,DC=local";
            return await db.SaveChangesAsync(Ct);
        });
        (status, body) = await LoginAsync();
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "LDAP_CONNECTION_ERROR", "connect", "URL do servidor LDAP inválida. Use ldap://servidor:389 ou ldaps://servidor:636."),
            (status, body.GetProperty("code").GetString(), body.GetProperty("stage").GetString(), body.GetProperty("message").GetString()));
        Assert.Equal(3, (await AuditAsync("falha_login_ad")).Count);
        Assert.Empty(factory.Ldap.Connections);
    }

    [Fact]
    public async Task Conta_AD_que_nao_esta_ativa_nem_chega_ao_AD()
    {
        await ConfigureLdapAsync();
        await factory.WithDbAsync(async db =>
        {
            (await db.Users.SingleAsync(u => u.Id == _joao, Ct)).Status = UserStatus.Bloqueado;
            return await db.SaveChangesAsync(Ct);
        });
        var (status, body) = await LoginAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, status);
        body.AssertError("BAD_REQUEST", "Credenciais inválidas.");
        Assert.Empty(factory.Ldap.Connections);
    }
}
