using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Inclusão e alteração de ciclos comparadas ao createCiclo/updateCiclo do Node: código pela SEQUENCE (sem reiniciar por ano),
/// ordem e campos das validações, um ciclo ATIVO por ativo, vínculos, troca técnica, dados fiscais (XML da NF), versão, trilha e
/// eventos.
/// </summary>
public sealed class CiclosEscritaApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;

    public async ValueTask InitializeAsync() => _s = await CicloTestData.SeedAsync(factory);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int AnoAtual => DateTime.UtcNow.AddHours(-3).Year;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private async Task<JsonElement> CreateAsync(object body)
    {
        var response = await Admin().PostJsonAsync("/api/v1/base-instalada", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.JsonAsync()).AssertSuccess("Ciclo criado com sucesso.");
    }

    /// <summary>A inclusão mínima: Ativo e, desde o bloco B11 (ABI-10), o Projeto — exigido em Pendente.</summary>
    private Dictionary<string, object?> Base(params (string Key, object? Value)[] extra)
    {
        var body = new Dictionary<string, object?> { ["ativo_id"] = _s.Ativo1, ["monitoramento"] = "SIM", ["projeto_id"] = _s.Base.ProjetoAtivo };
        foreach (var (key, value) in extra) body[key] = value;
        return body;
    }

    /// <summary>Inclusão direta em Ativo: loja, Projeto, Contrato e (ABI-10) a Data de Implantação informada.</summary>
    private Dictionary<string, object?> Completo(params (string Key, object? Value)[] extra) =>
        Base([("status", "ATIVO"), ("cliente_id", _s.Cliente), ("contrato_id", _s.Base.Contrato), ("data_ativacao", "2026-06-12"), .. extra]);

    private async Task AssertCamposAsync(object body, params (string Field, string Message)[] campos)
    {
        var response = await Admin().PostJsonAsync("/api/v1/base-instalada", body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var details = (await response.JsonAsync()).AssertError("VALIDATION_ERROR", campos[0].Message).GetProperty("details");
        Assert.Equal(campos, details.EnumerateArray().Select(d => (d.GetProperty("field").GetString()!, d.GetProperty("message").GetString()!)));
    }

    private async Task AssertErroAsync(object body, HttpStatusCode status, string code, string message, string? field)
    {
        var response = await Admin().PostJsonAsync("/api/v1/base-instalada", body);
        Assert.Equal(status, response.StatusCode);
        var details = (await response.JsonAsync()).AssertError(code, message).GetProperty("details");
        if (field is null) Assert.Empty(details.EnumerateArray());
        else
        {
            var detail = Assert.Single(details.EnumerateArray());
            Assert.Equal(["field", "message"], detail.Keys());
            Assert.Equal((field, message), (detail.GetProperty("field").GetString(), detail.GetProperty("message").GetString()));
        }
    }

    // ── Inclusão ─────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Inclusao_minima_gera_o_codigo_pela_sequence_grava_trilha_e_evento()
    {
        var data = await CreateAsync(Base());

        Assert.Equal(["id", "ciclo_codigo"], data.Keys());
        var id = data.GetProperty("id").GetInt32();
        Assert.Equal($"BI-{AnoAtual}-000001", data.GetProperty("ciclo_codigo").GetString());
        var ciclo = await CicloTestData.CicloAsync(factory, id);
        Assert.Equal(("PENDENTE", "ATIVO", true, (string?)null), (ciclo.Status, ciclo.Situacao, ciclo.Monitoramento, ciclo.MotivoMonitoramento));
        Assert.Equal(DateTime.UtcNow.AddHours(-3).Date, ciclo.DataInicio); // hoje no horário de São Paulo

        var audit = Assert.Single(await CicloTestData.AuditAsync(factory));
        Assert.Equal(("criacao_ciclo", (int?)id, "SUCCESS"), (audit.Action, audit.RecordId, audit.Result));
        var novos = JsonNode.Parse(audit.NewValues!)!.AsObject();
        // Sem cliente/contrato no corpo: chaves omitidas (undefined no Node). O código sai mascarado (10 dígitos), como lá.
        Assert.Equal(["business_unit_id", "ciclo_codigo", "ativo_id", "projeto_id", "status", "situacao", "monitoramento", "data_inicio"], novos.Select(p => p.Key));
        Assert.Equal((_s.Ativo1, "PENDENTE", "SIM"), (novos["ativo_id"]!.GetValue<int>(), novos["status"]!.GetValue<string>(), novos["monitoramento"]!.GetValue<string>()));

        var evento = Assert.Single(await CicloTestData.EventsAsync(factory));
        Assert.Equal(("ciclo.criado", (int?)id), (evento.Type, evento.CicloId));
        Assert.Equal(id, evento.Data["cicloId"]!.GetValue<int>());
        // ABI-14: a operação "inclusão" e o estado operacional do ciclo, que começa na versão 1.
        Assert.Equal("INCLUSAO", evento.Data["operacao"]!.GetValue<string>());
        Assert.Equal((id, 1), (evento.Data["estadoOperacional"]!["identificacao"]!["id"]!.GetValue<int>(),
            evento.Data["estadoOperacional"]!["controle"]!["versao"]!.GetValue<int>()));
        Assert.Equal(1, ciclo.Version);
    }

    [Fact]
    public async Task Codigo_nao_reinicia_por_ano_e_segue_o_maior_numero()
    {
        await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2024-000041", _s.Ativo2, c => { c.Situacao = "ENCERRADO"; c.Status = "ENCERRADO"; });
        await CicloTestData.AddCicloAsync(factory, _s.Base.Bu2, "INT-TMP-123456789", _s.Ativo3, c => { c.Situacao = "ENCERRADO"; c.Status = "ENCERRADO"; });

        var primeiro = await CreateAsync(Base());
        var segundo = await CreateAsync(Base(("ativo_id", _s.Ativo2)));

        Assert.Equal($"BI-{AnoAtual}-000042", primeiro.GetProperty("ciclo_codigo").GetString());
        Assert.Equal($"BI-{AnoAtual}-000043", segundo.GetProperty("ciclo_codigo").GetString());
    }

    [Fact]
    public async Task Inclusao_completa_grava_os_campos_e_registra_a_troca_tecnica_numa_so_operacao()
    {
        // Bloco B12 (ABI-17): o substituído é um ciclo Ativo (antes bastava a situação), e a inclusão com troca técnica o passa a Em processo de devolução.
        var substituido = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000010", _s.Ativo2, c =>
        {
            c.Status = "ATIVO";
            c.ClienteId = _s.Cliente;
            c.ProjetoId = _s.Base.ProjetoAtivo;
            c.ContratoId = _s.Base.Contrato;
        });
        var chave = new string('3', 44);

        var data = await CreateAsync(Completo(("localidade_id", _s.Localidade), ("filial_saida_id", _s.Filial), ("monitoramento", "NAO"),
            ("motivo_monitoramento", "REDE"), ("status_operacional", "ALOCADO"), ("id_pricing", "  PRC-9 "), ("nf_saida", " 123 "), ("nf_saida_serie", "1"),
            ("data_nf_saida", "2026-06-10"), ("chave_acesso_nf_saida", chave), ("troca_tecnica", true), ("ciclo_substituto_id", substituido),
            ("valor_amortizacao", 250.5), ("parcela_total", 12), ("parcela_atual", "2"), ("saldo_residual", "1000.00"), ("data_inicio", "2026-06-01"),
            ("observacao", "  "), ("localizacao", " Sala 2 ")));

        var id = data.GetProperty("id").GetInt32();
        var c = await CicloTestData.CicloAsync(factory, id);
        // AJ-BI-01: a Localidade saiu do ciclo — o localidade_id enviado é ignorado.
        Assert.Equal(("ATIVO", _s.Cliente, _s.Base.ProjetoAtivo, _s.Base.Contrato, (int?)null, _s.Filial), (c.Status, c.ClienteId!.Value,
            c.ProjetoId!.Value, c.ContratoId!.Value, c.LocalidadeId, c.FilialSaidaId!.Value));
        Assert.Equal(("PRC-9", "123", "REDE", "ALOCADO", (string?)null, "Sala 2"), (c.IdPricing, c.NfSaida, c.MotivoMonitoramento, c.StatusOperacional,
            c.Observacao, c.Localizacao));
        Assert.Equal((250.5m, 12, 2, 1000m, true, substituido), (c.ValorAmortizacao!.Value, c.ParcelaTotal!.Value, c.ParcelaAtual!.Value,
            c.SaldoResidual!.Value, c.TrocaTecnica, c.CicloSubstitutoId!.Value));
        Assert.Equal((new DateTime(2026, 6, 10), new DateTime(2026, 6, 1)), (c.DataNfSaida!.Value, c.DataInicio));
        Assert.Equal(new DateTime(2026, 6, 12), c.DataAtivacao); // ABI-10: a Data de Implantação informada

        // ABI-17: o substituído passou a Em processo de devolução (motivo "Troca técnica", Data da Solicitação de Devolução = a data da troca, que sem
        // data_troca é a Data de Início), com o histórico de status e a versão nova.
        var c1 = await CicloTestData.CicloAsync(factory, substituido);
        Assert.Equal(("EM_PROCESSO_DEVOLUCAO", "Troca técnica", new DateTime(2026, 6, 1), 2), (c1.Status, c1.MotivoDevolucao,
            c1.DataSolicitacaoDevolucao!.Value, c1.Version));
        var historico = await factory.WithDbAsync(db => db.CicloStatusHistories.SingleAsync(Ct));
        Assert.Equal((substituido, "ATIVO", "EM_PROCESSO_DEVOLUCAO"), (historico.CicloId, historico.StatusAnterior, historico.StatusNovo));

        var trilha = await CicloTestData.AuditAsync(factory);
        var novos = JsonNode.Parse(trilha.Single(a => a.Action == "criacao_ciclo").NewValues!)!.AsObject();
        Assert.Equal(["business_unit_id", "ciclo_codigo", "ativo_id", "cliente_id", "projeto_id", "contrato_id", "status", "situacao", "monitoramento",
            "data_inicio"], novos.Select(p => p.Key));
        Assert.Equal(("NAO", "2026-06-01"), (novos["monitoramento"]!.GetValue<string>(), novos["data_inicio"]!.GetValue<string>()));
        var passagem = JsonNode.Parse(trilha.Single(a => a.Action == "transicao_status_ciclo" && a.RecordId == substituido).NewValues!)!;
        Assert.Equal(("troca_tecnica", id), (passagem["operacao"]!.GetValue<string>(), passagem["ciclo_substituto_id"]!.GetValue<int>()));

        // ABI-17: um só evento (ciclo.troca_tecnica_registrada, sem ciclo.criado nem ciclo.status_alterado do substituído), com o estado dos dois ciclos.
        var evento = Assert.Single(await CicloTestData.EventsAsync(factory));
        Assert.Equal(("ciclo.troca_tecnica_registrada", id), (evento.Type, evento.CicloId));
        var relacionamentos = evento.Data["estadosOperacionais"]!["novo"]!["relacionamentos"]!;
        Assert.Equal((true, substituido), (relacionamentos["trocaTecnica"]!.GetValue<bool>(), relacionamentos["cicloSubstituidoId"]!.GetValue<int>()));
        Assert.Equal(_s.Ativo1, evento.Data["ativoId"]!.GetValue<int>());
        // O substituído aponta, no estado dele, para o ciclo novo (o substituto).
        var doSubstituido = evento.Data["estadosOperacionais"]!["substituido"]!;
        Assert.Equal(("EM_PROCESSO_DEVOLUCAO", id), (doSubstituido["status"]!["status"]!.GetValue<string>(),
            doSubstituido["relacionamentos"]!["cicloSubstitutoId"]!.GetValue<int>()));
    }

    [Fact]
    public async Task Inclusao_valida_na_ordem_do_Node()
    {
        var bad = HttpStatusCode.BadRequest;
        await AssertErroAsync(new { }, bad, "VALIDATION_ERROR", "Ativo é obrigatório.", "ativo_id");
        // Bloco B11 (ABI-10): os campos obrigatórios do status, todos de uma vez (Pendente e Em implantação: Projeto; Ativo: loja, Contrato e Data de
        // Implantação — sem assumir a data de hoje).
        await AssertCamposAsync(Base(("status", "ATIVO")), ("cliente_id", "Cliente (loja) é obrigatório para Ativo."),
            ("contrato_id", "Contrato é obrigatório para Ativo."), ("data_ativacao", "Data de Implantação é obrigatória para Ativo."));
        await AssertCamposAsync(Base(("status", "EM_IMPLANTACAO"), ("projeto_id", null)), ("projeto_id", "Projeto é obrigatório para Em implantação."));
        await AssertCamposAsync(Base(("projeto_id", null)), ("projeto_id", "Projeto é obrigatório para Pendente."));
        // Bloco B11 (ABI-07): a inclusão só em Pendente, Em implantação ou Ativo.
        await AssertErroAsync(Base(("status", "DEVOLVIDO")), bad, "VALIDATION_ERROR", "O ciclo é incluído em Pendente, Em implantação ou Ativo.", "status");
        await AssertErroAsync(Base(("status", "INATIVO")), bad, "VALIDATION_ERROR", "O ciclo é incluído em Pendente, Em implantação ou Ativo.", "status");
        await AssertErroAsync(Base(("monitoramento", null)), bad, "VALIDATION_ERROR", "Informe o motivo quando o monitoramento for “Não”.", null);
        await AssertErroAsync(Base(("motivo_monitoramento", "UBS")), bad, "VALIDATION_ERROR",
            "Motivo de monitoramento inválido. Use: USB, REDE, NAO_COMUNICAVEL, OUTRO.", null);
        await AssertErroAsync(Base(("status_operacional", "PARADO")), bad, "VALIDATION_ERROR", "Status operacional inválido. Use: BACKUP, EM_MANUTENCAO, ALOCADO.", null);
        await AssertErroAsync(Base(("ativo_id", 999999)), bad, "VALIDATION_ERROR", "Ativo não encontrado ou não pertence à Business Unit ativa.", "ativo_id");
        await AssertErroAsync(Base(("ativo_id", "abc")), bad, "VALIDATION_ERROR", "Ativo não encontrado ou não pertence à Business Unit ativa.", "ativo_id");
        await AssertErroAsync(Base(("ativo_id", _s.AtivoInativo)), bad, "VALIDATION_ERROR", "O ativo informado não está ativo.", "ativo_id");
        await AssertErroAsync(Completo(("cliente_id", _s.ClienteInativo)), bad, "VALIDATION_ERROR", "O cliente informado não está ativo.", "cliente_id");
        await AssertErroAsync(Completo(("projeto_id", _s.Base.ProjetoInativo)), bad, "VALIDATION_ERROR", "O Projeto PRJ-2 está Inativo e não aceita ciclo novo.", "projeto_id");
        await AssertErroAsync(Completo(("projeto_id", _s.Base.ProjetoOutraBu)), bad, "VALIDATION_ERROR",
            "Projeto não encontrado ou não pertence à Business Unit ativa.", "projeto_id");
        await AssertErroAsync(Completo(("contrato_id", _s.ContratoOutroProjeto)), bad, "VALIDATION_ERROR",
            "O contrato informado não pertence ao projeto selecionado.", "contrato_id");
        // AJ-BI-01: a loja sem Vínculo de Cliente vigente na data informada (Data de Início) é recusada no campo Cliente.
        var semVinculo = await LojaSemVinculoAsync();
        await AssertErroAsync(Completo(("cliente_id", semVinculo), ("data_inicio", "2026-06-01")), bad, "VALIDATION_ERROR",
            "A loja não tem Vínculo de Cliente vigente com o Projeto PRJ-1 e o Contrato CT-001 em 01/06/2026.", "cliente_id");
        await AssertErroAsync(Base(("cliente_id", semVinculo), ("projeto_id", _s.Base.ProjetoAtivo), ("data_inicio", "2026-06-01")), bad, "VALIDATION_ERROR",
            "A loja não tem Vínculo de Cliente vigente com o Projeto PRJ-1 em 01/06/2026.", "cliente_id");
        // AJ-BI-01: na inclusão em Ativo, a loja sem Código de Terceiros é recusada.
        var semCodigo = await LojaSemCodigoComVinculoAsync();
        await AssertErroAsync(Completo(("cliente_id", semCodigo)), bad, "VALIDATION_ERROR", "A loja Loja Sem Código não tem Código de Terceiros.", "cliente_id");
        await AssertErroAsync(Base(("troca_tecnica", "SIM"), ("ciclo_substituto_id", 999999)), bad, "VALIDATION_ERROR",
            "Ciclo substituto não encontrado ou não pertence à Business Unit ativa.", "ciclo_substituto_id");
        await AssertErroAsync(Base(("filial_saida_id", _s.FilialInativa)), bad, "VALIDATION_ERROR", "Filial de saída não está ativa.", "filial_saida_id");
        await AssertErroAsync(Base(("filial_saida_id", 999999)), bad, "VALIDATION_ERROR", "Filial não encontrada ou não pertence à empresa ativa.",
            "filial_saida_id"); // AJ-BI-03
        await AssertErroAsync(Base(("chave_acesso_nf_saida", "3526 0611 2223")), bad, "VALIDATION_ERROR", "Chave de acesso NFe deve ter 44 dígitos.", null);

        Assert.Empty(await factory.WithDbAsync(db => db.BaseInstaladaCiclos.ToListAsync(Ct)));
        var semTroca = await CreateAsync(Base(("troca_tecnica", "NAO"), ("ciclo_substituto_id", 999999))); // sem troca, o substituto é ignorado
        Assert.Null((await CicloTestData.CicloAsync(factory, semTroca.GetProperty("id").GetInt32())).CicloSubstitutoId);
    }

    [Fact]
    public async Task Inclusao_recusa_segundo_ciclo_ativo_do_ativo_mesmo_em_outra_BU()
    {
        var existente = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu2, "BI-2026-000020", _s.Ativo1);

        // Bloco B11 (ABI-07): o ciclo vigente pelo status, com a série do Ativo e o código do ciclo vigente.
        await AssertErroAsync(Base(), HttpStatusCode.Conflict, "CONFLICT", "O Ativo SN-1 já tem o ciclo vigente BI-2026-000020.", "ativo_id");

        var audit = Assert.Single(await CicloTestData.AuditAsync(factory));
        Assert.Equal(("tentativa_ciclo_duplicado", (int?)existente, "ERROR"), (audit.Action, audit.RecordId, audit.Result));
        Assert.Equal($$"""{"ativo_id":{{_s.Ativo1}},"business_unit_id":{{_s.Base.Bu1}}}""", audit.NewValues);
        Assert.Empty(await CicloTestData.EventsAsync(factory));
    }

    [Fact]
    public async Task Inclusao_com_projeto_fora_do_escopo_responde_403()
    {
        await factory.GrantAsync("Operador", true, true, true, false, "base_instalada");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1);
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);

        var response = await ana.PostJsonAsync("/api/v1/base-instalada", Completo());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        (await response.JsonAsync()).AssertError("projeto-fora-do-contexto", "O registro é de um Projeto fora do contexto da sessão."); // AJ-BI-02 (CTX-03)
    }

    /// <summary>Uma loja Ativa, com Código de Terceiros, sem Vínculo de Cliente (AJ-BI-01).</summary>
    private Task<int> LojaSemVinculoAsync() => factory.WithDbAsync(async db =>
    {
        var loja = Domain.Clientes.Cliente.Create(_s.Base.Bu1, "Cliente Gama", "Loja Gama", "44555666000154", "Rua G", "000300/01", null);
        db.Clientes.Add(loja);
        await db.SaveChangesAsync(Ct);
        return loja.Id;
    });

    /// <summary>Uma loja Ativa sem Código de Terceiros, com Vínculo de Cliente vigente com o Projeto Ativo (AJ-BI-01).</summary>
    private Task<int> LojaSemCodigoComVinculoAsync() => factory.WithDbAsync(async db =>
    {
        var loja = Domain.Clientes.Cliente.Create(_s.Base.Bu1, "Cliente Delta", "Loja Sem Código", "55666777000145", "Rua D", null, null);
        db.Clientes.Add(loja);
        await db.SaveChangesAsync(Ct);
        db.VinculosClientes.Add(Domain.Clientes.VinculoCliente.Create(_s.Base.Bu1, loja.Id, _s.Base.ProjetoAtivo, null, new DateTime(2020, 1, 1), null));
        await db.SaveChangesAsync(Ct);
        return loja.Id;
    });

    // ── Alteração ────────────────────────────────────────────────────────────────────────────────────────────────────

    private Task<int> PendenteAsync(Action<Domain.Ciclos.BaseInstaladaCiclo>? configure = null) =>
        CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000100", _s.Ativo1, c =>
        {
            c.ClienteId = _s.Cliente; c.ProjetoId = _s.Base.ProjetoAtivo; c.ContratoId = _s.Base.Contrato; c.LocalidadeId = _s.Localidade;
            configure?.Invoke(c);
        });

    private async Task<JsonElement> PatchAsync(int id, string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        var response = await Admin().PatchAsync($"/api/v1/base-instalada/{id}", Http.Body(json), Ct);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    [Fact]
    public async Task Alteracao_grava_trilha_e_eventos_fiscais_e_genericos()
    {
        var id = await PendenteAsync();

        var json = await PatchAsync(id, $$"""
            {"nf_saida":"NF-1","data_nf_saida":"2026-06-10","monitoramento":"SIM","valor_amortizacao":99.5,"observacao":"x",
             "localidade_id":{{_s.Localidade}},"status":"PENDENTE","version":1}
            """); // AJ-BI-01: o localidade_id enviado é ignorado

        Assert.Equal(JsonValueKind.Null, json.AssertSuccess("Ciclo atualizado com sucesso.").ValueKind);
        var c = await CicloTestData.CicloAsync(factory, id);
        // ABI-14: a versão do ciclo começa em 1 e soma 1 na alteração.
        Assert.Equal(("NF-1", new DateTime(2026, 6, 10), 99.5m, "x", 2), (c.NfSaida, c.DataNfSaida!.Value, c.ValorAmortizacao!.Value, c.Observacao, c.Version));

        var audit = (await CicloTestData.AuditAsync(factory)).Single();
        Assert.Equal("edicao_ciclo", audit.Action);
        Assert.Equal($$"""{"status":"PENDENTE","status_operacional":null,"situacao":"ATIVO","monitoramento":"SIM","cliente_id":{{_s.Cliente}},"projeto_id":{{_s.Base.ProjetoAtivo}},"contrato_id":{{_s.Base.Contrato}}}""",
            audit.OldValues);
        Assert.Equal("""{"monitoramento":true,"nf_saida":"NF-1","data_nf_saida":"2026-06-10","observacao":"x","valor_amortizacao":99.5}""",
            audit.NewValues);

        // ABI-14: uma alteração = um evento (dados fiscais junto com outros campos = ciclo.alterado), com a versão depois da alteração.
        var eventos = await CicloTestData.EventsAsync(factory);
        Assert.Equal(["ciclo.alterado"], eventos.Select(e => e.Type)); // loja igual: sem a troca da loja
        var generico = eventos[0].Data;
        // tinyint 1 × true não é mudança (booleanFields do Node, 29/11); DECIMAL comparado pelo valor.
        Assert.Equal("""["nf_saida","data_nf_saida","observacao","valor_amortizacao"]""", generico["alteracoes"]!.ToJsonString());
        Assert.Equal("""[{"field":"nf_saida","oldValue":null,"newValue":"NF-1"},{"field":"data_nf_saida","oldValue":null,"newValue":"2026-06-10"},{"field":"observacao","oldValue":null,"newValue":"x"},{"field":"valor_amortizacao","oldValue":null,"newValue":99.5}]""",
            generico["changes"]!.ToJsonString());
        Assert.Equal(("ALTERACAO", 2), (generico["operacao"]!.GetValue<string>(), generico["estadoOperacional"]!["controle"]!["versao"]!.GetValue<int>()));
        Assert.Equal("NF-1", generico["estadoOperacional"]!["datasDocumentos"]!["nfEnvio"]!["numero"]!.GetValue<string>());

        // Só dados fiscais: ciclo.dados_fiscais_alterados com os novos dados.
        (await PatchAsync(id, """{"nf_saida_serie":"3","version":2}""")).AssertSuccess("Ciclo atualizado com sucesso.");
        var fiscal = (await CicloTestData.EventsAsync(factory))[1];
        Assert.Equal("ciclo.dados_fiscais_alterados", fiscal.Type);
        Assert.Equal("""["nf_saida_serie"]""", fiscal.Data["camposAlterados"]!.ToJsonString());
        Assert.Equal("""{"nf_saida_serie":"3"}""", fiscal.Data["novosDados"]!.ToJsonString());
        Assert.Equal(3, fiscal.Data["estadoOperacional"]!["controle"]!["versao"]!.GetValue<int>());

        // ABI-14: a versão antiga é recusada com quem alterou e quando, e nada é gravado.
        var conflito = await PatchAsync(id, """{"observacao":"y","version":1}""", HttpStatusCode.Conflict);
        var mensagem = conflito.GetProperty("error").GetProperty("message").GetString()!;
        Assert.Equal("CONCURRENCY_CONFLICT", conflito.GetProperty("error").GetProperty("code").GetString());
        Assert.Matches(@"^O ciclo foi alterado por Usuário admin em \d{2}/\d{2}/\d{4} \d{2}:\d{2}\. Recarregue antes de salvar\.$", mensagem);
        Assert.Equal(("x", 3), ((await CicloTestData.CicloAsync(factory, id)).Observacao, (await CicloTestData.CicloAsync(factory, id)).Version));
    }

    [Fact]
    public async Task Monitoramento_reenviado_sem_mudanca_nao_gera_ciclo_alterado()
    {
        var id = await PendenteAsync();

        // 1 no banco e "SIM"/true no envio: grava (trilha), mas nenhum evento.
        (await PatchAsync(id, """{"monitoramento":true}""")).AssertSuccess("Ciclo atualizado com sucesso.");
        (await PatchAsync(id, """{"monitoramento":"SIM"}""")).AssertSuccess("Ciclo atualizado com sucesso.");
        Assert.Empty(await CicloTestData.EventsAsync(factory));
        Assert.Equal(2, (await CicloTestData.AuditAsync(factory)).Count);

        // 1 → false é mudança.
        (await PatchAsync(id, """{"monitoramento":false,"motivo_monitoramento":"REDE"}""")).AssertSuccess("Ciclo atualizado com sucesso.");
        var evento = Assert.Single(await CicloTestData.EventsAsync(factory));
        Assert.Equal("ciclo.alterado", evento.Type);
        Assert.Equal("""[{"field":"monitoramento","oldValue":1,"newValue":false},{"field":"motivo_monitoramento","oldValue":null,"newValue":"REDE"}]""",
            evento.Data["changes"]!.ToJsonString());
    }

    [Fact]
    public async Task Alteracao_recusa_status_encerrado_escopo_e_vinculos_depois_de_ativo()
    {
        var ativo = await PendenteAsync(c => c.Status = "ATIVO");
        (await PatchAsync(ativo, """{"status":"DEVOLVIDO"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Alteração de status deve ser feita pela ação de transição do ciclo (POST /transicionar-status).");
        // Bloco B12 (ABI-09): a partir de Ativo, a loja muda pela Troca de Endereço e o Projeto/Contrato por Mudar Contrato ou Projeto.
        (await PatchAsync(ativo, $$"""{"cliente_id":{{_s.ClienteB}}}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Para mudar a loja, use a Troca de Endereço.");
        // Reenviar os mesmos vínculos não conta como mudança.
        (await PatchAsync(ativo, $$"""{"cliente_id":{{_s.Cliente}},"projeto_id":"{{_s.Base.ProjetoAtivo}}","localizacao":"A"}""")).AssertSuccess("Ciclo atualizado com sucesso.");

        var encerrado = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000200", _s.Ativo2, c => c.Situacao = "ENCERRADO");
        (await PatchAsync(encerrado, """{"observacao":"x"}""", HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "Ciclo encerrado não pode ser alterado.");
        (await PatchAsync(999999, """{"observacao":"x"}""", HttpStatusCode.NotFound)).AssertError("NOT_FOUND", "Ciclo não encontrado.");

        await factory.GrantAsync("Operador", false, true, true, false, "base_instalada");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1);
        var proibido = await factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1).PatchAsync($"/api/v1/base-instalada/{ativo}", Http.Body("""{"observacao":"x"}"""), Ct);
        (await proibido.JsonAsync()).AssertError("projeto-fora-do-contexto", "O registro é de um Projeto fora do contexto da sessão."); // AJ-BI-02 (CTX-03)
    }

    [Fact]
    public async Task Alteracao_de_vinculos_em_pendente_confere_o_Vinculo_de_Cliente_vigente_e_a_troca_da_loja_gera_o_evento()
    {
        // AJ-BI-01: a troca da loja, do Projeto ou do Contrato confere o Vínculo de Cliente vigente da loja na data do dia (recusa no campo Cliente).
        var id = await PendenteAsync();
        var semVinculo = await LojaSemVinculoAsync();
        var hoje = DateTime.UtcNow.AddHours(-3).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        var erro = (await PatchAsync(id, $$"""{"cliente_id":{{semVinculo}}}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", $"A loja não tem Vínculo de Cliente vigente com o Projeto PRJ-1 e o Contrato CT-001 em {hoje}.");
        Assert.Equal("cliente_id", erro.GetProperty("details")[0].GetProperty("field").GetString());
        (await PatchAsync(id, $$"""{"cliente_id":{{semVinculo}},"contrato_id":null}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", $"A loja não tem Vínculo de Cliente vigente com o Projeto PRJ-1 em {hoje}.");
        Assert.Empty(await CicloTestData.AuditAsync(factory)); // nada gravado

        // O localidade_id enviado é ignorado (nem conferido, nem gravado); a alteração de outro campo não confere o vínculo.
        (await PatchAsync(id, $$"""{"localidade_id":{{_s.LocalidadeOutroCliente}},"localizacao":"Sala 9"}""")).AssertSuccess("Ciclo atualizado com sucesso.");
        Assert.Equal((_s.Localidade, "Sala 9"), ((await CicloTestData.CicloAsync(factory, id)).LocalidadeId, (await CicloTestData.CicloAsync(factory, id)).Localizacao));

        // Troca para a loja com vínculo vigente (o vínculo sem Contrato vale para o Contrato do ciclo): aceita. ABI-14: a troca da loja sai em
        // ciclo.alterado, com o estado operacional (ciclo.localidade_alterada saiu do catálogo).
        (await PatchAsync(id, $$"""{"cliente_id":{{_s.ClienteB}}}""")).AssertSuccess("Ciclo atualizado com sucesso.");
        var eventos = await CicloTestData.EventsAsync(factory);
        Assert.DoesNotContain(eventos, e => e.Type == "ciclo.localidade_alterada");
        var troca = Assert.Single(eventos, e => e.Type == "ciclo.alterado" && e.Data["alteracoes"]!.ToJsonString().Contains("cliente_id", StringComparison.Ordinal));
        Assert.Equal((_s.Cliente, _s.ClienteB), (troca.Data["lojaAnterior"]!.GetValue<int>(), troca.Data["lojaNova"]!.GetValue<int>()));
        Assert.Equal(_s.ClienteB, troca.Data["estadoOperacional"]!["cadastros"]!["loja"]!["id"]!.GetValue<int>());
        Assert.Equal(_s.ClienteB, (await CicloTestData.CicloAsync(factory, id)).ClienteId);
        // A cobertura da loja foi travada na operação (operações simultâneas da CLI-05).
        Assert.True(await factory.WithDbAsync(db => db.VinculosClientesCobertura.AnyAsync(c => c.ClienteId == _s.ClienteB, Ct)));
    }

    [Fact]
    public async Task Alteracao_com_xml_preenche_os_dados_fiscais_e_a_troca_tecnica_so_pela_operacao()
    {
        var id = await PendenteAsync();
        var chave = new string('4', 44);
        var xml = $"""<?xml version="1.0"?><nfeProc xmlns="http://www.portalfiscal.inf.br/nfe"><NFe><infNFe Id="NFe{chave}"><ide><nNF> 1234 </nNF><serie>7</serie><dhEmi>2026-06-15T10:00:00-03:00</dhEmi></ide></infNFe></NFe></nfeProc>""";

        (await PatchAsync(id, JsonSerializer.Serialize(new { xml_nf = xml, nf_saida_serie = "2" }))).AssertSuccess("Ciclo atualizado com sucesso.");
        var c = await CicloTestData.CicloAsync(factory, id);
        Assert.Equal(("1234", "2", new DateTime(2026, 6, 15), chave), (c.NfSaida, c.NfSaidaSerie, c.DataNfSaida!.Value, c.ChaveAcessoNfSaida)); // a série enviada vale

        // Bloco B12 (ABI-17): a troca técnica é registrada pela operação (que passa o substituído a Em processo de devolução), e não pela alteração.
        var outro = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000300", _s.Ativo2, x => x.Status = "ATIVO");
        const string PelaOperacao = "A troca técnica é registrada pela ação Troca técnica (no ciclo Ativo do equipamento substituído) ou na inclusão do ciclo novo.";
        (await PatchAsync(id, $$"""{"ciclo_substituto_id":{{outro}}}""", HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", PelaOperacao);
        (await PatchAsync(id, $$"""{"troca_tecnica":true,"ciclo_substituto_id":{{outro}}}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", PelaOperacao);
        // Reenviar os valores atuais (como o formulário faz) não conta como mudança.
        (await PatchAsync(id, """{"troca_tecnica":"NAO","ciclo_substituto_id":null,"observacao":"ok"}""")).AssertSuccess("Ciclo atualizado com sucesso.");

        // A referência ao substituído não é removida nem trocada.
        var novo = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000301", _s.Ativo3, x =>
        {
            x.TrocaTecnica = true;
            x.CicloSubstitutoId = outro;
        });
        const string Fixo = "O ciclo substituído da troca técnica não pode ser removido nem trocado.";
        var removido = await PatchAsync(novo, """{"troca_tecnica":"NAO"}""", HttpStatusCode.BadRequest);
        Assert.Equal("ciclo_substituto_id", removido.AssertError("VALIDATION_ERROR", Fixo).GetProperty("details")[0].GetProperty("field").GetString());
        (await PatchAsync(novo, """{"ciclo_substituto_id":null}""", HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", Fixo);
        (await PatchAsync(novo, $$"""{"ciclo_substituto_id":{{id}}}""", HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", Fixo);
        (await PatchAsync(novo, $$"""{"troca_tecnica":"SIM","ciclo_substituto_id":{{outro}}}""")).AssertSuccess("Ciclo atualizado com sucesso.");
        Assert.Equal((true, (int?)outro), ((await CicloTestData.CicloAsync(factory, novo)).TrocaTecnica, (await CicloTestData.CicloAsync(factory, novo)).CicloSubstitutoId));

        // O ciclo antigo marcado como troca técnica sem o substituído pode ser desmarcado.
        var antigo = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000302", _s.AtivoInativo, x => x.TrocaTecnica = true);
        (await PatchAsync(antigo, """{"troca_tecnica":"NAO"}""")).AssertSuccess("Ciclo atualizado com sucesso.");
        Assert.False((await CicloTestData.CicloAsync(factory, antigo)).TrocaTecnica);

        // ABI-14: um evento por alteração; a inclusão do XML leva o XML no evento; a troca técnica desmarcada sai em ciclo.alterado.
        var eventos = await CicloTestData.EventsAsync(factory);
        Assert.Equal(["ciclo.alterado", "ciclo.alterado", "ciclo.alterado"], eventos.Select(e => e.Type));
        Assert.Equal(xml, eventos[0].Data["xmlNf"]!.GetValue<string>());
        Assert.Null(eventos[1].Data["xmlNf"]);
        Assert.Equal((antigo, false), (eventos[2].CicloId!.Value,
            eventos[2].Data["estadoOperacional"]!["relacionamentos"]!["trocaTecnica"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task Alteracao_valida_monitoramento_status_operacional_filial_e_chave()
    {
        var id = await PendenteAsync();
        (await PatchAsync(id, """{"monitoramento":"NAO"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Informe o motivo quando o monitoramento for “Não”.");
        (await PatchAsync(id, """{"monitoramento":false,"motivo_monitoramento":"UBS"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Motivo de monitoramento inválido. Use: USB, REDE, NAO_COMUNICAVEL, OUTRO.");
        (await PatchAsync(id, """{"status_operacional":""}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Status operacional inválido. Use: BACKUP, EM_MANUTENCAO, ALOCADO.");
        (await PatchAsync(id, $$"""{"filial_saida_id":{{_s.FilialInativa}}}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Filial de saída não está ativa.");
        (await PatchAsync(id, """{"chave_acesso_nf_saida":"123"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Chave de acesso NFe deve ter 44 dígitos.");

        (await PatchAsync(id, """{"monitoramento":"NAO","motivo_monitoramento":"USB","status_operacional":null}""")).AssertSuccess("Ciclo atualizado com sucesso.");
        var c = await CicloTestData.CicloAsync(factory, id);
        Assert.Equal((false, "USB"), (c.Monitoramento, c.MotivoMonitoramento));
        (await PatchAsync(id, "{}")).AssertSuccess("Ciclo atualizado com sucesso."); // nada a gravar: sem trilha
        Assert.Single(await CicloTestData.AuditAsync(factory));
    }
}
