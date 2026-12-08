using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Localidades;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// /api/v1/ativos (CRUD, versão, eventos), /ativos/export, /ativos/importar(/previa), /ativos/:id/alteracoes e /lookups/ativos
/// comparados ao AtivosController/Service, ExportController, ImportAtivosController/Service, HistoryService e LookupController
/// do Node.
/// </summary>
public sealed class AtivosApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly string[] ListKeys =
    [
        "id", "business_unit_id", "codigo_terceiros", "descricao", "numero_serie", "numero_serie_logico", "patrimonio", "fabricante_id",
        "tecnologia_id", "modelo_id", "tipo_ativo_id", "status", "created_at", "updated_at", "fabricante_nome", "fabricante_codigo_terceiros",
        "tecnologia_nome", "tecnologia_codigo_terceiros", "modelo_nome", "modelo_part_number", "modelo_codigo_terceiros", "tipo_ativo_nome",
        "tipo_ativo_codigo_terceiros", "loja_atual",
    ];

    private SeedData _seed = null!;
    private int _fabricante, _outroFabricante, _tecnologia, _tipo, _modelo, _outroModelo, _modeloInativo, _modeloOutraBu, _localidade, _cliente;

    public async ValueTask InitializeAsync()
    {
        _seed = await factory.ResetAsync();
        await factory.GrantAdminAsync("ativos");
        await factory.WithDbAsync(async db =>
        {
            var fabricante = new Fabricante().Preencher(_seed.Bu1, "Dell", "DL");
            var outroFabricante = new Fabricante().Preencher(_seed.Bu1, "Lenovo", null);
            var tecnologia = new Tecnologia().Preencher(_seed.Bu1, "Wi-Fi", "WF");
            var tipo = new TipoAtivo().Preencher(_seed.Bu1, "Notebook", "NB");
            var fabricanteBu2 = new Fabricante().Preencher(_seed.Bu2, "HP", null);
            var tipoBu2 = new TipoAtivo().Preencher(_seed.Bu2, "Desktop", null);
            db.AddRange(fabricante, outroFabricante, tecnologia, tipo, fabricanteBu2, tipoBu2);
            var cliente = Cliente.Create(_seed.Bu1, "Cliente SA", "Sede Campinas", "11222333000181", "Rua A", "000500/01", null);
            db.Clientes.Add(cliente);
            await db.SaveChangesAsync(Ct);

            var modelo = ModeloAtivo.Create(_seed.Bu1, fabricante.Id, tecnologia.Id, tipo.Id, "Latitude 5440", "PN-5440", "LAT", null);
            var outroModelo = ModeloAtivo.Create(_seed.Bu1, outroFabricante.Id, null, tipo.Id, "ThinkPad", "PN-T14", null, null);
            var inativo = ModeloAtivo.Create(_seed.Bu1, fabricante.Id, null, tipo.Id, "Antigo", null, null, null);
            inativo.Status = "INATIVO";
            var outraBu = ModeloAtivo.Create(_seed.Bu2, fabricanteBu2.Id, null, tipoBu2.Id, "ProDesk", null, null, null);
            var localidade = new Localidade { BusinessUnitId = _seed.Bu1, ClienteId = cliente.Id, Nome = "Sede Campinas" };
            db.AddRange(modelo, outroModelo, inativo, outraBu, localidade);
            await db.SaveChangesAsync(Ct);
            (_fabricante, _outroFabricante, _tecnologia, _tipo) = (fabricante.Id, outroFabricante.Id, tecnologia.Id, tipo.Id);
            (_modelo, _outroModelo, _modeloInativo, _modeloOutraBu) = (modelo.Id, outroModelo.Id, inativo.Id, outraBu.Id);
            (_localidade, _cliente) = (localidade.Id, cliente.Id);
            return 0;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_seed.Admin, "admin", _seed.Bu1);

    private async Task<int> CreateAsync(HttpClient client, object body)
    {
        var response = await client.PostJsonAsync("/api/v1/ativos", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.JsonAsync()).AssertSuccess("Ativo criado com sucesso.").GetProperty("id").GetInt32();
    }

    private Task<int> AddCicloAsync(int ativoId, string situacao = "ATIVO", int? clienteId = null, DateTime? inicio = null) =>
        factory.WithDbAsync(async db =>
        {
            var ciclo = new BaseInstaladaCiclo
            {
                BusinessUnitId = _seed.Bu1, CicloCodigo = $"BI-2026-{Guid.NewGuid():N}"[..20], AtivoId = ativoId, Situacao = situacao,
                LocalidadeId = _localidade, ClienteId = clienteId ?? _cliente, DataInicio = inicio ?? new DateTime(2026, 6, 1),
                Monitoramento = true, ValorAmortizacao = 1500m,
            };
            db.BaseInstaladaCiclos.Add(ciclo);
            await db.SaveChangesAsync(Ct);
            return ciclo.Id;
        });

    private Task<List<DomainEventRow>> EventsAsync() => factory.WithDbAsync(db => db.DomainEvents.OrderBy(e => e.Id)
        .Select(e => new DomainEventRow(e.EventType, e.AtivoId, e.PayloadJson)).ToListAsync(Ct));

    private sealed record DomainEventRow(string EventType, int? AtivoId, string PayloadJson)
    {
        public JsonNode Data => JsonNode.Parse(PayloadJson)!["data"]!;
    }

    // ── CRUD ─────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Inclusao_deriva_do_modelo_grava_serie_logica_e_detalhe_tem_loja_atual_e_version()
    {
        var client = Admin();
        var id = await CreateAsync(client, new
        {
            descricao = " Notebook 01 ", modelo_id = $"{_modelo}", numero_serie = "SN-1", numero_serie_logico = " SNL-1 ", patrimonio = "PAT-1",
            codigo_terceiros = " EXT-1 ", fabricante_id = 999, tipo_ativo_id = 999, status = "QUEBRADO",
        });
        await AddCicloAsync(id, "ENCERRADO", inicio: new DateTime(2026, 9, 1));
        // AJ-BI-01: a localização atual mostra a loja (Cliente) do ciclo ATIVO, no lugar da Localidade.
        var outraLoja = await factory.WithDbAsync(async db =>
        {
            var l = Cliente.Create(_seed.Bu1, "Cliente SA", "Filial Recife", "11222333000262", "Rua R", "000500/02", null);
            db.Clientes.Add(l);
            await db.SaveChangesAsync(Ct);
            return l.Id;
        });
        await AddCicloAsync(id, clienteId: outraLoja, inicio: new DateTime(2026, 7, 1));

        var detail = (await (await client.GetAsync($"/api/v1/ativos/{id}", Ct)).JsonAsync()).AssertSuccess("Ativo carregado.");
        Assert.Equal([.. ListKeys, "version"], detail.Keys());
        Assert.Equal("Notebook 01", detail.GetProperty("descricao").GetString());
        Assert.Equal("SNL-1", detail.GetProperty("numero_serie_logico").GetString()); // a tela grava (AtivosController corrigido em 27/11)
        Assert.Equal("EXT-1", detail.GetProperty("codigo_terceiros").GetString());
        Assert.Equal(_fabricante, detail.GetProperty("fabricante_id").GetInt32()); // derivado do modelo, não do corpo
        Assert.Equal(_tecnologia, detail.GetProperty("tecnologia_id").GetInt32());
        Assert.Equal(_tipo, detail.GetProperty("tipo_ativo_id").GetInt32());
        Assert.Equal("ATIVO", detail.GetProperty("status").GetString());
        Assert.Equal("Dell", detail.GetProperty("fabricante_nome").GetString());
        Assert.Equal("PN-5440", detail.GetProperty("modelo_part_number").GetString());
        Assert.Equal("NB", detail.GetProperty("tipo_ativo_codigo_terceiros").GetString());
        Assert.Equal("000500/02 — Filial Recife", detail.GetProperty("loja_atual").GetString()); // só o ciclo ATIVO conta
        Assert.Equal(0, detail.GetProperty("version").GetInt32());

        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "criacao_ativo", Ct));
        Assert.Equal($$"""{"business_unit_id":{{_seed.Bu1}},"descricao":"Notebook 01","status":"ATIVO","modelo_id":{{_modelo}}}""", audit.NewValues);
        var criado = Assert.Single(await EventsAsync());
        Assert.Equal(("ativo.criado", id), (criado.EventType, criado.AtivoId!.Value));
        Assert.Equal(["ativoId", "ativoDescricao", "ativoCodigoTerceiros", "ativoNumeroSerie", "ativoNumeroSerieLogico", "ativoPatrimonio",
            "ativoStatus", "escopoContratadoItemId", "integrationImportId", "origemIntegracao", "fabricanteId", "fabricanteNome", "tecnologiaId",
            "tecnologiaNome", "modeloAtivoId", "modeloAtivoNome", "modeloAtivoPartNumber", "modeloAtivoCodigoTerceiros", "tipoAtivoId",
            "tipoAtivoNome", "businessUnitId", "businessUnitCodigo", "businessUnitNome"], criado.Data.AsObject().Select(p => p.Key));
    }

    [Fact]
    public async Task Inclusao_invalida()
    {
        var client = Admin();
        await CreateAsync(client, new { descricao = "Base", modelo_id = _modelo, numero_serie = "SN-1", patrimonio = "PAT-1" });

        async Task AssertErro(object body, string message, string? field)
        {
            var response = await client.PostJsonAsync("/api/v1/ativos", body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var details = (await response.JsonAsync()).AssertError("VALIDATION_ERROR", message).GetProperty("details");
            if (field is null) Assert.Empty(details.EnumerateArray());
            else Assert.Equal(field, details[0].GetProperty("field").GetString());
        }

        await AssertErro(new { descricao = "  ", modelo_id = _modelo }, "Descrição é obrigatória.", "descricao");
        await AssertErro(new { descricao = "X" }, "Modelo é obrigatório.", "modelo_id");
        await AssertErro(new { descricao = "X", modelo_id = "abc" }, "Modelo é obrigatório.", "modelo_id");
        await AssertErro(new { descricao = "X", modelo_id = _modeloInativo }, "Modelo não encontrado, inativo ou pertencente a outra Business Unit.", null);
        await AssertErro(new { descricao = "X", modelo_id = _modeloOutraBu }, "Modelo não encontrado, inativo ou pertencente a outra Business Unit.", null);
        await AssertErro(new { descricao = "X", modelo_id = _modelo, numero_serie = "SN-1" }, "Número de série já cadastrado nesta Business Unit.", "numero_serie");
        await AssertErro(new { descricao = "X", modelo_id = _modelo, patrimonio = "PAT-1" }, "Patrimônio já cadastrado nesta Business Unit.", "patrimonio");
    }

    [Fact]
    public async Task Alteracao_grava_eventos_na_ordem_do_Node_com_ciclo_atual_e_trilha()
    {
        var client = Admin();
        var id = await CreateAsync(client, new { descricao = "Antigo", modelo_id = _modelo, numero_serie = "SN-1", codigo_terceiros = "C1" });
        await AddCicloAsync(id);

        var response = await client.PutAsync($"/api/v1/ativos/{id}", Http.Body($$"""
            {"descricao":"Novo","modelo_id":{{_outroModelo}},"codigo_terceiros":"C2","numero_serie":"SN-2","numero_serie_logico":"SNL-9",
             "patrimonio":"","status":"ATIVO","version":0}
            """), Ct);
        Assert.Equal(JsonValueKind.Null, (await response.JsonAsync()).AssertSuccess("Ativo atualizado com sucesso.").ValueKind);

        var events = await EventsAsync();
        Assert.Equal(["ativo.criado", "ativo.modelo_alterado", "ativo.codigo_terceiros_alterado", "ativo.numero_serie_alterado",
            "ativo.numero_serie_logico_alterado", "ativo.alterado"], events.Select(e => e.EventType));
        Assert.All(events.Skip(1), e => Assert.Null(e.AtivoId)); // o Node não informa ativoId nos eventos de alteração

        var modelo = events[1].Data;
        Assert.Equal(_modelo, modelo["modeloAnteriorId"]!.GetValue<int>());
        Assert.Equal(_outroModelo, modelo["modeloNovoId"]!.GetValue<int>());
        Assert.Equal(_outroFabricante, modelo["fabricanteNovoId"]!.GetValue<int>());
        Assert.Null(modelo["tecnologiaNovaId"]);
        Assert.Equal($$"""[{"field":"modelo_id","oldValue":{{_modelo}},"newValue":{{_outroModelo}}}]""", modelo["changes"]!.ToJsonString());
        Assert.Equal("Lenovo", modelo["fabricanteNome"]!.GetValue<string>()); // retrato depois da gravação

        // Retrato com o ciclo atual: tinyint como 0/1 e DECIMAL como texto, como o mysql2 entrega (ADR-014).
        var ciclo = modelo["cicloAtual"]!;
        Assert.Equal(1, ciclo["monitoramento"]!.GetValue<int>());
        Assert.Equal(0, ciclo["trocaTecnica"]!.GetValue<int>());
        Assert.Equal("1500.00", ciclo["valorAmortizacao"]!.GetValue<string>());
        Assert.Equal("2026-06-01T03:00:00.000Z", ciclo["dataInicio"]!.GetValue<string>());
        Assert.Equal("Sede Campinas", ciclo["lojaNomeFantasia"]!.GetValue<string>()); // AJ-BI-01: a loja no retrato do ciclo
        Assert.Null(ciclo["ativo"]); // sem o ativo dentro do ciclo atual

        Assert.Equal("C1", events[2].Data["codigoTerceirosAnterior"]!.GetValue<string>());
        Assert.Equal("SN-2", events[3].Data["numeroSerieNovo"]!.GetValue<string>());
        Assert.Null(events[4].Data["numeroSerieLogicoAnterior"]);
        Assert.Equal(["descricao"], events[5].Data["changes"]!.AsArray().Select(c => c!["field"]!.GetValue<string>())); // patrimônio "" = nulo; situação igual

        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "edicao_ativo", Ct));
        Assert.Equal($$"""{"descricao":"Antigo","status":"ATIVO","modelo_id":{{_modelo}}}""", audit.OldValues);
        Assert.Equal($$"""
            {"descricao":"Novo","codigo_terceiros":"C2","numero_serie":"SN-2","numero_serie_logico":"SNL-9","patrimonio":null,"modelo_id":{{_outroModelo}},"fabricante_id":{{_outroFabricante}},"tecnologia_id":null,"tipo_ativo_id":{{_tipo}}}
            """.Trim(), audit.NewValues);

        var detail = (await (await client.GetAsync($"/api/v1/ativos/{id}", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(1, detail.GetProperty("version").GetInt32());
        Assert.Equal("ThinkPad", detail.GetProperty("modelo_nome").GetString());
    }

    [Fact]
    public async Task Alteracao_com_versao_antiga_situacao_invalida_e_ids()
    {
        var client = Admin();
        await CreateAsync(client, new { descricao = "Outro", modelo_id = _modelo, numero_serie = "SN-X" });
        var id = await CreateAsync(client, new { descricao = "A", modelo_id = _modelo });
        await client.PatchAsync($"/api/v1/ativos/{id}", Http.Body("""{"descricao":"B","version":0}"""), Ct);

        var stale = await client.PatchAsync($"/api/v1/ativos/{id}", Http.Body("""{"descricao":"C","version":0}"""), Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        (await stale.JsonAsync()).AssertError("CONCURRENCY_CONFLICT",
            "Outra pessoa alterou este registro enquanto você editava. Recarregue para ver a versão atual e refaça suas alterações.");

        var status = await client.PatchAsync($"/api/v1/ativos/{id}", Http.Body("""{"status":"QUEBRADO"}"""), Ct);
        Assert.Equal("status", (await status.JsonAsync())
            .AssertError("VALIDATION_ERROR", "Status inválido. Use: ATIVO, BAIXADO.").GetProperty("details")[0].GetProperty("field").GetString());
        // ABI-12: as situações antigas não são mais aceitas.
        foreach (var antiga in new[] { "INATIVO", "EM_MANUTENCAO", "DESCARTADO" })
            (await (await client.PatchAsync($"/api/v1/ativos/{id}", Http.Body($$"""{"status":"{{antiga}}"}"""), Ct)).JsonAsync())
                .AssertError("VALIDATION_ERROR", "Status inválido. Use: ATIVO, BAIXADO.");
        var serie = await client.PatchAsync($"/api/v1/ativos/{id}", Http.Body("""{"numero_serie":" SN-X "}"""), Ct);
        (await serie.JsonAsync()).AssertError("VALIDATION_ERROR", "Número de série já cadastrado nesta Business Unit.");
        var modelo = await client.PatchAsync($"/api/v1/ativos/{id}", Http.Body("""{"modelo_id":null}"""), Ct);
        (await modelo.JsonAsync()).AssertError("VALIDATION_ERROR", "Modelo não encontrado, inativo ou pertencente a outra Business Unit.");

        (await (await client.PutAsync("/api/v1/ativos/abc", Http.Body("{}"), Ct)).JsonAsync()).AssertError("VALIDATION_ERROR", "ID inválido.");
        (await (await client.GetAsync("/api/v1/ativos/0", Ct)).JsonAsync()).AssertError("VALIDATION_ERROR", "ID inválido.");
        (await (await client.GetAsync("/api/v1/ativos/99999", Ct)).JsonAsync()).AssertError("NOT_FOUND", "Ativo não encontrado.");
    }

    [Fact]
    public async Task Baixa_recusada_com_ciclo_ativo_e_depois_aceita()
    {
        var client = Admin();
        var id = await CreateAsync(client, new { descricao = "Equipamento", modelo_id = _modelo });
        var ciclo = await AddCicloAsync(id);

        var blocked = await client.DeleteAsync($"/api/v1/ativos/{id}", Ct);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        var codigo = await factory.WithDbAsync(db => db.BaseInstaladaCiclos.Where(c => c.Id == ciclo).Select(c => c.CicloCodigo).SingleAsync(Ct));
        var erro = (await blocked.JsonAsync()).AssertError("ATIVO_COM_CICLO_NAO_ENCERRADO", $"O Ativo Equipamento tem o ciclo {codigo} não encerrado.");
        Assert.Equal(ciclo, erro.GetProperty("details")[0].GetProperty("ciclo_id").GetInt32()); // ABI-12: a recusa lista o ciclo

        // Só a situação do ciclo encerra (a situação "ENCERRADO" do ciclo com status Ativo não basta: o ciclo não está encerrado).
        await factory.WithDbAsync(async db =>
        {
            var c = await db.BaseInstaladaCiclos.SingleAsync(x => x.Id == ciclo, Ct);
            c.Situacao = "ENCERRADO";
            c.Status = "ENCERRADO";
            return await db.SaveChangesAsync(Ct);
        });
        (await (await client.DeleteAsync($"/api/v1/ativos/{id}", Ct)).JsonAsync()).AssertSuccess("Ativo baixado com sucesso.");
        var baixado = await factory.WithDbAsync(db => db.Ativos.IgnoreQueryFilters().SingleAsync(a => a.Id == id, Ct));
        Assert.Equal("BAIXADO", baixado.Status);
        Assert.Null(baixado.DeletedAt); // ABI-12: a baixa é por situação, sem exclusão — o Ativo continua na lista
        var lista = (await (await client.GetAsync("/api/v1/ativos?status=BAIXADO", Ct)).JsonAsync()).GetProperty("data").GetProperty("data");
        Assert.Equal([id], lista.EnumerateArray().Select(a => a.GetProperty("id").GetInt32()));
        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "baixa_ativo", Ct));
        Assert.Equal("""{"descricao":"Equipamento","status":"ATIVO"}""", audit.OldValues);
        Assert.Equal("""{"status":"BAIXADO"}""", audit.NewValues);
        Assert.Contains(await EventsAsync(), e => e.EventType == "ativo.baixado");
        // Baixar de novo: já está Baixado.
        (await (await client.DeleteAsync($"/api/v1/ativos/{id}", Ct)).JsonAsync()).AssertError("VALIDATION_ERROR", "O Ativo já está Baixado.");
    }

    [Fact]
    public async Task Listagem_com_filtros_busca_no_part_number_e_ordenacao()
    {
        var client = Admin();
        await CreateAsync(client, new { descricao = "Bravo", modelo_id = _modelo, patrimonio = "P-2" });
        await CreateAsync(client, new { descricao = "Alfa", modelo_id = _outroModelo, numero_serie = "AAA" });
        await CreateAsync(client, new { descricao = "Charlie", modelo_id = _modelo, status = "BAIXADO" });

        var page = (await (await client.GetAsync("/api/v1/ativos?pageSize=500", Ct)).JsonAsync()).AssertSuccess("Ativos listados com sucesso.");
        Assert.Equal(100, page.GetProperty("pageSize").GetInt32()); // teto 100, como o Node
        Assert.Equal(["Alfa", "Bravo", "Charlie"], page.GetProperty("data").EnumerateArray().Select(a => a.GetProperty("descricao").GetString()));
        Assert.Equal(ListKeys, page.GetProperty("data")[0].Keys());

        var porPartNumber = (await (await client.GetAsync("/api/v1/ativos?search=t14", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(["Alfa"], porPartNumber.GetProperty("data").EnumerateArray().Select(a => a.GetProperty("descricao").GetString()));
        var filtros = (await (await client.GetAsync($"/api/v1/ativos?modelo_id={_modelo}abc&status=ATIVO&sort=patrimonio", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(["Bravo"], filtros.GetProperty("data").EnumerateArray().Select(a => a.GetProperty("descricao").GetString())); // parseInt("12abc") = 12
    }

    [Fact]
    public async Task Busca_unica_cobre_os_nomes_do_modelo_fabricante_tecnologia_e_tipo_e_vale_na_exportacao()
    {
        var client = Admin();
        var modeloImpressora = await factory.WithDbAsync(async db =>
        {
            var tipo = new TipoAtivo().Preencher(_seed.Bu1, "Impressora", null);
            db.TiposAtivo.Add(tipo);
            await db.SaveChangesAsync(Ct);
            var modelo = ModeloAtivo.Create(_seed.Bu1, _fabricante, null, tipo.Id, "Laser X", null, null, null);
            db.ModelosAtivo.Add(modelo);
            await db.SaveChangesAsync(Ct);
            return modelo.Id;
        });
        await CreateAsync(client, new { descricao = "Bravo", modelo_id = _modelo });
        await CreateAsync(client, new { descricao = "Alfa", modelo_id = _outroModelo });
        await CreateAsync(client, new { descricao = "Charlie", modelo_id = modeloImpressora });

        async Task<string?[]> Buscar(string termo) =>
            (await (await client.GetAsync($"/api/v1/ativos?search={Uri.EscapeDataString(termo)}", Ct)).JsonAsync()).GetProperty("data")
            .GetProperty("data").EnumerateArray().Select(a => a.GetProperty("descricao").GetString()).ToArray();

        Assert.Equal(["Bravo"], await Buscar("latitude"));        // nome do modelo
        Assert.Equal(["Alfa"], await Buscar("LENOVO"));           // nome do fabricante
        Assert.Equal(["Bravo", "Charlie"], await Buscar("dell")); // fabricante de dois modelos
        Assert.Equal(["Bravo"], await Buscar("wi-fi"));           // nome da tecnologia
        Assert.Equal(["Charlie"], await Buscar("impress"));       // nome do tipo de ativo
        Assert.Equal(["Alfa", "Bravo"], await Buscar("notebook"));
        Assert.Empty(await Buscar("inexistente"));

        var response = await client.GetAsync("/api/v1/ativos/export?search=impress", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var workbook = new XLWorkbook(new MemoryStream(await response.Content.ReadAsByteArrayAsync(Ct)));
        var sheet = workbook.Worksheet(1);
        Assert.Equal("Charlie", sheet.Cell(2, 1).GetString());
        Assert.True(sheet.Cell(3, 1).IsEmpty());
    }

    // ── Exportação, histórico e lookup ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Exportacao_xlsx_com_colunas_rotulos_e_data_hora_de_Sao_Paulo()
    {
        var client = Admin();
        var id = await CreateAsync(client, new { descricao = "Exportado", modelo_id = _modelo, numero_serie = "SN-E", numero_serie_logico = "L-E", status = "BAIXADO" });
        var createdAt = await factory.WithDbAsync(db => db.Ativos.Where(a => a.Id == id).Select(a => a.CreatedAt).SingleAsync(Ct));

        var response = await client.GetAsync("/api/v1/ativos/export?search=export", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("attachment; filename=\"ativos-", response.Content.Headers.GetValues("Content-Disposition").Single());
        using var workbook = new XLWorkbook(new MemoryStream(await response.Content.ReadAsByteArrayAsync(Ct)));
        var sheet = workbook.Worksheet(1);
        Assert.Equal("Ativos", sheet.Name);
        Assert.Equal(["Descrição", "Modelo", "Fabricante", "Tipo de ativo", "Tecnologia", "Número de série", "Número de série lógico", "Patrimônio",
            "Código de terceiros", "Situação", "Cadastrado em"], Enumerable.Range(1, 11).Select(c => sheet.Cell(1, c).GetString()));
        Assert.Equal(["Exportado", "Latitude 5440", "Dell", "Notebook", "Wi-Fi", "SN-E", "L-E"], Enumerable.Range(1, 7).Select(c => sheet.Cell(2, c).GetString()));
        Assert.Equal("Baixado", sheet.Cell(2, 10).GetString());
        Assert.Equal(createdAt, sheet.Cell(2, 11).GetDateTime(), TimeSpan.FromSeconds(1)); // horário local gravado, sem deslocar 3 h
        Assert.Equal("dd/mm/yyyy hh:mm", sheet.Cell(2, 11).Style.NumberFormat.Format);
        Assert.Equal(40d, sheet.Column(1).Width);
        Assert.True(sheet.Cell(3, 1).IsEmpty());
    }

    [Fact]
    public async Task Historico_lookup_e_permissoes()
    {
        var client = Admin();
        var id = await CreateAsync(client, new { descricao = "Zeta", modelo_id = _modelo, numero_serie = "SN-Z" });
        await CreateAsync(client, new { descricao = "Alfa", modelo_id = _outroModelo });
        await CreateAsync(client, new { descricao = "Baixado", modelo_id = _modelo, status = "BAIXADO" });
        await client.PatchAsync($"/api/v1/ativos/{id}", Http.Body("""{"descricao":"Zeta 2"}"""), Ct);

        var history = (await (await client.GetAsync($"/api/v1/ativos/{id}/alteracoes", Ct)).JsonAsync()).AssertSuccess("Success");
        Assert.Equal(["update", "create"], history.EnumerateArray().Select(e => e.GetProperty("type").GetString()));

        var items = (await (await client.GetAsync("/api/v1/lookups/ativos", Ct)).JsonAsync()).AssertSuccess("Lookup ativos.");
        Assert.Equal(["Alfa", "Zeta 2 — SN: SN-Z"], items.EnumerateArray().Select(i => i.GetProperty("label").GetString()));
        Assert.Equal(["numero_serie", "numero_serie_logico", "patrimonio", "codigo_terceiros", "fabricante", "modelo", "part_number"],
            items[1].GetProperty("meta").Keys());
        Assert.Equal("Dell", items[1].GetProperty("meta").GetProperty("fabricante").GetString());
        var baixados = (await (await client.GetAsync("/api/v1/lookups/ativos?status=BAIXADO&search=baix", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(["Baixado"], baixados.EnumerateArray().Select(i => i.GetProperty("label").GetString()));

        var ana = factory.ClientFor(_seed.Ana, "ana", _seed.Bu1);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.GetAsync("/api/v1/lookups/ativos", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.GetAsync("/api/v1/ativos/export", Ct)).StatusCode);
    }

    // ── Importação ───────────────────────────────────────────────────────────────────────────────────────────────────

    private static MultipartFormDataContent Upload(byte[] content, string fileName, string field = "file", string? justificativa = null)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, field, fileName);
        if (justificativa is not null) form.Add(new StringContent(justificativa), "justificativa");
        return form;
    }

    private static byte[] Csv(string text) => Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray();

    private Task<int> SeedAtivoAsync(string descricao, string? serie, string? patrimonio = null, string? codigo = null, int? modeloId = null) =>
        factory.WithDbAsync(async db =>
        {
            var ativo = new Ativo { BusinessUnitId = _seed.Bu1, Descricao = descricao, NumeroSerie = serie, Patrimonio = patrimonio, CodigoTerceiros = codigo };
            ativo.AplicarModelo(modeloId ?? _modelo, _fabricante, _tecnologia, _tipo);
            db.Ativos.Add(ativo);
            await db.SaveChangesAsync(Ct);
            return ativo.Id;
        });

    private string PlanilhaCsv() =>
        "Descrição;Modelo;Número de série;Patrimônio;Situação;Código de terceiros\r\n" +
        "Notebook novo;latitude 5440;SN-NOVO;;;\r\n" +                    // 2: NOVA (modelo pelo nome, sem caixa)
        "Notebook igual;LAT;SN-IGUAL;;Ativo;\r\n" +                        // 3: SEM_ALTERACAO (modelo pelo código de terceiros)
        "Notebook trocado;ThinkPad;SN-TROCA;;Baixado;\r\n" +               // 4: SUBSTITUICAO
        "\r\n" +                                                           // 5: vazia (ignorada, mas conta)
        "\"Monitor; 24\"\"\";Inexistente;SN-X;;;\r\n" +                    // 6: INCONSISTENTE (modelo)
        "Repetido A;LAT;SN-REP;;;\r\n" +                                   // 7: INCONSISTENTE (repetido)
        "Repetido B;LAT;sn rep;;Perdido;\r\n" +                            // 8: INCONSISTENTE (repetido + situação)
        "Sem identificação;LAT;;;;\r\n" +                                  // 9: INCONSISTENTE (identificação)
        "Conflito;LAT;;PAT-OUTRO;;COD-X\r\n";                              // 10: INCONSISTENTE (ativos diferentes)

    [Fact]
    public async Task Previa_CSV_classifica_as_linhas_sem_gravar()
    {
        await SeedAtivoAsync("Notebook igual", "SN-IGUAL");
        await SeedAtivoAsync("Original", "SN-TROCA");
        await SeedAtivoAsync("Dono do patrimônio", null, patrimonio: "PAT-OUTRO");
        await SeedAtivoAsync("Dono do código", null, codigo: "COD-X");

        var response = await Admin().PostAsync("/api/v1/ativos/importar/previa", Upload(Csv(PlanilhaCsv()), "ativos.csv"), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var previa = (await response.JsonAsync()).AssertSuccess("Success");
        Assert.Equal(["arquivo", "total", "contagem", "linhas"], previa.Keys());
        Assert.Equal("ativos.csv", previa.GetProperty("arquivo").GetString());
        Assert.Equal(8, previa.GetProperty("total").GetInt32());
        Assert.Equal("""{"NOVA":1,"SEM_ALTERACAO":1,"SUBSTITUICAO":1,"INCONSISTENTE":5}""", previa.GetProperty("contagem").GetRawText());

        var linhas = previa.GetProperty("linhas").EnumerateArray().ToList();
        Assert.Equal([2, 3, 4, 6, 7, 8, 9, 10], linhas.Select(l => l.GetProperty("linha").GetInt32()));
        Assert.Equal(["linha", "identificacao", "dados", "modeloId", "classificacao", "ativoId", "mudancas", "motivos"], linhas[0].Keys());
        Assert.Equal(_modelo, linhas[0].GetProperty("modeloId").GetInt32());
        Assert.Equal(JsonValueKind.Null, linhas[3].GetProperty("modeloId").ValueKind); // modelo não achado
        Assert.Equal(["descricao", "modelo", "numero_serie", "numero_serie_logico", "patrimonio", "codigo_terceiros", "status"], linhas[0].GetProperty("dados").Keys());
        Assert.Equal(["NOVA", "SEM_ALTERACAO", "SUBSTITUICAO", "INCONSISTENTE", "INCONSISTENTE", "INCONSISTENTE", "INCONSISTENTE", "INCONSISTENTE"],
            linhas.Select(l => l.GetProperty("classificacao").GetString()));
        Assert.Equal(JsonValueKind.Null, linhas[0].GetProperty("ativoId").ValueKind);

        var troca = linhas[2];
        Assert.Equal("SN-TROCA", troca.GetProperty("identificacao").GetString());
        Assert.Equal("""[{"campo":"descricao","de":"Original","para":"Notebook trocado"},{"campo":"modelo","de":"Latitude 5440","para":"ThinkPad"},{"campo":"status","de":"Ativo","para":"Baixado"}]""",
            troca.GetProperty("mudancas").GetRawText());

        Assert.Equal("Monitor; 24\"", linhas[3].GetProperty("dados").GetProperty("descricao").GetString()); // aspas e ";" dentro do campo
        Assert.Equal(["Modelo \"Inexistente\" não encontrado no cadastro."], Motivos(linhas[3]));
        Assert.Equal(["Número de série repetido na planilha (linhas 7, 8)."], Motivos(linhas[4]));
        Assert.Equal(["Situação \"Perdido\" inválida. Use: Ativo, Baixado.", "Número de série repetido na planilha (linhas 7, 8)."],
            Motivos(linhas[5]));
        Assert.Equal("—", linhas[6].GetProperty("identificacao").GetString());
        Assert.Equal(["Informe número de série, patrimônio ou código de terceiros para identificar o ativo."], Motivos(linhas[6]));
        Assert.Equal(["Número de série, patrimônio e código de terceiros pertencem a ativos diferentes já cadastrados."], Motivos(linhas[7]));

        Assert.Equal(4, await factory.WithDbAsync(db => db.Ativos.CountAsync(Ct))); // a prévia não grava
    }

    private static IEnumerable<string?> Motivos(JsonElement linha) => linha.GetProperty("motivos").EnumerateArray().Select(m => m.GetString());

    [Fact]
    public async Task Importar_exige_justificativa_e_grava_so_as_validas_pelo_cadastro()
    {
        var original = await SeedAtivoAsync("Original", "SN-TROCA");
        await SeedAtivoAsync("Notebook igual", "SN-IGUAL");
        var client = Admin();
        var planilha = "descricao,modelo,serial,patrimonio,status,codigo de terceiros\n" +
                       "Novo 1,Latitude 5440,SN-N1,,,\n" +
                       "Novo inativo,Antigo,SN-N2,,,\n" +           // o modelo existe, mas está INATIVO: INCONSISTENTE já na prévia
                       "Notebook igual,LAT,SN-IGUAL,,,\n" +
                       "Trocado,ThinkPad,SN-TROCA,PAT-9,baixado,\n" +
                       "Sem modelo,,SN-N3,,,\n";

        var previa = (await (await client.PostAsync("/api/v1/ativos/importar/previa", Upload(Csv(planilha), "ativos.csv"), Ct)).JsonAsync())
            .AssertSuccess("Success").GetProperty("linhas")[1];
        Assert.Equal("INCONSISTENTE", previa.GetProperty("classificacao").GetString());
        Assert.Equal(["Modelo \"Antigo\" está inativo."], Motivos(previa));
        Assert.Equal(_modeloInativo, previa.GetProperty("modeloId").GetInt32());

        var semJustificativa = await client.PostAsync("/api/v1/ativos/importar", Upload(Csv(planilha), "ativos.csv"), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, semJustificativa.StatusCode);
        Assert.Empty((await semJustificativa.JsonAsync())
            .AssertError("VALIDATION_ERROR", "Informe a justificativa das substituições.").GetProperty("details").EnumerateArray());

        var response = await client.PostAsync("/api/v1/ativos/importar", Upload(Csv(planilha), "ativos.csv", justificativa: "  Inventário 2026  "), Ct);

        var resultado = (await response.JsonAsync()).AssertSuccess("Importação concluída.");
        Assert.Equal("""{"criados":1,"atualizados":1,"ignorados":3,"falhas":[]}""", resultado.GetRawText());

        var trocado = await factory.WithDbAsync(db => db.Ativos.SingleAsync(a => a.Id == original, Ct));
        Assert.Equal(("Trocado", "PAT-9", "BAIXADO", _outroModelo, _outroFabricante), (trocado.Descricao, trocado.Patrimonio, trocado.Status, trocado.ModeloId!.Value, trocado.FabricanteId!.Value));
        Assert.True(await factory.WithDbAsync(db => db.Ativos.AnyAsync(a => a.NumeroSerie == "SN-N1" && a.Descricao == "Novo 1", Ct)));

        var actions = await factory.WithDbAsync(db => db.AuditLogs.OrderBy(a => a.Id).Select(a => a.Action).ToListAsync(Ct));
        Assert.Equal(["criacao_ativo", "edicao_ativo", "importacao_ativos"], actions); // pelo mesmo serviço do cadastro
        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "importacao_ativos", Ct));
        Assert.Equal(("ativos", (int?)null, "SUCCESS"), (audit.Entity, audit.RecordId, audit.Result));
        Assert.Equal("""{"arquivo":"ativos.csv","criados":1,"atualizados":1,"ignorados":3,"falhas":0,"justificativa":"Inventário 2026"}""", audit.NewValues);
    }

    [Fact]
    public async Task Previa_xlsx_le_a_primeira_aba_com_numeros_e_titulos_alternativos()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Ativos");
        sheet.Cell(1, 1).Value = "Descrição";
        sheet.Cell(1, 2).Value = "Código Modelo";
        sheet.Cell(1, 3).Value = "SN";
        sheet.Cell(1, 4).Value = "Patrimônio";
        sheet.Cell(2, 1).Value = "  Desktop  ";
        sheet.Cell(2, 2).Value = "LAT";
        sheet.Cell(2, 3).Value = 12345;
        sheet.Cell(2, 4).Value = 1.5;
        sheet.Cell(4, 1).Value = "Linha 4";
        sheet.Cell(4, 2).Value = "LAT";
        sheet.Cell(4, 4).Value = "P-4";
        workbook.Worksheets.Add("Outra").Cell(1, 1).Value = "ignorada";
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        var response = await Admin().PostAsync("/api/v1/ativos/importar/previa", Upload(stream.ToArray(), "Planilha.XLSX"), Ct);

        var previa = (await response.JsonAsync()).AssertSuccess("Success");
        var linhas = previa.GetProperty("linhas").EnumerateArray().ToList();
        Assert.Equal([2, 4], linhas.Select(l => l.GetProperty("linha").GetInt32()));
        var dados = linhas[0].GetProperty("dados");
        Assert.Equal("Desktop", dados.GetProperty("descricao").GetString());
        Assert.Equal("12345", dados.GetProperty("numero_serie").GetString()); // String(12345) do JavaScript
        Assert.Equal("1.5", dados.GetProperty("patrimonio").GetString());
        Assert.Equal(["NOVA", "NOVA"], linhas.Select(l => l.GetProperty("classificacao").GetString()));
    }

    [Theory]
    [InlineData("ativos.txt", "file", "Envie uma planilha .xlsx ou .csv.")]
    [InlineData("ativos.csv", "planilha", "Unexpected field")]
    public async Task Recebimento_recusa_tipo_e_campo_no_campo_file(string fileName, string field, string message)
    {
        var response = await Admin().PostAsync("/api/v1/ativos/importar/previa", Upload(Csv("descricao;modelo\nA;LAT"), fileName, field), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var detail = (await response.JsonAsync()).AssertError("VALIDATION_ERROR", message).GetProperty("details")[0];
        Assert.Equal(["field", "message"], detail.Keys());
        Assert.Equal("file", detail.GetProperty("field").GetString());
    }

    [Fact]
    public async Task Recebimento_sem_arquivo_arquivo_grande_ilegivel_e_sem_colunas()
    {
        var client = Admin();
        var semArquivo = await client.PostAsync("/api/v1/ativos/importar/previa", Http.Body("{}"), Ct);
        Assert.Empty((await semArquivo.JsonAsync()).AssertError("VALIDATION_ERROR", "Escolha a planilha para importar.").GetProperty("details").EnumerateArray());

        var grande = await client.PostAsync("/api/v1/ativos/importar/previa", Upload(new byte[5 * 1024 * 1024 + 1], "ativos.csv"), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, grande.StatusCode);
        var grandeError = (await grande.JsonAsync()).AssertError("VALIDATION_ERROR", "Arquivo grande demais: o limite é 5 MB.");
        Assert.Equal("file", grandeError.GetProperty("details")[0].GetProperty("field").GetString());

        var ilegivel = await client.PostAsync("/api/v1/ativos/importar/previa", Upload(Encoding.UTF8.GetBytes("não é zip"), "ativos.xlsx"), Ct);
        Assert.Empty((await ilegivel.JsonAsync())
            .AssertError("VALIDATION_ERROR", "Não foi possível ler o arquivo. Envie uma planilha .xlsx ou .csv válida.").GetProperty("details").EnumerateArray());

        var aspas = await client.PostAsync("/api/v1/ativos/importar/previa", Upload(Csv("descricao;modelo\n\"aberta;LAT"), "a.csv"), Ct);
        (await aspas.JsonAsync()).AssertError("VALIDATION_ERROR", "Não foi possível ler o arquivo. Envie uma planilha .xlsx ou .csv válida.");

        var colunas = await client.PostAsync("/api/v1/ativos/importar/previa", Upload(Csv("Descrição;Série\nA;1"), "a.csv"), Ct);
        (await colunas.JsonAsync()).AssertError("VALIDATION_ERROR", "Colunas obrigatórias ausentes: Modelo. Use o modelo da planilha.");

        var vazia = await client.PostAsync("/api/v1/ativos/importar/previa", Upload(Csv("Descrição;Modelo\n;\n"), "a.csv"), Ct);
        (await vazia.JsonAsync()).AssertError("VALIDATION_ERROR", "A planilha não tem linhas preenchidas abaixo do cabeçalho.");
    }

    [Fact]
    public async Task Importar_exige_create_e_update_na_ordem_do_Node()
    {
        await factory.GrantAsync("Administrador", create: true, read: true, update: false, delete: false, "ativos");

        var previa = await Admin().PostAsync("/api/v1/ativos/importar/previa", Upload(Csv("descricao;modelo;sn\nA;LAT;S1"), "a.csv"), Ct);
        Assert.Equal(HttpStatusCode.OK, previa.StatusCode); // a prévia só exige create

        var response = await Admin().PostAsync("/api/v1/ativos/importar", Upload(Csv("descricao;modelo;sn\nA;LAT;S1"), "a.csv"), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var detail = (await response.JsonAsync()).AssertError("BAD_REQUEST", "Você não possui permissão para executar esta ação neste módulo.")
            .GetProperty("details")[0];
        Assert.Equal(("ativos", "update"), (detail.GetProperty("moduleName").GetString(), detail.GetProperty("action").GetString()));
        var negados = await factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "acesso_negado_operacional", Ct));
        Assert.Equal(1, negados);
    }
}
