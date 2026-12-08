using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ciclos;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Transições de status (TransicaoController + CicloStateMachine + transicionarStatusCiclo do Node): respostas fora do envelope
/// (<c>{ success, data }</c> / <c>{ success: false, message }</c>), histórico de status, trilha e evento.
/// </summary>
public sealed class CiclosTransicaoApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;
    private int _pendente;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        _pendente = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000001", _s.Ativo1, c =>
        {
            c.ClienteId = _s.Cliente; c.ProjetoId = _s.Base.ProjetoAtivo; c.ContratoId = _s.Base.Contrato; c.LocalidadeId = _s.Localidade;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private async Task<JsonElement> TransicionarAsync(int id, object body, HttpStatusCode status = HttpStatusCode.OK, HttpClient? client = null)
    {
        var response = await (client ?? Admin()).PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status", body);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private static void AssertRawError(JsonElement json, string message) =>
        Assert.Equal($$"""{"success":false,"message":{{JsonSerializer.Serialize(message, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })}}}""",
            json.GetRawText());

    [Fact]
    public async Task Transicao_grava_status_historico_trilha_e_evento_fora_do_envelope()
    {
        var json = await TransicionarAsync(_pendente, new { status = "ATIVO", motivo = "ok", data_evento = "2026-06-10" });

        Assert.Equal(["success", "data"], json.Keys()); // sem message/metadata, como o res.json do Node
        var data = json.GetProperty("data");
        Assert.Equal(["id", "status", "status_label", "situacao", "proximas_transicoes"], data.Keys());
        Assert.Equal((_pendente, "ATIVO", "Ativo", "ATIVO"), (data.GetProperty("id").GetInt32(), data.GetProperty("status").GetString(),
            data.GetProperty("status_label").GetString(), data.GetProperty("situacao").GetString()));
        var proximas = data.GetProperty("proximas_transicoes").EnumerateArray().ToList();
        // Bloco B11 (ABI-07): do Ativo, sem Cancelado e sem Em movimentação; o motivo vem no pedido (não desabilita a passagem).
        Assert.Equal(["EM_PROCESSO_DEVOLUCAO", "DEVOLVIDO", "ENCERRADO"], proximas.Select(p => p.GetProperty("status").GetString()));
        Assert.Equal("""{"status":"EM_PROCESSO_DEVOLUCAO","label":"Em processo de devolução","requires":["Motivo da devolução"],"enabled":true}""",
            proximas[0].GetRawText());

        var c = await CicloTestData.CicloAsync(factory, _pendente);
        Assert.Equal(("ATIVO", "ATIVO", new DateTime(2026, 6, 10), _s.Base.Admin, (string?)null), (c.Status, c.Situacao, c.DataAtivacao!.Value,
            c.UltimoStatusPor!.Value, c.JustificativaTransicao));
        Assert.NotNull(c.UltimoStatusEm);

        var history = await factory.WithDbAsync(db => db.CicloStatusHistories.SingleAsync(Ct));
        Assert.Equal(("PENDENTE", "ATIVO", "ok", (int?)_s.Base.Admin, _s.Base.Bu1), (history.StatusAnterior, history.StatusNovo, history.Motivo, history.ChangedBy,
            history.BusinessUnitId));
        Assert.Equal("""{"data_evento":"2026-06-10","cicloCodigo":"BI-2026-000001"}""", history.MetadataJson);

        var audit = (await CicloTestData.AuditAsync(factory)).Single();
        Assert.Equal(("transicao_status_ciclo", """{"status":"PENDENTE","situacao":"ATIVO"}""", """{"status":"ATIVO","situacao":"ATIVO","motivo":"ok"}"""),
            (audit.Action, audit.OldValues, audit.NewValues));
        var evento = (await CicloTestData.EventsAsync(factory)).Single();
        Assert.Equal("ciclo.status_alterado", evento.Type);
        Assert.Equal(("PENDENTE", "ATIVO", "ok", _s.Base.Admin), (evento.Data["statusAnterior"]!.GetValue<string>(), evento.Data["statusNovo"]!.GetValue<string>(),
            evento.Data["motivo"]!.GetValue<string>(), evento.Data["changedBy"]!.GetValue<int>()));
        Assert.Equal("""[{"field":"status","oldValue":"PENDENTE","newValue":"ATIVO"}]""", evento.Data["changes"]!.ToJsonString());
    }

    [Fact]
    public async Task Transicao_invalida_grava_a_tentativa_e_responde_a_razao()
    {
        await CicloTestData.AddCicloAsync(factory, _s.Base.Bu2, "BI-2026-000099", _s.Ativo2); // outra BU
        var ativo = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000002", _s.Ativo2, c => c.Status = "ATIVO");

        AssertRawError(await TransicionarAsync(ativo, new { status = "PENDENTE" }, HttpStatusCode.BadRequest), "A passagem de Ativo para Pendente não é permitida.");
        var audit = (await CicloTestData.AuditAsync(factory)).Single();
        Assert.Equal(("tentativa_transicao_invalida", "ERROR", """{"status":"ATIVO"}""", """{"status":"PENDENTE"}"""),
            (audit.Action, audit.Result, audit.OldValues, audit.NewValues)); // motivo ausente: omitido
        Assert.Empty(await factory.WithDbAsync(db => db.CicloStatusHistories.ToListAsync(Ct)));

        // motivo: null no corpo vai para a trilha (só o ausente some).
        var ok = await TransicionarAsync(_pendente, new { status = "ATIVO", motivo = (string?)null, data_evento = "2026-06-10" });
        Assert.True(ok.GetProperty("success").GetBoolean());
        Assert.Equal("""{"status":"ATIVO","situacao":"ATIVO","motivo":null}""", (await CicloTestData.AuditAsync(factory)).Last().NewValues);
    }

    [Fact]
    public async Task Erros_de_entrada_escopo_e_permissao()
    {
        foreach (var id in new[] { "abc", "0" })
        {
            var response = await Admin().PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status", new { status = "ATIVO" });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            AssertRawError(await response.JsonAsync(), "ID inválido.");
            AssertRawError(await (await Admin().GetAsync($"/api/v1/base-instalada/{id}/proximas-transicoes", Ct)).JsonAsync(), "ID inválido.");
            AssertRawError(await (await Admin().GetAsync($"/api/v1/base-instalada/{id}/status-history", Ct)).JsonAsync(), "ID inválido.");
        }
        AssertRawError(await TransicionarAsync(_pendente, new { motivo = "x" }, HttpStatusCode.BadRequest), "O campo \"status\" é obrigatório.");
        AssertRawError(await TransicionarAsync(999999, new { status = "ATIVO" }, HttpStatusCode.NotFound), "Ciclo não encontrado.");
        AssertRawError(await TransicionarAsync(_pendente, new { status = "ATIVO", data_evento = "não é data" }, HttpStatusCode.InternalServerError),
            "Erro ao processar a transição de status."); // o erro de banco do Node

        await factory.GrantAsync("Operador", false, true, true, false, "base_instalada");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1);
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        // AJ-BI-02 (bloco B09): o ciclo de Projeto fora do contexto (CTX-03) leva o código na resposta fora do envelope.
        const string foraDoContexto = """{"success":false,"message":"O registro é de um Projeto fora do contexto da sessão.","code":"projeto-fora-do-contexto"}""";
        Assert.Equal(foraDoContexto, (await TransicionarAsync(_pendente, new { status = "ATIVO" }, HttpStatusCode.Forbidden, ana)).GetRawText());
        var proximas = await ana.GetAsync($"/api/v1/base-instalada/{_pendente}/proximas-transicoes", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, proximas.StatusCode);
        Assert.Equal(foraDoContexto, (await proximas.JsonAsync()).GetRawText());

        await factory.GrantAsync("Operador", false, true, false, false, "base_instalada"); // sem update: recusa da autorização, no envelope
        var semPermissao = await ana.PostJsonAsync($"/api/v1/base-instalada/{_pendente}/transicionar-status", new { status = "ATIVO" });
        Assert.Equal(HttpStatusCode.Forbidden, semPermissao.StatusCode);
        Assert.Equal(["success", "error", "message", "metadata"], (await semPermissao.JsonAsync()).Keys());
    }

    [Fact]
    public async Task Devolucao_grava_a_NF_e_encerramento_fecha_o_ciclo()
    {
        var id = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000003", _s.Ativo2, c => c.Status = "EM_PROCESSO_DEVOLUCAO");

        AssertRawError(await TransicionarAsync(id, new { status = "DEVOLVIDO", motivo = "fim" }, HttpStatusCode.BadRequest),
            "Número da NF de devolução é obrigatório para Devolvido. XML da NF de devolução é obrigatório para Devolvido."); // ABI-10

        var devolvido = await TransicionarAsync(id, new
        {
            status = "DEVOLVIDO", motivo = "fim", justificativa = "ok", nf_devolucao_numero = "77", nf_devolucao_xml = "<nfe/>", nf_devolucao_serie = "",
            nf_devolucao_data_emissao = "2026-06-20", nf_devolucao_filial_entrada_id = _s.Filial,
        });
        Assert.Equal(["ENCERRADO"], devolvido.GetProperty("data").GetProperty("proximas_transicoes").EnumerateArray().Select(p => p.GetProperty("status").GetString()));
        var c = await CicloTestData.CicloAsync(factory, id);
        Assert.Equal(("DEVOLVIDO", "ATIVO", "fim", "77", "<nfe/>", (string?)null), (c.Status, c.Situacao, c.MotivoDevolucao, c.NfDevolucaoNumero, c.NfDevolucaoXml,
            c.NfDevolucaoSerie));
        Assert.Equal((new DateTime(2026, 6, 20), _s.Filial, "ok"), (c.NfDevolucaoDataEmissao!.Value, c.NfDevolucaoFilialEntradaId!.Value, c.JustificativaTransicao));

        var encerrado = await TransicionarAsync(id, new { status = "ENCERRADO", motivo = "arquivado", data_evento = "2026-07-01" });
        Assert.Equal($$"""{"id":{{id}},"status":"ENCERRADO","status_label":"Encerrado","situacao":"ENCERRADO","proximas_transicoes":[]}""",
            encerrado.GetProperty("data").GetRawText());
        c = await CicloTestData.CicloAsync(factory, id);
        Assert.Equal((new DateTime(2026, 7, 1), new DateTime(2026, 7, 1), "arquivado"), (c.DataFim!.Value, c.DataEncerramento!.Value, c.MotivoEncerramento));
        AssertRawError(await TransicionarAsync(id, new { status = "CANCELADO", motivo = "x" }, HttpStatusCode.BadRequest),
            "A passagem de Encerrado para Cancelado não é permitida."); // ABI-07: fora da tabela
    }

    [Fact]
    public async Task Proximas_transicoes_e_historico_de_status()
    {
        var id = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000004", _s.Ativo2, c =>
        {
            c.Status = "EM_PROCESSO_DEVOLUCAO"; c.MotivoCancelamento = "anterior";
        });
        var proximas = await (await Admin().GetAsync($"/api/v1/base-instalada/{id}/proximas-transicoes", Ct)).JsonAsync();
        Assert.Equal(["success", "data"], proximas.Keys());
        Assert.Equal(["id", "status", "status_label", "proximas_transicoes"], proximas.GetProperty("data").Keys());
        // Bloco B11 (ABI-07): de Em processo de devolução, Devolvido e Encerrado (Cancelado saiu); habilitada, sem "reason".
        var transicoes = proximas.GetProperty("data").GetProperty("proximas_transicoes");
        Assert.Equal(["DEVOLVIDO", "ENCERRADO"], transicoes.EnumerateArray().Select(p => p.GetProperty("status").GetString()));
        Assert.Equal("""{"status":"ENCERRADO","label":"Encerrado","requires":["Motivo do encerramento"],"enabled":true}""", transicoes[1].GetRawText());

        await TransicionarAsync(_pendente, new { status = "EM_IMPLANTACAO" });
        await TransicionarAsync(_pendente, new { status = "ATIVO", motivo = "instalado", data_evento = "2026-06-10" });
        await factory.WithDbAsync(async db =>
        {
            db.CicloStatusHistories.Add(new CicloStatusHistory
            {
                CicloId = _pendente, BusinessUnitId = _s.Base.Bu1, StatusNovo = "PENDENTE", ChangedAt = new DateTime(2020, 1, 1), MetadataJson = "{}",
            });
            db.CicloStatusHistories.Add(new CicloStatusHistory
            {
                CicloId = _pendente, BusinessUnitId = _s.Base.Bu2, StatusNovo = "ATIVO", ChangedAt = new DateTime(2020, 1, 2),
            });
            return await db.SaveChangesAsync(Ct);
        });

        var json = await (await Admin().GetAsync($"/api/v1/base-instalada/{_pendente}/status-history", Ct)).JsonAsync();
        Assert.Equal(["success", "data"], json.Keys());
        var itens = json.GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(3, itens.Count); // o da outra BU fica de fora
        Assert.Equal(["id", "status_anterior", "status_novo", "motivo", "justificativa", "changed_at", "changed_by_name", "ciclo_codigo",
            "status_anterior_label", "status_novo_label"], itens[0].Keys());
        Assert.Equal((" ()", JsonValueKind.Null, JsonValueKind.Null), (itens[0].GetProperty("changed_by_name").GetString(),
            itens[0].GetProperty("ciclo_codigo").ValueKind, itens[0].GetProperty("status_anterior_label").ValueKind)); // sem autor e sem código
        Assert.Equal(("Usuário admin (admin)", "BI-2026-000001", "Pendente", "Em implantação"), (itens[1].GetProperty("changed_by_name").GetString(),
            itens[1].GetProperty("ciclo_codigo").GetString(), itens[1].GetProperty("status_anterior_label").GetString(),
            itens[1].GetProperty("status_novo_label").GetString()));
        Assert.Equal(("instalado", "Ativo"), (itens[2].GetProperty("motivo").GetString(), itens[2].GetProperty("status_novo_label").GetString()));
        itens[2].GetProperty("changed_at").AssertIsoUtc();

        var outro = await (await Admin().GetAsync("/api/v1/base-instalada/999999/status-history", Ct)).JsonAsync();
        AssertRawError(outro, "Ciclo não encontrado.");
    }
}
