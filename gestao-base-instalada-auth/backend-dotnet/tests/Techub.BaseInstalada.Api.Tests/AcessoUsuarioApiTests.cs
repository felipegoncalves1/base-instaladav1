using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Acesso do usuário por BU e por projeto (<c>/api/v1/admin/users/:userId/access</c> e <c>/api/v1/admin/projects-by-bu/:buId</c>),
/// comparado ao UserAccessService do Node.
/// </summary>
public sealed class AcessoUsuarioApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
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

    private HttpClient Admin(int? bu = null) => factory.ClientFor(_s.Admin, "admin", bu);

    private static async Task<JsonElement> SendAsync(HttpClient client, HttpMethod method, string url, string? json, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(method, url);
        if (json is not null) request.Content = Http.Body(json);
        var response = await client.SendAsync(request, Ct);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private Task<JsonElement> PutAccessAsync(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        SendAsync(Admin(_s.Bu1), HttpMethod.Put, $"/api/v1/admin/users/{_s.Ana}/access", json, status);

    private Task<List<AuditLog>> ScopeAuditAsync() =>
        factory.WithDbAsync(db => db.AuditLogs.Where(a => a.TargetUserId == _s.Ana).OrderBy(a => a.Id).ToListAsync(Ct));

    /// <summary>Vínculo atual sem abrangência (sem nenhuma linha de acesso a Projeto — o caso do relatório da AJ-USR-02).</summary>
    private Task ClearAnaAccessAsync() => factory.WithDbAsync(async db =>
    {
        db.UserProjectAccesses.RemoveRange(db.UserProjectAccesses.Where(a => a.UserId == _s.Ana));
        return await db.SaveChangesAsync(Ct);
    });

    private Task<List<UserProjectAccess>> ActiveProjectAccessAsync() =>
        factory.WithDbAsync(db => db.UserProjectAccesses.Where(a => a.UserId == _s.Ana && a.Ativo).OrderBy(a => a.Id).ToListAsync(Ct));

    [Fact]
    public async Task Leitura_do_acesso_com_modo_projetos_e_resumo_das_permissoes()
    {
        var data = (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/admin/users/{_s.Ana}/access", null, HttpStatusCode.OK))
            .AssertSuccess("Acesso do usuário carregado.");
        Assert.Equal(["user", "businessUnits", "availableRoles", "availableBusinessUnits"], data.Keys());
        Assert.Equal($$"""{"id":{{_s.Ana}},"name":"Usuário ana","email":"ana@techub.com.br","login":"ana","status":"ATIVO","auth_type":"local"}""",
            data.GetProperty("user").GetRawText());
        var bu = Assert.Single(data.GetProperty("businessUnits").EnumerateArray());
        Assert.Equal(["businessUnitId", "businessUnitName", "roleId", "roleName", "accessMode", "projectIds", "projects", "permissionsSummary"], bu.Keys());
        Assert.Equal(("Unidade Alfa", "Operador", "GLOBAL_BU", 0), (bu.GetProperty("businessUnitName").GetString(), bu.GetProperty("roleName").GetString(),
            bu.GetProperty("accessMode").GetString(), bu.GetProperty("projectIds").GetArrayLength())); // "Todos os Projetos da empresa"
        Assert.Equal("""{"module_name":"clientes","description":"Permissoes de acesso ao modulo clientes","can_create":false,"can_read":true,"can_update":false,"can_delete":false}""",
            bu.GetProperty("permissionsSummary")[0].GetRawText());
        Assert.Equal(["clientes", "projetos", "usuarios"], bu.GetProperty("permissionsSummary").EnumerateArray().Select(p => p.GetProperty("module_name").GetString()));
        Assert.Equal("""[{"id":1,"name":"Administrador"},{"id":2,"name":"Operador"}]""", data.GetProperty("availableRoles").GetRawText());
        Assert.Equal($$"""[{"id":{{_s.Bu1}},"name":"Unidade Alfa","code":"BU1"},{"id":{{_s.Bu2}},"name":"Unidade Beta","code":"BU2"}]""",
            data.GetProperty("availableBusinessUnits").GetRawText()); // sem a BU excluída

        // AJ-USR-02: sem nenhuma linha de acesso a Projeto, a abrangência vem nula (não é mais GLOBAL_BU por compatibilidade).
        await ClearAnaAccessAsync();
        bu = (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/admin/users/{_s.Ana}/access", null, HttpStatusCode.OK)).GetProperty("data")
            .GetProperty("businessUnits")[0];
        Assert.Equal(JsonValueKind.Null, bu.GetProperty("accessMode").ValueKind);

        // PROJECT_RESTRICTED: os projetos do acesso pelo nome (sem conferir a situação do projeto, como o Node).
        await factory.RestrictProjectsAsync(_s.Ana, _s.Bu1, _s.ProjetoInativo, _s.ProjetoAtivo);
        bu = (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/admin/users/{_s.Ana}/access", null, HttpStatusCode.OK)).GetProperty("data")
            .GetProperty("businessUnits")[0];
        Assert.Equal("PROJECT_RESTRICTED", bu.GetProperty("accessMode").GetString());
        Assert.Equal($"[{_s.ProjetoAtivo},{_s.ProjetoInativo}]", bu.GetProperty("projectIds").GetRawText());
        Assert.Equal($$"""{"id":{{_s.ProjetoAtivo}},"codigo_projeto":"PRJ-1","nome_projeto":"Projeto Ativo"}""", bu.GetProperty("projects")[0].GetRawText());

        (await SendAsync(Admin(), HttpMethod.Get, "/api/v1/admin/users/999/access", null, HttpStatusCode.NotFound)).AssertError("NOT_FOUND", "Usuário não encontrado.");
        foreach (var id in new[] { "abc", $"{_s.Ana}abc", "0" }) // id estrito (item 47): "12abc" não vale mais 12
            (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/admin/users/{id}/access", null, HttpStatusCode.NotFound)).AssertError("NOT_FOUND", "Usuário não encontrado.");
    }

    [Fact]
    public async Task Gravacao_valida_tudo_antes_na_ordem_com_os_erros_nos_campos()
    {
        await ClearAnaAccessAsync();
        (await PutAccessAsync("{}", HttpStatusCode.BadRequest)).AssertError("BAD_REQUEST", "businessUnits deve ser um array.");
        (await SendAsync(Admin(), HttpMethod.Put, "/api/v1/admin/users/999/access", """{"businessUnits":[]}""", HttpStatusCode.NotFound))
            .AssertError("NOT_FOUND", "Usuário não encontrado.");
        (await SendAsync(Admin(), HttpMethod.Put, "/api/v1/admin/users/9x/access", """{"businessUnits":[]}""", HttpStatusCode.NotFound))
            .AssertError("NOT_FOUND", "Usuário não encontrado.");

        async Task Erro(string items, string message, string field)
        {
            var error = (await PutAccessAsync($$"""{"businessUnits":{{items}}}""", HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", message);
            Assert.Equal([((string?)field, (string?)message)], error.GetProperty("details").EnumerateArray()
                .Select(d => (d.GetProperty("field").GetString(), d.GetProperty("message").GetString())));
        }

        // Formato (normalizeBuAccessConfigs), antes de qualquer consulta: accessMode obrigatório e da lista (item 43); ids estritos; projetos.
        await Erro($$"""[{"businessUnitId":{{_s.Bu1}},"roleId":2}]""", "Escolha a abrangência: Todos os Projetos da empresa ou Projetos selecionados.", "accessMode");
        await Erro($$"""[{"businessUnitId":{{_s.Bu1}},"roleId":2,"accessMode":"project_restricted","projectIds":[{{_s.ProjetoOutraBu}}]}]""",
            "Modo de acesso inválido. Use GLOBAL_BU ou PROJECT_RESTRICTED.", "accessMode");
        await Erro("""[{"roleId":2,"accessMode":"GLOBAL_BU"}]""", "Business Unit é obrigatória.", "businessUnitId"); // antes: 500 "Undefined binding(s)"
        await Erro("""[{"businessUnitId":null,"roleId":2,"accessMode":"GLOBAL_BU"}]""", "Business Unit é obrigatória.", "businessUnitId");
        await Erro("""[{"businessUnitId":1.5,"roleId":2,"accessMode":"GLOBAL_BU"}]""", "Business Unit inválida.", "businessUnitId");
        await Erro($$"""[{"businessUnitId":{{_s.Bu1}},"accessMode":"GLOBAL_BU"}]""", "Perfil é obrigatório.", "roleId");
        await Erro($$"""[{"businessUnitId":{{_s.Bu1}},"roleId":"2x","accessMode":"GLOBAL_BU"}]""", "Perfil inválido.", "roleId");
        await Erro("""["x"]""", "Vínculo de Business Unit inválido.", "businessUnits");
        await Erro($$"""[{"businessUnitId":{{_s.Bu1}},"roleId":2,"accessMode":"PROJECT_RESTRICTED","projectIds":[1,"a"]}]""", "Lista de projetos inválida.", "projectIds");
        await Erro($$"""[{"businessUnitId":{{_s.Bu1}},"roleId":2,"accessMode":"GLOBAL_BU"},{"businessUnitId":"{{_s.Bu1}}","roleId":1,"accessMode":"GLOBAL_BU"}]""",
            "Payload contém Business Units duplicadas.", "businessUnits");

        // Alvos no banco (assertAccessTargets), item a item na ordem.
        await Erro("""[{"businessUnitId":999,"roleId":2,"accessMode":"GLOBAL_BU"}]""", "Business Unit 999 não encontrada ou inativa.", "businessUnitId");
        await Erro($$"""[{"businessUnitId":{{_s.BuExcluida}},"roleId":2,"accessMode":"GLOBAL_BU"}]""", $"Business Unit {_s.BuExcluida} não encontrada ou inativa.",
            "businessUnitId");
        await Erro($$"""[{"businessUnitId":{{_s.Bu1}},"roleId":99,"accessMode":"GLOBAL_BU"}]""", "Papel 99 não encontrado.", "roleId");
        await Erro($$"""[{"businessUnitId":{{_s.Bu1}},"roleId":2,"accessMode":"PROJECT_RESTRICTED","projectIds":[]}]""",
            "Selecione ao menos um Projeto ou escolha Todos os Projetos da empresa.", "projectIds");
        await Erro($$"""[{"businessUnitId":{{_s.Bu1}},"roleId":2,"accessMode":"PROJECT_RESTRICTED"}]""",
            "Selecione ao menos um Projeto ou escolha Todos os Projetos da empresa.", "projectIds");
        await Erro($$"""[{"businessUnitId":{{_s.Bu1}},"roleId":2,"accessMode":"PROJECT_RESTRICTED","projectIds":[999]}]""", "Projeto 999 não encontrado.", "projectIds");
        await Erro($$"""[{"businessUnitId":{{_s.Bu1}},"roleId":2,"accessMode":"PROJECT_RESTRICTED","projectIds":[{{_s.ProjetoOutraBu}}]}]""",
            $"Projeto {_s.ProjetoOutraBu} não pertence à BU \"Unidade Alfa\". Operação cross-BU não permitida.", "projectIds");
        await Erro($$"""[{"businessUnitId":{{_s.Bu1}},"roleId":2,"accessMode":"GLOBAL_BU"},{"businessUnitId":{{_s.Bu2}},"roleId":99,"accessMode":"GLOBAL_BU"}]""",
            "Papel 99 não encontrado.", "roleId");

        Assert.Empty(await ScopeAuditAsync());
        Assert.Empty(await ActiveProjectAccessAsync());
    }

    [Fact]
    public async Task Gravacao_refaz_vinculos_perfis_e_acesso_por_projeto_com_a_trilha_do_Node()
    {
        await ClearAnaAccessAsync(); // vínculo sem abrangência: a primeira gravação define o escopo
        (await PutAccessAsync($$"""{"businessUnits":[{"businessUnitId":{{_s.Bu1}},"roleId":2,"accessMode":"GLOBAL_BU","projectIds":[{{_s.ProjetoAtivo}}]},{"businessUnitId":"{{_s.Bu2}}","roleId":1,"accessMode":"PROJECT_RESTRICTED","projectIds":[{{_s.ProjetoOutraBu}},"{{_s.ProjetoOutraBu}}"]}]}"""))
            .AssertSuccess("Acesso do usuário atualizado com sucesso.");

        var trilha = await ScopeAuditAsync();
        Assert.Equal(["definicao_escopo_projeto", "alteracao_business_unit_autorizada", "definicao_escopo_projeto"], trilha.Select(t => t.Action));
        // Valores normalizados (ids numéricos; projetos só no restrito, sem repetir), com a BU do cabeçalho e os ids da requisição (logWith).
        Assert.Equal(("user_project_access", (int?)null, $$"""{"business_unit_id":{{_s.Bu1}},"access_mode":"GLOBAL_BU","project_ids":[]}"""),
            (trilha[0].Entity, trilha[0].RecordId, trilha[0].NewValues));
        Assert.Equal($$"""{"business_unit_id":{{_s.Bu2}},"role_id":1}""", trilha[1].NewValues);
        Assert.Equal($$"""{"business_unit_id":{{_s.Bu2}},"access_mode":"PROJECT_RESTRICTED","project_ids":[{{_s.ProjetoOutraBu}}]}""",
            trilha[2].NewValues);
        Assert.All(trilha, t => Assert.Equal((_s.Admin, (int?)_s.Bu1, true), (t.ActorUserId!.Value, t.BusinessUnitId, t.RequestId is { Length: > 0 })));
        var acesso = await ActiveProjectAccessAsync();
        Assert.Equal([("GLOBAL_BU", _s.Bu1, (int?)null), ("PROJECT_RESTRICTED", _s.Bu2, _s.ProjetoOutraBu)],
            acesso.Select(a => (a.AccessType, a.BusinessUnitId, a.ProjetoId))); // projeto repetido entra uma vez
        Assert.Equal(UserStatus.Ativo, (await factory.WithDbAsync(db => db.Users.SingleAsync(u => u.Id == _s.Ana, Ct))).Status);

        // Só a BU 2, agora global e com outro perfil: a BU 1 sai (vínculo e acesso excluídos logicamente).
        (await PutAccessAsync($$"""{"businessUnits":[{"businessUnitId":{{_s.Bu2}},"roleId":2,"accessMode":"GLOBAL_BU"}]}""")).AssertSuccess("Acesso do usuário atualizado com sucesso.");
        trilha = (await ScopeAuditAsync()).Skip(3).ToList();
        Assert.Equal(["alteracao_papel_permissao", "alteracao_escopo_projeto", "remocao_business_unit"], trilha.Select(t => t.Action));
        Assert.Equal(($$"""{"business_unit_id":{{_s.Bu2}},"role_id":1}""", $$"""{"business_unit_id":{{_s.Bu2}},"role_id":2}"""), (trilha[0].OldValues, trilha[0].NewValues));
        Assert.Equal(($$"""{"business_unit_id":{{_s.Bu2}},"access_mode":"PROJECT_RESTRICTED"}""", $$"""{"business_unit_id":{{_s.Bu2}},"access_mode":"GLOBAL_BU","project_ids":[]}"""),
            (trilha[1].OldValues, trilha[1].NewValues));
        Assert.Equal(("user_business_units", $$"""{"business_unit_id":{{_s.Bu1}},"role_id":2}""", (string?)null), (trilha[2].Entity, trilha[2].OldValues, trilha[2].NewValues));
        acesso = await ActiveProjectAccessAsync();
        Assert.Equal([("GLOBAL_BU", _s.Bu2, (int?)null)], acesso.Select(a => (a.AccessType, a.BusinessUnitId, a.ProjetoId)));
        var vinculos = await factory.WithDbAsync(db => db.UserBusinessUnits.Where(u => u.UserId == _s.Ana).ToListAsync(Ct));
        Assert.Equal([(_s.Bu2, 2L)], vinculos.Select(v => (v.BusinessUnitId, v.RoleId)));

        // Mesmo modo de novo: nenhuma trilha de escopo (o Node só registra quando o modo muda).
        (await PutAccessAsync($$"""{"businessUnits":[{"businessUnitId":{{_s.Bu2}},"roleId":2,"accessMode":"GLOBAL_BU"}]}""")).AssertSuccess("Acesso do usuário atualizado com sucesso.");
        Assert.Equal(6, (await ScopeAuditAsync()).Count);
    }

    [Fact]
    public async Task Projetos_ativos_da_BU_da_rota_com_busca()
    {
        async Task<string[]> Codigos(string url, HttpClient? client = null) =>
            (await SendAsync(client ?? Admin(), HttpMethod.Get, url, null, HttpStatusCode.OK)).AssertSuccess("Projetos listados.")
            .EnumerateArray().Select(p => p.GetProperty("codigo_projeto").GetString()!).ToArray();

        var data = (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/admin/projects-by-bu/{_s.Bu1}", null, HttpStatusCode.OK)).AssertSuccess("Projetos listados.");
        Assert.Equal($$"""[{"id":{{_s.ProjetoAtivo}},"codigo_projeto":"PRJ-1","nome_projeto":"Projeto Ativo"}]""", data.GetRawText()); // sem o INATIVO
        Assert.Equal(["PRJ-3"], await Codigos($"/api/v1/admin/projects-by-bu/{_s.Bu2}", Admin(_s.Bu1))); // a BU da rota, não a do cabeçalho
        Assert.Equal(["PRJ-1"], await Codigos($"/api/v1/admin/projects-by-bu/{_s.Bu1}?search=%20PRJ-1%20"));
        Assert.Empty(await Codigos($"/api/v1/admin/projects-by-bu/{_s.Bu1}?search=zzz"));
        Assert.Equal(["PRJ-1"], await Codigos($"/api/v1/admin/projects-by-bu/{_s.Bu1}?search=%20%20"));
        foreach (var id in new[] { "abc", $"{_s.Bu1}x", "0" }) // id estrito: 400 "ID inválido." (antes, lista vazia)
            (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/admin/projects-by-bu/{id}", null, HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "ID inválido.");
    }
}
