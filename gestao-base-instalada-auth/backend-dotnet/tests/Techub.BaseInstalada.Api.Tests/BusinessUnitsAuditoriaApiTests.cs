using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Business Units (<c>/api/business-units</c> e a rota pública <c>/api/auth/business-units</c>) e consulta da trilha (<c>/api/audit-logs</c>),
/// comparadas ao BuController, à rota inline do <c>routes/index.ts</c> e ao AuditController do Node.
/// </summary>
public sealed class BusinessUnitsAuditoriaApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await factory.GrantAdminAsync("business_units", "auditoria");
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

    // ── Business Units ────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Lista_de_Business_Units_para_vincular_usuarios_e_sem_o_cadastro_antigo()
    {
        // Bloco B01 (EMP-04): business_units saiu do catálogo; a lista (vincular usuários) exige a leitura de "usuarios".
        await factory.GrantAdminAsync("usuarios");
        var lista = (await SendAsync(Admin(), HttpMethod.Get, "/api/business-units", null, HttpStatusCode.OK)).AssertSuccess("Business Units carregadas.");
        Assert.Equal($$"""[{"id":{{_s.Bu1}},"name":"Unidade Alfa","code":"BU1"},{"id":{{_s.Bu2}},"name":"Unidade Beta","code":"BU2"}]""", lista.GetRawText());
        (await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Get, "/api/business-units", null, HttpStatusCode.OK))
            .AssertSuccess("Business Units carregadas.");
        (await SendAsync(factory.ClientFor(_s.Ana, "ana", _s.Bu1), HttpMethod.Get, "/api/business-units", null, HttpStatusCode.Forbidden))
            .AssertError("ROLE_PERMISSION_NOT_FOUND", "Permissão não configurada para este perfil.");

        // O cadastro antigo deu lugar às Empresas (/api/v1/empresas, só do administrador global).
        var post = await Admin().PostAsync("/api/business-units", Http.Body("""{"name":"Nova","code":"BU3"}"""), Ct);
        Assert.True(post.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed, post.StatusCode.ToString());
    }

    [Fact]
    public async Task Rota_publica_de_Business_Units_fora_do_envelope_e_sem_autenticacao()
    {
        var response = await factory.CreateClient().GetAsync("/api/auth/business-units", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.JsonAsync();
        Assert.Equal(["success", "data"], json.Keys());
        Assert.True(json.GetProperty("success").GetBoolean());
        // AJ-USR-02: só o código e o nome das empresas Ativas (sem CNPJ, Razão Social nem o id), pelo nome.
        Assert.Equal("""[{"code":"BU1","name":"Unidade Alfa"},{"code":"BU2","name":"Unidade Beta"}]""", json.GetProperty("data").GetRawText());

        // Empresa Bloqueada não aparece; empresa Ativa com CNPJ e Razão Social: só o código e o nome.
        await factory.WithDbAsync(async db =>
        {
            var bu2 = await db.BusinessUnits.SingleAsync(b => b.Id == _s.Bu2, Ct);
            bu2.Status = EmpresaStatus.Bloqueada;
            var bu1 = await db.BusinessUnits.SingleAsync(b => b.Id == _s.Bu1, Ct);
            bu1.Cnpj = "11222333000181";
            bu1.RazaoSocial = "Unidade Alfa Ltda";
            return await db.SaveChangesAsync(Ct);
        });
        var restrita = await (await factory.CreateClient().GetAsync("/api/auth/business-units", Ct)).JsonAsync();
        Assert.Equal("""[{"code":"BU1","name":"Unidade Alfa"}]""", restrita.GetProperty("data").GetRawText());
    }

    // ── Auditoria ─────────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task<(int Antigo, int Login, int Edicao, int Sistema)> SeedAuditAsync() => await factory.WithDbAsync(async db =>
    {
        var excluido = new User { Name = "Pessoa Excluída", Email = "excluida@t.com", Login = "excluida", DeletedAt = new DateTime(2026, 1, 1) };
        db.Users.Add(excluido);
        await db.SaveChangesAsync(Ct);
        AuditLog Log(string action, DateTime when, int? actor, int? target = null, string? oldValues = null, string? newValues = null, int? bu = null,
            string? ip = null) => new()
        {
            Action = action, Entity = "users", Result = "SUCCESS", ActorUserId = actor, TargetUserId = target, BusinessUnitId = bu, RecordId = target,
            IpAddress = ip, UserAgent = "Mozilla", RequestId = "req_1", CorrelationId = "corr_1", OldValues = oldValues, NewValues = newValues, CreatedAt = when,
        };
        var antigo = Log("login_sucesso", new DateTime(2026, 11, 1, 8, 0, 0), _s.Ana, ip: "::ffff:10.0.0.5");
        var login = Log("login_falha", new DateTime(2026, 11, 2, 9, 0, 0), null, newValues: "null", bu: _s.Bu2);
        var edicao = Log("edicao_usuario_manual", new DateTime(2026, 11, 3, 10, 0, 0), _s.Admin, excluido.Id,
            """{"email":"joao.silva@techub.com.br","password":"x"}""", "\"{\\\"cpf\\\":\\\"12345678909\\\"}\"", bu: _s.Bu1, ip: "::1");
        var sistema = Log("tarefa_sistema", new DateTime(2026, 11, 3, 10, 0, 0), 0, newValues: "false");
        db.AuditLogs.AddRange(antigo, login, edicao, sistema);
        await db.SaveChangesAsync(Ct);
        return (antigo.Id, login.Id, edicao.Id, sistema.Id);
    });

    private async Task<JsonElement> LogsAsync(string query = "", HttpStatusCode status = HttpStatusCode.OK)
    {
        var json = await SendAsync(Admin(), HttpMethod.Get, $"/api/audit-logs{query}", null, status);
        return status == HttpStatusCode.OK ? json.AssertSuccess("Logs de auditoria carregados com sucesso.") : json;
    }

    private static int[] Ids(JsonElement page) => page.GetProperty("data").EnumerateArray().Select(e => e.GetProperty("id").GetInt32()).ToArray();

    [Fact]
    public async Task Trilha_de_todas_as_BUs_com_nomes_ip_normalizado_e_valores_mascarados()
    {
        var (antigo, login, edicao, sistema) = await SeedAuditAsync();
        var page = await LogsAsync();
        Assert.Equal(["data", "total", "page", "limit"], page.Keys());
        Assert.Equal((4, 1, 20), (page.GetProperty("total").GetInt32(), page.GetProperty("page").GetInt32(), page.GetProperty("limit").GetInt32()));
        Assert.Equal([sistema, edicao, login, antigo], Ids(page)); // mais recente primeiro; empate pelo id

        var item = page.GetProperty("data")[1];
        Assert.Equal(["id", "actor_user_id", "target_user_id", "action", "entity", "record_id", "result", "ip_address", "user_agent", "request_id",
            "correlation_id", "old_values", "new_values", "created_at", "actor_name", "target_name"], item.Keys());
        Assert.Equal(("Usuário admin", "Pessoa Excluída", "127.0.0.1"), (item.GetProperty("actor_name").GetString(),
            item.GetProperty("target_name").GetString(), item.GetProperty("ip_address").GetString())); // alvo excluído também tem nome
        Assert.Equal("""{"email":"jo***@t***.com.br","password":"***MASKED***"}""", item.GetProperty("old_values").GetRawText());
        Assert.Equal("""{"cpf":"*********09"}""", item.GetProperty("new_values").GetRawText()); // texto JSON dentro do JSON: JSON.parse de novo
        item.GetProperty("created_at").AssertIsoUtc();

        var semAutor = page.GetProperty("data")[2];
        Assert.Equal(("Sistema", "", JsonValueKind.Null, JsonValueKind.Null), (semAutor.GetProperty("actor_name").GetString(), semAutor.GetProperty("target_name").GetString(),
            semAutor.GetProperty("old_values").ValueKind, semAutor.GetProperty("new_values").ValueKind)); // JSON null = null
        Assert.Equal("Sistema", page.GetProperty("data")[0].GetProperty("actor_name").GetString()); // autor 0 = sem autor
        Assert.Equal(JsonValueKind.Null, page.GetProperty("data")[0].GetProperty("new_values").ValueKind); // false = valor "falso" → null
        Assert.Equal("10.0.0.5", page.GetProperty("data")[3].GetProperty("ip_address").GetString());
    }

    [Fact]
    public async Task Filtros_e_paginacao_como_o_Node()
    {
        var (antigo, login, edicao, sistema) = await SeedAuditAsync();
        Assert.Equal([antigo], Ids(await LogsAsync($"?user_id={_s.Ana}")));
        Assert.Equal([antigo], Ids(await LogsAsync($"?user_id={_s.Ana}abc"))); // o MySQL converte "1abc" em 1 na comparação
        Assert.Equal([sistema], Ids(await LogsAsync("?user_id=abc")));         // "abc" vale 0 (só o registro com autor 0)
        Assert.Empty(Ids(await LogsAsync("?user_id=1.5")));                    // não inteiro: nunca casa com a coluna inteira
        Assert.Equal([login, antigo], Ids(await LogsAsync("?action=login_")));  // LIKE sem escapar o "_"
        Assert.Equal([sistema, edicao, login], Ids(await LogsAsync("?date_from=2026-11-02")));
        Assert.Equal([antigo], Ids(await LogsAsync("?date_to=2026-11-02"))); // "2026-11-02" = meia-noite
        Assert.Equal([sistema, edicao, login, antigo], Ids(await LogsAsync("?date_from=ontem")));

        var segunda = await LogsAsync("?page=2&limit=3");
        Assert.Equal([antigo], Ids(segunda));
        Assert.Equal((4, 2, 3), (segunda.GetProperty("total").GetInt32(), segunda.GetProperty("page").GetInt32(), segunda.GetProperty("limit").GetInt32()));
        // resolvePagination (item 49, Node de 30/11): página/limite inválidos ou ≤ 0 = 1 e 20; limite com teto de 100.
        async Task<(int Count, int Page, int Limit)> Pagina(string query)
        {
            var page = await LogsAsync(query);
            return (Ids(page).Length, page.GetProperty("page").GetInt32(), page.GetProperty("limit").GetInt32());
        }
        Assert.Equal((0, 2, 20), await Pagina("?page=2&limit=abc")); // antes: sem LIMIT (a trilha inteira) e limit null
        Assert.Equal((4, 1, 20), await Pagina("?limit=0"));
        Assert.Equal((2, 1, 2), await Pagina("?page=x&limit=2"));
        Assert.Equal((4, 1, 20), await Pagina("?page=0"));            // antes: 400 (offset negativo no Knex)
        Assert.Equal((4, 1, 20), await Pagina("?limit=-1"));
        Assert.Equal((4, 1, 100), await Pagina("?limit=1000000"));
        Assert.Equal([sistema, edicao], Ids(await LogsAsync("?page=x&limit=2")));
    }
}
