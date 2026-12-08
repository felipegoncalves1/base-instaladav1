using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// /api/v1/vinculos-clientes de ponta a ponta (bloco B07): o Vínculo de Cliente — cadastro, edição e tela "Vínculos de Clientes" (CLI-04) e
/// encerramento com a verificação "ciclo sem vínculo" e as operações simultâneas (CLI-05) — e o encerramento dos vínculos pelo Projeto (PRJ-03, pela
/// regra da AJ-PRJ-01) e a trava da exclusão do Projeto (PRJ-04), agora com o Vínculo de Cliente real.
/// </summary>
public sealed class VinculosClientesApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _seed = null!;

    public async ValueTask InitializeAsync()
    {
        _seed = await factory.ResetAsync();
        await factory.GrantAdminAsync("vinculos_clientes", "projetos", "contratos");
        // Hoje (São Paulo): 10/07/2027 — as datas dos critérios das histórias.
        factory.Time.Set(new DateTimeOffset(2027, 7, 10, 15, 0, 0, TimeSpan.Zero));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Url = "/api/v1/vinculos-clientes";

    private HttpClient Admin(int? bu = null) => factory.ClientFor(_seed.Admin, "admin", bu ?? _seed.Bu1);

    private HttpClient Ana() => factory.ClientFor(_seed.Ana, "ana", _seed.Bu1);

    // ── Dados preparados ─────────────────────────────────────────────────────────────────────────────────────────────

    private Task<int> ClienteAsync(string razao, string? fantasia = "Loja", string status = ClienteStatus.Ativo, int? bu = null, string cidade = "Campinas") =>
        factory.WithDbAsync(async db =>
        {
            var c = Cliente.Create(bu ?? _seed.Bu1, razao, fantasia, "11222333000181", $"Rua {razao}", null, status);
            (c.Numero, c.Bairro, c.Cidade, c.Uf, c.Cep) = ("10", "Centro", cidade, "SP", "13010-000");
            db.Clientes.Add(c);
            await db.SaveChangesAsync(Ct);
            return c.Id;
        });

    private Task<int> ProjetoAsync(string codigo, string status = ProjetoStatus.Ativo, int? bu = null) =>
        factory.WithDbAsync(async db =>
        {
            var p = new Projeto { BusinessUnitId = bu ?? _seed.Bu1, CodigoProjeto = codigo, NomeProjeto = $"Projeto {codigo}", Status = status };
            db.Projetos.Add(p);
            await db.SaveChangesAsync(Ct);
            return p.Id;
        });

    private Task<int> ContratoAsync(int projetoId, string numero, string tipo = ContratoTipo.Contrato, string status = ContratoStatus.Ativo) =>
        factory.WithDbAsync(async db =>
        {
            var c = new Contrato { BusinessUnitId = _seed.Bu1, ProjetoId = projetoId, NumeroContrato = numero, Tipo = tipo, Status = status };
            db.Contratos.Add(c);
            await db.SaveChangesAsync(Ct);
            return c.Id;
        });

    private Task<int> CicloAsync(int clienteId, int projetoId, int? contratoId, string status, string codigo) =>
        factory.WithDbAsync(async db =>
        {
            var ativo = new Ativo { BusinessUnitId = _seed.Bu1, Descricao = "Impressora", NumeroSerie = $"SN-{codigo}" };
            db.Ativos.Add(ativo);
            await db.SaveChangesAsync(Ct);
            var ciclo = new BaseInstaladaCiclo
            {
                BusinessUnitId = _seed.Bu1, CicloCodigo = codigo, AtivoId = ativo.Id, ClienteId = clienteId, ProjetoId = projetoId, ContratoId = contratoId,
                Status = status, Situacao = status == "ATIVO" ? "ATIVO" : "INATIVO", DataInicio = new DateTime(2027, 1, 1),
            };
            db.BaseInstaladaCiclos.Add(ciclo);
            await db.SaveChangesAsync(Ct);
            return ciclo.Id;
        });

    /// <summary>Vínculo gravado direto no banco (dado preparado), com a situação informada.</summary>
    private Task<int> VinculoNoBancoAsync(int clienteId, int projetoId, DateTime inicio, DateTime? fim = null, int? contratoId = null,
        string status = VinculoClienteStatus.Ativo) =>
        factory.WithDbAsync(async db =>
        {
            var v = VinculoCliente.Create(_seed.Bu1, clienteId, projetoId, contratoId, inicio, fim);
            v.Status = status;
            db.VinculosClientes.Add(v);
            await db.SaveChangesAsync(Ct);
            return v.Id;
        });

    private Task<VinculoCliente> VinculoAsync(int id) =>
        factory.WithDbAsync(db => db.VinculosClientes.AsNoTracking().SingleAsync(v => v.Id == id, Ct));

    private static object Novo(int clienteId, int projetoId, string inicio, string? fim = null, int? contratoId = null) => new
    {
        cliente_id = clienteId, projeto_id = projetoId, contrato_id = contratoId, vigencia_inicial = inicio, vigencia_final = fim,
    };

    private async Task<int> CriarAsync(object body, HttpClient? client = null)
    {
        var response = await (client ?? Admin()).PostAsJsonAsync(Url, body, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var data = (await response.JsonAsync()).AssertSuccess("Vínculo de Cliente criado com sucesso.");
        Assert.Equal(["id"], data.Keys());
        return data.GetProperty("id").GetInt32();
    }

    private async Task<JsonElement> RecusaAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        return (await response.JsonAsync()).GetProperty("error");
    }

    private static string FieldMessage(JsonElement error, string field) =>
        error.GetProperty("details").EnumerateArray().Single(d => d.GetProperty("field").GetString() == field).GetProperty("message").GetString()!;

    private async Task<JsonElement> DetalheAsync(int id, HttpClient? client = null) =>
        (await (await (client ?? Admin()).GetAsync($"{Url}/{id}", Ct)).JsonAsync()).AssertSuccess("Vínculo de Cliente encontrado.");

    private async Task<JsonElement> ListaAsync(string query, HttpClient? client = null) =>
        (await (await (client ?? Admin()).GetAsync($"{Url}{query}", Ct)).JsonAsync()).AssertSuccess("Vínculos de Clientes listados com sucesso.");

    private Task<HttpResponseMessage> EncerrarAsync(int id, string? data, string? justificativa, HttpClient? client = null) =>
        (client ?? Admin()).PostAsJsonAsync($"{Url}/{id}/encerrar", new { data_encerramento = data, justificativa }, Ct);

    private Task<int> AuditCountAsync(string action) => factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == action, Ct));

    // ── CLI-04 — cadastro ────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CLI04_cadastro_com_cliente_e_Projeto_Ativos_fica_Ativo_sem_Contrato_com_trilha_e_evento()
    {
        var loja = await ClienteAsync("Mercado Alfa", "Filial Centro");
        var id = await CriarAsync(new { cliente_id = loja, projeto_id = _seed.ProjetoAtivo, vigencia_inicial = "2027-01-01", status = "ENCERRADO" });

        var detalhe = await DetalheAsync(id);
        Assert.Equal(
        [
            "id", "business_unit_id", "cliente_id", "cliente_razao_social", "cliente_nome_fantasia", "cliente_codigo_terceiros", "cliente_endereco",
            "cliente_status", "projeto_id", "codigo_projeto", "nome_projeto", "projeto_status", "contrato_id", "numero_contrato", "vigencia_inicial",
            "vigencia_final", "status", "encerrado_antes_do_inicio", "justificativa", "vigente_hoje", "somente_leitura", "created_at", "updated_at",
            "version",
        ], detalhe.Keys());
        Assert.Equal(("ATIVO", JsonValueKind.Null, "2027-01-01", JsonValueKind.Null, true),
            (detalhe.GetProperty("status").GetString(), detalhe.GetProperty("contrato_id").ValueKind, detalhe.GetProperty("vigencia_inicial").GetString(),
                detalhe.GetProperty("vigencia_final").ValueKind, detalhe.GetProperty("vigente_hoje").GetBoolean()));
        Assert.Equal(("Rua Mercado Alfa, 10 — Centro — Campinas/SP", "PRJ-1", false),
            (detalhe.GetProperty("cliente_endereco").GetString(), detalhe.GetProperty("codigo_projeto").GetString(),
                detalhe.GetProperty("somente_leitura").GetBoolean()));

        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "criacao_vinculo_cliente", Ct));
        Assert.Equal(("vinculos_clientes", (int?)id, (int?)_seed.Bu1), (trilha.Entity, trilha.RecordId, trilha.BusinessUnitId));
        var evento = await factory.WithDbAsync(db => db.DomainEvents.SingleAsync(e => e.EventType == "vinculo_cliente.criado", Ct));
        var data = JsonNode.Parse(evento.PayloadJson)!["data"]!;
        Assert.Equal((id, loja, "2027-01-01"), (data["vinculoClienteId"]!.GetValue<int>(), data["clienteId"]!.GetValue<int>(),
            data["vigenciaInicial"]!.GetValue<string>()));
        var historico = (await (await Admin().GetAsync($"{Url}/{id}/alteracoes", Ct)).JsonAsync()).AssertSuccess("Success");
        Assert.Equal(("criacao_vinculo_cliente", "create"), (historico[0].GetProperty("action").GetString(), historico[0].GetProperty("type").GetString()));
    }

    [Fact]
    public async Task CLI04_lista_de_Contratos_do_Projeto_so_os_Contratos_Ativos_sem_os_Aditivos()
    {
        var p1 = await ProjetoAsync("P1");
        await ContratoAsync(p1, "A");
        await ContratoAsync(p1, "B");
        await ContratoAsync(p1, "A1", ContratoTipo.Aditivo);
        await ContratoAsync(p1, "Z", status: ContratoStatus.Encerrado);

        var opcoes = (await (await Admin().GetAsync($"{Url}/opcoes/contratos?projeto_id={p1}", Ct)).JsonAsync()).AssertSuccess("Opções listadas com sucesso.");

        Assert.Equal(["A", "B"], opcoes.EnumerateArray().Select(c => c.GetProperty("numero_contrato").GetString()));
        Assert.Equal(["id", "label", "numero_contrato"], opcoes[0].Keys());
        var projetos = (await (await Admin().GetAsync($"{Url}/opcoes/projetos", Ct)).JsonAsync()).GetProperty("data");
        Assert.DoesNotContain(projetos.EnumerateArray(), p => p.GetProperty("codigo_projeto").GetString() == "PRJ-2"); // Inativo
        // O filtro da lista oferece também os não Ativos (todos=true): o Projeto Inativo e o Contrato Encerrado, ainda sem o Aditivo.
        var todosProjetos = (await (await Admin().GetAsync($"{Url}/opcoes/projetos?todos=true", Ct)).JsonAsync()).GetProperty("data");
        Assert.Contains(todosProjetos.EnumerateArray(), p => p.GetProperty("codigo_projeto").GetString() == "PRJ-2");
        var todosContratos = (await (await Admin().GetAsync($"{Url}/opcoes/contratos?projeto_id={p1}&todos=true", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(["A", "B", "Z"], todosContratos.EnumerateArray().Select(c => c.GetProperty("numero_contrato").GetString()));
    }

    [Fact]
    public async Task CLI04_recusas_no_campo_Contrato_de_outro_Projeto_Aditivo_Projeto_Bloqueado_e_Vigencia_Final_anterior()
    {
        var loja = await ClienteAsync("Loja L");
        var p1 = await ProjetoAsync("P1");
        var p2 = await ProjetoAsync("P2");
        var contratoC = await ContratoAsync(p2, "C");
        var aditivo = await ContratoAsync(p1, "A1", ContratoTipo.Aditivo);
        var encerrado = await ContratoAsync(p1, "E", status: ContratoStatus.Encerrado); // dado preparado até as histórias de Contratos
        var bloqueado = await ProjetoAsync("PB", ProjetoStatus.Bloqueado);

        var outroProjeto = await RecusaAsync(await Admin().PostAsJsonAsync(Url, Novo(loja, p1, "2027-01-01", contratoId: contratoC), Ct), HttpStatusCode.BadRequest);
        Assert.Equal("O Contrato C não pertence ao Projeto P1.", FieldMessage(outroProjeto, "contrato_id"));
        Assert.Equal("Aditivo não recebe vínculo: informe o Contrato de origem.",
            FieldMessage(await RecusaAsync(await Admin().PostAsJsonAsync(Url, Novo(loja, p1, "2027-01-01", contratoId: aditivo), Ct), HttpStatusCode.BadRequest),
                "contrato_id"));
        Assert.Equal("O Contrato E está Encerrado e não aceita Vínculo de Cliente novo.",
            FieldMessage(await RecusaAsync(await Admin().PostAsJsonAsync(Url, Novo(loja, p1, "2027-01-01", contratoId: encerrado), Ct), HttpStatusCode.BadRequest),
                "contrato_id"));
        Assert.Equal("O Projeto PB está Bloqueado e não aceita Vínculo de Cliente novo.",
            FieldMessage(await RecusaAsync(await Admin().PostAsJsonAsync(Url, Novo(loja, bloqueado, "2027-01-01"), Ct), HttpStatusCode.BadRequest), "projeto_id"));
        Assert.Equal("A Vigência Final deve ser igual ou posterior à Vigência Inicial.",
            FieldMessage(await RecusaAsync(await Admin().PostAsJsonAsync(Url, Novo(loja, p1, "2027-03-01", "2027-02-28"), Ct), HttpStatusCode.BadRequest),
                "vigencia_final"));
        Assert.Equal(0, await factory.WithDbAsync(db => db.VinculosClientes.CountAsync(Ct)));
    }

    [Fact]
    public async Task CLI04_todos_os_erros_de_uma_vez_e_o_cliente_Inativo_recusado_no_campo()
    {
        var vazio = await RecusaAsync(await Admin().PostAsJsonAsync(Url, new { }, Ct), HttpStatusCode.BadRequest);
        Assert.Equal("O campo Cliente é obrigatório.", vazio.GetProperty("message").GetString());
        Assert.Equal(["cliente_id", "projeto_id", "vigencia_inicial"], vazio.GetProperty("details").EnumerateArray().Select(d => d.GetProperty("field").GetString()));

        var inativo = await ClienteAsync("Loja Fechada", "Centro", ClienteStatus.Inativo);
        var recusa = await RecusaAsync(await Admin().PostAsJsonAsync(Url, Novo(inativo, _seed.ProjetoAtivo, "2027-01-01"), Ct), HttpStatusCode.BadRequest);
        Assert.Equal("O Cliente Loja Fechada (Centro) está Inativo e não aceita Vínculo de Cliente novo.", FieldMessage(recusa, "cliente_id"));
        Assert.Equal("Informe uma data válida no campo Vigência Inicial.",
            FieldMessage(await RecusaAsync(await Admin().PostAsJsonAsync(Url, Novo(inativo, _seed.ProjetoAtivo, "31/12/2027"), Ct), HttpStatusCode.BadRequest),
                "vigencia_inicial"));
    }

    // ── CLI-04 — duplicidade ─────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CLI04_duplicidade_por_vigencias_que_se_cruzam_inclusive_com_Encerrado_e_Projetos_diferentes_coexistem()
    {
        var loja = await ClienteAsync("Loja L");
        var p1 = await ProjetoAsync("P1");
        var p2 = await ProjetoAsync("P2");
        await CriarAsync(Novo(loja, p1, "2027-01-01"));

        var duplicado = await Admin().PostAsJsonAsync(Url, Novo(loja, p1, "2027-06-01"), Ct);
        Assert.Equal(HttpStatusCode.Conflict, duplicado.StatusCode);
        (await duplicado.JsonAsync()).AssertError("VINCULO_CLIENTE_DUPLICADO", "Já existe vínculo deste Cliente com o mesmo Projeto e Contrato na vigência informada.");
        await CriarAsync(Novo(loja, p2, "2027-01-01")); // Projetos diferentes coexistem

        var outra = await ClienteAsync("Loja M");
        await CriarAsync(Novo(outra, p1, "2027-01-01", "2027-05-31"));
        await CriarAsync(Novo(outra, p1, "2027-06-01")); // sem cruzar: aceito
        var contrato = await ContratoAsync(p1, "A");
        await CriarAsync(Novo(outra, p1, "2027-01-01", contratoId: contrato)); // com Contrato é outro valor: coexistem

        // Inclusive com vínculo Encerrado.
        var terceira = await ClienteAsync("Loja N");
        await VinculoNoBancoAsync(terceira, p1, new DateTime(2027, 1, 1), new DateTime(2027, 3, 31), status: VinculoClienteStatus.Encerrado);
        Assert.Equal(HttpStatusCode.Conflict, (await Admin().PostAsJsonAsync(Url, Novo(terceira, p1, "2027-03-01"), Ct)).StatusCode);
        await CriarAsync(Novo(terceira, p1, "2027-04-01"));
    }

    // ── CLI-04 — edição ──────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CLI04_edicao_nao_troca_cliente_nem_Projeto_e_o_Encerrado_e_somente_leitura()
    {
        var loja = await ClienteAsync("Loja L");
        var outra = await ClienteAsync("Loja M");
        var id = await CriarAsync(Novo(loja, _seed.ProjetoAtivo, "2027-01-01"));

        var troca = await RecusaAsync(await Admin().PutAsJsonAsync($"{Url}/{id}", new { cliente_id = outra, projeto_id = _seed.ProjetoInativo }, Ct),
            HttpStatusCode.BadRequest);
        Assert.Equal("O Cliente do vínculo não muda depois de gravado: encerre o vínculo e crie outro.", FieldMessage(troca, "cliente_id"));
        Assert.Equal("O Projeto do vínculo não muda depois de gravado: encerre o vínculo e crie outro.", FieldMessage(troca, "projeto_id"));
        var depois = await VinculoAsync(id);
        Assert.Equal((loja, _seed.ProjetoAtivo), (depois.ClienteId, depois.ProjetoId));

        var encerrado = await VinculoNoBancoAsync(loja, _seed.ProjetoAtivo, new DateTime(2026, 1, 1), new DateTime(2026, 12, 31),
            status: VinculoClienteStatus.Encerrado);
        var edicao = await Admin().PatchAsJsonAsync($"{Url}/{encerrado}", new { vigencia_final = "2026-11-30" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, edicao.StatusCode);
        (await edicao.JsonAsync()).AssertError("VALIDATION_ERROR", "Vínculo encerrado é somente leitura.");
        Assert.True((await DetalheAsync(encerrado)).GetProperty("somente_leitura").GetBoolean());
    }

    [Fact]
    public async Task CLI04_edicao_que_deixaria_o_ciclo_sem_vinculo_vigente_e_recusada_e_lista_o_ciclo()
    {
        // Dado preparado no teste (antes da AJ-BI-01, a loja do ciclo é o cliente_id do ciclo): ciclo Ativo da loja em P1 com o Contrato A, coberto só
        // pelo vínculo sem Contrato.
        var loja = await ClienteAsync("Loja L");
        var p1 = await ProjetoAsync("P1");
        var a = await ContratoAsync(p1, "A");
        var b = await ContratoAsync(p1, "B");
        var id = await CriarAsync(Novo(loja, p1, "2027-01-01"));
        await CicloAsync(loja, p1, a, "ATIVO", "BI-2027-000001");

        var recusa = await Admin().PatchAsJsonAsync($"{Url}/{id}", new { contrato_id = b }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, recusa.StatusCode);
        var error = (await recusa.JsonAsync()).AssertError("VINCULO_CLIENTE_SEM_COBERTURA",
            "O vínculo não pode ser alterado: os ciclos BI-2027-000001 ficariam sem vínculo. Encerre os ciclos ou crie outro vínculo antes.");
        Assert.Equal("BI-2027-000001", Assert.Single(error.GetProperty("details").EnumerateArray()).GetProperty("ciclo_codigo").GetString());
        Assert.Null((await VinculoAsync(id)).ContratoId);

        // A edição para o Contrato A continua cobrindo o ciclo: aceita, com o histórico e a versão.
        var ok = await Admin().PatchAsJsonAsync($"{Url}/{id}", new { contrato_id = a, version = 0 }, Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var detalhe = (await ok.JsonAsync()).AssertSuccess("Vínculo de Cliente atualizado com sucesso.");
        Assert.Equal(("A", 1), (detalhe.GetProperty("numero_contrato").GetString(), detalhe.GetProperty("version").GetInt32()));
        var historico = (await (await Admin().GetAsync($"{Url}/{id}/alteracoes", Ct)).JsonAsync()).GetProperty("data");
        var mudanca = Assert.Single(historico[0].GetProperty("changes").EnumerateArray());
        Assert.Equal(("contrato_id", "A"), (mudanca.GetProperty("field").GetString(), mudanca.GetProperty("newValue").GetString())); // o Contrato pelo número
        Assert.Equal(1, await factory.WithDbAsync(db => db.DomainEvents.CountAsync(e => e.EventType == "vinculo_cliente.alterado", Ct)));

        // Dar Vigência Final ao vínculo sem outro vínculo depois deixaria o ciclo sem cobertura a partir do dia seguinte (a verificação da CLI-05).
        var antecipada = await Admin().PatchAsJsonAsync($"{Url}/{id}", new { vigencia_final = "2027-09-30" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, antecipada.StatusCode);
        Assert.Null((await VinculoAsync(id)).VigenciaFinal);

        var stale = await Admin().PatchAsJsonAsync($"{Url}/{id}", new { vigencia_final = "2028-01-31", version = 0 }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        (await stale.JsonAsync()).AssertError("CONCURRENCY_CONFLICT",
            "Outra pessoa alterou este registro enquanto você editava. Recarregue para ver a versão atual e refaça suas alterações.");
    }

    // ── CLI-04 — consulta ────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CLI04_pelo_atalho_do_cliente_os_vinculos_em_ordem_cronologica_com_a_etiqueta_do_cliente()
    {
        var loja = await ClienteAsync("Mercado Alfa", "Filial Centro");
        var outra = await ClienteAsync("Mercado Beta");
        var p2 = await ProjetoAsync("P2");
        await CriarAsync(Novo(loja, p2, "2027-02-01"));
        await CriarAsync(Novo(loja, _seed.ProjetoAtivo, "2026-03-01", "2026-12-31"));
        await CriarAsync(Novo(outra, _seed.ProjetoAtivo, "2026-01-01"));

        var page = await ListaAsync($"?cliente_id={loja}");

        Assert.Equal(["data", "total", "page", "pageSize"], page.Keys());
        var itens = page.GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(["PRJ-1", "P2"], itens.Select(v => v.GetProperty("codigo_projeto").GetString())); // 2026, depois 2027
        Assert.Equal(
        [
            "id", "cliente_id", "cliente_razao_social", "cliente_nome_fantasia", "cliente_codigo_terceiros", "cliente_endereco", "cliente_status",
            "projeto_id", "codigo_projeto", "nome_projeto", "contrato_id", "numero_contrato", "vigencia_inicial", "vigencia_final", "status",
            "encerrado_antes_do_inicio", "vigente_hoje",
        ], itens[0].Keys());
        Assert.Equal((false, true), (itens[0].GetProperty("vigente_hoje").GetBoolean(), itens[1].GetProperty("vigente_hoje").GetBoolean()));

        var etiqueta = (await (await Admin().GetAsync($"{Url}/opcoes/clientes?id={loja}&todos=true", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal("Mercado Alfa (Filial Centro) — Rua Mercado Alfa, 10 — Centro — Campinas/SP", Assert.Single(etiqueta.EnumerateArray()).GetProperty("label").GetString());
    }

    [Fact]
    public async Task CLI04_filtros_por_texto_do_cliente_Projeto_Contrato_situacao_e_vigencia_que_cruza_o_periodo()
    {
        var alfa = await ClienteAsync("Mercado Alfa", "Filial Centro", cidade: "Jundiaí");
        var beta = await ClienteAsync("Mercado Beta");
        var p2 = await ProjetoAsync("P2");
        var contrato = await ContratoAsync(_seed.ProjetoAtivo, "A");
        await CriarAsync(Novo(alfa, _seed.ProjetoAtivo, "2027-01-01", contratoId: contrato));
        await CriarAsync(Novo(beta, p2, "2026-01-01", "2026-06-30"));
        await VinculoNoBancoAsync(beta, _seed.ProjetoAtivo, new DateTime(2026, 1, 1), new DateTime(2026, 3, 31), status: VinculoClienteStatus.Encerrado);

        static IEnumerable<string?> Lojas(JsonElement page) => page.GetProperty("data").EnumerateArray().Select(v => v.GetProperty("cliente_razao_social").GetString());
        Assert.Equal(["Mercado Alfa"], Lojas(await ListaAsync("?cliente=centro%20jundiai")));
        Assert.Equal(["Mercado Beta"], Lojas(await ListaAsync($"?projeto_id={p2}")));
        Assert.Equal(["Mercado Alfa"], Lojas(await ListaAsync($"?contrato_id={contrato}")));
        Assert.Equal(["Mercado Beta"], Lojas(await ListaAsync("?status=ENCERRADO")));
        Assert.Equal(["Mercado Beta", "Mercado Beta"], Lojas(await ListaAsync("?periodo_inicio=2026-01-01&periodo_fim=2026-12-31")));
        Assert.Equal(["Mercado Alfa"], Lojas(await ListaAsync("?periodo_inicio=2027-03-01")));
        Assert.Equal(3, (await ListaAsync(string.Empty)).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task CLI04_busca_unica_por_palavras_no_cliente_no_Projeto_e_no_Contrato()
    {
        var alfa = await ClienteAsync("Mercado Alfa", "Filial Centro", cidade: "Jundiaí");
        var beta = await ClienteAsync("Mercado Beta");
        await factory.WithDbAsync(async db =>
        {
            (await db.Clientes.SingleAsync(c => c.Id == beta, Ct)).Cnpj = "22333444000172";
            return await db.SaveChangesAsync(Ct);
        });
        var p2 = await ProjetoAsync("P2"); // "Projeto P2"
        var contrato = await ContratoAsync(_seed.ProjetoAtivo, "CT-77");
        await CriarAsync(Novo(alfa, _seed.ProjetoAtivo, "2027-01-01", contratoId: contrato));
        await CriarAsync(Novo(beta, p2, "2026-01-01", "2026-06-30"));

        static IEnumerable<string?> Lojas(JsonElement page) => page.GetProperty("data").EnumerateArray().Select(v => v.GetProperty("cliente_razao_social").GetString());
        async Task<IEnumerable<string?>> Buscar(string busca) => Lojas(await ListaAsync($"?busca={Uri.EscapeDataString(busca)}")).Order();

        Assert.Equal(["Mercado Alfa"], await Buscar("JUNDIAI"));           // cidade do cliente, sem acento
        Assert.Equal(["Mercado Alfa"], await Buscar("filial"));            // Nome Fantasia
        Assert.Equal(["Mercado Beta"], await Buscar("22.333.444"));        // CNPJ com máscara
        Assert.Equal(["Mercado Alfa"], await Buscar("prj-1"));             // código do Projeto
        Assert.Equal(["Mercado Alfa"], await Buscar("projeto ativo"));     // nome do Projeto (as duas palavras)
        Assert.Equal(["Mercado Alfa"], await Buscar("ct-77"));             // número do Contrato
        Assert.Equal(["Mercado Beta"], await Buscar("beta p2"));           // cada palavra num campo diferente (cliente e Projeto)
        Assert.Empty(await Buscar("alfa p2"));                             // todas as palavras precisam casar
        Assert.Equal(["Mercado Alfa", "Mercado Beta"], await Buscar("  mercado  "));
        // O filtro "cliente" continua só no cliente; junto com a busca, os dois valem.
        Assert.Empty(Lojas(await ListaAsync("?cliente=p2")));
        Assert.Equal(["Mercado Alfa"], Lojas(await ListaAsync("?cliente=mercado&busca=ct-77")));
        Assert.Equal(1, (await ListaAsync($"?busca=projeto&projeto_id={p2}")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task CLI04_usuario_restrito_ao_P1_ve_so_os_vinculos_de_P1_e_o_Projeto_fora_e_negado_com_a_trilha()
    {
        await factory.GrantAsync("Operador", true, true, true, false, "vinculos_clientes");
        var p2 = await ProjetoAsync("P2");
        var loja = await ClienteAsync("Loja L");
        await CriarAsync(Novo(loja, _seed.ProjetoAtivo, "2027-01-01"));
        var deP2 = await CriarAsync(Novo(loja, p2, "2027-01-01"));
        await factory.RestrictProjectsAsync(_seed.Ana, _seed.Bu1, _seed.ProjetoAtivo);

        var page = await ListaAsync(string.Empty, Ana());
        Assert.Equal(["PRJ-1"], page.GetProperty("data").EnumerateArray().Select(v => v.GetProperty("codigo_projeto").GetString()));
        Assert.Equal(0, (await ListaAsync($"?projeto_id={p2}", Ana())).GetProperty("total").GetInt32());

        var detalhe = await Ana().GetAsync($"{Url}/{deP2}", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, detalhe.StatusCode);
        (await detalhe.JsonAsync()).AssertError("projeto-fora-do-contexto", "O registro é de um Projeto fora do contexto da sessão.");
        var inclusao = await Ana().PostAsJsonAsync(Url, Novo(loja, p2, "2028-01-01"), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, inclusao.StatusCode);
        Assert.Equal(2, await factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "acesso_negado_operacional" && a.Entity == "vinculos_clientes", Ct)));
        var projetos = (await (await Ana().GetAsync($"{Url}/opcoes/projetos", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(["PRJ-1"], projetos.EnumerateArray().Select(p => p.GetProperty("codigo_projeto").GetString()));
    }

    [Fact]
    public async Task CLI04_CLI06_novo_vinculo_so_oferece_clientes_Ativos_e_o_filtro_oferece_todos()
    {
        await ClienteAsync("Loja Ativa");
        await ClienteAsync("Loja Inativa", status: ClienteStatus.Inativo);

        var novo = (await (await Admin().GetAsync($"{Url}/opcoes/clientes?search=loja", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(["Loja Ativa"], novo.EnumerateArray().Select(c => c.GetProperty("razao_social").GetString()));
        Assert.Equal(["id", "label", "razao_social", "nome_fantasia", "cnpj", "codigo_terceiros", "endereco", "status"], novo[0].Keys());
        var filtro = (await (await Admin().GetAsync($"{Url}/opcoes/clientes?search=loja&todos=true", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(["Loja Ativa", "Loja Inativa"], filtro.EnumerateArray().Select(c => c.GetProperty("razao_social").GetString()));
        var porEndereco = (await (await Admin().GetAsync($"{Url}/opcoes/clientes?search=rua%20loja%20ativa", Ct)).JsonAsync()).GetProperty("data");
        Assert.Single(porEndereco.EnumerateArray());
    }

    // ── CLI-04/CLI-05 — permissões e isolamento ──────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CLI04_CLI05_sem_a_acao_o_servidor_nega_e_registra_a_negacao()
    {
        var loja = await ClienteAsync("Loja L");
        var id = await CriarAsync(Novo(loja, _seed.ProjetoAtivo, "2027-01-01"));
        await factory.GrantAsync("Operador", false, true, false, false, "vinculos_clientes"); // Ana: só consultar

        var inclusao = await Ana().PostAsJsonAsync(Url, Novo(loja, _seed.ProjetoAtivo, "2028-01-01"), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, inclusao.StatusCode);
        var detail = (await inclusao.JsonAsync()).GetProperty("error").GetProperty("details")[0];
        Assert.Equal(("OPERATIONAL_PERMISSION_DENIED", "vinculos_clientes", "create"),
            (detail.GetProperty("code").GetString(), detail.GetProperty("moduleName").GetString(), detail.GetProperty("action").GetString()));
        Assert.Equal(1, await AuditCountAsync("acesso_negado_operacional"));

        var encerramento = await EncerrarAsync(id, "2027-07-31", "Fim", Ana());
        Assert.Equal(HttpStatusCode.Forbidden, encerramento.StatusCode);
        Assert.Equal("update", (await encerramento.JsonAsync()).GetProperty("error").GetProperty("details")[0].GetProperty("action").GetString());
        Assert.Equal(2, await AuditCountAsync("acesso_negado_operacional"));
        Assert.Equal(HttpStatusCode.OK, (await Ana().GetAsync($"{Url}/{id}", Ct)).StatusCode);

        await factory.GrantAsync("Operador", false, false, false, false, "vinculos_clientes");
        Assert.Equal(HttpStatusCode.Forbidden, (await Ana().GetAsync(Url, Ct)).StatusCode);
        Assert.Equal(3, await AuditCountAsync("acesso_negado_operacional"));
        Assert.Equal(VinculoClienteStatus.Ativo, (await VinculoAsync(id)).Status);
    }

    [Fact]
    public async Task Vinculo_de_outra_empresa_nao_aparece_e_a_tentativa_vai_para_a_trilha()
    {
        var lojaBu2 = await ClienteAsync("Loja BU2", bu: _seed.Bu2);
        var id = await factory.WithDbAsync(async db =>
        {
            var v = VinculoCliente.Create(_seed.Bu2, lojaBu2, _seed.ProjetoOutraBu, null, new DateTime(2027, 1, 1), null);
            db.VinculosClientes.Add(v);
            await db.SaveChangesAsync(Ct);
            return v.Id;
        });

        var response = await Admin().GetAsync($"{Url}/{id}", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        (await response.JsonAsync()).AssertError("NOT_FOUND", "Vínculo de Cliente não encontrado.");
        Assert.Equal(0, (await ListaAsync(string.Empty)).GetProperty("total").GetInt32());
        Assert.Equal(1, await AuditCountAsync("violacao_isolamento"));
    }

    // ── CLI-05 — encerramento ────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CLI05_encerramento_sem_ciclo_dependente_fica_Encerrado_com_a_data_como_Vigencia_Final_trilha_e_evento()
    {
        var loja = await ClienteAsync("Loja L");
        var id = await CriarAsync(Novo(loja, _seed.ProjetoAtivo, "2027-01-01"));

        var response = await EncerrarAsync(id, "2027-06-30", "Fim do atendimento");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var detalhe = (await response.JsonAsync()).AssertSuccess("Vínculo de Cliente encerrado com sucesso.");
        Assert.Equal(("ENCERRADO", "2027-06-30", "Fim do atendimento", false, true),
            (detalhe.GetProperty("status").GetString(), detalhe.GetProperty("vigencia_final").GetString(), detalhe.GetProperty("justificativa").GetString(),
                detalhe.GetProperty("vigente_hoje").GetBoolean(), detalhe.GetProperty("somente_leitura").GetBoolean()));
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "encerramento_vinculo_cliente", Ct));
        Assert.Equal("""{"status":"ATIVO","vigencia_final":null}""", trilha.OldValues);
        Assert.Equal(
            """{"status":"ENCERRADO","vigencia_final":"2027-06-30","encerrado_antes_do_inicio":false,"justificativa":"Fim do atendimento","motivo":"encerramento_vinculo","data_encerramento":"2027-06-30"}""",
            trilha.NewValues);
        Assert.Equal(_seed.Admin, trilha.ActorUserId);
        Assert.Equal(1, await factory.WithDbAsync(db => db.DomainEvents.CountAsync(e => e.EventType == "vinculo_cliente.encerrado", Ct)));
        Assert.Equal(1, (await ListaAsync($"?cliente_id={loja}")).GetProperty("total").GetInt32()); // sem exclusão: continua na consulta

        var deNovo = await EncerrarAsync(id, "2027-06-30", "De novo");
        Assert.Equal(HttpStatusCode.BadRequest, deNovo.StatusCode);
        (await deNovo.JsonAsync()).AssertError("VALIDATION_ERROR", "Vínculo encerrado é somente leitura.");
    }

    [Fact]
    public async Task CLI05_justificativa_e_data_obrigatorias_e_data_fora_da_vigencia_recusadas_no_campo()
    {
        var loja = await ClienteAsync("Loja L");
        var id = await CriarAsync(Novo(loja, _seed.ProjetoAtivo, "2027-03-01"));

        var semJustificativa = await RecusaAsync(await EncerrarAsync(id, "2027-06-30", null), HttpStatusCode.BadRequest);
        Assert.Equal("Informe a justificativa.", FieldMessage(semJustificativa, "justificativa"));
        var antes = await RecusaAsync(await EncerrarAsync(id, "2027-02-28", "Fim"), HttpStatusCode.BadRequest);
        Assert.Equal("A data de encerramento deve ser igual ou posterior à Vigência Inicial (01/03/2027).", FieldMessage(antes, "data_encerramento"));
        var semData = await RecusaAsync(await EncerrarAsync(id, null, null), HttpStatusCode.BadRequest);
        Assert.Equal(["data_encerramento", "justificativa"], semData.GetProperty("details").EnumerateArray().Select(d => d.GetProperty("field").GetString()));

        var comFim = await CriarAsync(Novo(loja, await ProjetoAsync("P2"), "2028-01-01", "2028-12-31"));
        Assert.Equal("A data de encerramento deve estar entre a Vigência Inicial (01/01/2028) e a Vigência Final (31/12/2028).",
            FieldMessage(await RecusaAsync(await EncerrarAsync(comFim, "2029-01-01", "Fim"), HttpStatusCode.BadRequest), "data_encerramento"));
        Assert.Equal(VinculoClienteStatus.Ativo, (await VinculoAsync(id)).Status);
    }

    [Fact]
    public async Task CLI05_ciclo_Pendente_coberto_so_pelo_vinculo_recusa_o_encerramento_e_o_ciclo_Encerrado_nao()
    {
        var loja = await ClienteAsync("Loja L");
        var v1 = await CriarAsync(Novo(loja, _seed.ProjetoAtivo, "2027-01-01"));
        await CicloAsync(loja, _seed.ProjetoAtivo, null, "PENDENTE", "BI-2027-000001");

        var recusa = await EncerrarAsync(v1, "2027-06-30", "Fim");
        Assert.Equal(HttpStatusCode.Conflict, recusa.StatusCode);
        (await recusa.JsonAsync()).AssertError("VINCULO_CLIENTE_SEM_COBERTURA",
            "O vínculo não pode ser encerrado: os ciclos BI-2027-000001 ficariam sem vínculo. Encerre os ciclos ou crie outro vínculo antes.");

        var outra = await ClienteAsync("Loja M");
        var comCicloEncerrado = await CriarAsync(Novo(outra, _seed.ProjetoAtivo, "2027-01-01"));
        await CicloAsync(outra, _seed.ProjetoAtivo, null, "ENCERRADO", "BI-2027-000002");
        Assert.Equal(HttpStatusCode.OK, (await EncerrarAsync(comCicloEncerrado, "2027-06-30", "Fim")).StatusCode);
    }

    [Fact]
    public async Task CLI05_outro_vinculo_cobre_o_ciclo_do_dia_seguinte_em_diante_sem_lacuna_ou_o_encerramento_e_recusado()
    {
        var p1 = await ProjetoAsync("P1");
        var a = await ContratoAsync(p1, "A");

        // V2 de 01/01/2027 sem Vigência Final cobre o ciclo de 01/07/2027 em diante: aceito.
        var l1 = await ClienteAsync("Loja L1");
        var v1 = await CriarAsync(Novo(l1, p1, "2027-01-01"));
        await CriarAsync(Novo(l1, p1, "2027-01-01", contratoId: a));
        await CicloAsync(l1, p1, a, "ATIVO", "BI-2027-000001");
        Assert.Equal(HttpStatusCode.OK, (await EncerrarAsync(v1, "2027-06-30", "Fim")).StatusCode);

        // V2 só de 01/08/2027: o ciclo ficaria sem cobertura de 01/07 a 31/07/2027 — recusado.
        var l2 = await ClienteAsync("Loja L2");
        var v1b = await CriarAsync(Novo(l2, p1, "2027-01-01"));
        await CriarAsync(Novo(l2, p1, "2027-08-01", contratoId: a));
        await CicloAsync(l2, p1, a, "ATIVO", "BI-2027-000002");
        var recusa = await EncerrarAsync(v1b, "2027-06-30", "Fim");
        Assert.Equal(HttpStatusCode.Conflict, recusa.StatusCode);
        Assert.Contains("BI-2027-000002", (await recusa.JsonAsync()).GetProperty("message").GetString());

        // Uma sequência sem intervalo também cobre: 01/07 a 31/07 com o Contrato e, de 01/08 em diante, sem Contrato.
        var l3 = await ClienteAsync("Loja L3");
        var v1c = await CriarAsync(Novo(l3, p1, "2027-01-01", "2027-06-30"));
        await CriarAsync(Novo(l3, p1, "2027-07-01", "2027-07-31", contratoId: a));
        await CriarAsync(Novo(l3, p1, "2027-08-01"));
        await CicloAsync(l3, p1, a, "PENDENTE", "BI-2027-000003");
        Assert.Equal(HttpStatusCode.OK, (await EncerrarAsync(v1c, "2027-06-30", "Fim")).StatusCode);
    }

    [Fact]
    public async Task CLI05_dois_usuarios_encerrando_ao_mesmo_tempo_os_vinculos_que_cobrem_o_mesmo_ciclo_so_um_e_aceito()
    {
        var loja = await ClienteAsync("Loja L");
        var v1 = await CriarAsync(Novo(loja, _seed.ProjetoAtivo, "2027-01-01"));
        var v2 = await CriarAsync(Novo(loja, _seed.ProjetoAtivo, "2027-01-01", contratoId: _seed.Contrato));
        await CicloAsync(loja, _seed.ProjetoAtivo, _seed.Contrato, "ATIVO", "BI-2027-000001");

        // Enquanto o encerramento de V1 confere a cobertura, outro usuário encerra V2 e termina primeiro.
        HttpResponseMessage? outro = null;
        factory.Corridas.AntesDoProximoToque(async () => outro = await EncerrarAsync(v2, "2027-06-30", "Outro usuário", factory.ClientFor(_seed.Felipe, "felipe.teste", _seed.Bu1)));

        var primeiro = await EncerrarAsync(v1, "2027-06-30", "Fim");

        Assert.Equal(HttpStatusCode.OK, outro!.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, primeiro.StatusCode);
        (await primeiro.JsonAsync()).AssertError("VINCULO_CLIENTE_SEM_COBERTURA",
            "O vínculo não pode ser encerrado: os ciclos BI-2027-000001 ficariam sem vínculo. Encerre os ciclos ou crie outro vínculo antes.");
        Assert.Equal((VinculoClienteStatus.Ativo, VinculoClienteStatus.Encerrado), ((await VinculoAsync(v1)).Status, (await VinculoAsync(v2)).Status));
        Assert.Equal(1, await AuditCountAsync("encerramento_vinculo_cliente"));
    }

    // ── PRJ-03 / PRJ-04 com o Vínculo de Cliente real (bloco B03; a regra da vigência é a da AJ-PRJ-01) ──────────────────

    [Fact]
    public async Task PRJ03_cancelar_o_Projeto_encerra_os_Vinculos_Ativos_e_bloquear_nao()
    {
        var p1 = await ProjetoAsync("P1");
        var loja = await ClienteAsync("Loja L");
        var outra = await ClienteAsync("Loja M");
        var vigente = await CriarAsync(Novo(loja, p1, "2027-01-01"));
        var futuro = await CriarAsync(Novo(outra, p1, "2027-09-01"));

        var bloqueio = await Admin().PostAsJsonAsync($"/api/v1/projetos/{p1}/bloquear", new { justificativa = "Pausa" }, Ct);
        Assert.Equal(HttpStatusCode.OK, bloqueio.StatusCode);
        Assert.Equal(VinculoClienteStatus.Ativo, (await VinculoAsync(vigente)).Status); // bloquear não encerra

        var cancelamento = await Admin().PostAsJsonAsync($"/api/v1/projetos/{p1}/cancelar", new { justificativa = "Cancelado pelo cliente" }, Ct);
        Assert.Equal(HttpStatusCode.OK, cancelamento.StatusCode);

        var v = await VinculoAsync(vigente);
        Assert.Equal((VinculoClienteStatus.Encerrado, (DateTime?)new DateTime(2027, 7, 10), "Cancelamento do Projeto", false),
            (v.Status, v.VigenciaFinal, v.Justificativa, v.EncerradoAntesDoInicio));
        var f = await VinculoAsync(futuro);
        Assert.Equal((VinculoClienteStatus.Encerrado, (DateTime?)new DateTime(2027, 9, 1), true), (f.Status, f.VigenciaFinal, f.EncerradoAntesDoInicio));
        Assert.False(f.VigenteEm(new DateTime(2027, 9, 1)));
        Assert.Equal(2, await AuditCountAsync("encerramento_vinculo_cliente"));
    }

    [Fact]
    public async Task PRJ04_Projeto_com_Vinculo_de_Cliente_encerrado_nao_pode_ser_excluido()
    {
        var p1 = await ProjetoAsync("P1");
        var loja = await ClienteAsync("Loja L");
        await VinculoNoBancoAsync(loja, p1, new DateTime(2026, 1, 1), new DateTime(2026, 6, 30), status: VinculoClienteStatus.Encerrado);

        var detalhe = (await (await Admin().GetAsync($"/api/v1/projetos/{p1}", Ct)).JsonAsync()).GetProperty("data");
        Assert.False(detalhe.GetProperty("pode_excluir").GetBoolean());
        Assert.Equal(1, detalhe.GetProperty("relacionamentos").GetProperty("vinculos_clientes").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, (await Admin().DeleteAsync($"/api/v1/projetos/{p1}", Ct)).StatusCode);
    }
}
