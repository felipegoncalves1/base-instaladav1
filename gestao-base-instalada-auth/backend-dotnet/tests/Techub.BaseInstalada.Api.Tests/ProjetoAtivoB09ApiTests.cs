using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B09 — as telas que seguem o Projeto ativo (CTX-03, modo Projeto ativo), pelos critérios de aceite: AJ-CTR-02 (Contratos e Aditivos),
/// AJ-BI-02 (Base Instalada, Dashboard e Ativos), AJ-API-02 (importação do escopo contratado) e AJ-CLI-01 (Clientes por empresa e Vínculos de
/// Clientes pelo Projeto ativo). P1 = o Projeto Ativo da semente (PRJ-1); P2 e P3, outros Projetos Ativos da mesma empresa.
/// </summary>
public sealed class ProjetoAtivoB09ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string ForaDoContexto = "O registro é de um Projeto fora do contexto da sessão.";
    private const string CodigoForaDoContexto = "projeto-fora-do-contexto";

    private SeedData _s = null!;
    private int _p1;
    private int _p2;
    private int _p3;

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await factory.GrantAdminAsync("contratos", "base_instalada", "dashboard", "ativos", "integracoes", "clientes", "vinculos_clientes", "projetos");
        // Hoje (São Paulo): 10/07/2027.
        factory.Time.Set(new DateTimeOffset(2027, 7, 10, 15, 0, 0, TimeSpan.Zero));
        _p1 = _s.ProjetoAtivo;
        _p2 = await ProjetoAsync("PRJ-B2");
        _p3 = await ProjetoAsync("PRJ-B3");
    }

    public ValueTask DisposeAsync()
    {
        factory.Time.Set(null);
        return ValueTask.CompletedTask;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>O administrador (abrangência "Todos os Projetos da empresa") com o Projeto ativo informado (nulo = "Todos os Projetos").</summary>
    private HttpClient Admin(int? projetoAtivo = null) => factory.ClientFor(_s.Admin, "admin", _s.Bu1, projetoAtivo);

    // ── Dados preparados ─────────────────────────────────────────────────────────────────────────────────────────────

    private Task<int> ProjetoAsync(string codigo) =>
        factory.WithDbAsync(async db =>
        {
            var p = new Projeto { BusinessUnitId = _s.Bu1, CodigoProjeto = codigo, NomeProjeto = $"Projeto {codigo}", Status = ProjetoStatus.Ativo };
            db.Projetos.Add(p);
            await db.SaveChangesAsync(Ct);
            return p.Id;
        });

    private Task<int> ContratoAsync(int projetoId, string numero, string tipo = ContratoTipo.Contrato) =>
        factory.WithDbAsync(async db =>
        {
            var c = new Contrato { BusinessUnitId = _s.Bu1, ProjetoId = projetoId, NumeroContrato = numero, Tipo = tipo, Status = ContratoStatus.Ativo };
            db.Contratos.Add(c);
            await db.SaveChangesAsync(Ct);
            return c.Id;
        });

    private Task<int> LojaAsync(string razao) =>
        factory.WithDbAsync(async db =>
        {
            var c = Cliente.Create(_s.Bu1, razao, $"Fantasia {razao}", "11222333000181", $"Rua {razao}", null, ClienteStatus.Ativo);
            (c.Numero, c.Bairro, c.Cidade, c.Uf, c.Cep) = ("10", "Centro", "Campinas", "SP", "13010-000");
            db.Clientes.Add(c);
            await db.SaveChangesAsync(Ct);
            return c.Id;
        });

    private Task<int> VinculoAsync(int lojaId, int projetoId) =>
        factory.WithDbAsync(async db =>
        {
            var v = VinculoCliente.Create(_s.Bu1, lojaId, projetoId, null, new DateTime(2027, 1, 1), null);
            db.VinculosClientes.Add(v);
            await db.SaveChangesAsync(Ct);
            return v.Id;
        });

    private Task<int> AtivoAsync(string descricao) =>
        factory.WithDbAsync(async db =>
        {
            var a = new Ativo { BusinessUnitId = _s.Bu1, Descricao = descricao, NumeroSerie = $"SN-{descricao}", Status = "ATIVO" };
            db.Ativos.Add(a);
            await db.SaveChangesAsync(Ct);
            return a.Id;
        });

    private Task<int> CicloAsync(string codigo, int ativoId, int? projetoId, string status = CicloStatus.Ativo, string situacao = CicloSituacao.Ativo,
        int? lojaId = null) =>
        CicloTestData.AddCicloAsync(factory, _s.Bu1, codigo, ativoId, c =>
        {
            c.ProjetoId = projetoId;
            c.Status = status;
            c.Situacao = situacao;
            c.ClienteId = lojaId;
        });

    private Task<int> NegacoesNoProjetoAtivoAsync() =>
        factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "acesso_negado_operacional" && a.OldValues!.Contains("\"modo\":\"projeto_ativo\""), Ct));

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.JsonAsync()).GetProperty("data");
    }

    private static async Task AssertForaDoContextoAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        (await response.JsonAsync()).AssertError(CodigoForaDoContexto, ForaDoContexto);
    }

    private static IEnumerable<string?> Campo(JsonElement lista, string campo) => lista.EnumerateArray().Select(i => i.GetProperty(campo).GetString());

    // ── AJ-CTR-02 — Contratos e Aditivos seguem o Projeto ativo ──────────────────────────────────────────────────────

    [Fact]
    public async Task AJ_CTR_02_lista_com_Projeto_ativo_so_dele_e_com_Todos_os_Projetos_a_abrangencia()
    {
        await ContratoAsync(_p1, "AD-P1", ContratoTipo.Aditivo); // o Aditivo segue o Projeto dele (o do Contrato de origem)
        var ctP2 = await ContratoAsync(_p2, "CT-P2");
        await ContratoAsync(_p3, "CT-P3");

        // Projeto ativo P1: só os Contratos (e Aditivos) de P1 — também nas opções das outras telas e na exportação.
        var p1 = Admin(_p1);
        Assert.Equal(["AD-P1", "CT-001"], Campo((await DataAsync(await p1.GetAsync("/api/v1/contratos", Ct))).GetProperty("data"), "numero_contrato"));
        Assert.Equal(0, (await DataAsync(await p1.GetAsync($"/api/v1/contratos?projeto_id={_p2}", Ct))).GetProperty("total").GetInt32());
        Assert.Equal(["AD-P1 (ADITIVO)", "CT-001 (CONTRATO)"], Campo(await DataAsync(await p1.GetAsync("/api/v1/lookups/contratos", Ct)), "label"));
        Assert.Empty((await DataAsync(await p1.GetAsync($"/api/v1/lookups/contratos?projeto_id={_p2}", Ct))).EnumerateArray());
        var export = await p1.GetAsync("/api/v1/contratos/export", Ct);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        using (var book = new ClosedXML.Excel.XLWorkbook(await export.Content.ReadAsStreamAsync(Ct)))
            Assert.Equal(["AD-P1", "CT-001"], book.Worksheet(1).RowsUsed().Skip(1).Select(r => r.Cell(1).GetString()));

        // "Todos os Projetos" com a abrangência P1 e P2: os de P1 e P2, e não os de P3.
        await factory.GrantAsync("Operador", false, true, false, false, "contratos");
        await factory.RestrictProjectsAsync(_s.Ana, _s.Bu1, _p1, _p2);
        var ana = factory.ClientFor(_s.Ana, "ana", _s.Bu1);
        Assert.Equal(["AD-P1", "CT-001", "CT-P2"], Campo((await DataAsync(await ana.GetAsync("/api/v1/contratos", Ct))).GetProperty("data"), "numero_contrato"));
        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync($"/api/v1/contratos/{ctP2}", Ct)).StatusCode);
    }

    [Fact]
    public async Task AJ_CTR_02_cadastro_com_Projeto_ativo_assume_P1_e_recusa_outro_Projeto()
    {
        var p1 = Admin(_p1);
        var criado = await p1.PostJsonAsync("/api/v1/contratos", new { numero_contrato = "CT-NOVO", tipo = "CONTRATO" });
        Assert.Equal(HttpStatusCode.Created, criado.StatusCode);
        var id = (await criado.JsonAsync()).GetProperty("data").GetProperty("id").GetInt32();
        Assert.Equal(_p1, await factory.WithDbAsync(db => db.Contratos.Where(c => c.Id == id).Select(c => c.ProjetoId).SingleAsync(Ct)));

        await AssertForaDoContextoAsync(await p1.PostJsonAsync("/api/v1/contratos", new { projeto_id = _p2, numero_contrato = "CT-X", tipo = "CONTRATO" }));
        Assert.False(await factory.WithDbAsync(db => db.Contratos.AnyAsync(c => c.NumeroContrato == "CT-X", Ct)));
        Assert.Equal(1, await NegacoesNoProjetoAtivoAsync());

        // Com "Todos os Projetos", o Projeto continua obrigatório (o usuário escolhe entre os da abrangência).
        var semProjeto = await Admin().PostJsonAsync("/api/v1/contratos", new { numero_contrato = "CT-Y", tipo = "CONTRATO" });
        (await semProjeto.JsonAsync()).AssertError("VALIDATION_ERROR", "Projeto é obrigatório.");
    }

    [Fact]
    public async Task AJ_CTR_02_rota_de_Contrato_de_outro_Projeto_responde_403_projeto_fora_do_contexto()
    {
        var ctP2 = await ContratoAsync(_p2, "CT-P2");
        var p1 = Admin(_p1);

        await AssertForaDoContextoAsync(await p1.GetAsync($"/api/v1/contratos/{ctP2}", Ct));
        await AssertForaDoContextoAsync(await p1.GetAsync($"/api/v1/contratos/{ctP2}/alteracoes", Ct));
        await AssertForaDoContextoAsync(await p1.PatchAsync($"/api/v1/contratos/{ctP2}", Http.Body("""{"descricao":"x"}"""), Ct));
        await AssertForaDoContextoAsync(await p1.DeleteAsync($"/api/v1/contratos/{ctP2}", Ct));
        // O dossiê do contrato (resposta fora do envelope, como sempre): 403 com a mensagem da rota.
        var dossie = await p1.GetAsync($"/api/v1/contratos/{ctP2}/dossie", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, dossie.StatusCode);
        Assert.Equal("Acesso não autorizado a este contrato.", (await dossie.JsonAsync()).GetProperty("error").GetString());

        Assert.Equal(5, await NegacoesNoProjetoAtivoAsync()); // a negação na trilha
        var contrato = await factory.WithDbAsync(db => db.Contratos.IgnoreQueryFilters().SingleAsync(c => c.Id == ctP2, Ct));
        Assert.Equal((ContratoStatus.Ativo, (string?)null), (contrato.Status, contrato.Descricao)); // nada gravado
        Assert.Equal(HttpStatusCode.OK, (await p1.GetAsync($"/api/v1/contratos/{_s.Contrato}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await p1.GetAsync($"/api/v1/contratos/{_s.Contrato}/dossie", Ct)).StatusCode);
    }

    // ── AJ-BI-02 — Base Instalada, Dashboard e Ativos ────────────────────────────────────────────────────────────────

    private async Task<(int A1, int A2, int A3, int C1, int C2, int C3, int C4)> CiclosAsync()
    {
        var a1 = await AtivoAsync("A1");
        var a2 = await AtivoAsync("A2");
        var a3 = await AtivoAsync("A3");
        var c1 = await CicloAsync("BI-2027-000001", a1, _p1);
        var c2 = await CicloAsync("BI-2027-000002", a2, _p2);
        var c3 = await CicloAsync("BI-2027-000003", a3, null, CicloStatus.Pendente); // ciclo Pendente sem Projeto
        var c4 = await CicloAsync("BI-2027-000004", a2, _p1, CicloStatus.Devolvido, CicloSituacao.Encerrado); // o ciclo anterior do A2, em P1
        return (a1, a2, a3, c1, c2, c3, c4);
    }

    [Fact]
    public async Task AJ_BI_02_Base_Instalada_com_Projeto_ativo_mostra_os_ciclos_dele_e_com_Todos_os_Projetos_a_abrangencia()
    {
        var (a1, a2, _, _, _, _, _) = await CiclosAsync();

        var p1 = Admin(_p1);
        Assert.Equal(["BI-2027-000001", "BI-2027-000004"],
            Campo((await DataAsync(await p1.GetAsync("/api/v1/base-instalada", Ct))).GetProperty("data"), "ciclo_codigo"));
        Assert.Equal(0, (await DataAsync(await p1.GetAsync($"/api/v1/base-instalada?projeto_id={_p2}", Ct))).GetProperty("total").GetInt32());
        // Visão por ativo: os ativos com ciclo de P1 e, de cada um, só os ciclos de P1 (o ciclo de P2 do A2 não aparece).
        var grupos = (await DataAsync(await p1.GetAsync("/api/v1/base-instalada/ciclos-por-ativo", Ct))).GetProperty("data");
        Assert.Equal([a1, a2], grupos.EnumerateArray().Select(g => g.GetProperty("ativo_id").GetInt32()));
        Assert.Equal(["BI-2027-000004"], Campo(grupos[1].GetProperty("ciclos"), "ciclo_codigo"));
        // A escolha do Projeto (visão por Projeto) fica só com o Projeto ativo.
        Assert.Equal(["PRJ-1"], Campo(await DataAsync(await p1.GetAsync("/api/v1/base-instalada/projetos-ativos", Ct)), "codigo_projeto"));
        Assert.Equal(HttpStatusCode.OK, (await p1.GetAsync($"/api/v1/base-instalada/projetos/{_p1}/overview", Ct)).StatusCode);

        // "Todos os Projetos": a abrangência (o administrador: a empresa toda, com o ciclo sem Projeto) e a escolha entre os Projetos dela.
        var todos = Admin();
        Assert.Equal(4, (await DataAsync(await todos.GetAsync("/api/v1/base-instalada", Ct))).GetProperty("total").GetInt32());
        Assert.Equal(["PRJ-1", "PRJ-B2"],
            Campo(await DataAsync(await todos.GetAsync("/api/v1/base-instalada/projetos-ativos", Ct)), "codigo_projeto").Order());
        var grupoA2 = (await DataAsync(await todos.GetAsync($"/api/v1/base-instalada/ciclos-por-ativo?ativo_id={a2}", Ct))).GetProperty("data")[0];
        Assert.Equal(2, grupoA2.GetProperty("ciclos").GetArrayLength());
    }

    [Fact]
    public async Task AJ_BI_02_Dashboard_com_Projeto_ativo_tem_os_numeros_so_de_P1()
    {
        await CiclosAsync();
        var lojaP1 = await LojaAsync("Loja P1");
        await VinculoAsync(lojaP1, _p1);
        await LojaAsync("Loja sem vinculo");
        await ContratoAsync(_p2, "CT-P2");

        async Task<JsonElement> KpisAsync(HttpClient client) =>
            (await DataAsync(await client.GetAsync("/api/v1/dashboard/base-instalada", Ct))).GetProperty("kpis");

        var p1 = await KpisAsync(Admin(_p1));
        Assert.Equal((1, 1, 1, 1, 1, 2), (p1.GetProperty("ciclosAtivos").GetInt32(), p1.GetProperty("ciclosEncerrados").GetInt32(),
            p1.GetProperty("projetosAtivos").GetInt32(), p1.GetProperty("contratosAtivos").GetInt32(), p1.GetProperty("clientesAtivos").GetInt32(),
            p1.GetProperty("totalAtivos").GetInt32()));

        var todos = await KpisAsync(Admin());
        Assert.Equal((2, 1, 3, 2, 2, 3), (todos.GetProperty("ciclosAtivos").GetInt32(), todos.GetProperty("ciclosEncerrados").GetInt32(),
            todos.GetProperty("projetosAtivos").GetInt32(), todos.GetProperty("contratosAtivos").GetInt32(), todos.GetProperty("clientesAtivos").GetInt32(),
            todos.GetProperty("totalAtivos").GetInt32()));
    }

    [Fact]
    public async Task AJ_BI_02_Ativos_com_Projeto_ativo_mostra_os_Ativos_da_empresa_toda()
    {
        await CiclosAsync();
        await AtivoAsync("Sem ciclo");
        var ativos = await DataAsync(await Admin(_p1).GetAsync("/api/v1/ativos", Ct));
        Assert.Equal(4, ativos.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task AJ_BI_02_rota_de_ciclo_de_outro_Projeto_responde_403_projeto_fora_do_contexto()
    {
        var (_, _, _, c1, c2, c3, _) = await CiclosAsync();
        var p1 = Admin(_p1);

        await AssertForaDoContextoAsync(await p1.GetAsync($"/api/v1/base-instalada/{c2}", Ct));
        await AssertForaDoContextoAsync(await p1.GetAsync($"/api/v1/base-instalada/{c2}/historico", Ct));
        await AssertForaDoContextoAsync(await p1.GetAsync($"/api/v1/base-instalada/{c2}/timeline", Ct));
        await AssertForaDoContextoAsync(await p1.GetAsync($"/api/v1/base-instalada/{c2}/alteracoes", Ct));
        await AssertForaDoContextoAsync(await p1.GetAsync($"/api/v1/base-instalada/{c2}/attachments", Ct));
        await AssertForaDoContextoAsync(await p1.PatchAsync($"/api/v1/base-instalada/{c2}", Http.Body("""{"observacao":"x"}"""), Ct));
        await AssertForaDoContextoAsync(await p1.PostJsonAsync($"/api/v1/base-instalada/{c2}/encerrar", new { motivoEncerramento = "x" }));
        await AssertForaDoContextoAsync(await p1.GetAsync($"/api/v1/base-instalada/projetos/{_p2}/overview", Ct));
        var transicao = await p1.PostJsonAsync($"/api/v1/base-instalada/{c2}/transicionar-status", new { status = "EM_PROCESSO_DEVOLUCAO" });
        Assert.Equal(HttpStatusCode.Forbidden, transicao.StatusCode);
        Assert.Equal(CodigoForaDoContexto, (await transicao.JsonAsync()).GetProperty("code").GetString());

        Assert.Equal(9, await NegacoesNoProjetoAtivoAsync());
        var ciclo = await CicloTestData.CicloAsync(factory, c2);
        Assert.Equal((CicloStatus.Ativo, CicloSituacao.Ativo, (string?)null), (ciclo.Status, ciclo.Situacao, ciclo.Observacao)); // nada gravado
        Assert.Equal(HttpStatusCode.OK, (await p1.GetAsync($"/api/v1/base-instalada/{c1}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await p1.GetAsync($"/api/v1/base-instalada/{c3}", Ct)).StatusCode); // sem Projeto: nada a conferir
    }

    [Fact]
    public async Task AJ_BI_02_inclusao_de_ciclo_assume_o_Projeto_ativo_e_recusa_outro_Projeto()
    {
        var ativo = await AtivoAsync("Novo");
        var outro = await AtivoAsync("Outro");
        var p1 = Admin(_p1);

        var criado = await p1.PostJsonAsync("/api/v1/base-instalada", new { ativo_id = ativo, monitoramento = "SIM" });
        Assert.Equal(HttpStatusCode.Created, criado.StatusCode);
        var id = (await criado.JsonAsync()).GetProperty("data").GetProperty("id").GetInt32();
        Assert.Equal(_p1, (await CicloTestData.CicloAsync(factory, id)).ProjetoId);

        await AssertForaDoContextoAsync(await p1.PostJsonAsync("/api/v1/base-instalada", new { ativo_id = outro, monitoramento = "SIM", projeto_id = _p2 }));
        Assert.False(await factory.WithDbAsync(db => db.BaseInstaladaCiclos.AnyAsync(c => c.AtivoId == outro, Ct)));
    }

    // ── AJ-API-02 — importação do escopo contratado segue o Projeto ativo ───────────────────────────────────────────

    private static string Escopo(string codigoProjeto, string externalId) => $$"""
        {"sourceSystem":"TECNOSET","externalId":"{{externalId}}","description":"Lote B09",
         "cliente":{"cnpj":"12.345.678/0001-95","razaoSocial":"Cliente Integrado","nomeFantasia":"CI","endereco":"Rua A","cidade":"São Paulo","estado":"SP","cep":"01000-000"},
         "projeto":{"codigoProjeto":"{{codigoProjeto}}","nomeProjeto":"Projeto {{codigoProjeto}}","dataInicio":"2027-01-01"},
         "itens":[{"externalItemId":"IT-{{externalId}}",
           "loja":{"codigoTerceiros":"244/4","nomeFantasia":"Loja Centro","tipo":"loja","endereco":"Rua das Flores","numero":"100","bairro":"Centro",
                   "cidade":"Campinas","uf":"SP","cep":"13010000"},
           "fabricante":{"nome":"Dell"},"tipoAtivo":{"nome":"Notebook"},"modelo":{"nome":"Latitude","partNumber":"PN-1","codigoTerceiros":"PRD-1"},"quantidade":1}]}
        """;

    private static Task<HttpResponseMessage> ImportarAsync(HttpClient client, string json) =>
        client.PostAsync("/api/v1/integracoes/escopo-contratado", Http.Body(json), Ct);

    [Fact]
    public async Task AJ_API_02_importacao_de_outro_Projeto_e_recusada_sem_gravar_nada_e_a_do_Projeto_ativo_segue_a_AJ_API_01()
    {
        var p1 = Admin(_p1);

        // Escopo de P2 (existente) e de um Projeto que a importação criaria: recusados, nada gravado.
        await AssertForaDoContextoAsync(await ImportarAsync(p1, Escopo("PRJ-B2", "EXT-P2")));
        await AssertForaDoContextoAsync(await ImportarAsync(p1, Escopo("PRJ-NOVO", "EXT-NOVO")));
        await factory.WithDbAsync(async db =>
        {
            Assert.Equal((0, 0, 0, 0, 0, 0, 0), (await db.IntegrationImports.CountAsync(Ct), await db.EscopoContratadoItens.IgnoreQueryFilters().CountAsync(Ct),
                await db.IntegrationLogs.CountAsync(Ct), await db.Clientes.IgnoreQueryFilters().CountAsync(Ct), await db.VinculosClientes.CountAsync(Ct),
                await db.Ativos.IgnoreQueryFilters().CountAsync(Ct), await db.DomainEvents.CountAsync(Ct)));
            Assert.False(await db.Projetos.IgnoreQueryFilters().AnyAsync(p => p.CodigoProjeto == "PRJ-NOVO", Ct));
            return 0;
        });
        Assert.Equal(2, await NegacoesNoProjetoAtivoAsync());

        // Escopo de P1: segue as regras da AJ-API-01 (loja criada, Vínculo de Cliente com o Projeto, ativo e ciclo Pendente).
        var aceito = await ImportarAsync(p1, Escopo("PRJ-1", "EXT-P1"));
        Assert.Equal(HttpStatusCode.Created, aceito.StatusCode);
        var item = (await aceito.JsonAsync()).GetProperty("data").GetProperty("items")[0];
        Assert.Equal(("VALIDADO", _p1, true, true), (item.GetProperty("status").GetString(), item.GetProperty("projetoId").GetInt32(),
            item.GetProperty("lojaCriada").GetBoolean(), item.GetProperty("vinculoCriado").GetBoolean()));
    }

    [Fact]
    public async Task AJ_API_02_lista_de_importacoes_e_itens_com_Projeto_ativo_so_os_dele()
    {
        var todos = Admin();
        var importP1 = (await (await ImportarAsync(todos, Escopo("PRJ-1", "EXT-1"))).JsonAsync()).GetProperty("data").GetProperty("importId").GetInt32();
        var importP2 = (await (await ImportarAsync(todos, Escopo("PRJ-B2", "EXT-2"))).JsonAsync()).GetProperty("data").GetProperty("importId").GetInt32();

        var p1 = Admin(_p1);
        Assert.Equal([importP1],
            (await DataAsync(await p1.GetAsync("/api/v1/integracoes/importacoes", Ct))).GetProperty("data").EnumerateArray().Select(i => i.GetProperty("id").GetInt32()));
        Assert.Equal(["PRJ-1"],
            Campo((await DataAsync(await p1.GetAsync("/api/v1/integracoes/escopo-contratado/itens", Ct))).GetProperty("data"), "codigo_projeto"));
        Assert.Equal(HttpStatusCode.Forbidden, (await p1.GetAsync($"/api/v1/integracoes/importacoes/{importP2}", Ct)).StatusCode);

        Assert.Equal(2, (await DataAsync(await todos.GetAsync("/api/v1/integracoes/importacoes", Ct))).GetProperty("total").GetInt32());
    }

    // ── AJ-CLI-01 — Clientes por empresa e Vínculos de Clientes pelo Projeto ativo ──────────────────────────────────

    [Fact]
    public async Task AJ_CLI_01_Clientes_da_empresa_toda_e_o_filtro_de_Projeto_pelos_vinculos_Ativos_do_contexto()
    {
        var lojaP1 = await LojaAsync("Loja P1");
        await VinculoAsync(lojaP1, _p1);
        var lojaP2 = await LojaAsync("Loja P2");
        await VinculoAsync(lojaP2, _p2);
        await LojaAsync("Loja sem vinculo");
        var ctP2 = await ContratoAsync(_p2, "CT-P2");
        var p1 = Admin(_p1);

        // A loja sem vínculo com P1 aparece: o Cliente é da empresa.
        Assert.Equal(["Loja P1", "Loja P2", "Loja sem vinculo"],
            Campo((await DataAsync(await p1.GetAsync("/api/v1/clientes", Ct))).GetProperty("data"), "razao_social"));
        Assert.Equal(["Loja P1"], Campo((await DataAsync(await p1.GetAsync($"/api/v1/clientes?projeto_id={_p1}", Ct))).GetProperty("data"), "razao_social"));
        // Projeto (ou Contrato) fora do contexto no filtro: a lista vazia, sem erro.
        Assert.Equal(0, (await DataAsync(await p1.GetAsync($"/api/v1/clientes?projeto_id={_p2}", Ct))).GetProperty("total").GetInt32());
        Assert.Equal(0, (await DataAsync(await p1.GetAsync($"/api/v1/clientes?contrato_id={ctP2}", Ct))).GetProperty("total").GetInt32());
        // O detalhe da loja de outro Projeto continua aberto (o Cliente é da empresa).
        Assert.Equal(HttpStatusCode.OK, (await p1.GetAsync($"/api/v1/clientes/{lojaP2}", Ct)).StatusCode);
    }

    [Fact]
    public async Task AJ_CLI_01_Vinculos_de_Clientes_com_Projeto_ativo_so_os_de_P1_e_inclusao_com_P2_recusada()
    {
        var loja = await LojaAsync("Loja L");
        await VinculoAsync(loja, _p1);
        var deP2 = await VinculoAsync(loja, _p2);
        var p1 = Admin(_p1);

        Assert.Equal(["PRJ-1"], Campo((await DataAsync(await p1.GetAsync("/api/v1/vinculos-clientes", Ct))).GetProperty("data"), "codigo_projeto"));
        Assert.Equal(["PRJ-1"], Campo(await DataAsync(await p1.GetAsync("/api/v1/vinculos-clientes/opcoes/projetos?todos=true", Ct)), "codigo_projeto"));
        Assert.Empty((await DataAsync(await p1.GetAsync($"/api/v1/vinculos-clientes/opcoes/contratos?projeto_id={_p2}", Ct))).EnumerateArray());

        var inclusao = await p1.PostAsJsonAsync("/api/v1/vinculos-clientes",
            new { cliente_id = loja, projeto_id = _p2, vigencia_inicial = "2028-01-01" }, Ct);
        await AssertForaDoContextoAsync(inclusao);
        Assert.Equal(2, await factory.WithDbAsync(db => db.VinculosClientes.CountAsync(Ct))); // nada gravado
        await AssertForaDoContextoAsync(await p1.GetAsync($"/api/v1/vinculos-clientes/{deP2}", Ct));
        await AssertForaDoContextoAsync(await p1.GetAsync($"/api/v1/vinculos-clientes/{deP2}/alteracoes", Ct));
        Assert.Equal(3, await NegacoesNoProjetoAtivoAsync());

        // Com "Todos os Projetos", a abrangência (o administrador: os dois).
        Assert.Equal(2, (await DataAsync(await Admin().GetAsync("/api/v1/vinculos-clientes", Ct))).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task AJ_CLI_01_detalhe_do_Cliente_com_Projeto_ativo_mostra_so_o_vinculo_e_o_ciclo_de_P1()
    {
        var loja = await LojaAsync("Loja L");
        await VinculoAsync(loja, _p1);
        await VinculoAsync(loja, _p2);
        await CicloAsync("BI-2027-000011", await AtivoAsync("X1"), _p1, lojaId: loja);
        await CicloAsync("BI-2027-000012", await AtivoAsync("X2"), _p2, lojaId: loja);

        var p1 = await DataAsync(await Admin(_p1).GetAsync($"/api/v1/clientes/{loja}", Ct));
        Assert.Equal(["PRJ-1"], Campo(p1.GetProperty("vinculos"), "codigo_projeto"));
        Assert.Equal(["BI-2027-000011"], Campo(p1.GetProperty("ciclos"), "ciclo_codigo"));

        var todos = await DataAsync(await Admin().GetAsync($"/api/v1/clientes/{loja}", Ct));
        Assert.Equal(2, todos.GetProperty("vinculos").GetArrayLength());
        Assert.Equal(2, todos.GetProperty("ciclos").GetArrayLength());
    }
}
