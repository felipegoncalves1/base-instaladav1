using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ativos;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Favoritos, tela Início, dashboard da Base Instalada e os lookups estáticos (areas/cargos/departamentos), comparados ao
/// FavoritesController/Service, HomeController/Service, DashboardController/Service e LookupController do Node.
/// </summary>
public sealed class PainelApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    /// <summary>29/11/2026 22:30 em São Paulo (o "hoje" do CURDATE() da Início é 29/11).</summary>
    private static readonly DateTimeOffset Instante = new(2026, 11, 30, 1, 30, 0, TimeSpan.Zero);

    private CicloSeed _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        factory.Time.Set(Instante);
    }

    public ValueTask DisposeAsync()
    {
        factory.Time.Set(null);
        return ValueTask.CompletedTask;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private static async Task<JsonElement> GetAsync(HttpClient client, string url, HttpStatusCode status = HttpStatusCode.OK)
    {
        var response = await client.GetAsync(url, Ct);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private static async Task<JsonElement> PostAsync(HttpClient client, string url, string json, HttpStatusCode status)
    {
        var response = await client.PostAsync(url, Http.Body(json), Ct);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    // ── Favoritos ────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Favorito_alterna_inclusao_e_remocao_com_trilha_e_BU()
    {
        const string body = """{"key":"clientes","label":"Clientes","route":"/clientes","moduleName":"clientes","icon":"users"}""";
        var adicionado = (await PostAsync(Admin(), "/api/v1/favorites/toggle", body, HttpStatusCode.OK)).AssertSuccess("Favorito adicionado.");
        Assert.Equal(["added", "favorite"], adicionado.Keys());
        var favorito = adicionado.GetProperty("favorite");
        Assert.Equal(["id", "type", "key", "label", "route", "icon", "module_name", "sort_order"], favorito.Keys());
        Assert.Equal(("MENU", "clientes", "users", 0), (favorito.GetProperty("type").GetString(), favorito.GetProperty("module_name").GetString(),
            favorito.GetProperty("icon").GetString(), favorito.GetProperty("sort_order").GetInt32()));

        var lista = (await GetAsync(Admin(), "/api/v1/favorites")).AssertSuccess("Favoritos listados.");
        Assert.Equal(favorito.GetRawText(), Assert.Single(lista.EnumerateArray()).GetRawText());

        var removido = (await PostAsync(Admin(), "/api/v1/favorites/toggle", body, HttpStatusCode.OK)).AssertSuccess("Favorito removido.");
        Assert.Equal("""{"added":false,"favorite":null}""", removido.GetRawText());
        Assert.Empty((await GetAsync(Admin(), "/api/v1/favorites")).AssertSuccess("Favoritos listados.").EnumerateArray());

        var trilha = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Entity == "user_favorites").OrderBy(a => a.Id).ToListAsync(Ct));
        Assert.Equal(["favorito_adicionado", "favorito_removido"], trilha.Select(a => a.Action));
        Assert.Equal("""{"type":"MENU","key":"clientes","label":"Clientes","route":"/clientes"}""", trilha[0].NewValues);
        Assert.Equal("""{"type":"MENU","key":"clientes","label":"Clientes"}""", trilha[1].OldValues);
        Assert.Equal((_s.Base.Bu1, _s.Base.Admin, favorito.GetProperty("id").GetInt32()), (trilha[1].BusinessUnitId!.Value, trilha[1].ActorUserId!.Value,
            trilha[1].RecordId!.Value));
        var gravado = await factory.WithDbAsync(db => db.UserFavorites.IgnoreQueryFilters().SingleAsync(Ct));
        Assert.Equal((false, true), (gravado.IsActive, gravado.DeletedAt is not null)); // exclusão lógica
    }

    [Fact]
    public async Task Favorito_valida_campos_permissao_do_modulo_e_tipo()
    {
        var url = "/api/v1/favorites/toggle";
        var faltando = (await PostAsync(Admin(), url, """{"key":"x","route":"/x"}""", HttpStatusCode.BadRequest))
            .AssertError("BAD_REQUEST", "key, label e route são obrigatórios.");
        Assert.Empty(faltando.GetProperty("details").EnumerateArray());
        (await PostAsync(Admin(), url, """{"key":"w","label":"Webhooks","route":"/webhooks","moduleName":"webhooks"}""", HttpStatusCode.Forbidden))
            .AssertError("FORBIDDEN", "Permissão negada para favoritar o módulo \"webhooks\".");

        // validateFavoritePayload (Node, 30/11): 400 no campo, antes da permissão do módulo (antes: erro de banco → 500).
        async Task Invalido(string json, string field, string message)
        {
            var error = (await PostAsync(Admin(), url, json, HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", message);
            Assert.Equal($$"""[{"field":"{{field}}","message":"{{message}}"}]""", error.GetProperty("details").GetRawText());
        }
        await Invalido("""{"type":"OUTRO","key":"w","label":"W","route":"/w","moduleName":"webhooks"}""", "type",
            "Tipo de favorito inválido. Use: MENU, ACTION, FILTER.");
        await Invalido("""{"type":"filter","key":"w","label":"W","route":"/w"}""", "type", "Tipo de favorito inválido. Use: MENU, ACTION, FILTER.");
        await Invalido("""{"type":5,"key":"w","label":"W","route":"/w"}""", "type", "Tipo de favorito inválido. Use: MENU, ACTION, FILTER.");
        await Invalido("""{"key":7,"label":"W","route":"/w"}""", "key", "key deve ser texto.");
        await Invalido($$"""{"key":"{{new string('k', 101)}}","label":"W","route":"/w"}""", "key", "key deve ter no máximo 100 caracteres.");
        await Invalido($$"""{"key":"k","label":"{{new string('l', 201)}}","route":"/w"}""", "label", "label deve ter no máximo 200 caracteres.");
        await Invalido($$"""{"key":"k","label":"L","route":"{{new string('r', 501)}}"}""", "route", "route deve ter no máximo 500 caracteres.");
        await Invalido("""{"key":"k","label":"L","route":"/r","icon":true}""", "icon", "icon deve ser texto.");
        await Invalido($$"""{"key":"k","label":"L","route":"/r","icon":"{{new string('i', 101)}}"}""", "icon", "icon deve ter no máximo 100 caracteres.");
        await Invalido("""{"key":"k","label":"L","route":"/r","moduleName":{"a":1}}""", "moduleName", "moduleName deve ser texto.");
        await Invalido($$"""{"key":"k","label":"L","route":"/r","moduleName":"{{new string('m', 101)}}"}""", "moduleName",
            "moduleName deve ter no máximo 100 caracteres.");
        await Invalido("""{"key":"k","label":"L","route":"/r","sortOrder":1.5}""", "sortOrder", "sortOrder deve ser um número inteiro.");
        await Invalido("""{"key":"k","label":"L","route":"/r","sortOrder":"2"}""", "sortOrder", "sortOrder deve ser um número inteiro.");
        Assert.Empty(await factory.WithDbAsync(db => db.UserFavorites.IgnoreQueryFilters().ToListAsync(Ct)));

        // Nos limites passa; null vale ausente; sem módulo não exige permissão; ordem acima do INT = erro de banco (500).
        var filtro = (await PostAsync(Admin(), url,
                $$"""{"type":"FILTER","key":"{{new string('k', 100)}}","label":"Filtro","route":"/x?y=1","icon":null,"moduleName":null,"sortOrder":2}""",
                HttpStatusCode.OK))
            .AssertSuccess("Favorito adicionado.").GetProperty("favorite");
        Assert.Equal(("FILTER", JsonValueKind.Null, JsonValueKind.Null, 2), (filtro.GetProperty("type").GetString(), filtro.GetProperty("module_name").ValueKind,
            filtro.GetProperty("icon").ValueKind, filtro.GetProperty("sort_order").GetInt32()));
        (await PostAsync(Admin(), url, """{"key":"g","label":"G","route":"/g","sortOrder":3000000000}""", HttpStatusCode.InternalServerError))
            .AssertError("INTERNAL_ERROR", "Erro ao alternar favorito.");
        (await PostAsync(Admin(), url, "5", HttpStatusCode.BadRequest)).AssertError("INVALID_JSON", "Payload JSON inválido.");

        var semBu = await factory.ClientFor(_s.Base.Admin, "admin").GetAsync("/api/v1/favorites", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, semBu.StatusCode);
        (await semBu.JsonAsync()).AssertError("FORBIDDEN", "Você não possui permissão para executar esta ação neste módulo.");
    }

    [Fact]
    public async Task Lista_esconde_modulos_sem_leitura_e_remove_pelo_id()
    {
        var (semPermissao, semModulo, outro) = await factory.WithDbAsync(async db =>
        {
            UserFavorite Novo(int user, string key, string? module, int order) =>
                new() { UserId = user, Type = "MENU", Key = key, Label = key, Route = $"/{key}", ModuleName = module, SortOrder = order };
            var a = Novo(_s.Base.Admin, "dash", "dashboard", 1);
            var b = Novo(_s.Base.Admin, "inicio", null, 2);
            var c = Novo(_s.Base.Admin, "clientes", "clientes", 0);
            var d = Novo(_s.Base.Ana, "clientes", "clientes", 0);
            db.UserFavorites.AddRange(a, b, c, d);
            await db.SaveChangesAsync(Ct);
            return (a.Id, b.Id, d.Id);
        });

        var lista = (await GetAsync(Admin(), "/api/v1/favorites")).AssertSuccess("Favoritos listados.");
        Assert.Equal(["clientes", "inicio"], lista.EnumerateArray().Select(f => f.GetProperty("key").GetString())); // dashboard sem leitura some; por sort_order

        var removido = await Admin().DeleteAsync($"/api/v1/favorites/{semModulo}", Ct);
        Assert.Equal(JsonValueKind.Null, (await removido.JsonAsync()).AssertSuccess("Favorito removido.").ValueKind);
        foreach (var id in new[] { semModulo.ToString(System.Globalization.CultureInfo.InvariantCulture), "abc", outro.ToString(System.Globalization.CultureInfo.InvariantCulture) })
        {
            var response = await Admin().DeleteAsync($"/api/v1/favorites/{id}", Ct);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            (await response.JsonAsync()).AssertError("NOT_FOUND", "Favorito não encontrado.");
        }
        Assert.Equal(1, await factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "favorito_removido" && a.RecordId == semModulo, Ct)));
        Assert.True(semPermissao > 0);
    }

    // ── Início ───────────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task SeedHomeAsync()
    {
        var b = _s.Base;
        await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000001", _s.Ativo1, c => c.ProjetoId = b.ProjetoAtivo);
        await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000002", _s.Ativo2, c => c.Monitoramento = false); // sem projeto
        await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000003", _s.Ativo3, c =>
        {
            c.Status = "EM_IMPLANTACAO"; c.ProjetoId = b.ProjetoAtivo; c.Monitoramento = false;
        });
        await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000004", _s.AtivoInativo, c =>
        {
            c.Status = "EM_PROCESSO_DEVOLUCAO"; c.ProjetoId = b.ProjetoAtivo;
        });
        await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000005", _s.Ativo1, c => { c.Status = "DEVOLVIDO"; c.Situacao = "ENCERRADO"; });
        await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000006", _s.Ativo1, c => c.DeletedAt = new DateTime(2026, 1, 1));
        await CicloTestData.AddCicloAsync(factory, b.Bu2, "BI-2026-000007", _s.Ativo1); // outra BU
        await factory.WithDbAsync(async db =>
        {
            db.Ativos.Add(new Ativo { BusinessUnitId = b.Bu1, Descricao = "Novo", NumeroSerie = "SN-NOVO" }); // sem ciclo
            db.Users.Add(new User { Name = "Pendente", Email = "p@techub.com.br", Login = "pendente", Status = "PENDENTE", AuthType = UserAuthType.Local });
            var contrato = await db.Contratos.IgnoreQueryFilters().SingleAsync(c => c.Id == b.Contrato, Ct);
            contrato.DataFim = new DateTime(2026, 12, 29); // vence em 30 dias
            var outro = await db.Contratos.IgnoreQueryFilters().SingleAsync(c => c.Id == _s.ContratoOutroProjeto, Ct);
            outro.DataFim = new DateTime(2026, 11, 29); // hoje: não entra (data_fim > CURDATE())
            db.UserFavorites.Add(new UserFavorite { UserId = b.Admin, Type = "MENU", Key = "clientes", Label = "Clientes", Route = "/clientes", ModuleName = "clientes" });
            return await db.SaveChangesAsync(Ct);
        });
    }

    [Fact]
    public async Task Inicio_com_acesso_global_boas_vindas_acoes_pendencias_projetos_e_favoritos()
    {
        await SeedHomeAsync();
        await factory.GrantAsync("Administrador", false, true, false, false, "ativos", "contratos", "aprovacao_usuarios");

        var data = (await GetAsync(Admin(), "/api/v1/home")).AssertSuccess("Dados da tela Início carregados.");

        Assert.Equal(["welcome", "quickActions", "pending", "authorizedProjects", "favorites"], data.Keys());
        Assert.Equal($$"""{"userName":"Usuário admin","activeBusinessUnit":{"id":{{_s.Base.Bu1}},"name":"Unidade Alfa"},"roleName":"Administrador","authType":"Senha Local","businessUnitsCount":2,"accessMode":"GLOBAL_BU","authorizedProjectsCount":null}""",
            data.GetProperty("welcome").GetRawText());
        Assert.Equal(["novo_ciclo", "novo_cliente", "aprovar_usuarios"], data.GetProperty("quickActions").EnumerateArray().Select(a => a.GetProperty("key").GetString()));
        Assert.Equal("""{"key":"novo_ciclo","label":"Novo ciclo","description":"Registrar a instalação de um equipamento","route":"/base-instalada/geral?action=new","moduleName":"base_instalada","icon":"plus-circle"}""",
            data.GetProperty("quickActions")[0].GetRawText());

        var pendencias = data.GetProperty("pending").EnumerateArray().ToList();
        Assert.Equal(["usuarios_pendentes", "ciclos_devolucao", "ciclos_pendentes", "ciclos_implantacao", "ciclos_sem_monitoramento", "ativos_sem_ciclo", "contratos_vencendo"],
            pendencias.Select(p => p.GetProperty("key").GetString()));
        Assert.Equal(["1 usuário aguardando aprovação", "1 ciclo em processo de devolução", "2 ciclos pendentes", "1 ciclo em implantação",
            "2 ciclos sem monitoramento", "1 ativo sem ciclo ativo", "1 contrato próximo do vencimento"], pendencias.Select(p => p.GetProperty("label").GetString()));
        Assert.Equal("""{"key":"ciclos_devolucao","label":"1 ciclo em processo de devolução","count":1,"description":"Equipamentos aguardando conclusão da devolução","route":"/base-instalada/geral?status=EM_PROCESSO_DEVOLUCAO&situacao=ATIVO","severity":"danger"}""",
            pendencias[1].GetRawText());
        Assert.Equal(("/base-instalada/geral?situacao=ATIVO", "warning"), (pendencias[4].GetProperty("route").GetString(), pendencias[4].GetProperty("severity").GetString()));

        Assert.Equal($$"""{"mode":"GLOBAL_BU","message":"Você possui acesso a todos os projetos da BU ativa.","items":[{"id":{{_s.Base.ProjetoAtivo}},"codigo_projeto":"PRJ-1","nome_projeto":"Projeto Ativo","status":"ATIVO"}]}""",
            data.GetProperty("authorizedProjects").GetRawText());
        var favorito = Assert.Single(data.GetProperty("favorites").EnumerateArray());
        Assert.Equal(["id", "type", "key", "label", "route", "icon", "module_name", "sort_order"], favorito.Keys());
    }

    [Fact]
    public async Task Inicio_com_acesso_restrito_conta_so_os_projetos_permitidos()
    {
        await SeedHomeAsync();
        await factory.GrantAsync("Operador", false, true, false, false, "base_instalada");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1, _s.Base.ProjetoAtivo);

        var data = (await GetAsync(factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1), "/api/v1/home")).AssertSuccess("Dados da tela Início carregados.");

        var welcome = data.GetProperty("welcome");
        Assert.Equal(("Operador", 1, "PROJECT_RESTRICTED", 1), (welcome.GetProperty("roleName").GetString(), welcome.GetProperty("businessUnitsCount").GetInt32(),
            welcome.GetProperty("accessMode").GetString(), welcome.GetProperty("authorizedProjectsCount").GetInt32()));
        Assert.Empty(data.GetProperty("quickActions").EnumerateArray());
        // Ciclo sem projeto entra (whereIn ... orWhereNull, Node desde 30/11, como a listagem e o dashboard); sem permissão de
        // ativos/contratos/aprovação, sem essas pendências.
        Assert.Equal([("ciclos_devolucao", 1), ("ciclos_pendentes", 2), ("ciclos_implantacao", 1), ("ciclos_sem_monitoramento", 2)],
            data.GetProperty("pending").EnumerateArray().Select(p => (p.GetProperty("key").GetString(), p.GetProperty("count").GetInt32())));
        Assert.Equal("2 ciclos pendentes", data.GetProperty("pending")[1].GetProperty("label").GetString());
        Assert.Equal($$"""{"mode":"PROJECT_RESTRICTED","message":"1 projeto autorizado para esta BU.","items":[{"id":{{_s.Base.ProjetoAtivo}},"codigo_projeto":"PRJ-1","nome_projeto":"Projeto Ativo","status":"ATIVO"}]}""",
            data.GetProperty("authorizedProjects").GetRawText());

        await factory.WithDbAsync(async db =>
        {
            db.UserProjectAccesses.RemoveRange(await db.UserProjectAccesses.IgnoreQueryFilters()
                .Where(u => u.UserId == _s.Base.Ana && u.ProjetoId != null).ToListAsync(Ct));
            return await db.SaveChangesAsync(Ct);
        });
        var semProjeto = (await GetAsync(factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1), "/api/v1/home")).AssertSuccess("Dados da tela Início carregados.");
        Assert.Equal("""{"mode":"PROJECT_RESTRICTED","message":"Nenhum projeto autorizado configurado para esta BU.","items":[]}""",
            semProjeto.GetProperty("authorizedProjects").GetRawText());
        Assert.Empty(semProjeto.GetProperty("pending").EnumerateArray());
    }

    // ── Dashboard ────────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task SeedDashboardAsync()
    {
        var b = _s.Base;
        await factory.GrantAdminAsync("dashboard");
        await factory.WithDbAsync(async db =>
        {
            db.Ativos.Add(new Ativo { BusinessUnitId = b.Bu1, Descricao = "Sem modelo", NumeroSerie = "SN-X" });
            db.Ativos.Add(new Ativo { BusinessUnitId = b.Bu1, Descricao = "Excluído", DeletedAt = new DateTime(2026, 1, 1) });
            return await db.SaveChangesAsync(Ct);
        });
        await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000001", _s.Ativo1, c =>
        {
            c.Status = "ATIVO"; c.ClienteId = _s.Cliente; c.ProjetoId = b.ProjetoAtivo; c.ContratoId = b.Contrato; c.ValorAmortizacao = 1500.50m;
            c.SaldoResidual = 100m; c.StatusOperacional = "BACKUP";
        });
        await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000002", _s.Ativo2, c => { c.NfDevolucao = "NF-D1"; c.ValorAmortizacao = 99.5m; });
        await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000003", _s.Ativo3, c =>
        {
            c.Status = "DEVOLVIDO"; c.Situacao = "ENCERRADO"; c.ProjetoId = b.ProjetoInativo; c.DataInicio = new DateTime(2026, 1, 1); c.DataFim = new DateTime(2026, 1, 11);
        });
        await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000004", _s.Ativo3, c =>
        {
            c.Status = "INATIVO"; c.Situacao = "ENCERRADO"; c.DataInicio = new DateTime(2026, 2, 1); c.DataFim = new DateTime(2026, 2, 6);
        });
        await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000005", _s.AtivoInativo, c =>
        {
            c.Status = "EM_IMPLANTACAO"; c.ClienteId = _s.Cliente; c.ProjetoId = b.ProjetoAtivo; c.ContratoId = b.Contrato; c.Monitoramento = false;
        });
        await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000006", _s.Ativo1, c => c.DeletedAt = new DateTime(2026, 1, 1));
        await CicloTestData.AddCicloAsync(factory, b.Bu2, "BI-2026-000007", _s.Ativo1);
    }

    [Fact]
    public async Task Dashboard_indicadores_distribuicoes_alertas_e_recentes()
    {
        await SeedDashboardAsync();

        var data = (await GetAsync(Admin(), "/api/v1/dashboard/base-instalada")).AssertSuccess("Dashboard carregado com sucesso.");

        Assert.Equal(["kpis", "distribuicoes", "alertas", "recentes", "filtrosAplicados"], data.Keys());
        Assert.Equal("""{"totalAtivos":5,"ativosEmCicloAtivo":3,"ativosEncerrados":1,"projetosAtivos":1,"contratosAtivos":2,"clientesAtivos":2,"ciclosAtivos":1,"ciclosEncerrados":2,"ciclosEmDevolucao":1,"tempoMedioCicloDias":7.5,"valorAmortizacaoTotal":1600,"saldoResidualTotal":100}""",
            data.GetProperty("kpis").GetRawText());
        var d = data.GetProperty("distribuicoes");
        Assert.Equal(["ativosPorStatus", "ciclosPorStatus", "ciclosPorStatusOperacional", "ativosPorTipo", "ativosPorFabricante", "ciclosPorProjeto"], d.Keys());
        // Bloco B10 (ABI-12): o Ativo que não está Ativo é o Baixado (o dado de referência dos ciclos deixou de usar a situação antiga INATIVO).
        Assert.Equal("""[{"status":"ATIVO","total":4},{"status":"BAIXADO","total":1}]""", d.GetProperty("ativosPorStatus").GetRawText());
        Assert.Equal(["ATIVO", "DEVOLVIDO", "EM_IMPLANTACAO", "INATIVO", "PENDENTE"], d.GetProperty("ciclosPorStatus").EnumerateArray().Select(s => s.GetProperty("status").GetString()));
        Assert.Equal("""[{"status_operacional":"Sem status","total":4},{"status_operacional":"BACKUP","total":1}]""", d.GetProperty("ciclosPorStatusOperacional").GetRawText());
        Assert.Equal("""[{"tipo":"Notebook","total":4},{"tipo":"Sem tipo","total":1}]""", d.GetProperty("ativosPorTipo").GetRawText());
        Assert.Equal("""[{"fabricante":"Dell","total":4},{"fabricante":"Sem fabricante","total":1}]""", d.GetProperty("ativosPorFabricante").GetRawText());
        Assert.Equal("""[{"projeto":"Sem projeto","total":2},{"projeto":"Projeto Ativo","total":2},{"projeto":"Projeto Inativo","total":1}]""",
            d.GetProperty("ciclosPorProjeto").GetRawText());

        var alertas = data.GetProperty("alertas");
        var devolucao = Assert.Single(alertas.GetProperty("ativosEmDevolucao").EnumerateArray());
        Assert.Equal(["id", "ciclo_codigo", "situacao", "nf_devolucao", "ativo_descricao", "cliente_nome"], devolucao.Keys());
        Assert.Equal(("BI-2026-000002", "NF-D1", "Notebook 2"), (devolucao.GetProperty("ciclo_codigo").GetString(), devolucao.GetProperty("nf_devolucao").GetString(),
            devolucao.GetProperty("ativo_descricao").GetString()));
        var semVinculo = Assert.Single(alertas.GetProperty("ciclosSemVinculoCompleto").EnumerateArray());
        Assert.Equal(["id", "ciclo_codigo", "situacao", "cliente_id", "projeto_id", "contrato_id", "ativo_descricao"], semVinculo.Keys());
        Assert.Equal("BI-2026-000002", semVinculo.GetProperty("ciclo_codigo").GetString());
        var inconsistente = Assert.Single(alertas.GetProperty("ativosComInconsistencia").EnumerateArray());
        Assert.Equal(["id", "ciclo_codigo", "situacao", "ativo_descricao", "ativo_status"], inconsistente.Keys());
        Assert.Equal(("BI-2026-000005", "Quebrado", "BAIXADO"), (inconsistente.GetProperty("ciclo_codigo").GetString(),
            inconsistente.GetProperty("ativo_descricao").GetString(), inconsistente.GetProperty("ativo_status").GetString()));

        var recentes = data.GetProperty("recentes");
        var ciclos = recentes.GetProperty("ciclosRecentes").EnumerateArray().ToList();
        Assert.Equal(["BI-2026-000005", "BI-2026-000004", "BI-2026-000003", "BI-2026-000002", "BI-2026-000001"], ciclos.Select(c => c.GetProperty("ciclo_codigo").GetString()));
        Assert.Equal(["id", "ciclo_codigo", "situacao", "status", "updated_at", "created_at", "ativo_descricao"], ciclos[0].Keys());
        Assert.Equal("2026-11-30T01:30:00.000Z", ciclos[0].GetProperty("updated_at").GetString());
        var ativos = recentes.GetProperty("ativosRecentes").EnumerateArray().ToList();
        Assert.Equal(5, ativos.Count);
        Assert.Equal(["id", "descricao", "status", "numero_serie", "updated_at", "created_at"], ativos[0].Keys());
        Assert.Equal("{}", data.GetProperty("filtrosAplicados").GetRawText());
    }

    [Fact]
    public async Task Dashboard_filtros_escopo_e_permissao()
    {
        await SeedDashboardAsync();

        // data_fim compara a data de INÍCIO (como o Node); número inválido = sem filtro e null em filtrosAplicados.
        var filtrado = (await GetAsync(Admin(), "/api/v1/dashboard/base-instalada?situacao=ENCERRADO&cliente_id=abc&data_fim=2026-01-31&status_ciclo="))
            .AssertSuccess("Dashboard carregado com sucesso.");
        Assert.Equal("""{"data_fim":"2026-01-31","cliente_id":null,"situacao":"ENCERRADO"}""", filtrado.GetProperty("filtrosAplicados").GetRawText());
        Assert.Equal((1, 10.0, 0), (filtrado.GetProperty("kpis").GetProperty("ciclosEncerrados").GetInt32(),
            filtrado.GetProperty("kpis").GetProperty("tempoMedioCicloDias").GetDouble(), filtrado.GetProperty("kpis").GetProperty("ciclosAtivos").GetInt32()));
        Assert.Equal("""[{"status":"DEVOLVIDO","total":1}]""", filtrado.GetProperty("distribuicoes").GetProperty("ciclosPorStatus").GetRawText());
        var porTipo = (await GetAsync(Admin(), $"/api/v1/dashboard/base-instalada?ativo_id={_s.Ativo1}")).AssertSuccess("Dashboard carregado com sucesso.");
        Assert.Equal((1, 1), (porTipo.GetProperty("kpis").GetProperty("totalAtivos").GetInt32(), porTipo.GetProperty("kpis").GetProperty("ciclosAtivos").GetInt32()));

        var semPermissao = await factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1).GetAsync("/api/v1/dashboard/base-instalada", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, semPermissao.StatusCode);

        await factory.GrantAsync("Operador", false, true, false, false, "dashboard");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1, _s.Base.ProjetoAtivo);
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        var restrito = (await GetAsync(ana, "/api/v1/dashboard/base-instalada")).AssertSuccess("Dashboard carregado com sucesso.");
        Assert.Equal(1, restrito.GetProperty("kpis").GetProperty("ciclosEncerrados").GetInt32()); // o do projeto inativo some; o sem projeto fica
        var foraDoEscopo = (await GetAsync(ana, $"/api/v1/dashboard/base-instalada?projeto_id={_s.Base.ProjetoInativo}")).AssertSuccess("Dashboard carregado com sucesso.");
        Assert.Equal((0, 0, 5), (foraDoEscopo.GetProperty("kpis").GetProperty("ciclosAtivos").GetInt32(),
            foraDoEscopo.GetProperty("kpis").GetProperty("ciclosEncerrados").GetInt32(), foraDoEscopo.GetProperty("kpis").GetProperty("totalAtivos").GetInt32()));
        Assert.Empty(foraDoEscopo.GetProperty("recentes").GetProperty("ciclosRecentes").EnumerateArray());
    }

    // ── Lookups estáticos ────────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("areas", "Lookup áreas.", 13, "Operações", "Outro")]
    [InlineData("cargos", "Lookup cargos.", 11, "Estagiário", "Outro")]
    [InlineData("departamentos", "Lookup departamentos.", 10, "Operações", "Outro")]
    public async Task Lookups_estaticos_so_com_autenticacao(string recurso, string mensagem, int total, string primeiro, string ultimo)
    {
        var semBu = factory.ClientFor(_s.Base.Ana, "ana"); // sem BU ativa nem permissão de módulo
        var itens = (await GetAsync(semBu, $"/api/v1/lookups/{recurso}")).AssertSuccess(mensagem).EnumerateArray().ToList();
        Assert.Equal(total, itens.Count);
        Assert.Equal($$$"""{"id":1,"label":"{{{primeiro}}}","meta":{}}""", itens[0].GetRawText());
        Assert.Equal((total, ultimo), (itens[^1].GetProperty("id").GetInt32(), itens[^1].GetProperty("label").GetString()));

        var anonimo = await factory.CreateClient().GetAsync($"/api/v1/lookups/{recurso}", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
    }
}
