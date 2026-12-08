using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Encerramento, cancelamento e encerramento em lote. Bloco B11 (ABI-07): os três são a passagem de status pela máquina de estados (um só caminho) —
/// o encerramento faz a passagem para Encerrado (o status final, se vier, só ENCERRADO), o cancelamento faz a passagem para Cancelado (só de Pendente
/// e Em implantação, com motivo, sem exclusão lógica) e o lote encerra um por um pelo encerramento individual. Continuam cobertos: trilha com as chaves
/// de antes, evento, motivo aparado e com até 500, observação, contexto, permissões e a prévia do lote.
/// </summary>
public sealed class CiclosEncerramentoApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;
    private int _ativo, _encerrado, _devolvidoAberto, _pendente, _movimentacao;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        var bu = _s.Base.Bu1;
        _ativo = await CicloTestData.AddCicloAsync(factory, bu, "BI-2026-000001", _s.Ativo1, c =>
        {
            c.Status = "ATIVO"; c.ClienteId = _s.Cliente; c.ProjetoId = _s.Base.ProjetoAtivo; c.ContratoId = _s.Base.Contrato;
        });
        _encerrado = await CicloTestData.AddCicloAsync(factory, bu, "BI-2026-000002", _s.Ativo2, c => { c.Status = "DEVOLVIDO"; c.Situacao = "ENCERRADO"; });
        _devolvidoAberto = await CicloTestData.AddCicloAsync(factory, bu, "BI-2026-000003", _s.Ativo3, c => c.Status = "DEVOLVIDO");
        _pendente = await CicloTestData.AddCicloAsync(factory, bu, "BI-2026-000004", _s.AtivoInativo);
        _movimentacao = await CicloTestData.AddCicloAsync(factory, bu, "BI-2026-000005", _s.Ativo3, c => c.Status = "EM_MOVIMENTACAO");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Hoje => DateTime.UtcNow.AddHours(-3).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private async Task<JsonElement> PostAsync(string url, object body, HttpStatusCode status, HttpClient? client = null)
    {
        var response = await (client ?? Admin()).PostJsonAsync(url, body);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private async Task<JsonElement> DeleteAsync(int id, object? body, HttpStatusCode status, HttpClient? client = null, string query = "")
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/base-instalada/{id}{query}");
        if (body is not null) request.Content = Http.Body(JsonSerializer.Serialize(body));
        var response = await (client ?? Admin()).SendAsync(request, Ct);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private static void AssertField(JsonElement error, string field) =>
        Assert.Equal(field, error.GetProperty("details")[0].GetProperty("field").GetString());

    private Task<List<Domain.Ciclos.CicloStatusHistory>> HistoricoAsync(int id) =>
        factory.WithDbAsync(db => db.CicloStatusHistories.IgnoreQueryFilters().Where(h => h.CicloId == id).OrderBy(h => h.Id).ToListAsync(Ct));

    // ── Encerramento individual ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Encerrar_faz_a_passagem_para_Encerrado_com_historico_trilha_e_evento()
    {
        var json = await PostAsync($"/api/v1/base-instalada/{_ativo}/encerrar",
            new { motivoEncerramento = " Fim do contrato ", observacao = "sem pendências" }, HttpStatusCode.OK);

        Assert.Equal(JsonValueKind.Null, json.AssertSuccess("Ciclo encerrado com sucesso.").ValueKind);
        var c = await CicloTestData.CicloAsync(factory, _ativo);
        Assert.Equal(("ENCERRADO", "ENCERRADO", Hoje, Hoje, "Fim do contrato", "sem pendências"), (c.Status, c.Situacao,
            c.DataFim!.Value.ToString("yyyy-MM-dd"), c.DataEncerramento!.Value.ToString("yyyy-MM-dd"), c.MotivoEncerramento, c.Observacao));

        // ABI-07 (um só caminho): o histórico de status registra a passagem, com usuário, data e motivo.
        var historico = Assert.Single(await HistoricoAsync(_ativo));
        Assert.Equal(("ATIVO", "ENCERRADO", "Fim do contrato", _s.Base.Admin), (historico.StatusAnterior, historico.StatusNovo, historico.Motivo, historico.ChangedBy!.Value));
        Assert.Contains("\"rota\":\"encerramento\"", historico.MetadataJson, StringComparison.Ordinal);

        var audit = (await CicloTestData.AuditAsync(factory)).Single();
        Assert.Equal("encerramento_ciclo", audit.Action);
        Assert.Equal("""{"status":"ATIVO","situacao":"ATIVO","data_fim":null}""", audit.OldValues);
        Assert.Equal($$"""{"status":"ENCERRADO","situacao":"ENCERRADO","data_fim":"{{Hoje}}","motivo_encerramento":"Fim do contrato","observacao":"sem pendências"}""",
            audit.NewValues);
        var evento = (await CicloTestData.EventsAsync(factory)).Single();
        Assert.Equal("ciclo.encerrado", evento.Type);
        Assert.Equal(("ENCERRADO", "Fim do contrato", Hoje), (evento.Data["statusFinal"]!.GetValue<string>(), evento.Data["motivo"]!.GetValue<string>(),
            evento.Data["dataFim"]!.GetValue<string>()));
        // ABI-14: operação "mudança de status", o status anterior e o estado operacional com a versão nova (o ciclo de teste começa na 1).
        Assert.Equal(("MUDANCA_STATUS", "ATIVO", "ENCERRADO"), (evento.Data["operacao"]!.GetValue<string>(), evento.Data["statusAnterior"]!.GetValue<string>(),
            evento.Data["estadoOperacional"]!["status"]!["status"]!.GetValue<string>()));
        Assert.Equal((2, 2), (evento.Data["estadoOperacional"]!["controle"]!["versao"]!.GetValue<int>(), c.Version));
        Assert.Equal(Hoje, evento.Data["estadoOperacional"]!["datasDocumentos"]!["dataEncerramento"]!.GetValue<string>());
    }

    [Fact]
    public async Task Encerrar_recusa_status_final_antigo_e_valida_os_dados()
    {
        var bad = HttpStatusCode.BadRequest;
        // ABI-07: a rota faz a passagem para Encerrado — Inativo (legado), Devolvido e Cancelado como status final são recusados.
        foreach (var antigo in new[] { "INATIVO", "DEVOLVIDO", "CANCELADO" })
            (await PostAsync($"/api/v1/base-instalada/{_ativo}/encerrar", new { statusFinal = antigo, motivoEncerramento = "x" }, bad))
                .AssertError("VALIDATION_ERROR", "Status de encerramento inválido. Use: ENCERRADO.");
        (await PostAsync("/api/v1/base-instalada/999999/encerrar", new { motivoEncerramento = "x" }, HttpStatusCode.NotFound))
            .AssertError("NOT_FOUND", "Ciclo não encontrado.");
        (await PostAsync($"/api/v1/base-instalada/{_encerrado}/encerrar", new { motivoEncerramento = "x" }, bad)).AssertError("VALIDATION_ERROR", "Ciclo já está encerrado.");
        // Em movimentação → Encerrado só pela conclusão da Troca de Endereço (ABI-08): bloco B12 — a rota de encerramento da origem Em movimentação é a
        // conclusão; sem o ciclo de destino da troca, não há o que concluir (a passagem genérica continua respondendo "Use a Troca de Endereço").
        (await PostAsync($"/api/v1/base-instalada/{_movimentacao}/encerrar", new { motivoEncerramento = "x" }, bad))
            .AssertError("VALIDATION_ERROR", "Não há Troca de Endereço em andamento neste ciclo.");
        (await PostAsync($"/api/v1/base-instalada/{_ativo}/encerrar", new { statusFinal = "ENCERRADO", motivoEncerramento = "  " }, bad))
            .AssertError("VALIDATION_ERROR", "Motivo de encerramento é obrigatório."); // ABI-07, critério 2: Ativo sem motivo é recusado
        // Mais de 500 caracteres (depois de aparar): 400 no campo motivoEncerramento (Node, 29/11).
        var longo = (await PostAsync($"/api/v1/base-instalada/{_ativo}/encerrar", new { motivoEncerramento = " " + new string('m', 501) + " " }, bad))
            .AssertError("VALIDATION_ERROR", "Motivo de encerramento deve ter no máximo 500 caracteres.");
        AssertField(longo, "motivoEncerramento");

        await factory.GrantAsync("Operador", false, true, true, false, "base_instalada");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1);
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        (await PostAsync($"/api/v1/base-instalada/{_ativo}/encerrar", new { motivoEncerramento = "x" }, HttpStatusCode.Forbidden, ana))
            .AssertError("projeto-fora-do-contexto", "O registro é de um Projeto fora do contexto da sessão."); // AJ-BI-02 (CTX-03)

        // O Devolvido (ainda aberto) é encerrado (ABI-07: Ativo, Em processo de devolução ou Devolvido → Encerrado).
        (await PostAsync($"/api/v1/base-instalada/{_devolvidoAberto}/encerrar", new { statusFinal = "ENCERRADO", motivoEncerramento = "x" }, HttpStatusCode.OK))
            .AssertSuccess("Ciclo encerrado com sucesso.");
        Assert.Equal("ENCERRADO", (await CicloTestData.CicloAsync(factory, _devolvidoAberto)).Status);
        // Bloco B09: a recusa fora do contexto também vai para a trilha do ciclo (a negação é registrada).
        var trilha = await CicloTestData.AuditAsync(factory);
        Assert.Single(trilha, a => a.Action == "acesso_negado_operacional");
        Assert.Empty(await HistoricoAsync(_ativo)); // nenhuma recusa gravou passagem
    }

    // ── Cancelamento ─────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Cancelar_faz_a_passagem_para_Cancelado_sem_exclusao_logica()
    {
        var json = await DeleteAsync(_pendente, new { motivo = "  Desistência do cliente  " }, HttpStatusCode.OK);

        Assert.Equal(JsonValueKind.Null, json.AssertSuccess("Ciclo cancelado com sucesso.").ValueKind);
        var c = await CicloTestData.CicloAsync(factory, _pendente);
        Assert.Equal(("CANCELADO", "ENCERRADO", Hoje, "Desistência do cliente", (DateTime?)null), (c.Status, c.Situacao,
            c.DataCancelamento!.Value.ToString("yyyy-MM-dd"), c.MotivoCancelamento, c.DeletedAt));
        // ABI-07: o ciclo cancelado continua visível na consulta, e o histórico registra a passagem.
        Assert.Equal(HttpStatusCode.OK, (await Admin().GetAsync($"/api/v1/base-instalada/{_pendente}", Ct)).StatusCode);
        var historico = Assert.Single(await HistoricoAsync(_pendente));
        Assert.Equal(("PENDENTE", "CANCELADO", "Desistência do cliente"), (historico.StatusAnterior, historico.StatusNovo, historico.Motivo));

        var audit = (await CicloTestData.AuditAsync(factory)).Single();
        Assert.Equal(("cancelamento_ciclo", """{"status":"PENDENTE","situacao":"ATIVO"}"""), (audit.Action, audit.OldValues));
        Assert.Equal($$"""{"status":"CANCELADO","situacao":"ENCERRADO","motivo_cancelamento":"Desistência do cliente","data_cancelamento":"{{Hoje}}"}""",
            audit.NewValues);
        var evento = (await CicloTestData.EventsAsync(factory)).Single();
        Assert.Equal(("ciclo.cancelado", "PENDENTE"), (evento.Type, evento.Data["statusAnterior"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Cancelar_recusa_depois_de_Ativo_sem_motivo_e_sem_permissao()
    {
        var bad = HttpStatusCode.BadRequest;
        // ABI-07: a passagem de Ativo (e de Devolvido) para Cancelado deixou de existir — depois de Ativo, o ciclo é encerrado.
        (await DeleteAsync(_ativo, new { motivo = "x" }, bad)).AssertError("VALIDATION_ERROR", "A passagem de Ativo para Cancelado não é permitida.");
        (await DeleteAsync(_devolvidoAberto, new { motivo = "x" }, bad))
            .AssertError("VALIDATION_ERROR", "A passagem de Devolvido para Cancelado não é permitida.");
        // Motivo obrigatório (no corpo ou na query string).
        AssertField((await DeleteAsync(_pendente, null, bad)).AssertError("VALIDATION_ERROR", "Informe o motivo do cancelamento."), "motivo");
        AssertField((await DeleteAsync(_pendente, new { motivo = new string('m', 501) }, bad))
            .AssertError("VALIDATION_ERROR", "Motivo do cancelamento deve ter no máximo 500 caracteres."), "motivo");
        (await DeleteAsync(_encerrado, new { motivo = "x" }, bad)).AssertError("VALIDATION_ERROR", "Ciclo encerrado não pode ser cancelado.");
        Assert.Equal("ATIVO", (await CicloTestData.CicloAsync(factory, _ativo)).Status);
        Assert.Empty(await CicloTestData.EventsAsync(factory));

        // Usuário com base_instalada alterar e sem excluir: negado (ABI-07, critério 4).
        await factory.GrantAsync("Operador", false, true, true, false, "base_instalada");
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        await DeleteAsync(_pendente, new { motivo = "x" }, HttpStatusCode.Forbidden, ana);
        Assert.Equal("PENDENTE", (await CicloTestData.CicloAsync(factory, _pendente)).Status);

        // O motivo pela query string também vale (a tela antiga mandava só ?version=).
        (await DeleteAsync(_pendente, null, HttpStatusCode.OK, query: "?motivo=Erro%20de%20cadastro")).AssertSuccess("Ciclo cancelado com sucesso.");
        Assert.Equal("Erro de cadastro", (await CicloTestData.CicloAsync(factory, _pendente)).MotivoCancelamento);
    }

    // ── Lote ─────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Previa_do_lote_classifica_cada_ciclo_sem_gravar()
    {
        var json = await PostAsync("/api/v1/base-instalada/encerrar-lote/previa",
            new { ids = new object?[] { _ativo, $"{_encerrado}", _movimentacao, 999999, _ativo, 0, -1, 1.5, null, _devolvidoAberto } }, HttpStatusCode.OK);

        var data = json.AssertSuccess("Success");
        Assert.Equal(["total", "contagem", "itens"], data.Keys());
        Assert.Equal(5, data.GetProperty("total").GetInt32());
        // ABI-07: o Devolvido aberto pode ser encerrado; o Em movimentação, não (só pela Troca de Endereço).
        Assert.Equal("""{"sera_encerrado":2,"ja_encerrado":1,"status_nao_permite":1,"sem_acesso":0,"nao_encontrado":1}""", data.GetProperty("contagem").GetRawText());
        var itens = data.GetProperty("itens").EnumerateArray().ToList();
        Assert.Equal(["id", "ciclo_codigo", "ativo_descricao", "resultado", "motivo"], itens[0].Keys());
        Assert.Equal($$"""{"id":{{_ativo}},"ciclo_codigo":"BI-2026-000001","ativo_descricao":"Notebook 1","resultado":"sera_encerrado","motivo":null}""", itens[0].GetRawText());
        Assert.Equal(["Já está encerrado.", "Status atual: EM_MOVIMENTACAO.", "Não encontrado nesta BU."], itens.Skip(1).Take(3).Select(i => i.GetProperty("motivo").GetString()));
        Assert.Equal("sera_encerrado", itens[4].GetProperty("resultado").GetString());
        Assert.Equal(JsonValueKind.Null, itens[3].GetProperty("ciclo_codigo").ValueKind);
        Assert.Equal("ATIVO", (await CicloTestData.CicloAsync(factory, _ativo)).Situacao);

        foreach (var body in new object[] { new { }, new { ids = "1,2" }, new { ids = new[] { 0, -5 } } })
            AssertField((await PostAsync("/api/v1/base-instalada/encerrar-lote/previa", body, HttpStatusCode.BadRequest))
                .AssertError("VALIDATION_ERROR", "Selecione ao menos um ciclo."), "ids");
        AssertField((await PostAsync("/api/v1/base-instalada/encerrar-lote/previa", new { ids = Enumerable.Range(1, 201).ToArray() }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Selecione no máximo 200 ciclos por vez."), "ids");
    }

    [Fact]
    public async Task Lote_encerra_um_por_um_pelo_encerramento_individual()
    {
        var json = await PostAsync("/api/v1/base-instalada/encerrar-lote",
            new { ids = new[] { _ativo, _encerrado, _pendente }, motivoEncerramento = "  Inventário  " }, HttpStatusCode.OK);

        Assert.Equal("""{"encerrados":2,"falhas":[],"ignorados":1}""", json.AssertSuccess("2 ciclo(s) encerrado(s).").GetRawText());
        Assert.Equal(("ENCERRADO", "ENCERRADO"), ((await CicloTestData.CicloAsync(factory, _ativo)).Status, (await CicloTestData.CicloAsync(factory, _pendente)).Status));
        var audits = await CicloTestData.AuditAsync(factory);
        Assert.Equal(["encerramento_ciclo", "encerramento_ciclo"], audits.Select(a => a.Action));
        Assert.Contains("\"motivo_encerramento\":\"Inventário\"}", audits[0].NewValues); // aparado; sem observação (undefined)
        Assert.Equal(["ciclo.encerrado", "ciclo.encerrado"], (await CicloTestData.EventsAsync(factory)).Select(e => e.Type));
        Assert.Equal("Inventário", (await CicloTestData.CicloAsync(factory, _ativo)).MotivoEncerramento);
        Assert.Single(await HistoricoAsync(_pendente)); // o histórico de status de cada ciclo encerrado
    }

    [Fact]
    public async Task Lote_recusa_motivo_acima_de_500_caracteres_antes_de_tentar_os_ciclos_e_aceita_500()
    {
        // validarDadosEncerramento do Node (30/11): o limite do encerramento individual vira 400 no campo, antes dos ciclos.
        AssertField((await PostAsync("/api/v1/base-instalada/encerrar-lote",
                new { ids = new[] { _ativo }, motivoEncerramento = new string('m', 501) }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Motivo de encerramento deve ter no máximo 500 caracteres."), "motivoEncerramento");
        Assert.Equal("ATIVO", (await CicloTestData.CicloAsync(factory, _ativo)).Situacao);
        Assert.Empty(await CicloTestData.AuditAsync(factory));

        // 500 depois de aparar passa (o lote e o individual).
        var quinhentos = new string('m', 500);
        var json = await PostAsync("/api/v1/base-instalada/encerrar-lote",
            new { ids = new[] { _ativo }, statusFinal = "ENCERRADO", motivoEncerramento = $"  {quinhentos}  " }, HttpStatusCode.OK);
        Assert.Equal("""{"encerrados":1,"falhas":[],"ignorados":0}""", json.AssertSuccess("1 ciclo(s) encerrado(s).").GetRawText());
        Assert.Equal(quinhentos, (await CicloTestData.CicloAsync(factory, _ativo)).MotivoEncerramento);
    }

    [Fact]
    public async Task Lote_valida_os_dados_comuns_e_respeita_o_escopo()
    {
        var url = "/api/v1/base-instalada/encerrar-lote";
        AssertField((await PostAsync(url, new { motivoEncerramento = "x" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Selecione ao menos um ciclo."), "ids"); // ids primeiro
        foreach (var antigo in new[] { "INATIVO", "DEVOLVIDO", "CANCELADO" })
            AssertField((await PostAsync(url, new { ids = new[] { _ativo }, statusFinal = antigo, motivoEncerramento = "x" }, HttpStatusCode.BadRequest))
                .AssertError("VALIDATION_ERROR", "Status final inválido. Use: ENCERRADO."), "statusFinal");
        AssertField((await PostAsync(url, new { ids = new[] { _ativo }, motivoEncerramento = " " }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Motivo de encerramento é obrigatório."), "motivoEncerramento");

        await factory.GrantAsync("Operador", false, true, true, false, "base_instalada");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1);
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        var previa = (await PostAsync($"{url}/previa", new { ids = new[] { _ativo, _pendente } }, HttpStatusCode.OK, ana)).AssertSuccess("Success");
        Assert.Equal(["sem_acesso", "sera_encerrado"], previa.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("resultado").GetString()));
        Assert.Equal("Sem acesso ao projeto deste ciclo.", previa.GetProperty("itens")[0].GetProperty("motivo").GetString());

        var resultado = (await PostAsync(url, new { ids = new[] { _ativo, _pendente }, motivoEncerramento = "x" }, HttpStatusCode.OK, ana))
            .AssertSuccess("1 ciclo(s) encerrado(s).");
        Assert.Equal("""{"encerrados":1,"falhas":[],"ignorados":1}""", resultado.GetRawText());
        Assert.Equal("ATIVO", (await CicloTestData.CicloAsync(factory, _ativo)).Situacao);
        Assert.Equal(1, await factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "encerramento_ciclo", Ct)));
    }
}
