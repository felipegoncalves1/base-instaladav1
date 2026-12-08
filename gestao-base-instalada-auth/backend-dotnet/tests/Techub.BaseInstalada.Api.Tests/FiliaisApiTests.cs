using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Filiais;
using CnpjVo = Techub.Core.Domain.ValueObjects.Cnpj;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B02 — FIL-01: cadastro da filial no modelo do Novo OE (campos fiscais, código único na empresa sem diferenciar maiúsculas inclusive
/// entre inativas, CNPJ alfanumérico), inativação e reativação com justificativa, sem exclusão, histórico, conversão das filiais atuais e a
/// permissão do módulo <c>filiais</c>. Cada teste segue um critério de aceite (comentário "CA n").
/// </summary>
public sealed class FiliaisApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly string[] FilialKeys =
    [
        "id", "business_unit_id", "codigo", "nome", "codigo_terceiros", "cnpj", "inscricao_estadual", "cidade", "estado", "status",
        "created_at", "updated_at", "deleted_at", "active_unique_key", "version",
    ];

    private SeedData _seed = null!;

    public async ValueTask InitializeAsync()
    {
        _seed = await factory.ResetAsync();
        await factory.GrantAdminAsync("filiais");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_seed.Admin, "admin", _seed.Bu1);

    private static readonly string CnpjNumerico = "11222333000181";
    private static readonly string CnpjAlfa = "12ABC34501DE" + CnpjVo.ComputeCheckDigits("12ABC34501DE");

    private static async Task<JsonElement> SendAsync(HttpClient client, HttpMethod method, string url, string? json, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(method, url);
        if (json is not null) request.Content = Http.Body(json);
        var response = await client.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(status == response.StatusCode, $"{method} {url}: {(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private async Task<JsonElement> CreateAsync(HttpClient client, object body)
    {
        var response = await client.PostJsonAsync("/api/v1/filiais", body);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, text);
        return JsonDocument.Parse(text).RootElement.Clone().AssertSuccess("Filial criada com sucesso.");
    }

    private Task<int> AddFilialAsync(int businessUnitId, string codigo, string nome = "Filial", string status = FilialStatus.Ativo,
        DateTime? deletedAt = null) =>
        factory.WithDbAsync(async db =>
        {
            var filial = new Filial { BusinessUnitId = businessUnitId, Codigo = codigo, Nome = nome, Status = status, DeletedAt = deletedAt };
            db.Filiais.Add(filial);
            await db.SaveChangesAsync(Ct);
            return filial.Id;
        });

    private Task<int> AddCicloAsync(string codigo, string status, int? filialSaida = null, int? filialEntrada = null) =>
        factory.WithDbAsync(async db =>
        {
            var ciclo = new BaseInstaladaCiclo
            {
                BusinessUnitId = _seed.Bu1, CicloCodigo = codigo, AtivoId = 1, Status = status, Situacao = CicloStateMachine.SituacaoOf(status),
                FilialSaidaId = filialSaida, NfDevolucaoFilialEntradaId = filialEntrada, DataInicio = new DateTime(2026, 6, 1),
            };
            db.BaseInstaladaCiclos.Add(ciclo);
            await db.SaveChangesAsync(Ct);
            return ciclo.Id;
        });

    private static void AssertField(JsonElement error, string field, string message) =>
        Assert.Contains(error.GetProperty("details").EnumerateArray(),
            d => d.TryGetProperty("field", out var f) && f.GetString() == field && d.GetProperty("message").GetString() == message);

    // ── CA 1 — Cadastro ──────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_Cadastro_valido_fica_Ativo_na_empresa_ativa_com_o_historico()
    {
        var filial = await CreateAsync(Admin(), new
        {
            codigo = " SP01 ", nome = " Filial São Paulo ", cnpj = "11.222.333/0001-81", cidade = " São Paulo ", estado = "sp",
            codigo_terceiros = "  ", inscricao_estadual = " 123 ", status = "INATIVO", // a situação enviada é ignorada
        });

        Assert.Equal(FilialKeys, filial.Keys());
        Assert.Equal(("SP01", "Filial São Paulo", CnpjNumerico, "SP", "ATIVO", _seed.Bu1),
            (filial.GetProperty("codigo").GetString(), filial.GetProperty("nome").GetString(), filial.GetProperty("cnpj").GetString(),
                filial.GetProperty("estado").GetString(), filial.GetProperty("status").GetString(), filial.GetProperty("business_unit_id").GetInt32()));
        Assert.Equal(JsonValueKind.Null, filial.GetProperty("codigo_terceiros").ValueKind);
        Assert.Equal(0, filial.GetProperty("version").GetInt32());

        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "criacao_filial", Ct));
        Assert.Equal((_seed.Bu1, (int?)filial.GetProperty("id").GetInt32(), (int?)_seed.Admin), (audit.BusinessUnitId!.Value, audit.RecordId, audit.ActorUserId));
        var novos = JsonNode.Parse(audit.NewValues!)!.AsObject();
        Assert.Equal(["codigo", "nome", "codigo_terceiros", "cnpj", "inscricao_estadual", "cidade", "estado", "status"], novos.Select(p => p.Key));
        Assert.Equal("SP01", novos["codigo"]!.GetValue<string>());

        var history = (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/filiais/{filial.GetProperty("id").GetInt32()}/alteracoes", null, HttpStatusCode.OK))
            .AssertSuccess("Success");
        Assert.Equal(["create"], history.EnumerateArray().Select(e => e.GetProperty("type").GetString()));
        Assert.Equal("Usuário admin", history[0].GetProperty("actor").GetProperty("name").GetString());
    }

    [Fact]
    public async Task CA1_Codigo_de_filial_Inativa_recusado_sem_diferenciar_maiusculas_e_sem_os_espacos()
    {
        await AddFilialAsync(_seed.Bu1, "SP01", status: FilialStatus.Inativo);

        var error = (await SendAsync(Admin(), HttpMethod.Post, "/api/v1/filiais", """{"codigo":" sp01 ","nome":"Outra"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Já existe filial cadastrada com este código nesta empresa.");
        AssertField(error, "codigo", "Já existe filial cadastrada com este código nesta empresa.");
        Assert.Equal(1, await factory.WithDbAsync(db => db.Filiais.CountAsync(Ct)));
    }

    [Fact]
    public async Task CA1_Mesmo_codigo_em_outra_empresa_e_aceito()
    {
        await AddFilialAsync(_seed.Bu2, "SP01");

        var filial = await CreateAsync(Admin(), new { codigo = "SP01", nome = "São Paulo" });

        Assert.Equal(_seed.Bu1, filial.GetProperty("business_unit_id").GetInt32());
    }

    [Fact]
    public async Task CA1_CNPJ_alfanumerico_valido_em_minusculas_gravado_em_maiusculas_e_sem_mascara()
    {
        var digitado = $"{CnpjAlfa[..2]}.{CnpjAlfa[2..5]}.{CnpjAlfa[5..8]}/{CnpjAlfa[8..12]}-{CnpjAlfa[12..]}".ToLowerInvariant();

        var filial = await CreateAsync(Admin(), new { codigo = "SP01", nome = "São Paulo", cnpj = digitado });

        Assert.Equal(CnpjAlfa, filial.GetProperty("cnpj").GetString());
    }

    [Fact]
    public async Task CA1_Obrigatorios_tamanhos_CNPJ_e_UF_recusados_todos_de_uma_vez_no_campo()
    {
        var error = (await SendAsync(Admin(), HttpMethod.Post, "/api/v1/filiais",
                $$"""{"codigo":"   ","nome":"{{new string('D', 121)}}","codigo_terceiros":"{{new string('T', 101)}}","cnpj":"11.222.333/0001-80","inscricao_estadual":"{{new string('I', 51)}}","cidade":"{{new string('C', 101)}}","estado":"XX"}""",
                HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O campo Código da Filial no ERP é obrigatório.");
        AssertField(error, "codigo", "O campo Código da Filial no ERP é obrigatório.");
        AssertField(error, "nome", "O campo Descrição permite no máximo 120 caracteres.");
        AssertField(error, "codigo_terceiros", "O campo Código de Terceiros permite no máximo 100 caracteres.");
        AssertField(error, "cnpj", "O CNPJ informado é inválido.");
        AssertField(error, "inscricao_estadual", "O campo Inscrição Estadual permite no máximo 50 caracteres.");
        AssertField(error, "cidade", "O campo Cidade permite no máximo 100 caracteres.");
        AssertField(error, "estado", "O campo UF deve ser uma unidade federativa válida.");

        var semDescricao = (await SendAsync(Admin(), HttpMethod.Post, "/api/v1/filiais", $$"""{"codigo":"{{new string('X', 31)}}"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O campo Código da Filial no ERP permite no máximo 30 caracteres.");
        AssertField(semDescricao, "nome", "O campo Descrição é obrigatório.");
        Assert.Equal(0, await factory.WithDbAsync(db => db.Filiais.CountAsync(Ct)));
    }

    [Fact]
    public async Task Edicao_so_dos_campos_enviados_ignora_a_situacao_com_versao_historico_anterior_e_novo_e_evento()
    {
        var client = Admin();
        await AddFilialAsync(_seed.Bu1, "RJ01");
        var id = (await CreateAsync(client, new { codigo = "SP01", nome = "Antiga", cnpj = CnpjNumerico })).GetProperty("id").GetInt32();

        var filial = (await SendAsync(client, HttpMethod.Put, $"/api/v1/filiais/{id}",
            """{"nome":" Nova ","cnpj":"11.222.333/0001-81","cidade":"  ","status":"INATIVO","version":0}""", HttpStatusCode.OK))
            .AssertSuccess("Filial atualizada com sucesso.");
        Assert.Equal(("Nova", "ATIVO", 1), (filial.GetProperty("nome").GetString(), filial.GetProperty("status").GetString(), filial.GetProperty("version").GetInt32()));

        (await SendAsync(client, HttpMethod.Patch, $"/api/v1/filiais/{id}", """{"nome":"Outra","version":0}""", HttpStatusCode.Conflict))
            .AssertError("CONCURRENCY_CONFLICT",
                "Outra pessoa alterou este registro enquanto você editava. Recarregue para ver a versão atual e refaça suas alterações.");
        var semMudanca = (await SendAsync(client, HttpMethod.Patch, $"/api/v1/filiais/{id}", """{"nome":"Nova","version":0}""", HttpStatusCode.OK))
            .AssertSuccess("Filial atualizada com sucesso.");
        Assert.Equal(1, semMudanca.GetProperty("version").GetInt32()); // nada mudou = nada gravado

        var codigo = (await SendAsync(client, HttpMethod.Patch, $"/api/v1/filiais/{id}", """{"codigo":" rj01 "}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Já existe filial cadastrada com este código nesta empresa.");
        AssertField(codigo, "codigo", "Já existe filial cadastrada com este código nesta empresa.");
        (await SendAsync(client, HttpMethod.Patch, $"/api/v1/filiais/{id}", """{"codigo":null}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O campo Código da Filial no ERP é obrigatório.");
        (await SendAsync(client, HttpMethod.Patch, $"/api/v1/filiais/{id}", """{"codigo":"sp01"}""", HttpStatusCode.OK)) // a própria, só a caixa
            .AssertSuccess("Filial atualizada com sucesso.");
        (await SendAsync(client, HttpMethod.Patch, "/api/v1/filiais/0", """{"nome":"X"}""", HttpStatusCode.NotFound)).AssertError("NOT_FOUND", "Filial não encontrada.");

        var audit = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == "edicao_filial").OrderBy(a => a.Id).FirstAsync(Ct));
        Assert.Equal("""{"nome":"Antiga"}""", audit.OldValues); // só o que mudou: CNPJ igual, cidade já vazia, situação ignorada
        Assert.Equal("""{"nome":"Nova"}""", audit.NewValues);
        var history = (await SendAsync(client, HttpMethod.Get, $"/api/v1/filiais/{id}/alteracoes", null, HttpStatusCode.OK)).AssertSuccess("Success");
        var edicao = history.EnumerateArray().Last(e => e.GetProperty("action").GetString() == "edicao_filial");
        Assert.Equal(("nome", "Antiga", "Nova"), (edicao.GetProperty("changes")[0].GetProperty("field").GetString(),
            edicao.GetProperty("changes")[0].GetProperty("oldValue").GetString(), edicao.GetProperty("changes")[0].GetProperty("newValue").GetString()));

        var evento = await factory.WithDbAsync(db => db.DomainEvents.Where(e => e.EventType == "filial.alterada").OrderBy(e => e.Id).FirstAsync(Ct));
        Assert.Equal(["nome"], JsonNode.Parse(evento.PayloadJson)!["data"]!["camposAlterados"]!.AsArray().Select(c => c!.GetValue<string>()));
    }

    // ── CA 2 — Inativação ────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_Filial_sem_uso_em_ciclo_nao_encerrado_fica_Inativa_com_a_justificativa_no_historico()
    {
        var id = await AddFilialAsync(_seed.Bu1, "SP01");
        await AddCicloAsync("BI-2026-000001", CicloStatus.Encerrado, filialSaida: id); // encerrado e cancelado não impedem
        await AddCicloAsync("BI-2026-000002", CicloStatus.Cancelado, filialEntrada: id);

        var filial = (await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/filiais/{id}/inativar", """{"justificativa":" Filial fechada "}""",
            HttpStatusCode.OK)).AssertSuccess("Filial inativada com sucesso.");

        Assert.Equal(("INATIVO", 1), (filial.GetProperty("status").GetString(), filial.GetProperty("version").GetInt32()));
        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "inativacao_filial", Ct));
        Assert.Equal(("""{"status":"ATIVO"}""", """{"status":"INATIVO","justificativa":"Filial fechada"}"""), (audit.OldValues, audit.NewValues));
        var history = (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/filiais/{id}/alteracoes", null, HttpStatusCode.OK)).AssertSuccess("Success");
        var changes = history[0].GetProperty("changes").EnumerateArray().ToList();
        Assert.Equal([("status", "ATIVO", "INATIVO"), ("justificativa", null, "Filial fechada")],
            changes.Select(c => (c.GetProperty("field").GetString(), c.GetProperty("oldValue").ValueKind == JsonValueKind.Null ? null : c.GetProperty("oldValue").GetString(),
                c.GetProperty("newValue").GetString())).ToList());
        var evento = await factory.WithDbAsync(db => db.DomainEvents.SingleAsync(e => e.EventType == "filial.alterada", Ct));
        Assert.Equal(["status"], JsonNode.Parse(evento.PayloadJson)!["data"]!["camposAlterados"]!.AsArray().Select(c => c!.GetValue<string>()));

        // Inativa: a inativação não cabe mais.
        (await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/filiais/{id}/inativar", """{"justificativa":"x"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Transição de situação não permitida para a filial.");
    }

    [Fact]
    public async Task CA2_Filial_de_saida_da_NF_de_Envio_de_ciclo_Ativo_recusada_com_a_lista_dos_ciclos()
    {
        var id = await AddFilialAsync(_seed.Bu1, "SP01");
        var ciclo = await AddCicloAsync("BI-2026-000007", CicloStatus.Ativo, filialSaida: id);

        var error = (await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/filiais/{id}/inativar", """{"justificativa":"Fechada"}""", HttpStatusCode.Conflict))
            .AssertError("FILIAL_EM_USO", "A filial é usada em ciclos não encerrados e não pode ser inativada.");

        var detalhe = Assert.Single(error.GetProperty("details").EnumerateArray());
        Assert.Equal(["code", "ciclo_id", "ciclo_codigo", "status", "uso"], detalhe.Keys());
        Assert.Equal((ciclo, "BI-2026-000007", "ATIVO", "NF_ENVIO"), (detalhe.GetProperty("ciclo_id").GetInt32(), detalhe.GetProperty("ciclo_codigo").GetString(),
            detalhe.GetProperty("status").GetString(), detalhe.GetProperty("uso").GetString()));
        Assert.Equal(FilialStatus.Ativo, await factory.WithDbAsync(db => db.Filiais.Where(f => f.Id == id).Select(f => f.Status).SingleAsync(Ct)));
        Assert.Equal(0, await factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "inativacao_filial", Ct)));
    }

    [Fact]
    public async Task CA2_Filial_de_entrada_da_NF_de_devolucao_de_ciclo_Em_processo_de_devolucao_recusada()
    {
        var id = await AddFilialAsync(_seed.Bu1, "SP01");
        await AddCicloAsync("BI-2026-000008", CicloStatus.EmProcessoDevolucao, filialEntrada: id); // (dado preparado no teste)

        var error = (await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/filiais/{id}/inativar", """{"justificativa":"Fechada"}""", HttpStatusCode.Conflict))
            .AssertError("FILIAL_EM_USO", "A filial é usada em ciclos não encerrados e não pode ser inativada.");

        Assert.Equal("NF_DEVOLUCAO", Assert.Single(error.GetProperty("details").EnumerateArray()).GetProperty("uso").GetString());
    }

    // ── CA 3 — Reativação e exclusão ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA3_Filial_Inativa_reativada_com_justificativa_volta_a_Ativa()
    {
        var id = await AddFilialAsync(_seed.Bu1, "RJ01", status: FilialStatus.Inativo);

        var filial = (await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/filiais/{id}/reativar", """{"justificativa":"Reaberta","version":0}""",
            HttpStatusCode.OK)).AssertSuccess("Filial reativada com sucesso.");

        Assert.Equal("ATIVO", filial.GetProperty("status").GetString());
        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "reativacao_filial", Ct));
        Assert.Equal(("""{"status":"INATIVO"}""", """{"status":"ATIVO","justificativa":"Reaberta"}"""), (audit.OldValues, audit.NewValues));
    }

    [Fact]
    public async Task CA3_Reativacao_sem_justificativa_recusada()
    {
        var id = await AddFilialAsync(_seed.Bu1, "RJ01", status: FilialStatus.Inativo);

        foreach (var corpo in new[] { """{"justificativa":"   "}""", "{}" })
        {
            var error = (await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/filiais/{id}/reativar", corpo, HttpStatusCode.BadRequest))
                .AssertError("VALIDATION_ERROR", "Informe a justificativa.");
            AssertField(error, "justificativa", "Informe a justificativa.");
        }
        (await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/filiais/{id}/reativar", $$"""{"justificativa":"{{new string('j', 1001)}}"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O campo Justificativa permite no máximo 1000 caracteres.");
        Assert.Equal(FilialStatus.Inativo, await factory.WithDbAsync(db => db.Filiais.Where(f => f.Id == id).Select(f => f.Status).SingleAsync(Ct)));
    }

    [Fact]
    public async Task CA3_Reativacao_de_filial_Ativa_recusada_pela_rota()
    {
        var id = await AddFilialAsync(_seed.Bu1, "SP01");

        (await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/filiais/{id}/reativar", """{"justificativa":"x"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Transição de situação não permitida para a filial.");
    }

    [Fact]
    public async Task CA3_Rota_de_exclusao_nao_existe_mais()
    {
        var id = await AddFilialAsync(_seed.Bu1, "SP01");

        (await SendAsync(Admin(), HttpMethod.Delete, $"/api/v1/filiais/{id}", null, HttpStatusCode.NotFound)).AssertError("ROUTE_NOT_FOUND", "Rota não encontrada.");

        var filial = await factory.WithDbAsync(db => db.Filiais.SingleAsync(f => f.Id == id, Ct));
        Assert.Equal((FilialStatus.Ativo, (DateTime?)null), (filial.Status, filial.DeletedAt));
    }

    // ── CA 4 — Conversão ─────────────────────────────────────────────────────────────────────────────────────────────

    private HttpClient Global() => factory.ClientFor(_seed.Felipe, "felipe.teste");

    [Fact]
    public async Task CA4_Excluida_usada_como_filial_de_saida_aparece_no_relatorio_como_codigo_repetido_e_a_conversao_nao_roda()
    {
        await factory.GrantGlobalAdminAsync(_seed.Felipe);
        var ativa = await AddFilialAsync(_seed.Bu1, "SP01");
        var excluida = await AddFilialAsync(_seed.Bu1, "sp01", deletedAt: new DateTime(2026, 5, 1));
        await AddCicloAsync("BI-2026-000001", CicloStatus.Encerrado, filialSaida: excluida);

        var relatorio = (await SendAsync(Global(), HttpMethod.Get, "/api/v1/filiais/conversao", null, HttpStatusCode.OK))
            .AssertSuccess("Relatório da conversão das filiais carregado.");
        Assert.Equal(["conversao_executada", "conversao_executada_em", "a_converter", "permanecem_excluidas", "itens"], relatorio.Keys());
        var itens = relatorio.GetProperty("itens").EnumerateArray().ToList();
        Assert.Equal([ativa, excluida], itens.Select(i => i.GetProperty("id").GetInt32()));
        Assert.All(itens, i => Assert.Equal(["CODIGO_REPETIDO"], i.GetProperty("motivos").EnumerateArray().Select(m => m.GetString())));
        Assert.Equal([false, true], itens.Select(i => i.GetProperty("excluida").GetBoolean()));
        Assert.Equal("BU1", itens[0].GetProperty("empresa_codigo").GetString());

        var error = (await SendAsync(Global(), HttpMethod.Post, "/api/v1/filiais/conversao", null, HttpStatusCode.Conflict))
            .AssertError("CONVERSION_BLOCKED_BY_REPORT",
                "A conversão das filiais não foi executada: corrija as pendências listadas no relatório da conversão.");
        Assert.Equal(2, error.GetProperty("details").GetArrayLength());
        Assert.NotNull(await factory.WithDbAsync(db => db.Filiais.IgnoreQueryFilters().Where(f => f.Id == excluida).Select(f => f.DeletedAt).SingleAsync(Ct)));
        Assert.Equal(0, await factory.WithDbAsync(db => db.SystemConfigs.CountAsync(c => c.ConfigKey == "FILIAIS_CONVERSAO_FIL01", Ct)));
    }

    [Fact]
    public async Task CA4_Excluida_sem_uso_que_repete_o_codigo_continua_excluida_fora_do_relatorio_e_a_conversao_roda()
    {
        await factory.GrantGlobalAdminAsync(_seed.Felipe);
        await AddFilialAsync(_seed.Bu1, "SP01");
        var repetida = await AddFilialAsync(_seed.Bu1, "sp01", deletedAt: new DateTime(2026, 5, 1));
        var unica = await AddFilialAsync(_seed.Bu2, "MG01", deletedAt: new DateTime(2026, 5, 2)); // outra empresa, sem repetição: vira Inativa

        var relatorio = (await SendAsync(Global(), HttpMethod.Get, "/api/v1/filiais/conversao", null, HttpStatusCode.OK))
            .AssertSuccess("Relatório da conversão das filiais carregado.");
        Assert.Empty(relatorio.GetProperty("itens").EnumerateArray());
        Assert.Equal((false, 1, 1), (relatorio.GetProperty("conversao_executada").GetBoolean(), relatorio.GetProperty("a_converter").GetInt32(),
            relatorio.GetProperty("permanecem_excluidas").GetInt32()));

        var resultado = (await SendAsync(Global(), HttpMethod.Post, "/api/v1/filiais/conversao", null, HttpStatusCode.OK))
            .AssertSuccess("Conversão das filiais executada com sucesso.");
        Assert.Equal((1, 1), (resultado.GetProperty("filiais_convertidas").GetInt32(), resultado.GetProperty("permaneceram_excluidas").GetInt32()));

        var filiais = await factory.WithDbAsync(db => db.Filiais.IgnoreQueryFilters().ToDictionaryAsync(f => f.Id, Ct));
        Assert.NotNull(filiais[repetida].DeletedAt);
        Assert.Equal((FilialStatus.Inativo, (DateTime?)null, _seed.Bu2), (filiais[unica].Status, filiais[unica].DeletedAt, filiais[unica].BusinessUnitId));
        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "conversao_filial", Ct));
        Assert.Equal(((int?)unica, (int?)_seed.Bu2, (int?)_seed.Felipe), (audit.RecordId, audit.BusinessUnitId, audit.ActorUserId));
        Assert.Contains("\"justificativa\":\"Conversão FIL-01: filial excluída logicamente passa a Inativa.\"", audit.NewValues, StringComparison.Ordinal);
        Assert.Equal(1, await factory.WithDbAsync(db => db.SystemConfigs.CountAsync(c => c.ConfigKey == "FILIAIS_CONVERSAO_FIL01", Ct)));

        // A convertida aparece na empresa dela como Inativa, com o histórico.
        var bu2 = factory.ClientFor(_seed.Admin, "admin", _seed.Bu2);
        var lista = (await SendAsync(bu2, HttpMethod.Get, "/api/v1/filiais?status=INATIVO", null, HttpStatusCode.OK)).AssertSuccess("Filiais listadas com sucesso.");
        Assert.Equal(["MG01"], lista.GetProperty("data").EnumerateArray().Select(f => f.GetProperty("codigo").GetString()));
        var history = (await SendAsync(bu2, HttpMethod.Get, $"/api/v1/filiais/{unica}/alteracoes", null, HttpStatusCode.OK)).AssertSuccess("Success");
        Assert.Equal("conversao_filial", Assert.Single(history.EnumerateArray()).GetProperty("action").GetString());

        // De novo: já executada.
        (await SendAsync(Global(), HttpMethod.Post, "/api/v1/filiais/conversao", null, HttpStatusCode.Conflict))
            .AssertError("CONVERSION_ALREADY_EXECUTED", "A conversão das filiais já foi executada.");
    }

    [Fact]
    public async Task CA4_Relatorio_lista_codigo_e_descricao_que_nao_cabem_e_a_conversao_e_so_do_administrador_global()
    {
        await factory.GrantGlobalAdminAsync(_seed.Felipe);
        var longa = await AddFilialAsync(_seed.Bu1, new string('C', 31), new string('D', 121));

        var item = Assert.Single((await SendAsync(Global(), HttpMethod.Get, "/api/v1/filiais/conversao", null, HttpStatusCode.OK))
            .AssertSuccess("Relatório da conversão das filiais carregado.").GetProperty("itens").EnumerateArray());
        Assert.Equal((longa, 31, 121), (item.GetProperty("id").GetInt32(), item.GetProperty("tamanho_codigo").GetInt32(), item.GetProperty("tamanho_descricao").GetInt32()));
        Assert.Equal(["CODIGO_TAMANHO", "DESCRICAO_TAMANHO"], item.GetProperty("motivos").EnumerateArray().Select(m => m.GetString()));

        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Post })
        {
            var negado = await SendAsync(Admin(), method, "/api/v1/filiais/conversao", null, HttpStatusCode.Forbidden);
            Assert.Equal("GLOBAL_ADMIN_REQUIRED", negado.GetProperty("error").GetProperty("code").GetString());
        }
        Assert.Equal(0, await factory.WithDbAsync(db => db.SystemConfigs.CountAsync(c => c.ConfigKey == "FILIAIS_CONVERSAO_FIL01", Ct)));
    }

    // ── CA 5 — Permissão ─────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA5_Sem_a_acao_excluir_a_inativacao_e_negada_e_registrada()
    {
        await factory.GrantAsync("Administrador", create: true, read: true, update: true, delete: false, "filiais");
        var id = await AddFilialAsync(_seed.Bu1, "SP01");

        var response = await Admin().PostAsync($"/api/v1/filiais/{id}/inativar", Http.Body("""{"justificativa":"x"}"""), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var detail = (await response.JsonAsync()).AssertError("BAD_REQUEST", "Você não possui permissão para executar esta ação neste módulo.")
            .GetProperty("details")[0];
        Assert.Equal(("filiais", "delete"), (detail.GetProperty("moduleName").GetString(), detail.GetProperty("action").GetString()));
        var negado = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "acesso_negado_operacional", Ct));
        Assert.Equal((int?)_seed.Admin, negado.ActorUserId);
        Assert.Equal(FilialStatus.Ativo, await factory.WithDbAsync(db => db.Filiais.Where(f => f.Id == id).Select(f => f.Status).SingleAsync(Ct)));

        // Com alterar, a reativação passa (alterar = edição e reativação).
        var inativa = await AddFilialAsync(_seed.Bu1, "RJ01", status: FilialStatus.Inativo);
        (await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/filiais/{inativa}/reativar", """{"justificativa":"ok"}""", HttpStatusCode.OK))
            .AssertSuccess("Filial reativada com sucesso.");
    }

    // ── Lista, lookup e isolamento ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Lookup_so_com_as_Ativas_no_formato_Codigo_Descricao_e_isolamento()
    {
        var client = Admin();
        var sp = (await CreateAsync(client, new { codigo = "SP01", nome = "Paulista", cidade = "São Paulo", estado = "SP", codigo_terceiros = "EXT" }))
            .GetProperty("id").GetInt32();
        await CreateAsync(client, new { codigo = "AA01", nome = "Sem cidade" });
        await AddFilialAsync(_seed.Bu1, "ZZ01", "Inativa", FilialStatus.Inativo);

        var items = (await SendAsync(client, HttpMethod.Get, "/api/v1/lookups/filiais", null, HttpStatusCode.OK)).AssertSuccess("Lookup filiais.");
        Assert.Equal(["AA01 - Sem cidade", "SP01 - Paulista"], items.EnumerateArray().Select(i => i.GetProperty("label").GetString()));
        Assert.Equal(["codigo", "nome", "codigo_terceiros", "cidade", "estado"], items[1].GetProperty("meta").Keys());

        var situacaoInvalida = (await SendAsync(client, HttpMethod.Get, "/api/v1/filiais?status=EXCLUIDA", null, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Status inválido.");
        AssertField(situacaoInvalida, "status", "Status inválido.");

        var bu2 = factory.ClientFor(_seed.Admin, "admin", _seed.Bu2);
        (await SendAsync(bu2, HttpMethod.Get, $"/api/v1/filiais/{sp}", null, HttpStatusCode.NotFound)).AssertError("NOT_FOUND", "Filial não encontrada.");
        (await SendAsync(bu2, HttpMethod.Post, $"/api/v1/filiais/{sp}/inativar", """{"justificativa":"x"}""", HttpStatusCode.NotFound))
            .AssertError("NOT_FOUND", "Filial não encontrada.");
        var semPermissao = await factory.ClientFor(_seed.Ana, "ana", _seed.Bu1).GetAsync("/api/v1/lookups/filiais", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, semPermissao.StatusCode);
    }
}
