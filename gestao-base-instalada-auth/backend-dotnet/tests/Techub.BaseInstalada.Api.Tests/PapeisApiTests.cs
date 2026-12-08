using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>Perfis e permissões (<c>/api/roles...</c> e <c>/api/permissions</c>), comparados ao RoleController do Node.</summary>
public sealed class PapeisApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await factory.GrantAdminAsync("papeis_permissoes");
        // Bloco B01 (AJ-USR-01): a passagem do Administrador sem empresa saiu; "admin" usa as rotas administrativas como administrador global.
        await factory.GrantGlobalAdminAsync(_s.Admin);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? bu = null) => factory.ClientFor(_s.Admin, "admin", bu);

    private static async Task<JsonElement> SendAsync(HttpClient client, HttpMethod method, string url, string? json, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(method, url);
        if (json is not null) request.Content = Http.Body(json);
        var response = await client.SendAsync(request, Ct);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private Task<List<AuditLog>> AuditAsync(string action) =>
        factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync(Ct));

    private Task<long> AddRoleAsync(string name, DateTime? deletedAt = null) => factory.WithDbAsync(async db =>
    {
        var role = new Role { Name = name, DeletedAt = deletedAt };
        db.Roles.Add(role);
        await db.SaveChangesAsync(Ct);
        return role.Id;
    });

    [Fact]
    public async Task Lista_e_cadastro_de_perfis()
    {
        var lista = (await SendAsync(Admin(), HttpMethod.Get, "/api/roles", null, HttpStatusCode.OK)).AssertSuccess("Perfis carregados.");
        Assert.Equal("""[{"id":1,"name":"Administrador","description":null},{"id":2,"name":"Operador","description":null}]""", lista.GetRawText());

        (await SendAsync(Admin(), HttpMethod.Post, "/api/roles", """{"description":"x"}""", HttpStatusCode.BadRequest))
            .AssertError("BAD_REQUEST", "Nome do perfil e obrigatorio.");
        // Nome em uso = 400 no campo; de perfil excluído = 409 no campo (itens 45–46, Node de 30/11).
        var emUso = (await SendAsync(Admin(), HttpMethod.Post, "/api/roles", """{"name":"Operador"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Já existe um perfil com este nome.");
        Assert.Equal("""[{"field":"name","message":"Já existe um perfil com este nome."}]""", emUso.GetProperty("details").GetRawText());
        await AddRoleAsync("Antigo", new DateTime(2026, 1, 1));
        var excluido = (await SendAsync(Admin(), HttpMethod.Post, "/api/roles", """{"name":"Antigo"}""", HttpStatusCode.Conflict))
            .AssertError("CONFLICT", "Este nome pertence a um perfil excluído e não pode ser reutilizado.");
        Assert.Equal("name", excluido.GetProperty("details")[0].GetProperty("field").GetString());
        (await SendAsync(Admin(), HttpMethod.Post, "/api/roles", """{"name":{"x":1}}""", HttpStatusCode.BadRequest))
            .AssertError("INVALID_JSON", "Payload JSON inválido.");

        var criado = (await SendAsync(Admin(_s.Bu1), HttpMethod.Post, "/api/roles", """{"name":"Técnico","description":"Campo"}""", HttpStatusCode.Created))
            .AssertSuccess("Perfil funcional criado com sucesso.");
        Assert.Equal(["id"], criado.Keys());
        var id = criado.GetProperty("id").GetInt64();
        (await SendAsync(Admin(), HttpMethod.Post, "/api/roles", """{"name":"Sem descrição"}""", HttpStatusCode.Created)).AssertSuccess("Perfil funcional criado com sucesso.");

        var trilha = await AuditAsync("alteracao_papel_permissao");
        Assert.Equal(2, trilha.Count);
        Assert.Equal(("roles", (int)id, _s.Bu1, """{"name":"Técnico","description":"Campo"}"""),
            (trilha[0].Entity, trilha[0].RecordId!.Value, trilha[0].BusinessUnitId!.Value, trilha[0].NewValues));
        Assert.Equal(((int?)null, """{"name":"Sem descrição"}"""), (trilha[1].BusinessUnitId, trilha[1].NewValues)); // sem cabeçalho = sem BU
        Assert.Null((await factory.WithDbAsync(db => db.Roles.SingleAsync(r => r.Name == "Sem descrição", Ct))).Description);
    }

    [Fact]
    public async Task Matriz_de_permissoes_agrupada_pelo_catalogo_do_Node()
    {
        var data = (await SendAsync(Admin(), HttpMethod.Get, "/api/permissions?role_id=1", null, HttpStatusCode.OK))
            .AssertSuccess("Permissoes do sistema carregadas.");
        Assert.Equal(["papeis_permissoes", "clientes", "projetos"], data.EnumerateArray().Select(p => p.GetProperty("module_name").GetString()));
        Assert.Equal("""{"id":1,"module_name":"clientes","description":"Permissoes de acesso ao modulo clientes","can_create":true,"can_read":true,"can_update":true,"can_delete":true,"parent_key":"outros","parent_label":"Outros","display_name":"clientes","sort_order":999}""",
            data[1].GetRawText());
        Assert.Equal(("administracao", "Administracao", "Papeis e Permissoes", 30), (data[0].GetProperty("parent_key").GetString(),
            data[0].GetProperty("parent_label").GetString(), data[0].GetProperty("display_name").GetString(), data[0].GetProperty("sort_order").GetInt32()));
        Assert.Equal("", data[2].GetProperty("description").GetString()); // a descrição vazia fica como está

        var operador = (await SendAsync(Admin(), HttpMethod.Get, "/api/permissions?role_id=2", null, HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal([false, true, false], operador.EnumerateArray().Select(p => p.GetProperty("can_read").GetBoolean()));

        // Sem role_id (ou ""): o catálogo, sem junção — uma linha por módulo, marcações falsas no fim (item 48, Node de 30/11).
        foreach (var query in new[] { "", "?role_id=" })
        {
            var catalogo = (await SendAsync(Admin(), HttpMethod.Get, $"/api/permissions{query}", null, HttpStatusCode.OK)).GetProperty("data");
            Assert.Equal(["papeis_permissoes", "clientes", "projetos"], catalogo.EnumerateArray().Select(p => p.GetProperty("module_name").GetString()));
            Assert.Equal("""{"id":1,"module_name":"clientes","description":"Permissoes de acesso ao modulo clientes","parent_key":"outros","parent_label":"Outros","display_name":"clientes","sort_order":999,"can_create":false,"can_read":false,"can_update":false,"can_delete":false}""",
                catalogo[1].GetRawText());
        }
        // role_id inválido = 400 no campo (antes: 0/NaN = sem filtro de perfil).
        foreach (var query in new[] { "?role_id=abc", "?role_id=0", "?role_id=3abc" })
        {
            var error = (await SendAsync(Admin(), HttpMethod.Get, $"/api/permissions{query}", null, HttpStatusCode.BadRequest))
                .AssertError("VALIDATION_ERROR", "Perfil inválido.");
            Assert.Equal("""[{"field":"role_id","message":"Perfil inválido."}]""", error.GetProperty("details").GetRawText());
        }
        var nenhum = (await SendAsync(Admin(), HttpMethod.Get, "/api/permissions?role_id=999", null, HttpStatusCode.OK)).GetProperty("data");
        Assert.All(nenhum.EnumerateArray(), p => Assert.False(p.GetProperty("can_read").GetBoolean()));

        // Linha de role_permissions excluída não marca a matriz do perfil (o join filtra rp.deleted_at).
        await factory.WithDbAsync(async db =>
        {
            foreach (var rp in db.RolePermissions.Where(rp => rp.RoleId == 2)) rp.DeletedAt = new DateTime(2026, 11, 1);
            return await db.SaveChangesAsync(Ct);
        });
        operador = (await SendAsync(Admin(), HttpMethod.Get, "/api/permissions?role_id=2", null, HttpStatusCode.OK)).GetProperty("data");
        Assert.All(operador.EnumerateArray(), p => Assert.False(p.GetProperty("can_read").GetBoolean()));
    }

    [Fact]
    public async Task Troca_da_matriz_apaga_e_grava_numa_transacao()
    {
        (await SendAsync(Admin(), HttpMethod.Put, "/api/roles/2/permissions", "{}", HttpStatusCode.BadRequest))
            .AssertError("BAD_REQUEST", "Lista de permissoes deve ser um array.");

        // Erros que no Node são do banco (permissão inexistente, item nulo, repetido, perfil inexistente): 400 com a mensagem da rota, nada muda.
        foreach (var (url, json) in new[]
                 {
                     ("/api/roles/2/permissions", """[{"permission_id":999,"can_read":true}]"""),
                     ("/api/roles/2/permissions", "[null]"),
                     ("/api/roles/2/permissions", """[{"permission_id":2},{"permission_id":"2"}]"""),
                     ("/api/roles/2/permissions", """[{"can_read":true}]"""),
                 })
            (await SendAsync(Admin(), HttpMethod.Put, url, json, HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "Erro ao atualizar permissoes.");
        Assert.Equal(1, await factory.WithDbAsync(db => db.RolePermissions.CountAsync(rp => rp.RoleId == 2, Ct)));

        (await SendAsync(Admin(_s.Bu1), HttpMethod.Put, "/api/roles/2/permissions",
                """[{"permission_id":"2","can_read":1,"can_update":"x","can_create":0,"token":"segredo"}]""", HttpStatusCode.OK))
            .AssertSuccess("Matriz de permissoes atualizada com sucesso.");
        var linhas = await factory.WithDbAsync(db => db.RolePermissions.Where(rp => rp.RoleId == 2).ToListAsync(Ct));
        var linha = Assert.Single(linhas);
        Assert.Equal((2, false, true, true, false), (linha.PermissionId, linha.CanCreate, linha.CanRead, linha.CanUpdate, linha.CanDelete));
        var trilha = Assert.Single(await AuditAsync("alteracao_papel_permissao"));
        Assert.Equal(("role_permissions", 2, _s.Bu1), (trilha.Entity, trilha.RecordId!.Value, trilha.BusinessUnitId!.Value));
        Assert.Equal("""{"permissionsList":[{"permission_id":"2","can_read":1,"can_update":"x","can_create":0,"token":"***MASKED***"}]}""", trilha.NewValues);

        // Id estrito e perfil conferido (item 47, Node de 30/11): "2abc" não apaga mais as permissões do perfil 2; perfil inexistente ou
        // excluído = 404 NOT_FOUND, antes mesmo de conferir a lista.
        foreach (var (url, json) in new[] { ("/api/roles/2abc/permissions", "[]"), ("/api/roles/999/permissions", "[]"), ("/api/roles/abc/permissions", "{}") })
            (await SendAsync(Admin(), HttpMethod.Put, url, json, HttpStatusCode.NotFound)).AssertError("NOT_FOUND", "Perfil funcional não encontrado.");
        var excluido = await AddRoleAsync("Excluído", new DateTime(2026, 1, 1));
        (await SendAsync(Admin(), HttpMethod.Put, $"/api/roles/{excluido}/permissions", "[]", HttpStatusCode.NotFound))
            .AssertError("NOT_FOUND", "Perfil funcional não encontrado.");
        Assert.Equal(1, await factory.WithDbAsync(db => db.RolePermissions.CountAsync(rp => rp.RoleId == 2, Ct)));
        Assert.Single(await AuditAsync("alteracao_papel_permissao"));
    }

    [Fact]
    public async Task Exclusao_protege_o_Administrador_e_perfis_com_usuarios()
    {
        (await SendAsync(Admin(), HttpMethod.Delete, "/api/roles/1", null, HttpStatusCode.BadRequest))
            .AssertError("BAD_REQUEST", "O perfil Administrador padrão é blindado e não pode ser excluído.");
        // 404 com o código NOT_FOUND (item 60, Node de 30/11; antes BAD_REQUEST), também para o id que não é inteiro positivo.
        foreach (var id in new[] { "999", "abc", "1.0" })
            (await SendAsync(Admin(), HttpMethod.Delete, $"/api/roles/{id}", null, HttpStatusCode.NotFound)).AssertError("NOT_FOUND", "Perfil funcional não encontrado.");
        var outroAdmin = await AddRoleAsync("ADMINISTRADOR");
        (await SendAsync(Admin(), HttpMethod.Delete, $"/api/roles/{outroAdmin}", null, HttpStatusCode.BadRequest))
            .AssertError("BAD_REQUEST", "O perfil Administrador é blindado e não pode ser excluído.");
        (await SendAsync(Admin(), HttpMethod.Delete, "/api/roles/2", null, HttpStatusCode.BadRequest))
            .AssertError("BAD_REQUEST", "Não é possível excluir o perfil porque existem usuários associados a ele.");

        var temporario = await AddRoleAsync("Temporário");
        (await SendAsync(Admin(), HttpMethod.Delete, $"/api/roles/{temporario}", null, HttpStatusCode.OK)).AssertSuccess("Perfil funcional excluído com sucesso.");
        Assert.NotNull((await factory.WithDbAsync(db => db.Roles.IgnoreQueryFilters().SingleAsync(r => r.Id == temporario, Ct))).DeletedAt);
        var trilha = Assert.Single(await AuditAsync("exclusao_papel_permissao"));
        Assert.Equal(("roles", (int)temporario, $$"""{"id":{{temporario}},"name":"Temporário"}""", (string?)null),
            (trilha.Entity, trilha.RecordId!.Value, trilha.OldValues, trilha.NewValues));
        (await SendAsync(Admin(), HttpMethod.Delete, $"/api/roles/{temporario}", null, HttpStatusCode.NotFound)).AssertError("NOT_FOUND", "Perfil funcional não encontrado.");
        Assert.DoesNotContain("Temporário", (await SendAsync(Admin(), HttpMethod.Get, "/api/roles", null, HttpStatusCode.OK)).GetRawText());
    }

    [Fact]
    public async Task Usuarios_do_perfil_com_a_BU_mesmo_excluida()
    {
        await factory.WithDbAsync(async db =>
        {
            db.UserBusinessUnits.Add(new UserBusinessUnit { UserId = _s.Ana, BusinessUnitId = _s.BuExcluida, RoleId = 2 });
            db.UserBusinessUnits.Add(new UserBusinessUnit { UserId = _s.Provisoria, BusinessUnitId = _s.Bu2, RoleId = 2, DeletedAt = new DateTime(2026, 1, 1) });
            return await db.SaveChangesAsync(Ct);
        });
        var data = (await SendAsync(Admin(), HttpMethod.Get, "/api/roles/2/users", null, HttpStatusCode.OK)).AssertSuccess("Usuários do perfil carregados.");
        Assert.Equal($$"""{"user_id":{{_s.Ana}},"user_name":"Usuário ana","user_email":"ana@techub.com.br","user_login":"ana","bu_id":{{_s.Bu1}},"bu_name":"Unidade Alfa","bu_code":"BU1"}""",
            data[0].GetRawText());
        Assert.Equal([_s.Bu1, _s.BuExcluida], data.EnumerateArray().Select(u => u.GetProperty("bu_id").GetInt32()));

        var admins = (await SendAsync(Admin(), HttpMethod.Get, "/api/roles/1/users", null, HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal([(_s.Admin, _s.Bu1), (_s.Admin, _s.Bu2), (_s.Felipe, _s.Bu1)],
            admins.EnumerateArray().Select(u => (u.GetProperty("user_id").GetInt32(), u.GetProperty("bu_id").GetInt32())));
        (await SendAsync(Admin(), HttpMethod.Get, "/api/roles/abc/users", null, HttpStatusCode.NotFound)).AssertError("NOT_FOUND", "Perfil funcional não encontrado.");
        Assert.Equal(0, (await SendAsync(Admin(), HttpMethod.Get, "/api/roles/999/users", null, HttpStatusCode.OK)).GetProperty("data").GetArrayLength());
    }
}
