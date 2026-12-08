using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Projetos;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// /api/v1/contratos (CRUD, escopo por projeto, versão), /contratos/export, /contratos/:id/alteracoes e os lookups de
/// contratos e de cadastros (com as permissões exatas do Node), comparados ao Node.
/// </summary>
public sealed class ContratosApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _seed = null!;
    private int _projetoB;

    public async ValueTask InitializeAsync()
    {
        _seed = await factory.ResetAsync();
        await factory.GrantAdminAsync("contratos");
        _projetoB = await factory.WithDbAsync(async db =>
        {
            var projeto = new Projeto { BusinessUnitId = _seed.Bu1, CodigoProjeto = "PRJ-B", NomeProjeto = "Projeto B" };
            db.Projetos.Add(projeto);
            await db.SaveChangesAsync();
            return projeto.Id;
        });
    }

    public ValueTask DisposeAsync()
    {
        factory.Time.Set(null);
        return ValueTask.CompletedTask;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? bu = null) => factory.ClientFor(_seed.Admin, "admin", bu ?? _seed.Bu1);

    /// <summary>Bloco B11 (ABI-13): o Contrato pai (do tipo Contrato) para os Aditivos do Projeto B.</summary>
    private Task<int> PaiAsync(HttpClient client) => CreateAsync(client, new { projeto_id = _projetoB, numero_contrato = "PAI-B", tipo = "CONTRATO" });

    private static async Task<int> CreateAsync(HttpClient client, object body)
    {
        var response = await client.PostJsonAsync("/api/v1/contratos", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.JsonAsync()).GetProperty("data").GetProperty("id").GetInt32();
    }

    // ── CRUD ─────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Inclusao_detalhe_com_projeto_e_version_e_listagem()
    {
        var client = Admin();
        var pai = await PaiAsync(client);

        var created = await client.PostAsync("/api/v1/contratos", Http.Body(
            $$"""{"projeto_id":"{{_projetoB}}","numero_contrato":" CT-100 ","tipo":" aditivo ","descricao":" Desc ","data_inicio":"2026-01-01","data_fim":"2026-12-31","contrato_pai_id":{{pai}}}"""), Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.JsonAsync()).AssertSuccess("Contrato criado com sucesso.").GetProperty("id").GetInt32();

        var get = await client.GetAsync($"/api/v1/contratos/{id}", Ct);
        var contrato = (await get.JsonAsync()).AssertSuccess("Contrato encontrado.");
        Assert.Equal(["id", "business_unit_id", "projeto_id", "numero_contrato", "tipo", "descricao", "data_inicio", "data_fim", "status",
            "created_at", "updated_at", "projeto_codigo", "projeto_nome", "version", "contrato_pai_id", "numero_contrato_pai", "aviso", "tipo_bloqueado"],
            contrato.Keys());
        // ABI-13: o Aditivo mostra o número do Contrato pai; sem ligação, o tipo e o Contrato pai estão livres.
        Assert.Equal((pai, "PAI-B", false), (contrato.GetProperty("contrato_pai_id").GetInt32(), contrato.GetProperty("numero_contrato_pai").GetString(),
            contrato.GetProperty("tipo_bloqueado").GetBoolean()));
        Assert.Equal("CT-100", contrato.GetProperty("numero_contrato").GetString());
        Assert.Equal("ADITIVO", contrato.GetProperty("tipo").GetString());
        Assert.Equal("Desc", contrato.GetProperty("descricao").GetString());
        Assert.Equal("PRJ-B", contrato.GetProperty("projeto_codigo").GetString());
        Assert.Equal(0, contrato.GetProperty("version").GetInt32());

        var list = await client.GetAsync($"/api/v1/contratos?projeto_id={_projetoB}&page=abc", Ct);
        var page = (await list.JsonAsync()).AssertSuccess("Contratos listados com sucesso.");
        Assert.Equal(1, page.GetProperty("page").GetInt32());
        Assert.Equal(["id", "business_unit_id", "projeto_id", "numero_contrato", "tipo", "descricao", "data_inicio", "data_fim", "status",
            "created_at", "updated_at", "projeto_codigo", "projeto_nome", "contrato_pai_id", "numero_contrato_pai", "aviso"], page.GetProperty("data")[0].Keys());

        var audit = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == "criacao_contrato").OrderBy(a => a.Id).ToListAsync(Ct));
        Assert.Equal($$"""{"business_unit_id":{{_seed.Bu1}},"projeto_id":{{_projetoB}},"numero_contrato":"CT-100","tipo":"ADITIVO","status":"ATIVO","contrato_pai_id":{{pai}}}""",
            audit[1].NewValues);
        Assert.Empty(await factory.WithDbAsync(db => db.DomainEvents.ToListAsync(Ct))); // o Node não emite contrato.criado
    }

    [Fact]
    public async Task Inclusao_invalida_na_ordem_do_Node()
    {
        var client = Admin();

        async Task<JsonElement> Erro(string body, string code, string message, HttpStatusCode status = HttpStatusCode.BadRequest)
        {
            var response = await client.PostAsync("/api/v1/contratos", Http.Body(body), Ct);
            Assert.Equal(status, response.StatusCode);
            return (await response.JsonAsync()).AssertError(code, message).GetProperty("details");
        }

        Assert.Equal("projeto_id", (await Erro("""{"projeto_id":0,"numero_contrato":"X"}""", "VALIDATION_ERROR", "Projeto é obrigatório."))[0].GetProperty("field").GetString());
        Assert.Equal("numero_contrato", (await Erro($$"""{"projeto_id":{{_projetoB}},"numero_contrato":" "}""", "VALIDATION_ERROR", "Número do contrato é obrigatório."))[0].GetProperty("field").GetString());
        Assert.Empty((await Erro($$"""{"projeto_id":{{_projetoB}},"numero_contrato":"X","tipo":"OUTRO"}""", "VALIDATION_ERROR", "Tipo inválido. Use: CONTRATO, ADITIVO.")).EnumerateArray());
        Assert.Equal("projeto_id", (await Erro($$"""{"projeto_id":{{_seed.ProjetoOutraBu}},"numero_contrato":"X","tipo":"CONTRATO"}""", "VALIDATION_ERROR",
            "Projeto não encontrado ou não pertence à Business Unit ativa."))[0].GetProperty("field").GetString());
        Assert.Equal("projeto_id", (await Erro("""{"projeto_id":"abc","numero_contrato":"X","tipo":"CONTRATO"}""", "VALIDATION_ERROR",
            "Projeto não encontrado ou não pertence à Business Unit ativa."))[0].GetProperty("field").GetString());
        Assert.Equal("projeto_id", (await Erro($$"""{"projeto_id":{{_seed.ProjetoInativo}},"numero_contrato":"X","tipo":"CONTRATO"}""", "VALIDATION_ERROR",
            "O Projeto PRJ-2 está Inativo e não aceita Contrato novo."))[0].GetProperty("field").GetString());
        Assert.Equal("numero_contrato", (await Erro($$"""{"projeto_id":{{_seed.ProjetoAtivo}},"numero_contrato":"CT-001","tipo":"CONTRATO"}""", "VALIDATION_ERROR",
            "Número do contrato já cadastrado neste projeto."))[0].GetProperty("field").GetString());
        Assert.Equal("data_fim", (await Erro($$"""{"projeto_id":{{_projetoB}},"numero_contrato":"CT-001","tipo":"CONTRATO","data_inicio":"2026-02-01","data_fim":"2026-01-31"}""",
            "VALIDATION_ERROR", "Data de fim deve ser maior ou igual à data de início."))[0].GetProperty("field").GetString());

        // Mesmo número em outro projeto é permitido.
        await CreateAsync(client, new { projeto_id = _projetoB, numero_contrato = "CT-001", tipo = "CONTRATO" });
    }

    [Fact]
    public async Task Alteracao_com_versao_trilha_e_evento_sem_mudanca_falsa_de_data()
    {
        var client = Admin();
        var pai = await PaiAsync(client);
        var id = await CreateAsync(client, new { projeto_id = _projetoB, numero_contrato = "CT-7", tipo = "CONTRATO", data_inicio = "2026-03-01" });

        var update = await client.PutAsync($"/api/v1/contratos/{id}", Http.Body(
            $$"""{"numero_contrato":"CT-7","tipo":"aditivo","data_inicio":"2026-03-01","descricao":"Nova","contrato_pai_id":{{pai}},"version":"0"}"""), Ct);
        (await update.JsonAsync()).AssertSuccess("Contrato atualizado com sucesso.");

        var stale = await client.PatchAsync($"/api/v1/contratos/{id}", Http.Body("""{"descricao":"Outra","version":0}"""), Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        (await stale.JsonAsync()).AssertError("CONCURRENCY_CONFLICT",
            "Outra pessoa alterou este registro enquanto você editava. Recarregue para ver a versão atual e refaça suas alterações.");

        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "edicao_contrato", Ct));
        // ABI-13: a trilha registra o Contrato pai anterior e o novo.
        Assert.Equal($$"""{"numero_contrato":"CT-7","tipo":"CONTRATO","status":"ATIVO","projeto_id":{{_projetoB}},"contrato_pai_id":null}""", audit.OldValues);
        Assert.Equal($$"""{"numero_contrato":"CT-7","tipo":"ADITIVO","contrato_pai_id":{{pai}},"descricao":"Nova","data_inicio":"2026-03-01"}""", audit.NewValues);

        var evento = await factory.WithDbAsync(db => db.DomainEvents.SingleAsync(Ct));
        Assert.Equal("contrato.alterado", evento.EventType);
        var data = JsonNode.Parse(evento.PayloadJson)!["data"]!.AsObject();
        Assert.Equal(["contratoId", "contratoNumero", "contratoTipo", "contratoDescricao", "contratoDataInicio", "contratoDataFim", "contratoStatus",
            "projetoId", "projetoNome", "projetoCodigo", "contratoPaiId", "numeroContratoPai", "businessUnitId", "businessUnitCodigo", "businessUnitNome",
            "camposAlterados", "changes"], data.Select(p => p.Key));
        Assert.Equal(["tipo", "contrato_pai_id", "descricao"], data["camposAlterados"]!.AsArray().Select(c => c!.GetValue<string>()));
        Assert.Equal("PAI-B", data["numeroContratoPai"]!.GetValue<string>()); // ABI-13: o evento do Aditivo leva o número do Contrato pai
        Assert.Equal("2026-03-01T03:00:00.000Z", data["contratoDataInicio"]!.GetValue<string>());
    }

    [Fact]
    public async Task Troca_de_projeto_confere_o_numero_no_projeto_de_destino()
    {
        var client = Admin();
        var id = await CreateAsync(client, new { projeto_id = _projetoB, numero_contrato = "CT-001", tipo = "CONTRATO" });

        var response = await client.PatchAsync($"/api/v1/contratos/{id}", Http.Body($$"""{"projeto_id":{{_seed.ProjetoAtivo}}}"""), Ct);

        var error = (await response.JsonAsync()).AssertError("VALIDATION_ERROR", "Número do contrato já cadastrado neste projeto.");
        Assert.Equal("numero_contrato", error.GetProperty("details")[0].GetProperty("field").GetString());
        var nulo = await client.PatchAsync($"/api/v1/contratos/{id}", Http.Body("""{"projeto_id":null}"""), Ct);
        (await nulo.JsonAsync()).AssertError("VALIDATION_ERROR", "Projeto é obrigatório.");
    }

    [Fact]
    public async Task Escopo_por_projeto_lista_so_os_permitidos_e_403_fora_deles()
    {
        var outro = await CreateAsync(Admin(), new { projeto_id = _projetoB, numero_contrato = "CT-B", tipo = "CONTRATO" });
        await factory.GrantAdminAsync("contratos");
        await factory.RestrictProjectsAsync(_seed.Felipe, _seed.Bu1, _seed.ProjetoAtivo);
        var restrito = factory.ClientFor(_seed.Felipe, "felipe.teste", _seed.Bu1);

        var list = await restrito.GetAsync("/api/v1/contratos", Ct);
        Assert.Equal([_seed.Contrato], (await list.JsonAsync()).AssertSuccess("Contratos listados com sucesso.").GetProperty("data")
            .EnumerateArray().Select(c => c.GetProperty("id").GetInt32()));

        // AJ-CTR-02 (bloco B09): com "Todos os Projetos", o contexto é a abrangência — fora dela, 403 projeto-fora-do-contexto (CTX-03).
        var get = await restrito.GetAsync($"/api/v1/contratos/{outro}", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, get.StatusCode);
        (await get.JsonAsync()).AssertError("projeto-fora-do-contexto", "O registro é de um Projeto fora do contexto da sessão.");

        var create = await restrito.PostJsonAsync("/api/v1/contratos", new { projeto_id = _projetoB, numero_contrato = "N", tipo = "CONTRATO" });
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Empty((await create.JsonAsync()).AssertError("projeto-fora-do-contexto", "O registro é de um Projeto fora do contexto da sessão.")
            .GetProperty("details").EnumerateArray());
    }

    [Fact]
    public async Task Sem_projeto_permitido_a_listagem_vem_vazia()
    {
        await factory.GrantAdminAsync("contratos");
        await factory.RestrictProjectsAsync(_seed.Felipe, _seed.Bu1);

        var response = await factory.ClientFor(_seed.Felipe, "felipe.teste", _seed.Bu1).GetAsync("/api/v1/contratos?page=2", Ct);

        var page = (await response.JsonAsync()).AssertSuccess("Contratos listados com sucesso.");
        Assert.Equal("""{"data":[],"total":0,"page":2,"pageSize":10}""", page.GetRawText());
    }

    [Fact]
    public async Task Cancelamento_com_ciclo_ativo_id_invalido_e_cancelamento()
    {
        var client = Admin();
        await factory.WithDbAsync(async db =>
        {
            db.BaseInstaladaCiclos.Add(new BaseInstaladaCiclo { BusinessUnitId = _seed.Bu1, CicloCodigo = "BI-1", AtivoId = 1, ContratoId = _seed.Contrato });
            return await db.SaveChangesAsync(Ct);
        });

        var blocked = await client.DeleteAsync($"/api/v1/contratos/{_seed.Contrato}", Ct);
        (await blocked.JsonAsync()).AssertError("CONFLICT", "Este contrato possui ciclos ativos na base instalada e não pode ser cancelado.");

        var nan = await client.GetAsync("/api/v1/contratos/abc", Ct);
        Assert.Equal(HttpStatusCode.NotFound, nan.StatusCode);
        (await nan.JsonAsync()).AssertError("NOT_FOUND", "Contrato não encontrado."); // Number('abc') = NaN

        var id = await CreateAsync(client, new { projeto_id = _projetoB, numero_contrato = "CT-X", tipo = "CONTRATO" });
        (await (await client.DeleteAsync($"/api/v1/contratos/{id}", Ct)).JsonAsync()).AssertSuccess("Contrato cancelado com sucesso.");
        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "cancelamento_contrato", Ct));
        Assert.Equal("""{"numero_contrato":"CT-X","tipo":"CONTRATO","status":"ATIVO"}""", audit.OldValues);
        Assert.StartsWith("""{"status":"CANCELADO","deleted_at":""", audit.NewValues);
    }

    // ── AJ-CTR-01 (bloco B08): os Vínculos de Cliente Ativos com o Contrato são encerrados no encerramento e no cancelamento ──────────────

    private Task<int> VinculoAsync(string codigo, int? contratoId, DateTime inicio) =>
        factory.WithDbAsync(async db =>
        {
            var loja = db.Clientes.Local.FirstOrDefault(c => c.CodigoTerceiros == codigo)
                       ?? await db.Clientes.FirstOrDefaultAsync(c => c.CodigoTerceiros == codigo, Ct);
            if (loja is null)
            {
                loja = Cliente.Create(_seed.Bu1, "Rede Contrato", $"Loja {codigo}", "11222333000181", $"Rua {codigo}", codigo, null);
                db.Clientes.Add(loja);
                await db.SaveChangesAsync(Ct);
            }
            var vinculo = VinculoCliente.Create(_seed.Bu1, loja.Id, _seed.ProjetoAtivo, contratoId, inicio, null);
            db.VinculosClientes.Add(vinculo);
            await db.SaveChangesAsync(Ct);
            return vinculo.Id;
        });

    private Task<VinculoCliente> VinculoDoBancoAsync(int id) =>
        factory.WithDbAsync(db => db.VinculosClientes.AsNoTracking().SingleAsync(v => v.Id == id, Ct));

    [Fact]
    public async Task AJCTR01_encerrar_o_Contrato_encerra_os_vinculos_Ativos_com_ele_na_data_do_dia_e_o_futuro_fica_Encerrado_antes_do_inicio()
    {
        factory.Time.Set(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(-3)));
        var v1 = await VinculoAsync("000801/01", _seed.Contrato, new DateTime(2026, 1, 1));
        var v2 = await VinculoAsync("000801/02", _seed.Contrato, new DateTime(2026, 5, 1));
        var futuro = await VinculoAsync("000801/03", _seed.Contrato, new DateTime(2027, 1, 10));

        var response = await Admin().PatchAsync($"/api/v1/contratos/{_seed.Contrato}", Http.Body("""{"status":"ENCERRADO"}"""), Ct);
        (await response.JsonAsync()).AssertSuccess("Contrato atualizado com sucesso.");

        foreach (var id in new[] { v1, v2 })
        {
            var v = await VinculoDoBancoAsync(id);
            Assert.Equal(("ENCERRADO", (DateTime?)new DateTime(2026, 12, 1), false, "Encerramento do Contrato"),
                (v.Status, v.VigenciaFinal, v.EncerradoAntesDoInicio, v.Justificativa));
        }
        var naoComecou = await VinculoDoBancoAsync(futuro);
        Assert.Equal(("ENCERRADO", (DateTime?)new DateTime(2027, 1, 10), true), (naoComecou.Status, naoComecou.VigenciaFinal, naoComecou.EncerradoAntesDoInicio));
        // Na mesma gravação: a trilha do Contrato diz quantos vínculos encerrou; cada vínculo tem a sua trilha, com o motivo.
        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "edicao_contrato", Ct));
        Assert.Contains("\"vinculos_clientes_encerrados\":3", audit.NewValues);
        var trilhas = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == "encerramento_vinculo_cliente").ToListAsync(Ct));
        Assert.Equal(3, trilhas.Count);
        Assert.All(trilhas, t => Assert.Contains("encerramento_contrato", t.NewValues));
        Assert.Equal(3, await factory.WithDbAsync(db => db.DomainEvents.CountAsync(e => e.EventType == "vinculo_cliente.encerrado", Ct)));
    }

    [Fact]
    public async Task AJCTR01_cancelar_o_Contrato_encerra_so_o_vinculo_com_ele_e_a_recusa_nao_encerra_nenhum()
    {
        factory.Time.Set(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(-3)));
        var comContrato = await VinculoAsync("000802/01", _seed.Contrato, new DateTime(2026, 1, 1));
        var doProjeto = await VinculoAsync("000802/01", null, new DateTime(2026, 1, 1)); // a mesma loja L, no nível do Projeto

        // Recusado (ciclo não encerrado no Contrato): nenhum vínculo é encerrado.
        var cicloId = await factory.WithDbAsync(async db =>
        {
            var ciclo = new BaseInstaladaCiclo { BusinessUnitId = _seed.Bu1, CicloCodigo = "BI-CTR-1", AtivoId = 1, ContratoId = _seed.Contrato };
            db.BaseInstaladaCiclos.Add(ciclo);
            await db.SaveChangesAsync(Ct);
            return ciclo.Id;
        });
        var bloqueado = await Admin().DeleteAsync($"/api/v1/contratos/{_seed.Contrato}", Ct);
        (await bloqueado.JsonAsync()).AssertError("CONFLICT", "Este contrato possui ciclos ativos na base instalada e não pode ser cancelado.");
        Assert.Equal("ATIVO", (await VinculoDoBancoAsync(comContrato)).Status);
        await factory.WithDbAsync(async db =>
        {
            db.BaseInstaladaCiclos.Remove(await db.BaseInstaladaCiclos.SingleAsync(c => c.Id == cicloId, Ct));
            return await db.SaveChangesAsync(Ct);
        });

        (await (await Admin().DeleteAsync($"/api/v1/contratos/{_seed.Contrato}", Ct)).JsonAsync()).AssertSuccess("Contrato cancelado com sucesso.");

        var encerrado = await VinculoDoBancoAsync(comContrato);
        Assert.Equal(("ENCERRADO", (DateTime?)new DateTime(2026, 12, 1), "Cancelamento do Contrato"), (encerrado.Status, encerrado.VigenciaFinal, encerrado.Justificativa));
        var projeto = await VinculoDoBancoAsync(doProjeto);
        Assert.Equal(("ATIVO", (DateTime?)null), (projeto.Status, projeto.VigenciaFinal));
        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "cancelamento_contrato", Ct));
        Assert.Contains("\"vinculos_clientes_encerrados\":1", audit.NewValues);
        Assert.Contains("cancelamento_contrato",
            (await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "encerramento_vinculo_cliente", Ct))).NewValues);
    }

    [Fact]
    public async Task Busca_unica_da_lista_cobre_numero_descricao_projeto_e_contrato_pai_e_vale_na_exportacao()
    {
        var client = Admin();
        var pai = await CreateAsync(client, new { projeto_id = _projetoB, numero_contrato = "PAI-77", tipo = "CONTRATO" });
        await CreateAsync(client, new { projeto_id = _projetoB, numero_contrato = "AD-1", tipo = "ADITIVO", descricao = "Ampliação das lojas", contrato_pai_id = pai });
        await CreateAsync(client, new { projeto_id = _seed.ProjetoAtivo, numero_contrato = "CT-200", tipo = "CONTRATO", descricao = "Manutenção" });

        async Task<List<string?>> Buscar(string termo) =>
            (await (await client.GetAsync($"/api/v1/contratos?search={Uri.EscapeDataString(termo)}", Ct)).JsonAsync())
            .AssertSuccess("Contratos listados com sucesso.").GetProperty("data").EnumerateArray()
            .Select(c => c.GetProperty("numero_contrato").GetString()).ToList();

        Assert.Equal(["AD-1"], await Buscar("ad-1"));                         // número do contrato
        Assert.Equal(["AD-1"], await Buscar("LOJAS"));                        // descrição
        Assert.Equal(["CT-200"], await Buscar("manuten"));
        Assert.Equal(["AD-1", "PAI-77"], await Buscar("projeto b"));          // nome do Projeto
        Assert.Equal(["AD-1", "PAI-77"], await Buscar("prj-b"));              // código do Projeto
        Assert.Equal(["CT-001", "CT-200"], await Buscar("prj-1"));
        Assert.Equal(["AD-1", "PAI-77"], await Buscar("pai-77"));             // o próprio número e o Contrato pai do Aditivo
        Assert.Empty(await Buscar("nada-casa"));

        var response = await client.GetAsync("/api/v1/contratos/export?search=pai-77", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var workbook = new XLWorkbook(new MemoryStream(await response.Content.ReadAsByteArrayAsync(Ct)));
        Assert.Equal(["AD-1", "PAI-77"], new[] { 2, 3 }.Select(r => workbook.Worksheet(1).Cell(r, 1).GetString()));
        Assert.True(workbook.Worksheet(1).Cell(4, 1).IsEmpty());
    }

    // ── Exportação, histórico e lookups ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Exportacao_xlsx_com_projeto_tipo_e_datas()
    {
        var client = Admin();
        var pai = await CreateAsync(client, new { projeto_id = _projetoB, numero_contrato = "ZZ-PAI", tipo = "CONTRATO" });
        await CreateAsync(client, new { projeto_id = _projetoB, numero_contrato = "CT-E", tipo = "ADITIVO", data_fim = "2026-12-31", status = "ENCERRADO", contrato_pai_id = pai });

        var response = await client.GetAsync($"/api/v1/contratos/export?projeto_id={_projetoB}", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("attachment; filename=\"contratos-", response.Content.Headers.GetValues("Content-Disposition").Single());
        using var workbook = new XLWorkbook(new MemoryStream(await response.Content.ReadAsByteArrayAsync(Ct)));
        var sheet = workbook.Worksheet(1);
        Assert.Equal("Contratos", sheet.Name);
        Assert.Equal(["Número do contrato", "Tipo", "Projeto", "Descrição", "Início", "Fim", "Situação"],
            Enumerable.Range(1, 7).Select(c => sheet.Cell(1, c).GetString()));
        Assert.Equal(["CT-E", "Aditivo", "PRJ-B - Projeto B", ""], Enumerable.Range(1, 4).Select(c => sheet.Cell(2, c).GetString()));
        Assert.True(sheet.Cell(2, 5).IsEmpty());
        Assert.Equal(new DateTime(2026, 12, 31), sheet.Cell(2, 6).GetDateTime());
        Assert.Equal("Encerrado", sheet.Cell(2, 7).GetString());
        Assert.Equal([22d, 12d, 36d, 36d, 12d, 12d, 12d], Enumerable.Range(1, 7).Select(c => sheet.Column(c).Width));
    }

    [Fact]
    public async Task Historico_do_contrato_com_o_texto_do_projeto()
    {
        var client = Admin();
        var id = await CreateAsync(client, new { projeto_id = _seed.ProjetoAtivo, numero_contrato = "CT-H", tipo = "CONTRATO" });
        await client.PatchAsync($"/api/v1/contratos/{id}", Http.Body($$"""{"projeto_id":{{_projetoB}}}"""), Ct);

        var response = await client.GetAsync($"/api/v1/contratos/{id}/alteracoes", Ct);

        var history = (await response.JsonAsync()).AssertSuccess("Success");
        var change = history[0].GetProperty("changes")[0];
        Assert.Equal("projeto_id", change.GetProperty("field").GetString());
        Assert.Equal("PRJ-1 - Projeto Ativo", change.GetProperty("oldValue").GetString());
        Assert.Equal("PRJ-B - Projeto B", change.GetProperty("newValue").GetString());
    }

    [Fact]
    public async Task Lookup_de_contratos_com_projeto_e_cliente()
    {
        var client = Admin();
        var pai = await PaiAsync(client);
        var aditivo = await CreateAsync(client, new { projeto_id = _projetoB, numero_contrato = "AD-1", tipo = "ADITIVO", contrato_pai_id = pai });

        var all = await client.GetAsync("/api/v1/lookups/contratos?search=prj", Ct);
        var items = (await all.JsonAsync()).AssertSuccess("Lookup contratos.");
        Assert.Equal(["AD-1 (ADITIVO)", "CT-001 (CONTRATO)", "PAI-B (CONTRATO)"], items.EnumerateArray().Select(i => i.GetProperty("label").GetString()));
        Assert.Equal(["tipo", "codigo_projeto", "nome_projeto", "contrato_pai_id"], items[0].GetProperty("meta").Keys());

        var porProjeto = await client.GetAsync($"/api/v1/lookups/contratos?projeto_id={_projetoB}&cliente_id=999", Ct); // cliente ignorado com projeto
        Assert.Equal([aditivo, pai], (await porProjeto.JsonAsync()).GetProperty("data").EnumerateArray().Select(i => i.GetProperty("id").GetInt32()));
        // Bloco B11 (ABI-13): o Contrato do ciclo só do tipo Contrato; o Aditivo do ciclo só os do Contrato escolhido.
        var soContratos = await client.GetAsync($"/api/v1/lookups/contratos?projeto_id={_projetoB}&tipo=CONTRATO", Ct);
        Assert.Equal([pai], (await soContratos.JsonAsync()).GetProperty("data").EnumerateArray().Select(i => i.GetProperty("id").GetInt32()));
        var doPai = await client.GetAsync($"/api/v1/lookups/contratos?contrato_pai_id={pai}&tipo=ADITIVO", Ct);
        Assert.Equal([aditivo], (await doPai.JsonAsync()).GetProperty("data").EnumerateArray().Select(i => i.GetProperty("id").GetInt32()));
        var porCliente = await client.GetAsync("/api/v1/lookups/contratos?cliente_id=999", Ct);
        Assert.Empty((await porCliente.JsonAsync()).GetProperty("data").EnumerateArray());
    }

    [Theory]
    [InlineData("fabricantes", "Lookup fabricantes.")]
    [InlineData("tecnologias", "Lookup tecnologias.")]
    [InlineData("tipos-ativo", "Lookup tipos de ativo.")]
    public async Task Lookups_de_cadastros_exigem_ativos_read_como_no_Node(string recurso, string message)
    {
        await factory.GrantAdminAsync("fabricantes", "tecnologias", "tipos_ativo");
        var client = Admin();
        var semAtivos = await client.GetAsync($"/api/v1/lookups/{recurso}", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, semAtivos.StatusCode); // a permissão do próprio cadastro não basta

        await factory.GrantAsync("Administrador", false, true, false, false, "ativos");
        await client.PostJsonAsync($"/api/v1/cadastros/{recurso}", new { nome = "Zulu", codigo_terceiros = "Z1" });
        await client.PostJsonAsync($"/api/v1/cadastros/{recurso}", new { nome = "Alfa" });
        var inativo = await client.PostJsonAsync($"/api/v1/cadastros/{recurso}", new { nome = "Inativo" });
        var inativoId = (await inativo.JsonAsync()).GetProperty("data").GetProperty("id").GetInt32();
        await client.PostJsonAsync($"/api/v1/cadastros/{recurso}/{inativoId}/inativar", new { justificativa = "Fora de linha" }); // CAT-01: só pela ação

        var response = await client.GetAsync($"/api/v1/lookups/{recurso}?pageSize=0", Ct);

        var items = (await response.JsonAsync()).AssertSuccess(message);
        Assert.Equal(["Alfa", "Zulu"], items.EnumerateArray().Select(i => i.GetProperty("label").GetString()));
        Assert.Equal("""{"codigo_terceiros":"Z1"}""", items[1].GetProperty("meta").GetRawText());
    }

    [Fact]
    public async Task Lookup_de_modelos_com_rotulo_e_filtros()
    {
        await factory.GrantAdminAsync("fabricantes", "tecnologias", "tipos_ativo", "modelos_ativo");
        var client = Admin();
        var fab = (await (await client.PostJsonAsync("/api/v1/cadastros/fabricantes", new { nome = "Dell" })).JsonAsync()).GetProperty("data").GetProperty("id").GetInt32();
        var tec = (await (await client.PostJsonAsync("/api/v1/cadastros/tecnologias", new { nome = "Portátil" })).JsonAsync()).GetProperty("data").GetProperty("id").GetInt32();
        var tipo = (await (await client.PostJsonAsync("/api/v1/cadastros/tipos-ativo", new { nome = "Notebook" })).JsonAsync()).GetProperty("data").GetProperty("id").GetInt32();
        await client.PostJsonAsync("/api/v1/cadastros/modelos-ativo",
            new { nome = "Latitude", part_number = "PN-1", codigo_produto = "PRD-1", fabricante_id = fab, tecnologia_id = tec, tipo_ativo_id = tipo });
        // Modelo atual sem Part Number (de antes da conversão da CAT-05): o rótulo sai sem o "[PN]".
        await factory.WithDbAsync(async db =>
        {
            db.ModelosAtivo.Add(new Techub.BaseInstalada.Domain.Cadastros.ModeloAtivo
            {
                BusinessUnitId = _seed.Bu1, FabricanteId = fab, TipoAtivoId = tipo, Nome = "Basico",
            });
            return await db.SaveChangesAsync(Ct);
        });

        var response = await client.GetAsync($"/api/v1/lookups/modelos-ativo?fabricante_id={fab}&tecnologia_id=abc", Ct);

        var items = (await response.JsonAsync()).AssertSuccess("Lookup modelos de ativo.");
        Assert.Equal(["Basico (Dell)", "Latitude [PN-1] (Dell)"], items.EnumerateArray().Select(i => i.GetProperty("label").GetString()));
        Assert.Equal(["fabricante", "fabricante_id", "fabricante_codigo_terceiros", "tecnologia", "tecnologia_id", "tecnologia_codigo_terceiros",
            "tipo_ativo", "tipo_ativo_id", "tipo_ativo_codigo_terceiros", "part_number", "codigo_terceiros"], items[0].GetProperty("meta").Keys());
        Assert.Equal("Notebook", items[0].GetProperty("meta").GetProperty("tipo_ativo").GetString());
    }
}
