using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// /api/v1/localidades (CRUD, versão, escopo por projeto), /localidades/:id/alteracoes e /lookups/localidades comparados ao
/// LocalidadesController/Service, HistoryService e LookupController do Node.
/// </summary>
public sealed class LocalidadesApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _seed = null!;
    private int _cliente, _outroCliente, _clienteOutraBu;

    public async ValueTask InitializeAsync()
    {
        _seed = await factory.ResetAsync();
        await factory.GrantAdminAsync("localidades");
        (_cliente, _outroCliente, _clienteOutraBu) = await factory.WithDbAsync(async db =>
        {
            var c1 = Cliente.Create(_seed.Bu1, "Alfa Ltda", null, "11222333000181", "Rua A", null, null);
            var c2 = Cliente.Create(_seed.Bu1, "Beta SA", null, "11222333000181", "Rua B", null, null);
            var c3 = Cliente.Create(_seed.Bu2, "Gama BU2", null, "11222333000181", "Rua G", null, null);
            db.Clientes.AddRange(c1, c2, c3);
            await db.SaveChangesAsync();
            return (c1.Id, c2.Id, c3.Id);
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_seed.Admin, "admin", _seed.Bu1);

    private async Task<int> CreateAsync(HttpClient client, string json)
    {
        var response = await client.PostAsync("/api/v1/localidades", Http.Body(json), Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.JsonAsync()).AssertSuccess("Localidade criada com sucesso.").GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task Inclusao_normaliza_campos_detalhe_com_l_estrela_e_listagem()
    {
        var client = Admin();
        var id = await CreateAsync(client, $$"""
            {"cliente_id":"{{_cliente}}","nome":" Matriz ","codigo_localidade":" L-01 ","cep":"01310-100","estado":" sp ",
             "responsavel_telefone":"(11) 98765-4321","cidade":" São Paulo ","status":"XYZ"}
            """);

        var detail = (await (await client.GetAsync($"/api/v1/localidades/{id}", Ct)).JsonAsync()).AssertSuccess("Localidade carregada.");
        Assert.Equal(["id", "business_unit_id", "cliente_id", "codigo_localidade", "nome", "tipo_localidade", "cnpj_unidade", "endereco", "numero",
            "complemento", "bairro", "cidade", "estado", "cep", "responsavel_nome", "codigo_terceiros", "responsavel_email", "responsavel_telefone",
            "status", "created_at", "updated_at", "deleted_at", "active_loc_key", "version", "cliente_nome"], detail.Keys());
        Assert.Equal("Matriz", detail.GetProperty("nome").GetString());
        Assert.Equal("L-01", detail.GetProperty("codigo_localidade").GetString());
        Assert.Equal("UNIDADE", detail.GetProperty("tipo_localidade").GetString());
        Assert.Equal("01310100", detail.GetProperty("cep").GetString());
        Assert.Equal("SP", detail.GetProperty("estado").GetString());
        Assert.Equal("11987654321", detail.GetProperty("responsavel_telefone").GetString());
        Assert.Equal("ATIVO", detail.GetProperty("status").GetString()); // situação inválida na inclusão vira ATIVO
        Assert.Equal(1, detail.GetProperty("active_loc_key").GetInt32());
        Assert.Equal(0, detail.GetProperty("version").GetInt32());
        Assert.Equal("Alfa Ltda", detail.GetProperty("cliente_nome").GetString());
        detail.GetProperty("created_at").AssertIsoUtc();

        var page = (await (await client.GetAsync("/api/v1/localidades?search=alfa&pageSize=500", Ct)).JsonAsync())
            .AssertSuccess("Localidades listadas com sucesso.");
        Assert.Equal(["data", "total", "page", "pageSize"], page.Keys());
        Assert.Equal(200, page.GetProperty("pageSize").GetInt32()); // teto 200, como o Node
        Assert.Equal(["id", "cliente_id", "cliente_nome", "codigo_localidade", "nome", "tipo_localidade", "cnpj_unidade", "endereco", "numero",
            "complemento", "bairro", "cidade", "estado", "cep", "responsavel_nome", "responsavel_email", "responsavel_telefone", "status",
            "created_at", "updated_at"], page.GetProperty("data")[0].Keys());

        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "criacao_localidade", Ct));
        Assert.Equal(id, audit.RecordId);
        Assert.Equal($$"""{"business_unit_id":{{_seed.Bu1}},"cliente_id":"{{_cliente}}","nome":" Matriz ","codigo_localidade":" L-01 "}""", audit.NewValues);
        // CLI-07 (bloco B08): o evento localidade.criada deixou de ser emitido (saiu do catálogo).
        Assert.Empty(await factory.WithDbAsync(db => db.DomainEvents.ToListAsync(Ct)));
    }

    [Fact]
    public async Task Busca_unica_cobre_o_Codigo_de_Terceiros_da_localidade_e_o_Nome_Fantasia_e_o_Codigo_de_Terceiros_do_cliente()
    {
        var client = Admin();
        await factory.WithDbAsync(async db =>
        {
            var beta = await db.Clientes.SingleAsync(c => c.Id == _outroCliente, Ct);
            (beta.NomeFantasia, beta.CodigoTerceiros) = ("Loja Praia", "000900/01");
            return await db.SaveChangesAsync(Ct);
        });
        var matriz = await CreateAsync(client, $$"""{"cliente_id":"{{_cliente}}","nome":"Matriz"}""");
        var filial = await CreateAsync(client, $$"""{"cliente_id":"{{_outroCliente}}","nome":"Filial"}""");
        await factory.WithDbAsync(async db =>
        {
            (await db.Localidades.SingleAsync(l => l.Id == matriz, Ct)).CodigoTerceiros = "EXT-L1";
            return await db.SaveChangesAsync(Ct);
        });

        async Task<List<int>> Buscar(string termo) =>
            (await (await client.GetAsync($"/api/v1/localidades?search={Uri.EscapeDataString(termo)}", Ct)).JsonAsync())
            .AssertSuccess("Localidades listadas com sucesso.").GetProperty("data").EnumerateArray().Select(l => l.GetProperty("id").GetInt32()).ToList();

        Assert.Equal([matriz], await Buscar("ext-l1"));  // Código de Terceiros da localidade
        Assert.Equal([filial], await Buscar("PRAIA"));   // Nome Fantasia do cliente
        Assert.Equal([filial], await Buscar("000900"));  // Código de Terceiros do cliente
        Assert.Equal([matriz], await Buscar("alfa"));    // Razão Social do cliente, como antes
        Assert.Empty(await Buscar("nada-casa"));
    }

    [Theory]
    [InlineData("""{"cliente_id":1}""", "Nome é obrigatório.", "nome", 400, "VALIDATION_ERROR")]
    [InlineData("""{"nome":"X","cliente_id":0}""", "Cliente é obrigatório.", "cliente_id", 400, "VALIDATION_ERROR")]
    [InlineData("""{"nome":"X","cliente_id":"abc"}""", "Cliente não encontrado ou não pertence à BU ativa.", "cliente_id", 400, "VALIDATION_ERROR")]
    public async Task Inclusao_invalida(string body, string message, string field, int status, string code)
    {
        var response = await Admin().PostAsync("/api/v1/localidades", Http.Body(body), Ct);

        Assert.Equal(status, (int)response.StatusCode);
        var error = (await response.JsonAsync()).AssertError(code, message);
        Assert.Equal(field, error.GetProperty("details")[0].GetProperty("field").GetString());
    }

    [Fact]
    public async Task Inclusao_recusa_cliente_de_outra_BU_tipo_invalido_e_codigo_repetido_do_mesmo_cliente()
    {
        var client = Admin();
        var outraBu = await client.PostJsonAsync("/api/v1/localidades", new { nome = "X", cliente_id = _clienteOutraBu });
        (await outraBu.JsonAsync()).AssertError("VALIDATION_ERROR", "Cliente não encontrado ou não pertence à BU ativa.");

        var tipo = await client.PostJsonAsync("/api/v1/localidades", new { nome = "X", cliente_id = _cliente, tipo_localidade = "GALPAO" });
        var tipoError = (await tipo.JsonAsync()).AssertError("VALIDATION_ERROR", "Tipo de localidade inválido.");
        Assert.Equal("tipo_localidade", tipoError.GetProperty("details")[0].GetProperty("field").GetString());

        await CreateAsync(client, $$"""{"nome":"A","cliente_id":{{_cliente}},"codigo_localidade":"L1","tipo_localidade":"CD"}""");
        var repetido = await client.PostJsonAsync("/api/v1/localidades", new { nome = "B", cliente_id = _cliente, codigo_localidade = "L1" });
        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        var conflict = (await repetido.JsonAsync()).AssertError("CONFLICT", "Código de localidade já existe para este cliente.");
        Assert.Equal("codigo_localidade", conflict.GetProperty("details")[0].GetProperty("field").GetString());

        // O código é único por cliente: outro cliente pode usar o mesmo.
        await CreateAsync(client, $$"""{"nome":"C","cliente_id":{{_outroCliente}},"codigo_localidade":"L1"}""");
    }

    [Fact]
    public async Task Alteracao_com_versao_trilha_e_evento_dos_campos_que_mudaram()
    {
        var client = Admin();
        var id = await CreateAsync(client, $$"""{"nome":"Antiga","cliente_id":{{_cliente}},"cidade":"Campinas"}""");

        var ok = await client.PutAsync($"/api/v1/localidades/{id}", Http.Body("""{"nome":" Nova ","cidade":"Campinas","cep":"13.000-000","version":0}"""), Ct);
        Assert.Equal(JsonValueKind.Null, (await ok.JsonAsync()).AssertSuccess("Localidade atualizada com sucesso.").ValueKind);

        var stale = await client.PatchAsync($"/api/v1/localidades/{id}", Http.Body("""{"nome":"Outra","version":0}"""), Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        (await stale.JsonAsync()).AssertError("CONCURRENCY_CONFLICT",
            "Outra pessoa alterou este registro enquanto você editava. Recarregue para ver a versão atual e refaça suas alterações.");

        var status = await client.PatchAsync($"/api/v1/localidades/{id}", Http.Body("""{"status":"ARQUIVADA"}"""), Ct);
        var statusError = (await status.JsonAsync()).AssertError("VALIDATION_ERROR", "Status inválido.");
        Assert.Equal("status", statusError.GetProperty("details")[0].GetProperty("field").GetString());

        var detail = (await (await client.GetAsync($"/api/v1/localidades/{id}", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(1, detail.GetProperty("version").GetInt32());

        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "edicao_localidade", Ct));
        Assert.Equal("""{"nome":"Antiga","status":"ATIVO"}""", audit.OldValues);
        Assert.Equal("""{"nome":"Nova","cidade":"Campinas","cep":"13000000"}""", audit.NewValues);
        // CLI-07 (bloco B08): o evento localidade.alterada deixou de ser emitido (saiu do catálogo).
        Assert.False(await factory.WithDbAsync(db => db.DomainEvents.AnyAsync(e => e.EventType.StartsWith("localidade."), Ct)));
    }

    [Fact]
    public async Task Alteracao_com_tipo_fora_do_enum_responde_400_no_campo_como_o_Node_corrigido()
    {
        var client = Admin();
        var id = await CreateAsync(client, $$"""{"nome":"X","cliente_id":{{_cliente}}}""");

        foreach (var tipo in new[] { "\"GALPAO\"", "null", "\"\"" })
        {
            var response = await client.PatchAsync($"/api/v1/localidades/{id}", Http.Body($$"""{"tipo_localidade":{{tipo}}}"""), Ct);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var error = (await response.JsonAsync()).AssertError("VALIDATION_ERROR", "Tipo de localidade inválido.");
            Assert.Equal("tipo_localidade", error.GetProperty("details")[0].GetProperty("field").GetString());
        }
        var ok = await client.PatchAsync($"/api/v1/localidades/{id}", Http.Body("""{"tipo_localidade":"CD"}"""), Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var missing = await client.PatchAsync("/api/v1/localidades/abc", Http.Body("""{"nome":"Y"}"""), Ct);
        (await missing.JsonAsync()).AssertError("NOT_FOUND", "Localidade não encontrada.");
    }

    [Fact]
    public async Task Exclusao_recusada_com_ciclo_ativo_e_depois_aceita()
    {
        var client = Admin();
        var id = await CreateAsync(client, $$"""{"nome":"Filial","cliente_id":{{_cliente}}}""");
        await factory.WithDbAsync(async db =>
        {
            db.BaseInstaladaCiclos.Add(new BaseInstaladaCiclo { BusinessUnitId = _seed.Bu1, CicloCodigo = "BI-2026-000001", AtivoId = 1, LocalidadeId = id });
            return await db.SaveChangesAsync(Ct);
        });

        var blocked = await client.DeleteAsync($"/api/v1/localidades/{id}", Ct);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Empty((await blocked.JsonAsync())
            .AssertError("CONFLICT", "Não é possível excluir esta localidade pois há ciclos ativos vinculados a ela.").GetProperty("details").EnumerateArray());

        await factory.WithDbAsync(async db =>
        {
            (await db.BaseInstaladaCiclos.SingleAsync(Ct)).Situacao = "ENCERRADO";
            return await db.SaveChangesAsync(Ct);
        });
        (await (await client.DeleteAsync($"/api/v1/localidades/{id}", Ct)).JsonAsync()).AssertSuccess("Localidade excluída com sucesso.");

        var excluida = await factory.WithDbAsync(db => db.Localidades.IgnoreQueryFilters().SingleAsync(l => l.Id == id, Ct));
        Assert.Equal("INATIVO", excluida.Status);
        Assert.NotNull(excluida.DeletedAt);
        (await (await client.GetAsync($"/api/v1/localidades/{id}", Ct)).JsonAsync()).AssertError("NOT_FOUND", "Localidade não encontrada.");
        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "exclusao_localidade", Ct));
        Assert.Equal("""{"nome":"Filial","status":"ATIVO"}""", audit.OldValues);
        Assert.Null(audit.NewValues);
    }

    [Fact]
    public async Task Listagem_no_acesso_restrito_so_clientes_dos_projetos_permitidos()
    {
        var client = Admin();
        await CreateAsync(client, $$"""{"nome":"Do Alfa","cliente_id":{{_cliente}}}""");
        await CreateAsync(client, $$"""{"nome":"Do Beta","cliente_id":{{_outroCliente}}}""");
        await factory.WithDbAsync(async db =>
        {
            db.ClienteProjetos.Add(ClienteProjeto.Create(_seed.Bu1, _cliente, _seed.ProjetoAtivo));
            return await db.SaveChangesAsync(Ct);
        });

        await factory.RestrictProjectsAsync(_seed.Felipe, _seed.Bu1, _seed.ProjetoAtivo);
        var felipe = factory.ClientFor(_seed.Felipe, "felipe.teste", _seed.Bu1);
        var restrito = (await (await felipe.GetAsync("/api/v1/localidades", Ct)).JsonAsync()).AssertSuccess("Localidades listadas com sucesso.");
        Assert.Equal(["Do Alfa"], restrito.GetProperty("data").EnumerateArray().Select(l => l.GetProperty("nome").GetString()));

        var todos = (await (await client.GetAsync($"/api/v1/localidades?cliente_id={_outroCliente}", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(1, todos.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task AJBI01_lookup_de_localidades_nao_existe_mais()
    {
        // AJ-BI-01 (bloco B08): o ciclo não usa mais a Localidade; o lookup saiu.
        var response = await Admin().GetAsync($"/api/v1/lookups/localidades?cliente_id={_cliente}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        (await response.JsonAsync()).AssertError("ROUTE_NOT_FOUND", "Rota não encontrada.");
    }

    [Fact]
    public async Task CLI07_depois_da_conversao_a_rota_de_localidades_nao_existe_mais()
    {
        var client = Admin();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/localidades", Ct)).StatusCode); // até a conversão, a tela continua
        await factory.WithDbAsync(async db =>
        {
            db.SystemConfigs.Add(new Domain.Configuracoes.SystemConfig { ConfigKey = "CLIENTES_CONVERSAO_CLI07", ConfigValue = "2026-12-01T10:00:00" });
            await db.SaveChangesAsync(Ct);
            return 0;
        });
        foreach (var rota in new[] { "/api/v1/localidades", "/api/v1/localidades/1", "/api/v1/localidades/1/alteracoes" })
        {
            var response = await client.GetAsync(rota, Ct);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            (await response.JsonAsync()).AssertError("ROUTE_NOT_FOUND", "Rota não encontrada.");
        }
        var anonimo = await factory.CreateClient().GetAsync("/api/v1/localidades", Ct); // antes da autenticação: como uma rota desconhecida
        Assert.Equal(HttpStatusCode.NotFound, anonimo.StatusCode);
    }

    [Fact]
    public async Task Historico_e_isolamento_por_BU()
    {
        var client = Admin();
        var id = await CreateAsync(client, $$"""{"nome":"Antes","cliente_id":{{_cliente}}}""");
        await client.PatchAsync($"/api/v1/localidades/{id}", Http.Body("""{"nome":"Depois"}"""), Ct);

        var history = (await (await client.GetAsync($"/api/v1/localidades/{id}/alteracoes", Ct)).JsonAsync()).AssertSuccess("Success");
        Assert.Equal(["update", "create"], history.EnumerateArray().Select(e => e.GetProperty("type").GetString()));

        var bu2 = factory.ClientFor(_seed.Admin, "admin", _seed.Bu2);
        (await (await bu2.GetAsync($"/api/v1/localidades/{id}", Ct)).JsonAsync()).AssertError("NOT_FOUND", "Localidade não encontrada.");
        (await (await bu2.GetAsync($"/api/v1/localidades/{id}/alteracoes", Ct)).JsonAsync())
            .AssertError("NOT_FOUND", "Registro não encontrado ou não pertence à BU ativa.");
    }

    [Fact]
    public async Task Sem_permissao_do_modulo_403()
    {
        var response = await factory.ClientFor(_seed.Ana, "ana", _seed.Bu1).GetAsync("/api/v1/localidades", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var detail = (await response.JsonAsync()).AssertError("BAD_REQUEST", "Você não possui permissão para executar esta ação neste módulo.")
            .GetProperty("details")[0];
        Assert.Equal("localidades", detail.GetProperty("moduleName").GetString());
    }
}
