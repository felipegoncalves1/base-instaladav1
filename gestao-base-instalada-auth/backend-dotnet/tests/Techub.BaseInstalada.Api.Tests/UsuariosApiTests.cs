using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Configuracoes;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Administração de usuários (<c>/api/users...</c>), comparada ao UserController/UserService do Node: autorização legada
/// <c>authorizePermission</c> (com a correção de segurança do ADR-022), listagem, detalhe, cadastro, perfil, situação, vínculo com BU e
/// exclusão, com as mensagens, códigos, trilhas e os defeitos reproduzidos.
/// </summary>
public sealed class UsuariosApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await factory.GrantAdminAsync("usuarios");
        // Bloco B01 (AJ-USR-01): a passagem do Administrador sem empresa saiu; "admin" usa as rotas administrativas como administrador global.
        await factory.GrantGlobalAdminAsync(_s.Admin);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Administrador (BU 1 e BU 2) sem o cabeçalho de BU, como a tela de configurações chama quando não há BU ativa.</summary>
    private HttpClient Admin(int? bu = null) => factory.ClientFor(_s.Admin, "admin", bu);

    private static async Task<JsonElement> SendAsync(HttpClient client, HttpMethod method, string url, string? json, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(method, url);
        if (json is not null) request.Content = Http.Body(json);
        var response = await client.SendAsync(request, Ct);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private Task<List<AuditLog>> AuditAsync(params string[] actions) =>
        factory.WithDbAsync(db => db.AuditLogs.Where(a => actions.Contains(a.Action)).OrderBy(a => a.Id).ToListAsync(Ct));

    private Task<User> UserAsync(int id) => factory.WithDbAsync(db => db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == id, Ct));

    private Task AddRefreshTokensAsync(int userId, int count) => factory.WithDbAsync(async db =>
    {
        for (var i = 0; i < count; i++)
            db.RefreshTokens.Add(new RefreshToken { UserId = userId, TokenHash = $"sha256:{userId}-{i}", ExpiresAt = DateTime.Now.AddDays(7) });
        return await db.SaveChangesAsync(Ct);
    });

    private Task<int> RefreshTokenCountAsync(int userId) => factory.WithDbAsync(db => db.RefreshTokens.CountAsync(t => t.UserId == userId, Ct));

    // ── Autorização legada (authorizePermission) ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Autorizacao_administrativa_sem_empresa_ativa_so_para_o_administrador_global_e_com_empresa_pelo_vinculo_e_pela_permissao()
    {
        // Sem empresa ativa (CTX-02): só o administrador global passa; o perfil Administrador numa empresa (felipe.teste) e os demais recebem o
        // 403 genérico, com a tentativa na trilha (violação de isolamento).
        // Mais de uma empresa disponível: a sessão sem empresa fica sem empresa (com uma só, ela seria assumida — CTX-01).
        await factory.LinkExtraCompanyAsync(_s.Felipe, "Administrador");
        await factory.LinkExtraCompanyAsync(_s.Ana);
        (await SendAsync(Admin(), HttpMethod.Get, "/api/users", null, HttpStatusCode.OK)).AssertSuccess("Usuários listados com sucesso.");
        var semEmpresa = (await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste"), HttpMethod.Get, "/api/users", null, HttpStatusCode.Forbidden))
            .AssertError("FORBIDDEN", "Você não possui permissão para executar esta ação neste módulo.");
        Assert.Equal("ACTIVE_BUSINESS_UNIT_REQUIRED", semEmpresa.GetProperty("details")[0].GetProperty("code").GetString());
        var ana = factory.ClientFor(_s.Ana, "ana");
        (await SendAsync(ana, HttpMethod.Get, "/api/users", null, HttpStatusCode.Forbidden))
            .AssertError("FORBIDDEN", "Você não possui permissão para executar esta ação neste módulo.");
        var tentativas = await AuditAsync("violacao_isolamento");
        Assert.Equal(2, tentativas.Count);
        Assert.All(tentativas, a => Assert.Equal("usuarios", a.Entity));
        Assert.Equal(_s.Felipe, tentativas[0].ActorUserId);
        await factory.WithDbAsync(async db =>
        {
            db.AuditLogs.RemoveRange(db.AuditLogs);
            return await db.SaveChangesAsync(Ct);
        });

        // Com empresa ativa: empresa sem vínculo sai do contexto (409); perfil sem linha do módulo = 403 ROLE_PERMISSION_NOT_FOUND; linha sem a
        // ação = 403 PERMISSION_DENIED + trilha.
        (await SendAsync(factory.ClientFor(_s.Ana, "ana", _s.Bu2), HttpMethod.Get, "/api/users", null, HttpStatusCode.Conflict))
            .AssertError("context_invalidated", "A empresa selecionada deixou de estar disponível para você. Selecione a empresa para continuar.");
        (await SendAsync(factory.ClientFor(_s.Ana, "ana", _s.Bu1), HttpMethod.Get, "/api/users", null, HttpStatusCode.Forbidden))
            .AssertError("ROLE_PERMISSION_NOT_FOUND", "Permissão não configurada para este perfil.");
        await factory.GrantAsync("Operador", false, false, true, false, "usuarios");
        (await SendAsync(factory.ClientFor(_s.Ana, "ana", _s.Bu1), HttpMethod.Get, "/api/users", null, HttpStatusCode.Forbidden))
            .AssertError("PERMISSION_DENIED", "Você não possui permissão para executar esta ação neste módulo.");
        Assert.Single(await AuditAsync("contexto_invalidado"));
        var negados = await AuditAsync("acesso_negado");
        Assert.Equal("usuarios", Assert.Single(negados).Entity);
        Assert.Contains("\"requiredAction\":\"read\"", negados[0].OldValues);

        // Módulo sem linha em permissions = 500 PERMISSION_MODULE_NOT_FOUND. O master não passa mais por ser master (AJ-USR-01): sem vínculo e sem
        // o privilégio não tem empresa disponível (a sessão é encerrada — CTX-01); com o privilégio, entra sem empresa.
        (await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Get, "/api/roles", null, HttpStatusCode.InternalServerError))
            .AssertError("PERMISSION_MODULE_NOT_FOUND", "Módulo de permissão não mapeado.");
        var master = await factory.WithDbAsync(async db =>
        {
            var user = new User { Name = "Master", Email = "master@techub.com.br", Login = "master", Status = UserStatus.Ativo };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            return user.Id;
        });
        (await SendAsync(factory.ClientFor(master, "master"), HttpMethod.Get, "/api/users", null, HttpStatusCode.Unauthorized))
            .AssertError("NO_COMPANY_AVAILABLE", "Não há empresa disponível para você. Entre em contato com o administrador.");
        await factory.GrantGlobalAdminAsync(master);
        (await SendAsync(factory.ClientFor(master, "master"), HttpMethod.Get, "/api/users", null, HttpStatusCode.OK)).AssertSuccess("Usuários listados com sucesso.");
    }

    [Fact]
    public async Task Seguranca_vinculo_excluido_nao_autoriza_mais_as_rotas_administrativas()
    {
        // No Node o authorizePermission não filtra deleted_at: o administrador removido das BUs continuava administrando (ADR-022).
        // ("admin" sem o privilégio de administrador global, para valer só o vínculo.) Sem nenhum vínculo vigente, não há empresa disponível:
        // a sessão é encerrada (CTX-01).
        await factory.GrantGlobalAdminAsync(_s.Admin, false);
        await factory.WithDbAsync(async db =>
        {
            foreach (var vinculo in db.UserBusinessUnits.Where(u => u.UserId == _s.Admin)) vinculo.DeletedAt = new DateTime(2026, 11, 1);
            return await db.SaveChangesAsync(Ct);
        });
        (await SendAsync(Admin(), HttpMethod.Get, "/api/users", null, HttpStatusCode.Unauthorized))
            .AssertError("NO_COMPANY_AVAILABLE", "Não há empresa disponível para você. Entre em contato com o administrador.");
        (await SendAsync(Admin(_s.Bu1), HttpMethod.Get, "/api/users", null, HttpStatusCode.Unauthorized))
            .AssertError("NO_COMPANY_AVAILABLE", "Não há empresa disponível para você. Entre em contato com o administrador.");

        // Perfil excluído e linha de permissão excluída também não autorizam (felipe.teste: Administrador na BU 1).
        await factory.WithDbAsync(async db =>
        {
            foreach (var rp in db.RolePermissions) rp.DeletedAt = new DateTime(2026, 11, 1);
            return await db.SaveChangesAsync(Ct);
        });
        (await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Get, "/api/users", null, HttpStatusCode.Forbidden))
            .AssertError("ROLE_PERMISSION_NOT_FOUND", "Permissão não configurada para este perfil.");
        await factory.WithDbAsync(async db =>
        {
            (await db.Roles.SingleAsync(r => r.Name == "Administrador", Ct)).DeletedAt = new DateTime(2026, 11, 1);
            return await db.SaveChangesAsync(Ct);
        });
        (await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Get, "/api/users", null, HttpStatusCode.Unauthorized))
            .AssertError("NO_COMPANY_AVAILABLE", "Não há empresa disponível para você. Entre em contato com o administrador.");
    }

    // ── GET /api/users ────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Lista_com_as_colunas_do_Node_filtros_e_paginacao_com_padrao_e_teto()
    {
        var page = (await SendAsync(Admin(), HttpMethod.Get, "/api/users", null, HttpStatusCode.OK)).AssertSuccess("Usuários listados com sucesso.");
        Assert.Equal(["data", "total", "page", "limit"], page.Keys());
        Assert.Equal((5, 1, 10), (page.GetProperty("total").GetInt32(), page.GetProperty("page").GetInt32(), page.GetProperty("limit").GetInt32()));
        var first = page.GetProperty("data")[0];
        Assert.Equal(["id", "name", "email", "login", "auth_type", "status", "department", "position", "created_at"], first.Keys());
        Assert.Equal("", first.GetProperty("position").GetString()); // sem o `|| null` do detalhe
        first.GetProperty("created_at").AssertIsoUtc();

        async Task<string[]> Logins(string query) =>
            (await SendAsync(Admin(), HttpMethod.Get, $"/api/users?{query}", null, HttpStatusCode.OK)).AssertSuccess("Usuários listados com sucesso.")
            .GetProperty("data").EnumerateArray().Select(u => u.GetProperty("login").GetString()!).ToArray();
        Assert.Equal(["bloqueado"], await Logins("status=BLOQUEADO"));
        Assert.Equal(["provisoria"], await Logins("query=provis"));
        Assert.Equal(["felipe.teste"], await Logins("query=felipe.teste%40techub"));
        Assert.Equal(["bloqueado", "provisoria"], await Logins("page=2&limit=2&query=techub")); // todos casam; por id

        // resolvePagination (Node de 30/11): inválido ou ≤ 0 = 1 e 10; limite com teto de 100; "2abc" não vale mais 2.
        async Task<(int Page, int Limit, int Count)> Pagina(string query)
        {
            var data = (await SendAsync(Admin(), HttpMethod.Get, $"/api/users?{query}", null, HttpStatusCode.OK)).GetProperty("data");
            return (data.GetProperty("page").GetInt32(), data.GetProperty("limit").GetInt32(), data.GetProperty("data").GetArrayLength());
        }
        Assert.Equal((2, 2, 2), await Pagina("page=2&limit=2"));
        Assert.Equal((1, 10, 5), await Pagina("page=0&limit=abc"));
        Assert.Equal((1, 4, 4), await Pagina("page=2abc&limit=4"));
        Assert.Equal((1, 10, 5), await Pagina("page=-1&limit=-5")); // antes: 400 (offset negativo no Knex)
        Assert.Equal((1, 100, 5), await Pagina("limit=1000000"));
        Assert.Equal((9, 10, 0), await Pagina("page=9"));
    }

    // ── GET /api/users/:id ────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Detalhe_e_o_contexto_do_usuario_e_id_estrito()
    {
        var data = (await SendAsync(Admin(), HttpMethod.Get, $"/api/users/{_s.Ana}", null, HttpStatusCode.OK)).AssertSuccess("Detalhes do usuário carregados.");
        Assert.Equal(["id", "name", "email", "login", "auth_type", "status", "department", "position", "created_at", "updated_at", "businessUnits",
            "activeBusinessUnit", "activeBusinessUnitId", "role", "permissions", "projects", "accessMode", "allowedProjectIds",
            "requiresBusinessUnitSelection", "selectionMode", "preferences", "photo", "isLocalAccount", "mustChangePassword", "isGlobalAdmin"], data.Keys());
        Assert.Equal("automatic", data.GetProperty("selectionMode").GetString()); // um vínculo só
        Assert.Equal(JsonValueKind.Null, data.GetProperty("position").ValueKind);   // "" vira null

        var multi = (await SendAsync(Admin(), HttpMethod.Get, $"/api/users/{_s.Admin}", null, HttpStatusCode.OK)).GetProperty("data");
        Assert.True(multi.GetProperty("requiresBusinessUnitSelection").GetBoolean());

        (await SendAsync(Admin(), HttpMethod.Get, "/api/users/999", null, HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "Usuário não encontrado.");
        // Id estrito (item 47): "12abc" não vale mais 12; texto, zero e fração = 400 "ID inválido.".
        foreach (var id in new[] { $"{_s.Ana}abc", "abc", "0", "1.5" })
            (await SendAsync(Admin(), HttpMethod.Get, $"/api/users/{id}", null, HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "ID inválido.");
    }

    // ── POST /api/users ───────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Cadastro_valida_na_ordem_do_Node_com_os_erros_nos_campos()
    {
        async Task Erro(string json, string code, string message, string? field = null, HttpStatusCode status = HttpStatusCode.BadRequest)
        {
            var error = (await SendAsync(Admin(), HttpMethod.Post, "/api/users", json, status)).AssertError(code, message);
            if (field is null) Assert.Equal(0, error.GetProperty("details").GetArrayLength());
            else Assert.Equal([((string?)field, (string?)message)], error.GetProperty("details").EnumerateArray()
                .Select(d => (d.GetProperty("field").GetString(), d.GetProperty("message").GetString())));
        }

        await Erro("""{"name":"X","email":"x@t.com","login":"x"}""", "BAD_REQUEST",
            "Campos obrigatórios ausentes (nome, e-mail, login e tipo de autenticação).");
        await Erro("""{"name":"X","email":"x@t.com","login":"x","auth_type":"ldap"}""", "VALIDATION_ERROR",
            "Tipo de autenticação inválido. Use local ou ad.", "auth_type");
        await Erro("""{"name":"X","email":"x@t.com","login":" Master ","auth_type":"ad"}""", "VALIDATION_ERROR", "O login \"master\" é reservado.", "login");
        await Erro("""{"name":"X","email":"ana@techub.com.br","login":"novo","auth_type":"local"}""", "VALIDATION_ERROR",
            "E-mail já está em uso por outro usuário.", "email");
        await Erro("""{"name":"X","email":"x@t.com","login":"ana","auth_type":"ad"}""", "VALIDATION_ERROR", "Login já está em uso por outro usuário.", "login");
        await factory.WithDbAsync(async db =>
        {
            db.Users.Add(new User { Name = "Antigo", Email = "antigo@t.com", Login = "antigo", DeletedAt = new DateTime(2026, 1, 1) });
            return await db.SaveChangesAsync(Ct);
        });
        await Erro("""{"name":"X","email":"antigo@t.com","login":"x","auth_type":"ad"}""", "CONFLICT",
            "Este e-mail pertence a um usuário excluído e não pode ser reutilizado.", "email", HttpStatusCode.Conflict);
        await Erro("""{"name":"X","email":"x@t.com","login":"antigo","auth_type":"ad"}""", "CONFLICT",
            "Este login pertence a um usuário excluído e não pode ser reutilizado.", "login", HttpStatusCode.Conflict);
        // "LOCAL" vira local (exige a senha); senha que não é texto vale "" (typeof === 'string').
        await Erro("""{"name":"X","email":"x@t.com","login":"x","auth_type":"LOCAL"}""", "VALIDATION_ERROR",
            "A senha é obrigatória para cadastro manual local.", "password");
        await Erro("""{"name":"X","email":"x@t.com","login":"x","auth_type":"local","password":12345678}""", "VALIDATION_ERROR",
            "A senha é obrigatória para cadastro manual local.", "password");
        // Política da troca de senha ("A senha …"), padrão forte; o "_" agora conta como caractere especial.
        await Erro("""{"name":"X","email":"x@t.com","login":"x","auth_type":"local","password":"semforca1"}""", "VALIDATION_ERROR",
            "A senha precisa ter uma letra maiúscula e um caractere especial (ex.: ! @ # $ %).", "password");
        // Vínculos: formato e alvos antes de gravar, no campo businessUnits.
        await Erro("""{"name":"X","email":"x@t.com","login":"x","auth_type":"ad","businessUnits":[{"business_unit_id":999,"role_id":1,"accessMode":"GLOBAL_BU"}]}""",
            "VALIDATION_ERROR", "Business Unit 999 não encontrada ou inativa.", "businessUnits");
        // AJ-USR-02: o vínculo nasce com a abrangência; em "Projetos selecionados", ao menos um Projeto.
        await Erro($$"""{"name":"X","email":"x@t.com","login":"x","auth_type":"ad","businessUnits":[{"business_unit_id":{{_s.Bu1}},"role_id":2}]}""",
            "VALIDATION_ERROR", "Escolha a abrangência: Todos os Projetos da empresa ou Projetos selecionados.", "businessUnits");
        await Erro($$"""{"name":"X","email":"x@t.com","login":"x","auth_type":"ad","businessUnits":[{"business_unit_id":{{_s.Bu1}},"role_id":2,"accessMode":"PROJECT_RESTRICTED","projectIds":[]}]}""",
            "VALIDATION_ERROR", "Selecione ao menos um Projeto ou escolha Todos os Projetos da empresa.", "businessUnits");
        await Erro("""{"name":"X","email":"x@t.com","login":"x","auth_type":"ad","businessUnits":[null]}""", "VALIDATION_ERROR",
            "Vínculo de Business Unit inválido.", "businessUnits");
        await Erro("""{"name":"X","email":"x@t.com","login":"x","auth_type":"ad","businessUnits":{"x":1}}""", "VALIDATION_ERROR",
            "businessUnits deve ser um array.", "businessUnits");
        await Erro($$"""{"name":"X","email":"x@t.com","login":"x","auth_type":"ad","businessUnits":[{"business_unit_id":{{_s.Bu1}},"role_id":2,"accessMode":"GLOBAL_BU"},{"businessUnitId":"{{_s.Bu1}}","roleId":1,"accessMode":"GLOBAL_BU"}]}""",
            "VALIDATION_ERROR", "Payload contém Business Units duplicadas.", "businessUnits");
        await Erro($$"""{"name":"X","email":"x@t.com","login":"x","auth_type":"ad","businessUnits":[{"business_unit_id":{{_s.Bu1}},"role_id":99,"accessMode":"GLOBAL_BU"}]}""",
            "VALIDATION_ERROR", "Papel 99 não encontrado.", "businessUnits");
        Assert.Equal(0, await factory.WithDbAsync(db => db.Users.CountAsync(u => u.Login == "x", Ct)));

        // Tipo errado no corpo (número no lugar de texto) e corpo que não é objeto: 400 INVALID_JSON.
        await Erro("""{"name":5,"email":"x@t.com","login":"x","auth_type":"ad"}""", "INVALID_JSON", "Payload JSON inválido.");
        await Erro("\"texto\"", "INVALID_JSON", "Payload JSON inválido.");
    }

    [Fact]
    public async Task Cadastro_local_com_senha_provisoria_vinculos_acesso_por_projeto_e_trilha_mascarada()
    {
        var data = (await SendAsync(Admin(_s.Bu1), HttpMethod.Post, "/api/users",
                $$"""{"name":"Nova Pessoa","email":"nova.pessoa@techub.com.br","login":"nova","auth_type":"local","password":"Senha@Forte1","position":"","businessUnits":[{"business_unit_id":"{{_s.Bu2}}","role_id":2,"access_mode":"GLOBAL_BU","extra":"x"},{"businessUnitId":{{_s.Bu1}},"roleId":"2","accessMode":"PROJECT_RESTRICTED","projectIds":[{{_s.ProjetoAtivo}},{{_s.ProjetoAtivo}}]}]}""",
                HttpStatusCode.Created))
            .AssertSuccess("Usuário criado com sucesso por administração direta.");
        Assert.Equal(["userId", "mustChangePassword"], data.Keys());
        Assert.True(data.GetProperty("mustChangePassword").GetBoolean());
        var id = data.GetProperty("userId").GetInt32();

        var user = await UserAsync(id);
        Assert.Equal((UserStatus.Ativo, UserAuthType.Local, true, null, null), (user.Status, user.AuthType, user.MustChangePassword, user.Position, user.Department));
        Assert.StartsWith("$2", user.PasswordHash);
        Assert.True(BCrypt.Net.BCrypt.Verify("Senha@Forte1", user.PasswordHash));
        var vinculos = await factory.WithDbAsync(db => db.UserBusinessUnits.Where(u => u.UserId == id).OrderBy(u => u.Id).ToListAsync(Ct));
        Assert.Equal([(_s.Bu2, 2L), (_s.Bu1, 2L)], vinculos.Select(v => (v.BusinessUnitId, v.RoleId)));
        // GLOBAL_BU ("Todos os Projetos da empresa") = uma linha sem projeto; PROJECT_RESTRICTED = uma por projeto, sem repetir.
        var acesso = await factory.WithDbAsync(db => db.UserProjectAccesses.Where(a => a.UserId == id).OrderBy(a => a.Id).ToListAsync(Ct));
        Assert.Equal([(_s.Bu2, (int?)null, "GLOBAL_BU", true), (_s.Bu1, (int?)_s.ProjetoAtivo, "PROJECT_RESTRICTED", true)],
            acesso.Select(a => (a.BusinessUnitId, a.ProjetoId, a.AccessType, a.Ativo)));

        // A conta nova entra com a senha provisória e cai na troca obrigatória.
        var login = await factory.CreateClient().PostAsync("/api/auth/login", Http.Body("""{"login":"nova","password":"Senha@Forte1"}"""), Ct);
        Assert.Equal(HttpStatusCode.Conflict, login.StatusCode);

        var trilha = Assert.Single(await AuditAsync("criacao_usuario"));
        Assert.Equal((_s.Admin, id, id, "users", _s.Bu1), (trilha.ActorUserId!.Value, trilha.TargetUserId!.Value, trilha.RecordId!.Value, trilha.Entity,
            trilha.BusinessUnitId!.Value));
        Assert.StartsWith("""{"name":"Nova Pessoa","email":"no***@t***.com.br","login":"nova","auth_type":"local","status":"ATIVO","position":"","businessUnits":[{"business_unit_id":""",
            trilha.NewValues);
        Assert.EndsWith(""""must_change_password":true}"""", trilha.NewValues);
        Assert.Null(trilha.OldValues);
    }

    [Fact]
    public async Task Cadastro_AD_sem_senha_e_politica_de_senha_da_troca()
    {
        var ad = (await SendAsync(Admin(), HttpMethod.Post, "/api/users", """{"name":"Rede","email":"rede@t.com","login":"rede","auth_type":"AD","password":"x"}""",
            HttpStatusCode.Created)).GetProperty("data");
        Assert.False(ad.GetProperty("mustChangePassword").GetBoolean());
        var user = await UserAsync(ad.GetProperty("userId").GetInt32());
        Assert.Equal((UserAuthType.ActiveDirectory, (string?)null, false), (user.AuthType, user.PasswordHash, user.MustChangePassword));
        Assert.Equal("""{"name":"Rede","email":"re***@*.com","login":"rede","auth_type":"ad","status":"ATIVO","must_change_password":false}""",
            Assert.Single(await AuditAsync("criacao_usuario")).NewValues); // tipo normalizado; position/department não enviados ficam fora

        // ENFORCE_STRONG_PASSWORD "TRUE" agora exige a forte (antes só "true" exato ligava); "false" = básica (letra e número), até 64.
        await factory.WithDbAsync(async db =>
        {
            db.SystemConfigs.Add(new SystemConfig { ConfigKey = "ENFORCE_STRONG_PASSWORD", ConfigValue = "TRUE" });
            return await db.SaveChangesAsync(Ct);
        });
        (await SendAsync(Admin(), HttpMethod.Post, "/api/users", """{"name":"B","email":"b@t.com","login":"b","auth_type":"local","password":"abcdefgh"}""",
            HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "A senha precisa ter uma letra maiúscula, um número e um caractere especial (ex.: ! @ # $ %).");
        await factory.WithDbAsync(async db =>
        {
            (await db.SystemConfigs.SingleAsync(c => c.ConfigKey == "ENFORCE_STRONG_PASSWORD", Ct)).ConfigValue = "false";
            return await db.SaveChangesAsync(Ct);
        });
        (await SendAsync(Admin(), HttpMethod.Post, "/api/users", """{"name":"B","email":"b@t.com","login":"b","auth_type":"local","password":"abcdefgh"}""",
            HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "A senha precisa ter um número.");
        (await SendAsync(Admin(), HttpMethod.Post, "/api/users", $$"""{"name":"B","email":"b@t.com","login":"b","auth_type":"local","password":"Aa1@{{new string('x', 70)}}"}""",
            HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "A senha pode ter no máximo 64 caracteres.");
        (await SendAsync(Admin(), HttpMethod.Post, "/api/users", """{"name":"B","email":"b@t.com","login":"b","auth_type":"local","password":"semregra1"}""",
            HttpStatusCode.Created)).AssertSuccess("Usuário criado com sucesso por administração direta.");
    }

    // ── PATCH /api/users/:id ──────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Perfil_grava_so_os_campos_enviados_com_a_trilha_mascarada_na_transacao()
    {
        (await SendAsync(Admin(_s.Bu1), HttpMethod.Patch, $"/api/users/{_s.Ana}",
                """{"name":"  Ana Souza ","email":"ana.souza@techub.com.br","login":"ana.souza","department":"  ","position":"Analista"}""", HttpStatusCode.OK))
            .AssertSuccess("Perfil do usuário atualizado com sucesso.");
        var user = await UserAsync(_s.Ana);
        Assert.Equal(("Ana Souza", "ana.souza@techub.com.br", "ana.souza", (string?)null, "Analista"),
            (user.Name, user.Email, user.Login, user.Department, user.Position));

        // AuditService.logWith (item 54): máscara, BU do cabeçalho e ids da requisição.
        var trilha = Assert.Single(await AuditAsync("edicao_usuario_manual"));
        Assert.Equal((_s.Admin, _s.Ana, _s.Ana, (int?)_s.Bu1, "127.0.0.1"),
            (trilha.ActorUserId!.Value, trilha.TargetUserId!.Value, trilha.RecordId!.Value, trilha.BusinessUnitId, trilha.IpAddress));
        Assert.False(string.IsNullOrEmpty(trilha.RequestId));
        Assert.Equal("""{"name":"Usuário ana","email":"an***@t***.com.br","login":"ana","department":"TI","position":null}""", trilha.OldValues);
        Assert.Equal("""{"name":"Ana Souza","email":"an***@t***.com.br","login":"ana.souza","department":null,"position":"Analista"}""", trilha.NewValues);

        // Só o departamento: não exige nome nem apaga o cargo (item 42).
        (await SendAsync(Admin(), HttpMethod.Patch, $"/api/users/{_s.Ana}", """{"department":"Suporte"}""", HttpStatusCode.OK))
            .AssertSuccess("Perfil do usuário atualizado com sucesso.");
        user = await UserAsync(_s.Ana);
        Assert.Equal(("Ana Souza", "Suporte", "Analista"), (user.Name, user.Department, user.Position));
        Assert.Equal("""{"department":"Suporte"}""", (await AuditAsync("edicao_usuario_manual"))[1].NewValues);

        // Nada enviado: sucesso sem gravar nem registrar.
        (await SendAsync(Admin(), HttpMethod.Patch, $"/api/users/{_s.Ana}", "{}", HttpStatusCode.OK)).AssertSuccess("Perfil do usuário atualizado com sucesso.");
        Assert.Equal(2, (await AuditAsync("edicao_usuario_manual")).Count);
    }

    [Fact]
    public async Task Perfil_valida_os_campos_enviados_AD_e_master()
    {
        async Task Erro(string id, string json, string message, string? field, string code = "VALIDATION_ERROR",
            HttpStatusCode status = HttpStatusCode.BadRequest)
        {
            var error = (await SendAsync(Admin(), HttpMethod.Patch, $"/api/users/{id}", json, status)).AssertError(code, message);
            if (field is not null) Assert.Equal(field, error.GetProperty("details")[0].GetProperty("field").GetString());
        }

        var ana = _s.Ana.ToString(System.Globalization.CultureInfo.InvariantCulture);
        await Erro(ana, """{"name":" "}""", "Nome é obrigatório para usuários manuais.", "name");
        await Erro(ana, """{"email":null}""", "E-mail é obrigatório para usuários manuais.", "email");
        await Erro(ana, """{"email":"admin@techub.com.br"}""", "E-mail já está em uso por outro usuário.", "email");
        await Erro(ana, """{"login":" "}""", "Login é obrigatório para usuários manuais.", "login");
        await Erro(ana, """{"login":"admin"}""", "Login já está em uso por outro usuário.", "login");
        await Erro(ana, """{"login":"MASTER"}""", "O login \"master\" é reservado.", "login");
        await Erro("999", """{"name":"Ana"}""", "Usuário não encontrado.", null);
        await Erro("7abc", """{"name":"Ana"}""", "ID inválido.", null);

        var (ad, master) = await factory.WithDbAsync(async db =>
        {
            var rede = new User { Name = "Rede", Email = "rede@t.com", Login = "rede", AuthType = UserAuthType.ActiveDirectory, Status = UserStatus.Ativo };
            var m = new User { Name = "Master", Email = "master@t.com", Login = "master", Status = UserStatus.Ativo };
            db.Users.AddRange(rede, m);
            db.Users.Add(new User { Name = "Excluído", Email = "excluido@t.com", Login = "excluido", DeletedAt = new DateTime(2026, 1, 1) });
            await db.SaveChangesAsync(Ct);
            return (rede.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), m.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        });
        // E-mail de usuário excluído: 409 no campo.
        await Erro(ana, """{"email":"excluido@t.com"}""", "Este e-mail pertence a um usuário excluído e não pode ser reutilizado.", "email", "CONFLICT",
            HttpStatusCode.Conflict);

        // AD: nome/e-mail/login = 400 com um detalhe por campo; departamento e cargo gravam (o que a tela envia).
        var error = (await SendAsync(Admin(), HttpMethod.Patch, $"/api/users/{ad}", """{"name":"Outro","login":"x","department":"TI"}""",
            HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "Nome, e-mail e login de usuários AD vêm da rede e não podem ser alterados.");
        Assert.Equal(["name", "login"], error.GetProperty("details").EnumerateArray().Select(d => d.GetProperty("field").GetString()));
        (await SendAsync(Admin(), HttpMethod.Patch, $"/api/users/{ad}", """{"department":" Engenharia ","position":"Gerente"}""", HttpStatusCode.OK))
            .AssertSuccess("Perfil do usuário atualizado com sucesso.");
        var rede = await UserAsync(int.Parse(ad, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(("Rede", "Engenharia", "Gerente"), (rede.Name, rede.Department, rede.Position));

        // Login do master não muda (nem de caixa); o mesmo login e o nome passam (item 53).
        await Erro(master, """{"login":"root"}""", "O login da conta master não pode ser alterado.", "login");
        await Erro(master, """{"login":"Master"}""", "O login da conta master não pode ser alterado.", "login");
        (await SendAsync(Admin(), HttpMethod.Patch, $"/api/users/{master}", """{"name":"Administrador Master","login":"master"}""", HttpStatusCode.OK))
            .AssertSuccess("Perfil do usuário atualizado com sucesso.");
        Assert.Equal(2, (await AuditAsync("edicao_usuario_manual")).Count);
    }

    // ── PATCH /api/users/:id/status ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Situacao_normalizada_encerra_as_sessoes_e_protege_o_master_e_a_propria_conta()
    {
        await AddRefreshTokensAsync(_s.Ana, 2);
        (await SendAsync(Admin(), HttpMethod.Patch, $"/api/users/{_s.Ana}/status", "{}", HttpStatusCode.BadRequest))
            .AssertError("BAD_REQUEST", "Status é obrigatório.");
        foreach (var status in new[] { "\"SUSPENSO\"", "2", "true", "{}" })
        {
            var error = (await SendAsync(Admin(), HttpMethod.Patch, $"/api/users/{_s.Ana}/status", $$"""{"status":{{status}}}""", HttpStatusCode.BadRequest))
                .AssertError("VALIDATION_ERROR", "Status inválido. Use ATIVO, BLOQUEADO, INATIVO ou PENDENTE.");
            Assert.Equal("status", error.GetProperty("details")[0].GetProperty("field").GetString());
        }
        (await SendAsync(Admin(), HttpMethod.Patch, "/api/users/999/status", """{"status":"ATIVO"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Usuário não encontrado.");
        (await SendAsync(Admin(), HttpMethod.Patch, "/api/users/x/status", """{"status":"ATIVO"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "ID inválido.");

        // "bloqueado" grava BLOQUEADO e agora encerra as sessões (item 56).
        (await SendAsync(Admin(_s.Bu1), HttpMethod.Patch, $"/api/users/{_s.Ana}/status", """{"status":"bloqueado"}""", HttpStatusCode.OK))
            .AssertSuccess("Status do usuário atualizado.");
        Assert.Equal(UserStatus.Bloqueado, (await UserAsync(_s.Ana)).Status);
        Assert.Equal(0, await RefreshTokenCountAsync(_s.Ana));
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientFor(_s.Ana, "ana").GetAsync("/api/auth/me", Ct)).StatusCode);
        var trilha = Assert.Single(await AuditAsync("bloqueio_inativacao"));
        Assert.Equal(("""{"status":"ATIVO"}""", """{"status":"BLOQUEADO"}""", (int?)_s.Bu1), (trilha.OldValues, trilha.NewValues, trilha.BusinessUnitId));

        // Própria conta e master (item 51): 400 no campo, nada gravado; o master pode voltar a ATIVO.
        (await SendAsync(Admin(), HttpMethod.Patch, $"/api/users/{_s.Admin}/status", """{"status":"BLOQUEADO"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Você não pode alterar a situação da sua própria conta.");
        var master = await factory.WithDbAsync(async db =>
        {
            var user = new User { Name = "Master", Email = "master@t.com", Login = "master", Status = UserStatus.Bloqueado };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            return user.Id;
        });
        (await SendAsync(Admin(), HttpMethod.Patch, $"/api/users/{master}/status", """{"status":"INATIVO"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "A situação da conta master não pode ser alterada.");
        (await SendAsync(Admin(), HttpMethod.Patch, $"/api/users/{master}/status", """{"status":"ativo"}""", HttpStatusCode.OK))
            .AssertSuccess("Status do usuário atualizado.");
        Assert.Equal((UserStatus.Ativo, UserStatus.Ativo), ((await UserAsync(master)).Status, (await UserAsync(_s.Admin)).Status));
        Assert.Equal(2, (await AuditAsync("bloqueio_inativacao")).Count);
    }

    // ── POST /api/users/:id/business-units ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Vinculo_conferido_volta_o_usuario_para_pendente_e_encerra_as_sessoes()
    {
        await AddRefreshTokensAsync(_s.Ana, 1);
        async Task Erro(string id, string json, string code, string message, string? field = null)
        {
            var error = (await SendAsync(Admin(), HttpMethod.Post, $"/api/users/{id}/business-units", json, HttpStatusCode.BadRequest)).AssertError(code, message);
            if (field is not null) Assert.Equal(field, error.GetProperty("details")[0].GetProperty("field").GetString());
        }
        var ana = _s.Ana.ToString(System.Globalization.CultureInfo.InvariantCulture);
        await Erro(ana, """{"business_unit_id":2}""", "BAD_REQUEST", "Business Unit e Papel são obrigatórios.");
        await Erro("abc", """{"business_unit_id":2,"role_id":2}""", "VALIDATION_ERROR", "ID inválido.");
        await Erro(ana, """{"business_unit_id":"5abc","role_id":2}""", "VALIDATION_ERROR", "Business Unit inválida.", "business_unit_id");
        await Erro(ana, """{"business_unit_id":2,"role_id":1.5}""", "VALIDATION_ERROR", "Perfil inválido.", "role_id");
        await Erro("999", """{"business_unit_id":2,"role_id":2}""", "VALIDATION_ERROR", "Usuário não encontrado.");
        await Erro(ana, $$"""{"business_unit_id":{{_s.BuExcluida}},"role_id":2}""", "VALIDATION_ERROR", "Business Unit não encontrada ou inativa.", "business_unit_id");
        await Erro(ana, $$"""{"business_unit_id":{{_s.Bu2}},"role_id":99}""", "VALIDATION_ERROR", "Perfil funcional não encontrado.", "role_id");
        // A própria conta voltaria a PENDENTE (item 51).
        await Erro(_s.Admin.ToString(System.Globalization.CultureInfo.InvariantCulture), $$"""{"business_unit_id":{{_s.Bu2}},"role_id":2}""",
            "VALIDATION_ERROR", "Você não pode alterar o vínculo da sua própria conta: ela voltaria para PENDENTE e você perderia o acesso.");
        Assert.Empty(await AuditAsync("alteracao_business_unit_autorizada", "alteracao_papel_permissao"));

        (await SendAsync(Admin(), HttpMethod.Post, $"/api/users/{_s.Ana}/business-units", $$"""{"business_unit_id":"{{_s.Bu2}}","role_id":"2"}""", HttpStatusCode.OK))
            .AssertSuccess("Associação de Business Unit efetuada com sucesso.");
        Assert.Equal(UserStatus.Pendente, (await UserAsync(_s.Ana)).Status);
        Assert.Equal(0, await RefreshTokenCountAsync(_s.Ana));
        var vinculo = await factory.WithDbAsync(db => db.UserBusinessUnits.SingleAsync(u => u.UserId == _s.Ana && u.BusinessUnitId == _s.Bu2, Ct));

        var trilha = await AuditAsync("alteracao_business_unit_autorizada", "usuario_retorno_pendente_pos_vinculo", "alteracao_papel_permissao");
        Assert.Equal(["alteracao_business_unit_autorizada", "usuario_retorno_pendente_pos_vinculo"], trilha.Select(t => t.Action));
        Assert.Equal(("user_business_units", vinculo.Id, (string?)null, $$"""{"business_unit_id":{{_s.Bu2}},"role_id":2}"""),
            (trilha[0].Entity, trilha[0].RecordId!.Value, trilha[0].OldValues, trilha[0].NewValues));
        Assert.Equal(("users", _s.Ana, """{"status":"ATIVO"}""", """{"status":"PENDENTE"}"""),
            (trilha[1].Entity, trilha[1].RecordId!.Value, trilha[1].OldValues, trilha[1].NewValues));

        // Vínculo existente: troca o perfil (mesmo igual) e, já pendente, não registra de novo o retorno.
        (await SendAsync(Admin(), HttpMethod.Post, $"/api/users/{_s.Ana}/business-units", $$"""{"business_unit_id":{{_s.Bu2}},"role_id":1}""", HttpStatusCode.OK))
            .AssertSuccess("Associação de Business Unit efetuada com sucesso.");
        var troca = Assert.Single(await AuditAsync("alteracao_papel_permissao"));
        Assert.Equal((vinculo.Id, """{"role_id":2}""", """{"role_id":1}"""), (troca.RecordId!.Value, troca.OldValues, troca.NewValues));
        Assert.Single(await AuditAsync("usuario_retorno_pendente_pos_vinculo"));
    }

    [Fact]
    public async Task Vinculo_da_conta_master_nao_volta_a_pendente_nem_encerra_sessoes()
    {
        var master = await factory.WithDbAsync(async db =>
        {
            var user = new User { Name = "Master", Email = "master@t.com", Login = "Master", Status = UserStatus.Ativo };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            return user.Id;
        });
        await AddRefreshTokensAsync(master, 1);
        (await SendAsync(Admin(), HttpMethod.Post, $"/api/users/{master}/business-units", $$"""{"business_unit_id":{{_s.Bu1}},"role_id":1}""", HttpStatusCode.OK))
            .AssertSuccess("Associação de Business Unit efetuada com sucesso.");
        Assert.Equal((UserStatus.Ativo, 1), ((await UserAsync(master)).Status, await RefreshTokenCountAsync(master)));
        Assert.Empty(await AuditAsync("usuario_retorno_pendente_pos_vinculo"));
        Assert.Single(await AuditAsync("alteracao_business_unit_autorizada"));
    }

    // ── DELETE /api/users/:id ─────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Exclusao_logica_com_vinculos_acesso_por_projeto_e_sessoes_e_protecao_do_master_e_de_si_mesmo()
    {
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 22, 15, 0, TimeSpan.FromHours(-3)));
        await AddRefreshTokensAsync(_s.Ana, 2);
        await factory.RestrictProjectsAsync(_s.Ana, _s.Bu1, _s.ProjetoAtivo);
        (await SendAsync(Admin(), HttpMethod.Delete, $"/api/users/{_s.Admin}", null, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Este usuário não pode ser excluído.");
        var master = await factory.WithDbAsync(async db =>
        {
            var user = new User { Name = "Master", Email = "master@t.com", Login = " MASTER", Status = UserStatus.Ativo };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            return user.Id;
        });
        (await SendAsync(Admin(), HttpMethod.Delete, $"/api/users/{master}", null, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Este usuário não pode ser excluído."); // o master é reconhecido sem caixa (item 53)
        (await SendAsync(Admin(), HttpMethod.Delete, "/api/users/1.0", null, HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "ID inválido.");

        (await SendAsync(Admin(), HttpMethod.Delete, $"/api/users/{_s.Ana}", null, HttpStatusCode.OK)).AssertSuccess("Usuário excluído com sucesso.");
        var user = await UserAsync(_s.Ana);
        Assert.Equal((UserStatus.Inativo, new DateTime(2026, 11, 30, 22, 15, 0)), (user.Status, user.DeletedAt!.Value));
        Assert.Equal(0, await factory.WithDbAsync(db => db.UserBusinessUnits.CountAsync(u => u.UserId == _s.Ana, Ct)));
        Assert.Equal(0, await RefreshTokenCountAsync(_s.Ana));
        // Acesso por projeto também sai (item 58): deleted_at e ativo = false.
        var acesso = await factory.WithDbAsync(db => db.UserProjectAccesses.IgnoreQueryFilters()
            .Where(a => a.UserId == _s.Ana && a.AccessType == "PROJECT_RESTRICTED").ToListAsync(Ct));
        Assert.Equal(2, acesso.Count);
        Assert.All(acesso, a => Assert.Equal((false, new DateTime(2026, 11, 30, 22, 15, 0)), (a.Ativo, a.DeletedAt!.Value)));
        var trilha = Assert.Single(await AuditAsync("exclusao_usuario"));
        Assert.Equal("""{"name":"Usuário ana","email":"an***@t***.com.br","login":"ana","auth_type":"local","status":"ATIVO"}""", trilha.OldValues);
        Assert.Equal("""{"deleted_at":"2026-12-01T01:15:00.000Z","status":"INATIVO"}""", trilha.NewValues);

        (await SendAsync(Admin(), HttpMethod.Delete, $"/api/users/{_s.Ana}", null, HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "Usuário não encontrado.");
        (await SendAsync(Admin(), HttpMethod.Get, "/api/users", null, HttpStatusCode.OK)).GetProperty("data").GetProperty("data").EnumerateArray()
            .Select(u => u.GetProperty("id").GetInt32()).ToList().ForEach(id => Assert.NotEqual(_s.Ana, id));
    }
}
