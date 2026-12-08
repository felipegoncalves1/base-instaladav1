using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B12 — ABI-08 (Troca de Endereço por ciclo novo, com conclusão, desistência e conversão em devolução), ABI-09 (Mudar Contrato ou Projeto por
/// ciclo novo e vínculos travados a partir de Ativo) e ABI-17 (troca técnica numa só operação, com desistência): os critérios de aceite pela Api. A
/// atomicidade das duas gravações no SQL Server real está em <c>CiclosB12Tests</c> (suíte SQL).
/// </summary>
public sealed class MovimentacoesB12ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string Lock = "O ciclo é o destino de uma Troca de Endereço ainda não efetivada. Conclua a Troca de Endereço ou use a desistência.";
    private const string Efetivada = "A movimentação já foi efetivada. Para voltar à loja anterior, registre uma nova Troca de Endereço.";
    private const string NaoDesfaz =
        "A troca técnica não pode ser desfeita: o ciclo substituído já tem devolução registrada ou o equipamento foi baixado. Faça a regularização operacional.";

    private CicloSeed _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        // Hoje (São Paulo): 15/12/2026.
        factory.Time.Set(new DateTimeOffset(2026, 12, 15, 15, 0, 0, TimeSpan.Zero));
    }

    public ValueTask DisposeAsync()
    {
        factory.Time.Set(null);
        return ValueTask.CompletedTask;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? projetoAtivo = null) => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1, projetoAtivo);

    // ── Dados preparados ─────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Ciclo na loja Cliente Alfa, no Projeto PRJ-1 e no Contrato CT-001 (o Ativo com a Data de Implantação 01/03/2026).</summary>
    private Task<int> CicloAsync(string codigo, int ativo, string status, Action<BaseInstaladaCiclo>? configure = null) =>
        CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, codigo, ativo, c =>
        {
            c.Status = status;
            c.Situacao = CicloStateMachine.SituacaoOf(status);
            c.ClienteId = _s.Cliente;
            c.ProjetoId = _s.Base.ProjetoAtivo;
            c.ContratoId = _s.Base.Contrato;
            c.DataInicio = new DateTime(2026, 2, 1);
            if (CicloStatus.DeAtivoEmDiante.Contains(status)) c.DataAtivacao = new DateTime(2026, 3, 1);
            configure?.Invoke(c);
        });

    private Task<int> LojaAsync(string razao, string? codigo = null, string status = ClienteStatus.Ativo) =>
        factory.WithDbAsync(async db =>
        {
            var loja = Cliente.Create(_s.Base.Bu1, razao, $"Fantasia {razao}", "44555666000154", $"Rua {razao}", codigo, status);
            db.Clientes.Add(loja);
            await db.SaveChangesAsync(Ct);
            return loja.Id;
        });

    private Task VinculoAsync(int loja, int projeto, int? contrato = null, DateTime? inicio = null, DateTime? fim = null) =>
        factory.WithDbAsync(async db =>
        {
            db.VinculosClientes.Add(VinculoCliente.Create(_s.Base.Bu1, loja, projeto, contrato, inicio ?? new DateTime(2020, 1, 1), fim));
            return await db.SaveChangesAsync(Ct);
        });

    private Task<int> ProjetoAsync(string codigo, string status = ProjetoStatus.Ativo) =>
        factory.WithDbAsync(async db =>
        {
            var p = new Projeto { BusinessUnitId = _s.Base.Bu1, CodigoProjeto = codigo, NomeProjeto = $"Projeto {codigo}", Status = status };
            db.Projetos.Add(p);
            await db.SaveChangesAsync(Ct);
            return p.Id;
        });

    private Task<int> ContratoAsync(int projeto, string numero, string status = ContratoStatus.Ativo) =>
        factory.WithDbAsync(async db =>
        {
            var c = new Contrato { BusinessUnitId = _s.Base.Bu1, ProjetoId = projeto, NumeroContrato = numero, Status = status };
            db.Contratos.Add(c);
            await db.SaveChangesAsync(Ct);
            return c.Id;
        });

    private Task MudarProjetoAsync(int projeto, string status) =>
        factory.WithDbAsync(async db =>
        {
            (await db.Projetos.SingleAsync(p => p.Id == projeto, Ct)).Status = status;
            return await db.SaveChangesAsync(Ct);
        });

    private Task AlterarCicloAsync(int id, Action<BaseInstaladaCiclo> alterar) =>
        factory.WithDbAsync(async db =>
        {
            alterar(await db.BaseInstaladaCiclos.IgnoreQueryFilters().SingleAsync(c => c.Id == id, Ct));
            return await db.SaveChangesAsync(Ct);
        });

    private static async Task<JsonElement> Expect(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private async Task<JsonElement> PostAsync(string url, object body, HttpStatusCode status, HttpClient? client = null) =>
        await Expect(await (client ?? Admin()).PostJsonAsync(url, body), status);

    private async Task<string> TransicionarRecusadoAsync(int id, object body)
    {
        var json = await Expect(await Admin().PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status", body), HttpStatusCode.BadRequest);
        return json.GetProperty("message").GetString()!;
    }

    private async Task<JsonElement> CancelarAsync(int id, string motivo, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/base-instalada/{id}") { Content = Http.Body(JsonSerializer.Serialize(new { motivo })) };
        return await Expect(await Admin().SendAsync(request, Ct), status);
    }

    /// <summary>Troca de Endereço da origem para a loja (Pendente, Data de Saída 10/11/2026): o id do destino.</summary>
    private async Task<int> TrocaEnderecoAsync(int origem, int loja, object? corpo = null)
    {
        var data = (await PostAsync($"/api/v1/base-instalada/{origem}/troca-endereco", corpo ?? new { cliente_id = loja, data_saida = "2026-11-10" },
            HttpStatusCode.OK)).AssertSuccess("Troca de Endereço registrada.");
        return data.GetProperty("outro").GetProperty("id").GetInt32();
    }

    private async Task<int> TrocaTecnicaAsync(int substituido, int ativoNovo, string status = "EM_IMPLANTACAO", string data = "2026-12-10")
    {
        var resposta = (await PostAsync($"/api/v1/base-instalada/{substituido}/troca-tecnica",
            new { ativo_id = ativoNovo, status, data_troca = data, monitoramento = "SIM" }, HttpStatusCode.Created)).AssertSuccess("Troca técnica registrada.");
        return resposta.GetProperty("id").GetInt32();
    }

    private Task<List<CicloStatusHistory>> HistoricoAsync() => factory.WithDbAsync(db => db.CicloStatusHistories.OrderBy(h => h.Id).ToListAsync(Ct));

    // ── ABI-08: Troca de Endereço ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ABI08_CA1_troca_de_endereco_poe_a_origem_em_movimentacao_e_cria_o_destino_com_um_so_evento()
    {
        var c1 = await CicloAsync("BI-2026-000801", _s.Ativo1, CicloStatus.Ativo, c =>
        {
            (c.ValorAmortizacao, c.SaldoResidual, c.ParcelaTotal, c.ParcelaAtual) = (1200m, 800m, 10, 2);
            c.StatusOperacional = "ALOCADO";
        });

        var c2 = await TrocaEnderecoAsync(c1, _s.ClienteB);

        var origem = await CicloTestData.CicloAsync(factory, c1);
        Assert.Equal((CicloStatus.EmMovimentacao, CicloSituacao.Ativo, 2, 1200m, 800m), (origem.Status, origem.Situacao, origem.Version,
            origem.ValorAmortizacao!.Value, origem.SaldoResidual!.Value));
        var destino = await CicloTestData.CicloAsync(factory, c2);
        Assert.Equal((CicloStatus.Pendente, _s.ClienteB, _s.Ativo1, _s.Base.ProjetoAtivo, _s.Base.Contrato), (destino.Status, destino.ClienteId!.Value,
            destino.AtivoId, destino.ProjetoId!.Value, destino.ContratoId!.Value));
        Assert.Equal(((int?)c1, CicloMotivoMovimentacao.TrocaEndereco, (DateTime?)new DateTime(2026, 11, 10), new DateTime(2026, 11, 10)),
            (destino.CicloOrigemId, destino.MotivoMovimentacao, destino.DataSaidaLocalidadeOrigem, destino.DataInicio));
        // PH-02: o destino nasce sem os campos de amortização; os da origem ficam como estão. O status operacional (do equipamento) passa.
        Assert.Equal(((decimal?)null, (decimal?)null, (int?)null, (int?)null, "ALOCADO"), (destino.ValorAmortizacao, destino.SaldoResidual,
            destino.ParcelaTotal, destino.ParcelaAtual, destino.StatusOperacional));

        // Um só evento, na transação, com o estado dos dois ciclos; nenhum ciclo.status_alterado das passagens.
        var evento = Assert.Single(await CicloTestData.EventsAsync(factory));
        Assert.Equal(("ciclo.troca_endereco_iniciada", (int?)c1), (evento.Type, evento.CicloId));
        Assert.Equal(("TROCA_ENDERECO_INICIADA", c1, c2, "2026-11-10"), (evento.Data["operacao"]!.GetValue<string>(), evento.Data["cicloOrigemId"]!.GetValue<int>(),
            evento.Data["cicloDestinoId"]!.GetValue<int>(), evento.Data["dataSaida"]!.GetValue<string>()));
        var estados = evento.Data["estadosOperacionais"]!;
        Assert.Equal(("EM_MOVIMENTACAO", "PENDENTE"), (estados["origem"]!["status"]!["status"]!.GetValue<string>(),
            estados["destino"]!["status"]!["status"]!.GetValue<string>()));
        var relacionamentos = estados["destino"]!["relacionamentos"]!;
        Assert.Equal((c1, "TROCA_ENDERECO", "2026-11-10"), (relacionamentos["cicloOrigemId"]!.GetValue<int>(),
            relacionamentos["motivoMovimentacao"]!.GetValue<string>(), relacionamentos["dataSaidaLocalidadeOrigem"]!.GetValue<string>()));
        Assert.Equal("000200/01", estados["destino"]!["vinculos"]!["loja"]!["codigoTerceiros"]!.GetValue<string>());
        Assert.Equal(2, evento.Data["estadoOperacional"]!["controle"]!["versao"]!.GetValue<int>());

        // O histórico de status registra a passagem da origem (com a operação); a trilha dos dois ciclos usa as ações da timeline.
        var historico = Assert.Single(await HistoricoAsync());
        Assert.Equal((c1, "ATIVO", "EM_MOVIMENTACAO"), (historico.CicloId, historico.StatusAnterior, historico.StatusNovo));
        Assert.Equal("troca_endereco", JsonNode.Parse(historico.MetadataJson!)!["operacao"]!.GetValue<string>());
        var trilha = await CicloTestData.AuditAsync(factory);
        Assert.Contains(trilha, a => a.Action == "transicao_status_ciclo" && a.RecordId == c1);
        Assert.Contains(trilha, a => a.Action == "criacao_ciclo" && a.RecordId == c2 && a.NewValues!.Contains("\"motivo_movimentacao\":\"TROCA_ENDERECO\""));

        // A consulta mostra os dois ciclos do mesmo Ativo, sem erro de ciclo duplicado; o detalhe liga a origem ao destino.
        var lista = (await Expect(await Admin().GetAsync($"/api/v1/base-instalada?ativo_id={_s.Ativo1}", Ct), HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal(2, lista.GetProperty("total").GetInt32());
        var detalheDestino = (await Expect(await Admin().GetAsync($"/api/v1/base-instalada/{c2}", Ct), HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal(("BI-2026-000801", "TROCA_ENDERECO", "DESTINO", false), (detalheDestino.GetProperty("ciclo_origem_codigo").GetString(),
            detalheDestino.GetProperty("motivo_movimentacao").GetString(), detalheDestino.GetProperty("troca_endereco").GetProperty("papel").GetString(),
            detalheDestino.GetProperty("troca_endereco").GetProperty("efetivada").GetBoolean()));
        var detalheOrigem = (await Expect(await Admin().GetAsync($"/api/v1/base-instalada/{c1}", Ct), HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal([c2], detalheOrigem.GetProperty("ciclos_derivados").EnumerateArray().Select(d => d.GetProperty("id").GetInt32()));
        Assert.Equal(JsonValueKind.Null, detalheOrigem.GetProperty("troca_endereco").GetProperty("aviso").ValueKind); // destino ainda Pendente
    }

    [Fact]
    public async Task ABI08_CA1_recusas_da_troca_de_endereco_nao_mudam_nada()
    {
        var c1 = await CicloAsync("BI-2026-000811", _s.Ativo1, CicloStatus.Ativo);
        var semVinculo = await LojaAsync("Loja Sem Vínculo", "000300/01");
        var url = $"/api/v1/base-instalada/{c1}/troca-endereco";

        var antes = await PostAsync(url, new { cliente_id = _s.ClienteB, data_saida = "2026-02-28" }, HttpStatusCode.BadRequest);
        var detalhe = Assert.Single(antes.AssertError("VALIDATION_ERROR",
            "A Data de Saída da Localidade de Origem não pode ser anterior à Data de Implantação.").GetProperty("details").EnumerateArray());
        Assert.Equal("data_saida", detalhe.GetProperty("field").GetString());
        (await PostAsync(url, new { cliente_id = _s.ClienteB, data_saida = "2026-12-20" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "A Data de Saída da Localidade de Origem não pode ser futura.");
        (await PostAsync(url, new { cliente_id = _s.ClienteB }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Data de Saída da Localidade de Origem é obrigatória.");
        (await PostAsync(url, new { cliente_id = _s.ClienteInativo, data_saida = "2026-11-10" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O cliente informado não está ativo.");
        (await PostAsync(url, new { cliente_id = semVinculo, data_saida = "2026-11-10" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "A loja não tem Vínculo de Cliente vigente com o Projeto PRJ-1 e o Contrato CT-001 em 10/11/2026.");
        (await PostAsync(url, new { cliente_id = _s.Cliente, data_saida = "2026-11-10" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "A loja de destino precisa ser diferente da loja de origem.");
        (await PostAsync(url, new { cliente_id = _s.ClienteB, data_saida = "2026-11-10", status_destino = "EM_IMPLANTACAO" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O ciclo de destino nasce Pendente ou Ativo.");
        (await PostAsync(url, new { cliente_id = _s.ClienteB, data_saida = "2026-11-10", status_destino = "ATIVO" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Data de Implantação é obrigatória para Ativo.");
        var pendente = await CicloAsync("BI-2026-000812", _s.Ativo2, CicloStatus.Pendente);
        (await PostAsync($"/api/v1/base-instalada/{pendente}/troca-endereco", new { cliente_id = _s.ClienteB, data_saida = "2026-11-10" },
            HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "A Troca de Endereço é feita a partir do ciclo Ativo.");

        Assert.Equal((CicloStatus.Ativo, 1), ((await CicloTestData.CicloAsync(factory, c1)).Status, (await CicloTestData.CicloAsync(factory, c1)).Version));
        Assert.Equal(2, await factory.WithDbAsync(db => db.BaseInstaladaCiclos.CountAsync(Ct)));
        Assert.Empty(await CicloTestData.EventsAsync(factory));

        // O destino Ativo nasce com a Data de Implantação informada.
        var ativo = await TrocaEnderecoAsync(c1, _s.ClienteB, new { cliente_id = _s.ClienteB, data_saida = "2026-11-10", status_destino = "ATIVO",
            data_ativacao = "2026-11-12" });
        var destino = await CicloTestData.CicloAsync(factory, ativo);
        Assert.Equal((CicloStatus.Ativo, (DateTime?)new DateTime(2026, 11, 12)), (destino.Status, destino.DataAtivacao));
    }

    [Fact]
    public async Task ABI08_CA1_Projeto_Bloqueado_aceita_a_troca_com_vinculo_vigente_e_recusa_sem_vinculo()
    {
        var c1 = await CicloAsync("BI-2026-000821", _s.Ativo1, CicloStatus.Ativo);
        await MudarProjetoAsync(_s.Base.ProjetoAtivo, ProjetoStatus.Bloqueado);
        var l3 = await LojaAsync("Loja L3", "000400/01");

        (await PostAsync($"/api/v1/base-instalada/{c1}/troca-endereco", new { cliente_id = l3, data_saida = "2026-11-10" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "A loja não tem Vínculo de Cliente vigente com o Projeto PRJ-1 e o Contrato CT-001 em 10/11/2026.");

        var c2 = await TrocaEnderecoAsync(c1, _s.ClienteB);
        var destino = await CicloTestData.CicloAsync(factory, c2);
        Assert.Equal((_s.Base.ProjetoAtivo, _s.Base.Contrato), (destino.ProjetoId!.Value, destino.ContratoId!.Value));
    }

    [Fact]
    public async Task ABI08_CA2_conclusao_exige_o_destino_Ativo_e_encerra_a_origem_com_o_motivo_da_troca()
    {
        var c1 = await CicloAsync("BI-2026-000831", _s.Ativo1, CicloStatus.Ativo);
        var c2 = await TrocaEnderecoAsync(c1, _s.ClienteB);
        var codigoDestino = (await CicloTestData.CicloAsync(factory, c2)).CicloCodigo;

        (await PostAsync($"/api/v1/base-instalada/{c1}/encerrar", new { motivoEncerramento = "fim" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", $"O ciclo de origem só é encerrado depois que o ciclo de destino {codigoDestino} estiver Ativo.");
        Assert.Equal(CicloStatus.EmMovimentacao, (await CicloTestData.CicloAsync(factory, c1)).Status);

        // O destino passa a Em implantação e a Ativo pela passagem de status (ciclo.status_alterado, como as demais passagens).
        await PostAsync($"/api/v1/base-instalada/{c2}/transicionar-status", new { status = "EM_IMPLANTACAO" }, HttpStatusCode.OK);
        Assert.Equal(CicloStatus.EmMovimentacao, (await CicloTestData.CicloAsync(factory, c1)).Status);
        await PostAsync($"/api/v1/base-instalada/{c2}/transicionar-status", new { status = "ATIVO", data_evento = "2026-11-20" }, HttpStatusCode.OK);
        var aviso = (await Expect(await Admin().GetAsync($"/api/v1/base-instalada/{c1}", Ct), HttpStatusCode.OK)).GetProperty("data").GetProperty("troca_endereco");
        Assert.Equal(("Troca de Endereço: destino ativo — encerre o ciclo de origem", true), (aviso.GetProperty("aviso").GetString(),
            aviso.GetProperty("efetivada").GetBoolean()));

        (await PostAsync($"/api/v1/base-instalada/{c1}/encerrar", new { motivoEncerramento = "fim", observacao = "Loja nova" }, HttpStatusCode.OK))
            .AssertSuccess("Ciclo encerrado com sucesso.");
        var origem = await CicloTestData.CicloAsync(factory, c1);
        Assert.Equal((CicloStatus.Encerrado, CicloSituacao.Encerrado, "Troca de Endereço", (DateTime?)new DateTime(2026, 12, 15), "Loja nova"),
            (origem.Status, origem.Situacao, origem.MotivoEncerramento, origem.DataEncerramento, origem.Observacao));
        Assert.Equal(["ciclo.troca_endereco_iniciada", "ciclo.status_alterado", "ciclo.status_alterado", "ciclo.troca_endereco_concluida"],
            (await CicloTestData.EventsAsync(factory)).Select(e => e.Type));
        var concluida = (await CicloTestData.EventsAsync(factory))[^1];
        Assert.Equal(("ENCERRADO", "ATIVO"), (concluida.Data["estadosOperacionais"]!["origem"]!["status"]!["status"]!.GetValue<string>(),
            concluida.Data["estadosOperacionais"]!["destino"]!["status"]!["status"]!.GetValue<string>()));
        Assert.Contains(await CicloTestData.AuditAsync(factory), a => a.Action == "encerramento_ciclo" && a.RecordId == c1);

        // A rota própria da conclusão dá o mesmo resultado (aqui, não há mais troca em andamento).
        (await PostAsync($"/api/v1/base-instalada/{c1}/troca-endereco/concluir", new { }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Não há Troca de Endereço em andamento neste ciclo.");
    }

    [Fact]
    public async Task ABI08_CA3_desistencia_antes_da_efetivacao_volta_a_origem_e_cancela_o_destino_e_a_trava_do_destino()
    {
        var c1 = await CicloAsync("BI-2026-000841", _s.Ativo1, CicloStatus.Ativo);
        var c2 = await TrocaEnderecoAsync(c1, _s.ClienteB);

        // Até a efetivação, o destino só passa a Em implantação e a Ativo (nem devolução, encerramento ou cancelamento fora da desistência).
        Assert.Equal(Lock, await TransicionarRecusadoAsync(c2, new { status = "ENCERRADO", motivo = "x" }));
        Assert.Equal(Lock, await TransicionarRecusadoAsync(c2, new { status = "EM_PROCESSO_DEVOLUCAO", motivo = "x" }));
        Assert.Equal(Lock, await TransicionarRecusadoAsync(c2, new { status = "CANCELADO", motivo = "x" }));
        (await CancelarAsync(c2, "x", HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", Lock);
        (await PostAsync($"/api/v1/base-instalada/{c2}/encerrar", new { motivoEncerramento = "x" }, HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", Lock);
        (await Expect(await Admin().PatchAsync($"/api/v1/base-instalada/{c2}", Http.Body($$"""{"cliente_id":{{_s.Cliente}}}"""), Ct), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", Lock);
        var proximas = (await Expect(await Admin().GetAsync($"/api/v1/base-instalada/{c2}/proximas-transicoes", Ct), HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal(["EM_IMPLANTACAO", "ATIVO"], proximas.GetProperty("proximas_transicoes").EnumerateArray().Select(p => p.GetProperty("status").GetString()));
        await PostAsync($"/api/v1/base-instalada/{c2}/transicionar-status", new { status = "EM_IMPLANTACAO" }, HttpStatusCode.OK);
        Assert.Equal(CicloStatus.EmMovimentacao, (await CicloTestData.CicloAsync(factory, c1)).Status);

        (await PostAsync($"/api/v1/base-instalada/{c1}/troca-endereco/desistir", new { justificativa = "  " }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Informe a justificativa da desistência.");

        // A desistência não exige base_instalada excluir (Q-060 a): o operador com alterar desiste, também pelo destino.
        await factory.GrantAsync("Operador", true, true, true, false, "base_instalada");
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        var resposta = (await PostAsync($"/api/v1/base-instalada/{c2}/troca-endereco/desistir", new { justificativa = "Cliente desistiu" }, HttpStatusCode.OK, ana))
            .AssertSuccess("Desistência da Troca de Endereço registrada.");
        Assert.Equal(("ciclo.troca_endereco_desistida", c1), (resposta.GetProperty("evento").GetString(), resposta.GetProperty("outro").GetProperty("id").GetInt32()));
        var origem = await CicloTestData.CicloAsync(factory, c1);
        Assert.Equal((CicloStatus.Ativo, (DateTime?)new DateTime(2026, 3, 1)), (origem.Status, origem.DataAtivacao)); // a Data de Implantação continua
        var destino = await CicloTestData.CicloAsync(factory, c2);
        Assert.Equal((CicloStatus.Cancelado, "Movimentação desistida", "Cliente desistiu"), (destino.Status, destino.MotivoCancelamento, destino.JustificativaTransicao));
        var eventos = await CicloTestData.EventsAsync(factory);
        Assert.Equal(["ciclo.troca_endereco_iniciada", "ciclo.status_alterado", "ciclo.troca_endereco_desistida"], eventos.Select(e => e.Type));
        Assert.Equal(("ATIVO", "CANCELADO"), (eventos[^1].Data["estadosOperacionais"]!["origem"]!["status"]!["status"]!.GetValue<string>(),
            eventos[^1].Data["estadosOperacionais"]!["destino"]!["status"]!["status"]!.GetValue<string>()));
        Assert.Equal(["EM_IMPLANTACAO→CANCELADO", "EM_MOVIMENTACAO→ATIVO"], (await HistoricoAsync()).Skip(2).Select(h => $"{h.StatusAnterior}→{h.StatusNovo}"));

        // Depois da efetivação (destino Ativo), a desistência é recusada.
        var c3 = await TrocaEnderecoAsync(c1, _s.ClienteB);
        await PostAsync($"/api/v1/base-instalada/{c3}/transicionar-status", new { status = "ATIVO", data_evento = "2026-11-20" }, HttpStatusCode.OK);
        (await PostAsync($"/api/v1/base-instalada/{c1}/troca-endereco/desistir", new { justificativa = "Voltar" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", Efetivada);
    }

    [Fact]
    public async Task ABI08_CA4_conversao_em_devolucao_e_devolucao_com_ciclo_novo()
    {
        var c1 = await CicloAsync("BI-2026-000851", _s.Ativo1, CicloStatus.Ativo);
        var c2 = await TrocaEnderecoAsync(c1, _s.ClienteB);
        var url = $"/api/v1/base-instalada/{c1}/troca-endereco/converter-devolucao";

        (await PostAsync(url, new { }, HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "Informe o motivo da solicitação de devolução.");
        (await PostAsync(url, new { motivo = "Equipamento voltou para a base" }, HttpStatusCode.OK)).AssertSuccess("Troca de Endereço convertida em devolução.");
        var origem = await CicloTestData.CicloAsync(factory, c1);
        Assert.Equal((CicloStatus.EmProcessoDevolucao, "Equipamento voltou para a base", (DateTime?)new DateTime(2026, 12, 15)),
            (origem.Status, origem.MotivoDevolucao, origem.DataSolicitacaoDevolucao));
        var evento = (await CicloTestData.EventsAsync(factory))[^1];
        Assert.Equal(("ciclo.troca_endereco_convertida_devolucao", c2), (evento.Type, evento.Data["cicloDestinoId"]!.GetValue<int>()));
        // A trava do destino acabou: a origem não está mais Em movimentação.
        (await CancelarAsync(c2, "Não vai mais", HttpStatusCode.OK)).AssertSuccess("Ciclo cancelado com sucesso.");

        // Devolução com ciclo novo: o Ativo cujo último ciclo está Devolvido ganha o ciclo novo com a origem e o motivo.
        var devolvido = await CicloAsync("BI-2026-000852", _s.Ativo2, CicloStatus.Devolvido);
        var criado = (await PostAsync("/api/v1/base-instalada", new { ativo_id = _s.Ativo2, monitoramento = "SIM", projeto_id = _s.Base.ProjetoAtivo },
            HttpStatusCode.Created)).AssertSuccess("Ciclo criado com sucesso.").GetProperty("id").GetInt32();
        var novo = await CicloTestData.CicloAsync(factory, criado);
        Assert.Equal(((int?)devolvido, CicloMotivoMovimentacao.DevolucaoCicloNovo), (novo.CicloOrigemId, novo.MotivoMovimentacao));
        var criadoEvento = (await CicloTestData.EventsAsync(factory))[^1];
        Assert.Equal(("ciclo.criado", "DEVOLUCAO_CICLO_NOVO"), (criadoEvento.Type,
            criadoEvento.Data["estadoOperacional"]!["relacionamentos"]!["motivoMovimentacao"]!.GetValue<string>()));
        var derivados = (await Expect(await Admin().GetAsync($"/api/v1/base-instalada/{devolvido}", Ct), HttpStatusCode.OK)).GetProperty("data")
            .GetProperty("ciclos_derivados");
        Assert.Equal(("DEVOLUCAO_CICLO_NOVO", criado), (derivados[0].GetProperty("motivo_movimentacao").GetString(), derivados[0].GetProperty("id").GetInt32()));
        // Em processo de devolução também (a origem convertida, último ciclo do Ativo 1 sem contar o destino Cancelado).
        var outro = (await PostAsync("/api/v1/base-instalada", new { ativo_id = _s.Ativo1, monitoramento = "SIM", projeto_id = _s.Base.ProjetoAtivo },
            HttpStatusCode.Created)).AssertSuccess("Ciclo criado com sucesso.").GetProperty("id").GetInt32();
        Assert.Equal((int?)c1, (await CicloTestData.CicloAsync(factory, outro)).CicloOrigemId);
    }

    // ── ABI-09: Mudar Contrato ou Projeto ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ABI09_CA1_mudanca_de_contrato_encerra_o_ciclo_e_cria_o_novo_com_um_so_evento()
    {
        var ct2 = await ContratoAsync(_s.Base.ProjetoAtivo, "CT-002");
        var c1 = await CicloAsync("BI-2026-000901", _s.Ativo1, CicloStatus.Ativo, c => (c.ValorAmortizacao, c.SaldoResidual) = (900m, 300m));
        var url = $"/api/v1/base-instalada/{c1}/mudar-vinculo";

        (await PostAsync(url, new { contrato_id = ct2, data_efetiva = "2026-02-01" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "A data efetiva da mudança não pode ser anterior à Data de Implantação.");
        (await PostAsync(url, new { contrato_id = _s.Base.Contrato, data_efetiva = "2026-11-01" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Informe outro Contrato ou outro Projeto.");
        var encerrado = await ContratoAsync(_s.Base.ProjetoAtivo, "CT-ENC", ContratoStatus.Encerrado);
        (await PostAsync(url, new { contrato_id = encerrado, data_efetiva = "2026-11-01" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O Contrato CT-ENC está Encerrado e não aceita ciclo novo.");

        var resposta = (await PostAsync(url, new { contrato_id = ct2, data_efetiva = "2026-11-01" }, HttpStatusCode.OK))
            .AssertSuccess("Mudança de Contrato ou Projeto registrada.");
        var c2 = resposta.GetProperty("outro").GetProperty("id").GetInt32();
        var anterior = await CicloTestData.CicloAsync(factory, c1);
        Assert.Equal((CicloStatus.Encerrado, "Mudança de Contrato", (DateTime?)new DateTime(2026, 11, 1), 900m), (anterior.Status, anterior.MotivoEncerramento,
            anterior.DataEncerramento, anterior.ValorAmortizacao!.Value));
        var novo = await CicloTestData.CicloAsync(factory, c2);
        Assert.Equal((CicloStatus.Ativo, ct2, (DateTime?)new DateTime(2026, 11, 1), (int?)c1, CicloMotivoMovimentacao.MudancaContrato, _s.Cliente),
            (novo.Status, novo.ContratoId!.Value, novo.DataAtivacao, novo.CicloOrigemId, novo.MotivoMovimentacao, novo.ClienteId!.Value));
        Assert.Equal(((decimal?)null, (decimal?)null), (novo.ValorAmortizacao, novo.SaldoResidual)); // PH-02

        var evento = Assert.Single(await CicloTestData.EventsAsync(factory));
        Assert.Equal(("ciclo.mudanca_vinculo_registrada", (int?)c1, "MUDANCA_CONTRATO"), (evento.Type, evento.CicloId,
            evento.Data["motivoMovimentacao"]!.GetValue<string>()));
        Assert.Equal(("ENCERRADO", "ATIVO", "CT-002"), (evento.Data["estadosOperacionais"]!["encerrado"]!["status"]!["status"]!.GetValue<string>(),
            evento.Data["estadosOperacionais"]!["novo"]!["status"]!["status"]!.GetValue<string>(),
            evento.Data["estadosOperacionais"]!["novo"]!["vinculos"]!["numeroContrato"]!.GetValue<string>()));
        Assert.Equal(("ATIVO", "ENCERRADO"), ((await HistoricoAsync()).Single().StatusAnterior!, (await HistoricoAsync()).Single().StatusNovo));
    }

    [Fact]
    public async Task ABI09_CA2_mudanca_de_projeto_segue_a_abrangencia_e_exige_Projeto_e_vinculo()
    {
        var p2 = await ProjetoAsync("PRJ-B2");
        var ct9 = await ContratoAsync(p2, "CT-9");
        var p3 = await ProjetoAsync("PRJ-B3", ProjetoStatus.Bloqueado);
        var ctP3 = await ContratoAsync(p3, "CT-P3");
        var c1 = await CicloAsync("BI-2026-000911", _s.Ativo1, CicloStatus.Ativo);
        var url = $"/api/v1/base-instalada/{c1}/mudar-vinculo";

        (await PostAsync(url, new { projeto_id = p2, contrato_id = ct9, data_efetiva = "2026-11-01" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "A loja não tem Vínculo de Cliente vigente com o Projeto PRJ-B2 e o Contrato CT-9 em 01/11/2026.");
        await VinculoAsync(_s.Cliente, p2);
        await VinculoAsync(_s.Cliente, p3);
        (await PostAsync(url, new { projeto_id = p3, contrato_id = ctP3, data_efetiva = "2026-11-01" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O Projeto PRJ-B3 está Bloqueado e não aceita ciclo novo.");

        // Usuário sem acesso a P2: 403 projeto-fora-do-contexto, com a negação na trilha.
        await factory.GrantAsync("Operador", true, true, true, false, "base_instalada");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1, _s.Base.ProjetoAtivo);
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        var negado = await PostAsync(url, new { projeto_id = p2, contrato_id = ct9, data_efetiva = "2026-11-01" }, HttpStatusCode.Forbidden, ana);
        negado.AssertError("projeto-fora-do-contexto", "O registro é de um Projeto fora do contexto da sessão.");
        Assert.Contains(await CicloTestData.AuditAsync(factory, null), a => a.Action == "acesso_negado_operacional");
        Assert.Equal(CicloStatus.Ativo, (await CicloTestData.CicloAsync(factory, c1)).Status);

        // Com o Projeto ativo P1 e P1 e P2 na abrangência, a mudança para P2 é aceita (a abrangência, e não o Projeto ativo).
        var c2 = (await PostAsync(url, new { projeto_id = p2, contrato_id = ct9, data_efetiva = "2026-11-01" }, HttpStatusCode.OK, Admin(_s.Base.ProjetoAtivo)))
            .AssertSuccess("Mudança de Contrato ou Projeto registrada.").GetProperty("outro").GetProperty("id").GetInt32();
        Assert.Equal(("Mudança de Projeto", CicloStatus.Encerrado), ((await CicloTestData.CicloAsync(factory, c1)).MotivoEncerramento,
            (await CicloTestData.CicloAsync(factory, c1)).Status));
        var novo = await CicloTestData.CicloAsync(factory, c2);
        Assert.Equal((CicloStatus.Ativo, p2, ct9, CicloMotivoMovimentacao.MudancaProjeto), (novo.Status, novo.ProjetoId!.Value, novo.ContratoId!.Value,
            novo.MotivoMovimentacao));
    }

    [Fact]
    public async Task ABI09_CA2_Projeto_Bloqueado_do_ciclo_recusa_a_mudanca_de_Contrato_com_a_mensagem_do_Projeto()
    {
        var ct2 = await ContratoAsync(_s.Base.ProjetoAtivo, "CT-002");
        var c1 = await CicloAsync("BI-2026-000921", _s.Ativo1, CicloStatus.Ativo);
        await MudarProjetoAsync(_s.Base.ProjetoAtivo, ProjetoStatus.Bloqueado);
        (await PostAsync($"/api/v1/base-instalada/{c1}/mudar-vinculo", new { contrato_id = ct2, data_efetiva = "2026-11-01" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O Projeto PRJ-1 está Bloqueado e não aceita ciclo novo.");
        Assert.Equal(CicloStatus.Ativo, (await CicloTestData.CicloAsync(factory, c1)).Status);
        Assert.Empty(await CicloTestData.EventsAsync(factory));
    }

    [Fact]
    public async Task ABI09_CA3_vinculos_travados_a_partir_de_Ativo_e_conferidos_em_Pendente_e_Em_implantacao()
    {
        var ct2 = await ContratoAsync(_s.Base.ProjetoAtivo, "CT-002");
        var c1 = await CicloAsync("BI-2026-000931", _s.Ativo1, CicloStatus.Ativo);
        async Task<JsonElement> PatchAsync(int id, string json, HttpStatusCode status, HttpClient? client = null) =>
            await Expect(await (client ?? Admin()).PatchAsync($"/api/v1/base-instalada/{id}", Http.Body(json), Ct), status);

        (await PatchAsync(c1, $$"""{"cliente_id":{{_s.ClienteB}}}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Para mudar a loja, use a Troca de Endereço.");
        (await PatchAsync(c1, $$"""{"contrato_id":{{ct2}}}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Para mudar o Projeto ou o Contrato, use Mudar Contrato ou Projeto.");
        var ambos = (await PatchAsync(c1, $$"""{"cliente_id":{{_s.ClienteB}},"projeto_id":{{_s.Base.ProjetoInativo}}}""", HttpStatusCode.BadRequest))
            .GetProperty("error").GetProperty("details");
        Assert.Equal(["cliente_id", "projeto_id"], ambos.EnumerateArray().Select(d => d.GetProperty("field").GetString()));
        // Em movimentação também (a partir de Ativo).
        var movimentacao = await CicloAsync("BI-2026-000932", _s.Ativo2, CicloStatus.EmMovimentacao);
        (await PatchAsync(movimentacao, $$"""{"cliente_id":{{_s.ClienteB}}}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Para mudar a loja, use a Troca de Endereço.");

        // Em implantação, a troca só da loja confere a loja (inativa = recusa).
        var implantacao = await CicloAsync("BI-2026-000933", _s.Ativo3, CicloStatus.EmImplantacao);
        (await PatchAsync(implantacao, $$"""{"cliente_id":{{_s.ClienteInativo}}}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O cliente informado não está ativo.");

        // Pendência do B09: com o Projeto ativo P1, o ciclo Pendente muda para outro Projeto da abrangência (antes, recusado pelo Projeto ativo).
        var p2 = await ProjetoAsync("PRJ-B2");
        var pendente = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000934", _s.AtivoInativo, c => c.ProjetoId = _s.Base.ProjetoAtivo);
        (await PatchAsync(pendente, $$"""{"projeto_id":{{p2}}}""", HttpStatusCode.OK, Admin(_s.Base.ProjetoAtivo))).AssertSuccess("Ciclo atualizado com sucesso.");
        Assert.Equal(p2, (await CicloTestData.CicloAsync(factory, pendente)).ProjetoId);
    }

    // ── ABI-17: troca técnica ────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ABI17_CA1_troca_tecnica_cria_o_ciclo_novo_e_passa_o_substituido_numa_so_operacao()
    {
        // O Ativo novo é de outro modelo: a elegibilidade comercial é conferida no OE.
        var a2 = await factory.WithDbAsync(async db =>
        {
            var original = await db.Ativos.SingleAsync(a => a.Id == _s.Ativo2, Ct);
            var modelo = ModeloAtivo.Create(_s.Base.Bu1, original.FabricanteId!.Value, null, original.TipoAtivoId!.Value, "Outro Modelo", "PN-2", "PRD-2", null);
            db.ModelosAtivo.Add(modelo);
            await db.SaveChangesAsync(Ct);
            original.AplicarModelo(modelo.Id, original.FabricanteId!.Value, null, original.TipoAtivoId!.Value);
            await db.SaveChangesAsync(Ct);
            return original.Id;
        });
        var c1 = await CicloAsync("BI-2026-001701", _s.Ativo1, CicloStatus.Ativo);

        var c2 = await TrocaTecnicaAsync(c1, a2);

        var novo = await CicloTestData.CicloAsync(factory, c2);
        Assert.Equal((a2, CicloStatus.EmImplantacao, _s.Cliente, _s.Base.ProjetoAtivo, _s.Base.Contrato, true, (int?)c1), (novo.AtivoId, novo.Status,
            novo.ClienteId!.Value, novo.ProjetoId!.Value, novo.ContratoId!.Value, novo.TrocaTecnica, novo.CicloSubstitutoId));
        var substituido = await CicloTestData.CicloAsync(factory, c1);
        Assert.Equal((CicloStatus.EmProcessoDevolucao, "Troca técnica", (DateTime?)new DateTime(2026, 12, 10)), (substituido.Status, substituido.MotivoDevolucao,
            substituido.DataSolicitacaoDevolucao));

        // Visível nos dois sentidos: "Substitui o ciclo C1" e "Substituído pelo ciclo C2".
        var detalheNovo = (await Expect(await Admin().GetAsync($"/api/v1/base-instalada/{c2}", Ct), HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal("BI-2026-001701", detalheNovo.GetProperty("ciclo_substituido_codigo").GetString());
        var detalheSubstituido = (await Expect(await Admin().GetAsync($"/api/v1/base-instalada/{c1}", Ct), HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal((c2, novo.CicloCodigo), (detalheSubstituido.GetProperty("substituido_por_id").GetInt32(),
            detalheSubstituido.GetProperty("substituido_por_codigo").GetString()));

        // Um só ciclo.troca_tecnica_registrada (sem ciclo.criado e sem ciclo.status_alterado do substituído), com o estado dos dois ciclos.
        var evento = Assert.Single(await CicloTestData.EventsAsync(factory));
        Assert.Equal(("ciclo.troca_tecnica_registrada", (int?)c2), (evento.Type, evento.CicloId));
        Assert.Equal(("EM_IMPLANTACAO", "EM_PROCESSO_DEVOLUCAO", c2), (evento.Data["estadosOperacionais"]!["novo"]!["status"]!["status"]!.GetValue<string>(),
            evento.Data["estadosOperacionais"]!["substituido"]!["status"]!["status"]!.GetValue<string>(),
            evento.Data["estadosOperacionais"]!["substituido"]!["relacionamentos"]!["cicloSubstitutoId"]!.GetValue<int>()));
        Assert.Equal("PRD-2", evento.Data["estadoOperacional"]!["cadastros"]!["modelo"]!["codigoProduto"]!.GetValue<string>());
    }

    [Fact]
    public async Task ABI17_CA1_troca_tecnica_no_Projeto_Bloqueado_e_aceita_no_mesmo_Projeto_e_Contrato()
    {
        var c1 = await CicloAsync("BI-2026-001711", _s.Ativo1, CicloStatus.Ativo);
        await MudarProjetoAsync(_s.Base.ProjetoAtivo, ProjetoStatus.Bloqueado);
        var c2 = await TrocaTecnicaAsync(c1, _s.Ativo2, "PENDENTE");
        var novo = await CicloTestData.CicloAsync(factory, c2);
        Assert.Equal((_s.Base.ProjetoAtivo, _s.Base.Contrato), (novo.ProjetoId!.Value, novo.ContratoId!.Value));
    }

    [Fact]
    public async Task ABI17_CA2_recusas_da_troca_tecnica()
    {
        var url = (int id) => $"/api/v1/base-instalada/{id}/troca-tecnica";
        object Corpo(int ativo) => new { ativo_id = ativo, status = "PENDENTE", data_troca = "2026-12-10", monitoramento = "SIM" };

        var devolvendo = await CicloAsync("BI-2026-001721", _s.Ativo1, CicloStatus.EmProcessoDevolucao);
        (await PostAsync(url(devolvendo), Corpo(_s.Ativo2), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Só o ciclo Ativo pode ser substituído na troca técnica.");

        // O ciclo Ativo que já tem substituto (troca técnica de antes do bloco B12, sem a passagem do substituído) não é substituído de novo.
        var substituido = await CicloAsync("BI-2026-001722", _s.Ativo3, CicloStatus.Ativo);
        var substituto = await CicloAsync("BI-2026-001723", _s.AtivoInativo, CicloStatus.Pendente, c => (c.TrocaTecnica, c.CicloSubstitutoId) = (true, substituido));
        (await PostAsync(url(substituido), Corpo(_s.Ativo2), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O ciclo BI-2026-001722 já foi substituído pelo ciclo BI-2026-001723.");

        // O Ativo novo com ciclo vigente (RN-BI-02) e o mesmo Ativo do substituído.
        await AlterarCicloAsync(substituto, c => (c.Status, c.Situacao) = (CicloStatus.Cancelado, CicloSituacao.Encerrado));
        await CicloAsync("BI-2026-001724", _s.Ativo2, CicloStatus.Pendente);
        (await PostAsync(url(substituido), Corpo(_s.Ativo2), HttpStatusCode.Conflict))
            .AssertError("CONFLICT", "O Ativo SN-2 já tem o ciclo vigente BI-2026-001724.");
        (await PostAsync(url(substituido), Corpo(_s.Ativo3), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O Ativo novo da troca técnica precisa ser outro Ativo.");

        // A loja sem vínculo vigente com o Projeto na data da troca: recusa no campo da loja.
        var lojaVencida = await LojaAsync("Loja Vencida", "000500/01");
        await VinculoAsync(lojaVencida, _s.Base.ProjetoAtivo, fim: new DateTime(2026, 6, 30));
        var semVinculo = await CicloAsync("BI-2026-001725", _s.Ativo1, CicloStatus.Ativo, c => c.ClienteId = lojaVencida);
        var recusa = (await PostAsync(url(semVinculo), Corpo(_s.Ativo2), HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR",
            "A loja não tem Vínculo de Cliente vigente com o Projeto PRJ-1 e o Contrato CT-001 em 10/12/2026.");
        Assert.Equal("cliente_id", recusa.GetProperty("details")[0].GetProperty("field").GetString());
        Assert.Equal(CicloStatus.Ativo, (await CicloTestData.CicloAsync(factory, semVinculo)).Status); // nada gravado

        // Usuário com base_instalada alterar e sem incluir (e com incluir sem alterar, pela inclusão): negado, com a negação na trilha.
        await factory.GrantAsync("Operador", false, true, true, false, "base_instalada");
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.PostJsonAsync(url(substituido), Corpo(_s.AtivoInativo))).StatusCode);
        await factory.GrantAsync("Operador", true, true, false, false, "base_instalada");
        var inclusao = await ana.PostJsonAsync("/api/v1/base-instalada", new { ativo_id = _s.AtivoInativo, monitoramento = "SIM", troca_tecnica = true,
            ciclo_substituto_id = substituido });
        Assert.Equal(HttpStatusCode.Forbidden, inclusao.StatusCode);
        Assert.Equal(2, (await CicloTestData.AuditAsync(factory, null)).Count(a => a.Action == "acesso_negado_operacional"));
        Assert.Equal(CicloStatus.Ativo, (await CicloTestData.CicloAsync(factory, substituido)).Status);
        Assert.Empty(await CicloTestData.EventsAsync(factory));
    }

    [Fact]
    public async Task ABI17_CA3_e_CA4_referencia_fixa_e_falha_na_gravacao_do_substituido_nao_grava_o_ciclo_novo()
    {
        var c1 = await CicloAsync("BI-2026-001731", _s.Ativo1, CicloStatus.Ativo);

        // O substituído mudou depois de aberto na tela (a versão carregada não é a atual): nada é gravado, nem o ciclo novo.
        var conflito = await PostAsync($"/api/v1/base-instalada/{c1}/troca-tecnica", new { ativo_id = _s.Ativo2, status = "PENDENTE", monitoramento = "SIM",
            version = 7 }, HttpStatusCode.Conflict);
        Assert.Equal("CONCURRENCY_CONFLICT", conflito.GetProperty("error").GetProperty("code").GetString());
        Assert.Single(await factory.WithDbAsync(db => db.BaseInstaladaCiclos.ToListAsync(Ct)));
        Assert.Equal((CicloStatus.Ativo, 1), ((await CicloTestData.CicloAsync(factory, c1)).Status, (await CicloTestData.CicloAsync(factory, c1)).Version));

        var c2 = await TrocaTecnicaAsync(c1, _s.Ativo2, "PENDENTE");
        foreach (var corpo in new[] { """{"ciclo_substituto_id":null}""", """{"troca_tecnica":"NAO"}""", $$"""{"ciclo_substituto_id":{{c2}}}""" })
            (await Expect(await Admin().PatchAsync($"/api/v1/base-instalada/{c2}", Http.Body(corpo), Ct), HttpStatusCode.BadRequest))
                .AssertError("VALIDATION_ERROR", "O ciclo substituído da troca técnica não pode ser removido nem trocado.");
        Assert.Equal((int?)c1, (await CicloTestData.CicloAsync(factory, c2)).CicloSubstitutoId);
    }

    [Fact]
    public async Task ABI17_CA5_desistencia_cancela_o_ciclo_novo_e_devolve_o_substituido_a_Ativo()
    {
        var c1 = await CicloAsync("BI-2026-001741", _s.Ativo1, CicloStatus.Ativo);
        var c2 = await TrocaTecnicaAsync(c1, _s.Ativo2);

        (await CancelarAsync(c2, "Equipamento novo com defeito", HttpStatusCode.OK)).AssertSuccess("Ciclo cancelado com sucesso.");
        var novo = await CicloTestData.CicloAsync(factory, c2);
        Assert.Equal((CicloStatus.Cancelado, "Equipamento novo com defeito"), (novo.Status, novo.MotivoCancelamento));
        var substituido = await CicloTestData.CicloAsync(factory, c1);
        Assert.Equal((CicloStatus.Ativo, (DateTime?)new DateTime(2026, 3, 1), (DateTime?)null, (string?)null), (substituido.Status, substituido.DataAtivacao,
            substituido.DataSolicitacaoDevolucao, substituido.MotivoDevolucao));
        var eventos = await CicloTestData.EventsAsync(factory);
        Assert.Equal(["ciclo.troca_tecnica_registrada", "ciclo.troca_tecnica_desistida"], eventos.Select(e => e.Type));
        Assert.Equal(("CANCELADO", "ATIVO"), (eventos[1].Data["estadosOperacionais"]!["novo"]!["status"]!["status"]!.GetValue<string>(),
            eventos[1].Data["estadosOperacionais"]!["substituido"]!["status"]!["status"]!.GetValue<string>()));
        Assert.Equal(["ATIVO→EM_PROCESSO_DEVOLUCAO", "EM_IMPLANTACAO→CANCELADO", "EM_PROCESSO_DEVOLUCAO→ATIVO"],
            (await HistoricoAsync()).Select(h => $"{h.StatusAnterior}→{h.StatusNovo}"));

        // De volta a Ativo, C1 aceita nova troca técnica (o ciclo novo Cancelado não conta como substituto); a desistência também pela passagem de status.
        var c3 = await TrocaTecnicaAsync(c1, _s.Ativo3, "PENDENTE");
        await PostAsync($"/api/v1/base-instalada/{c3}/transicionar-status", new { status = "CANCELADO", motivo = "Desistência" }, HttpStatusCode.OK);
        Assert.Equal(CicloStatus.Ativo, (await CicloTestData.CicloAsync(factory, c1)).Status);
        Assert.Equal("ciclo.troca_tecnica_desistida", (await CicloTestData.EventsAsync(factory))[^1].Type);
    }

    [Fact]
    public async Task ABI17_CA5_desistencia_recusada_com_NF_de_devolucao_Devolvido_ou_outro_ciclo_vigente()
    {
        var c1 = await CicloAsync("BI-2026-001751", _s.Ativo1, CicloStatus.Ativo);
        var c2 = await TrocaTecnicaAsync(c1, _s.Ativo2);

        await AlterarCicloAsync(c1, c => c.NfDevolucaoNumero = "NF-DEV-1");
        (await CancelarAsync(c2, "x", HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", NaoDesfaz);
        await AlterarCicloAsync(c1, c => (c.NfDevolucaoNumero, c.Status) = (null, CicloStatus.Devolvido));
        (await CancelarAsync(c2, "x", HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", NaoDesfaz);
        Assert.Equal(CicloStatus.EmImplantacao, (await CicloTestData.CicloAsync(factory, c2)).Status);

        // O Ativo do substituído ganhou outro ciclo vigente depois da troca: a volta respeitaria a RN-BI-02 — recusada.
        await AlterarCicloAsync(c1, c => c.Status = CicloStatus.EmProcessoDevolucao);
        await CicloAsync("BI-2026-001752", _s.Ativo1, CicloStatus.Pendente);
        (await CancelarAsync(c2, "x", HttpStatusCode.Conflict)).AssertError("CONFLICT", "O Ativo SN-1 já tem o ciclo vigente BI-2026-001752.");
        Assert.Equal((CicloStatus.EmImplantacao, CicloStatus.EmProcessoDevolucao),
            ((await CicloTestData.CicloAsync(factory, c2)).Status, (await CicloTestData.CicloAsync(factory, c1)).Status));
        Assert.Equal(["ciclo.troca_tecnica_registrada"], (await CicloTestData.EventsAsync(factory)).Select(e => e.Type));
    }
}
