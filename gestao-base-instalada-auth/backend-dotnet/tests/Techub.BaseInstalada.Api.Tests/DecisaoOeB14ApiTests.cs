using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using static Techub.BaseInstalada.Api.Tests.SolicitacoesOeTestData;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B14 — ABI-04 (Confirmação e recusa da Solicitação de Conciliação, com a resposta ao OE), pelos critérios de aceite: a permissão
/// (<c>solicitacoes_oe</c> alterar, na abrangência) e a concorrência, a confirmação de cada tipo pelos serviços da operação manual (inclusive os
/// cadastros criados), a atomicidade (aqui, o que o InMemory permite provar; a transação inteira é provada na suíte SQL Server), a recusa com as
/// dependentes, a entrega da resposta e o conflito de versão (rotas do middleware e a regularização).
/// </summary>
public sealed class DecisaoOeB14ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;
    private int _p2;
    private const string Fila = "/api/v1/solicitacoes-oe";

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        await factory.GrantAdminAsync(SolicitacaoOeMessages.Module);
        await HabilitarAsync(factory);
        _p2 = await factory.WithDbAsync(async db =>
        {
            var p2 = new Projeto { BusinessUnitId = _s.Base.Bu1, CodigoProjeto = "PRJ-20", NomeProjeto = "Projeto Dois", DataInicio = new DateTime(2026, 1, 1) };
            db.Projetos.Add(p2);
            (await db.Projetos.SingleAsync(p => p.Id == _s.Base.ProjetoAtivo, Ct)).DataInicio = new DateTime(2026, 1, 1);
            var modelo = await db.ModelosAtivo.FirstAsync(Ct);
            db.ModelosAtivo.Add(ModeloAtivo.Create(_s.Base.Bu1, modelo.FabricanteId, null, modelo.TipoAtivoId, "Modelo PN-001", "PN-001", "PRD-001", null));
            await db.SaveChangesAsync(Ct);
            return p2.Id;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? projetoAtivo = null) => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1, projetoAtivo);

    private async Task<int> ReceberAsync(JsonObject corpo)
    {
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, corpo)).StatusCode);
        return (await SolicitacoesAsync(factory, corpo["numeroSolicitacao"]!.GetValue<string>())).Single(s => s.BusinessUnitId == _s.Base.Bu1).Id;
    }

    private Task<HttpResponseMessage> ConfirmarAsync(int id, object? corpo = null, HttpClient? cliente = null) =>
        (cliente ?? Admin()).PostAsJsonAsync($"{Fila}/{id}/confirmar", corpo ?? new { versao = 1, ciente_alertas = true }, Ct);

    private static async Task<JsonElement> Sucesso(HttpResponseMessage resposta, string mensagem)
    {
        var corpo = await resposta.Content.ReadAsStringAsync(Ct);
        Assert.True(resposta.StatusCode == HttpStatusCode.OK, corpo);
        return JsonDocument.Parse(corpo).RootElement.Clone().AssertSuccess(mensagem);
    }

    private Task<int> CicloAsync(string codigo, int ativo, Action<BaseInstaladaCiclo>? ajustar = null) =>
        CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, codigo, ativo, c =>
        {
            c.ProjetoId = _s.Base.ProjetoAtivo;
            c.ContratoId = _s.Base.Contrato;
            c.ClienteId = _s.Cliente;
            c.Status = CicloStatus.Ativo;
            c.DataAtivacao = new DateTime(2026, 6, 1);
            ajustar?.Invoke(c);
        });

    private static JsonObject Inclusao(string numero, string serie, Action<JsonObject, JsonObject>? ajustar = null)
    {
        var dados = new JsonObject
        {
            ["numeroSerie"] = serie, ["partNumber"] = "PN-001", ["codigoProjeto"] = "PRJ-1", ["numeroContrato"] = "CT-001", ["codigoTerceiros"] = "000100/01",
            ["status"] = "ATIVO", ["dataImplantacao"] = "2026-11-05",
        };
        var cadastros = new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = "PRJ-1" } };
        ajustar?.Invoke(dados, cadastros);
        return Cabecalho(numero, 1, SolicitacaoOeTipo.InclusaoCiclo, "BU1", "2026-11-20T10:00:00-03:00", dados, Item($"OE-{numero}", serie), cadastros);
    }

    private static JsonObject Simples(string numero, string tipo, int cicloId, string serie, JsonObject dados, string? justificativa = null)
    {
        var corpo = Cabecalho(numero, 1, tipo, "BU1", "2026-11-20T10:00:00-03:00", dados, Item($"OE-{numero}", serie, cicloId));
        if (justificativa is not null) corpo["justificativa"] = justificativa;
        return corpo;
    }

    private Task<List<(string Type, int? CicloId, JsonNode Data)>> EventosAsync() => CicloTestData.EventsAsync(factory);

    private Task<SolicitacaoOe> SolicitacaoAsync(int id) => factory.WithDbAsync(db => db.SolicitacoesOe.AsNoTracking().SingleAsync(s => s.Id == id, Ct));

    // ── CA1: Permissão e concorrência ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_so_consultar_403_com_a_negacao_e_o_Projeto_ativo_P1_confirma_a_solicitacao_do_P2_da_abrangencia()
    {
        var c3 = await CicloAsync("BI-2026-000201", _s.Ativo3, c => { c.ProjetoId = _p2; c.ContratoId = null; });
        var id = await ReceberAsync(Encerramento("600", c3, "SN-3", "PRJ-20"));

        await factory.GrantAsync("Operador", false, true, false, false, SolicitacaoOeMessages.Module);
        foreach (var rota in new[] { "confirmar", "recusar", "regularizar" })
        {
            var negada = await factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1).PostAsJsonAsync($"{Fila}/{id}/{rota}", new { versao = 1, motivo = "x" }, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, negada.StatusCode);
        }
        Assert.Equal(3, await factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "acesso_negado_operacional" && a.Entity == SolicitacaoOeMessages.Module, Ct)));

        // Projeto ativo P1 e a solicitação do P2 (da abrangência): gravada, sem a recusa projeto-fora-do-contexto; o ciclo passa a Encerrado.
        var data = await Sucesso(await ConfirmarAsync(id, cliente: Admin(_s.Base.ProjetoAtivo)), SolicitacaoOeMessages.Confirmada);
        Assert.Equal(("CONFIRMADA", "AGUARDANDO_ENTREGA"), (data.GetProperty("situacao").GetString(), data.GetProperty("resposta_situacao").GetString()));
        Assert.Equal(CicloStatus.Encerrado, (await CicloTestData.CicloAsync(factory, c3)).Status);
        var s = await SolicitacaoAsync(id);
        Assert.Equal((SolicitacaoOeDecisao.Confirmada, 1, _s.Base.Admin), (s.Decisao, s.VersaoDecidida, s.DecididaPor));
        Assert.NotNull(s.DecisaoEstadoJson);
        Assert.True(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "confirmacao_solicitacao_oe" && a.RecordId == id, Ct)));
    }

    [Fact]
    public async Task CA1_dois_analistas_vale_a_primeira_decisao_e_a_versao_2_recebida_depois_recusa_a_confirmacao_da_1()
    {
        var ciclo = await CicloAsync("BI-2026-000202", _s.Ativo1);
        var id = await ReceberAsync(Simples("601", SolicitacaoOeTipo.RetiradaCobranca, ciclo, "SN-1", new JsonObject { ["dataRetirada"] = "2026-11-19" }, "Fim da cobrança"));
        await Sucesso(await ConfirmarAsync(id), SolicitacaoOeMessages.Confirmada);
        var s = await SolicitacaoAsync(id);
        var segundo = await ConfirmarAsync(id, cliente: factory.ClientFor(_s.Base.Felipe, "felipe.teste", _s.Base.Bu1));
        Assert.Equal(HttpStatusCode.Conflict, segundo.StatusCode);
        (await segundo.JsonAsync()).AssertError(SolicitacaoOeMessages.JaDecididaPorCodigo,
            $"Solicitação já decidida por Usuário admin em {s.DecididaEm!.Value.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}.");

        var outro = await CicloAsync("BI-2026-000203", _s.Ativo2);
        var id2 = await ReceberAsync(Simples("602", SolicitacaoOeTipo.RetiradaCobranca, outro, "SN-2", new JsonObject { ["dataRetirada"] = "2026-11-19" }, "Fim"));
        var v2 = Simples("602", SolicitacaoOeTipo.RetiradaCobranca, outro, "SN-2", new JsonObject { ["dataRetirada"] = "2026-11-20" }, "Fim");
        v2["versao"] = 2;
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, v2)).StatusCode);
        var recusada = await ConfirmarAsync(id2);
        Assert.Equal(HttpStatusCode.Conflict, recusada.StatusCode);
        (await recusada.JsonAsync()).AssertError(SolicitacaoOeMessages.VersaoSubstituidaCodigo, "Esta versão foi substituída pela versão 2.");
        Assert.Null((await SolicitacaoAsync(id2)).Decisao);
    }

    // ── CA2: Inclusão de ciclo ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_inclusao_em_Ativo_cria_o_Ativo_e_o_ciclo_grava_a_decisao_e_a_resposta_com_os_identificadores_e_o_ID_do_OE()
    {
        var id = await ReceberAsync(Inclusao("610", "SN-610"));
        var data = await Sucesso(await ConfirmarAsync(id), SolicitacaoOeMessages.Confirmada);
        var cicloId = data.GetProperty("ciclos")[0].GetProperty("id").GetInt32();
        var ciclo = await CicloTestData.CicloAsync(factory, cicloId);
        Assert.Equal((CicloStatus.Ativo, new DateTime(2026, 11, 5), _s.Cliente, _s.Base.Contrato), (ciclo.Status, ciclo.DataAtivacao, ciclo.ClienteId, ciclo.ContratoId));
        var ativo = await factory.WithDbAsync(db => db.Ativos.AsNoTracking().SingleAsync(a => a.Id == ciclo.AtivoId, Ct));
        Assert.Equal(("SN-610", "Modelo PN-001"), (ativo.NumeroSerie, ativo.Descricao));

        var eventos = await EventosAsync();
        var resposta = eventos.Single(e => e.Type == SolicitacaoOeEventos.Confirmada).Data;
        Assert.Equal(("CONFIRMACAO", "610", "CONFIRMADA"), (resposta["operacao"]!.GetValue<string>(), resposta["numeroSolicitacao"]!.GetValue<string>(),
            resposta["decisao"]!.GetValue<string>()));
        Assert.Equal(("OE-610", cicloId, ativo.Id, true), (resposta["identificadores"]!["idCicloOe"]!.GetValue<string>(), resposta["identificadores"]!["cicloId"]!.GetValue<int>(),
            resposta["identificadores"]!["ativoId"]!.GetValue<int>(), resposta["identificadores"]!["ativoCriado"]!.GetValue<bool>()));
        Assert.Equal(cicloId, resposta["estadosOperacionais"]!["ciclo"]!["identificacao"]!["id"]!.GetValue<int>());
        Assert.Equal("admin", resposta["decididaPor"]!["login"]!.GetValue<string>());
        // Os eventos da operação levam o Nº e a versão nos metadados.
        var metadados = await factory.WithDbAsync(db => db.DomainEvents.AsNoTracking().Where(e => e.EventType == "ciclo.criado" || e.EventType == "ativo.criado")
            .Select(e => e.MetadataJson).ToListAsync(Ct));
        Assert.Equal(2, metadados.Count);
        Assert.All(metadados, m => Assert.Equal("610", JsonNode.Parse(m)!["solicitacaoOe"]!["numeroSolicitacao"]!.GetValue<string>()));

        // O mesmo caso com o número de série de um Ativo existente sem ciclo vigente: o ciclo é criado para ele, sem Ativo novo.
        var ativos = await factory.WithDbAsync(db => db.Ativos.CountAsync(Ct));
        var id2 = await ReceberAsync(Inclusao("611", "SN-2"));
        var data2 = await Sucesso(await ConfirmarAsync(id2), SolicitacaoOeMessages.Confirmada);
        Assert.Equal(_s.Ativo2, (await CicloTestData.CicloAsync(factory, data2.GetProperty("ciclos")[0].GetProperty("id").GetInt32())).AtivoId);
        Assert.Equal(ativos, await factory.WithDbAsync(db => db.Ativos.CountAsync(Ct)));
    }

    [Fact]
    public async Task CA2_inclusao_cria_Projeto_Contrato_e_loja_com_o_vinculo_e_a_loja_existente_nao_muda()
    {
        var id = await ReceberAsync(Inclusao("612", "SN-612", (d, c) =>
        {
            d["codigoProjeto"] = "PRJ01";
            d["numeroContrato"] = "CT-01";
            d["codigoTerceiros"] = "000244/04";
            c["projeto"] = new JsonObject { ["codigo"] = "PRJ01", ["nome"] = "Projeto Um", ["dataInicio"] = "2026-01-01" };
            c["contrato"] = new JsonObject { ["numero"] = "CT-01", ["tipo"] = "CONTRATO" };
            c["loja"] = new JsonObject
            {
                ["codigoTerceiros"] = "000244/04", ["razaoSocial"] = "Loja Nova Ltda", ["nomeFantasia"] = "Loja Nova", ["cnpj"] = "11444777000161",
                ["endereco"] = new JsonObject { ["logradouro"] = "Rua Nova", ["numero"] = "10", ["bairro"] = "Centro", ["cidade"] = "Campinas", ["uf"] = "SP", ["cep"] = "13010000" },
            };
        }));
        await Sucesso(await ConfirmarAsync(id), SolicitacaoOeMessages.Confirmada);
        var (projeto, contrato, loja, vinculo, ciclo) = await factory.WithDbAsync(async db =>
        {
            var p = await db.Projetos.AsNoTracking().SingleAsync(x => x.CodigoProjeto == "PRJ01", Ct);
            var k = await db.Contratos.AsNoTracking().SingleAsync(x => x.NumeroContrato == "CT-01", Ct);
            var l = await db.Clientes.AsNoTracking().SingleAsync(x => x.CodigoTerceiros == "000244/04", Ct);
            var v = await db.VinculosClientes.AsNoTracking().SingleAsync(x => x.ClienteId == l.Id, Ct);
            var c = await db.BaseInstaladaCiclos.AsNoTracking().SingleAsync(x => x.ProjetoId == p.Id, Ct);
            return (p, k, l, v, c);
        });
        Assert.Equal(ProjetoOrigem.Integracao, projeto.Origem);
        Assert.Equal(projeto.Id, contrato.ProjetoId);
        Assert.Equal((ClienteOrigem.Integracao, "Loja Nova"), (loja.Origem, loja.NomeFantasia));
        Assert.Equal((projeto.Id, (int?)null, new DateTime(2026, 1, 1), (DateTime?)null), (vinculo.ProjetoId, vinculo.ContratoId, vinculo.VigenciaInicial, vinculo.VigenciaFinal));
        Assert.Equal((loja.Id, contrato.Id, CicloStatus.Ativo), (ciclo.ClienteId, ciclo.ContratoId, ciclo.Status));
        var resposta = (await EventosAsync()).Single(e => e.Type == SolicitacaoOeEventos.Confirmada).Data;
        Assert.Equal(projeto.Id, resposta["cadastrosCriados"]!["projetoId"]!.GetValue<int>());

        // A loja 000100/01 existe com o Nome Fantasia "Sede Alfa"; a solicitação traz outro nome: a loja continua como está.
        var id2 = await ReceberAsync(Inclusao("613", "SN-613", (_, c) => c["loja"] = new JsonObject { ["codigoTerceiros"] = "000100/01", ["nomeFantasia"] = "Sede Alfa 2" }));
        await Sucesso(await ConfirmarAsync(id2), SolicitacaoOeMessages.Confirmada);
        Assert.Equal("Sede Alfa", await factory.WithDbAsync(db => db.Clientes.Where(c => c.Id == _s.Cliente).Select(c => c.NomeFantasia).SingleAsync(Ct)));
    }

    [Fact]
    public async Task CA2_e_CA4_regra_da_maquina_de_estados_impede_e_nada_e_criado_e_a_solicitacao_continua_Aguardando_analise()
    {
        var id = await ReceberAsync(Inclusao("614", "SN-614", (d, c) =>
        {
            d["codigoProjeto"] = "PRJ02";
            d["dataImplantacao"] = "2099-01-01"; // a Data de Implantação futura (ABI-10)
            d["status"] = "ATIVO";
            d["numeroContrato"] = "CT-02";
            c["projeto"] = new JsonObject { ["codigo"] = "PRJ02", ["nome"] = "Projeto Dois Novo", ["dataInicio"] = "2026-01-01" };
            c["contrato"] = new JsonObject { ["numero"] = "CT-02", ["tipo"] = "CONTRATO" };
        }));
        var resposta = await ConfirmarAsync(id);
        Assert.Equal((HttpStatusCode)422, resposta.StatusCode);
        var erro = (await resposta.JsonAsync()).AssertError(SolicitacaoOeMessages.VerificacaoImpedeCodigo, SolicitacaoOeMessages.VerificacaoImpede);
        Assert.Contains(erro.GetProperty("details").EnumerateArray(), d => d.GetProperty("message").GetString() == "A Data de Implantação não pode ser futura.");
        Assert.False(await factory.WithDbAsync(db => db.Projetos.AnyAsync(p => p.CodigoProjeto == "PRJ02", Ct)));
        Assert.Equal(SolicitacaoOeSituacao.AguardandoAnalise, (await SolicitacaoAsync(id)).Situacao);

        // A passagem de status fora da tabela: a tela mostra a regra e nada muda.
        var encerrado = await CicloAsync("BI-2026-000204", _s.Ativo1, c => { c.Status = CicloStatus.Encerrado; c.Situacao = CicloSituacao.Encerrado; });
        var id2 = await ReceberAsync(Simples("615", SolicitacaoOeTipo.MudancaStatus, encerrado, "SN-1",
            new JsonObject { ["statusNovo"] = "ATIVO", ["dataEfetiva"] = "2026-11-19", ["dataImplantacao"] = "2026-11-19" }));
        var fora = await ConfirmarAsync(id2);
        Assert.Equal((HttpStatusCode)422, fora.StatusCode);
        Assert.Contains((await fora.JsonAsync()).GetProperty("error").GetProperty("details").EnumerateArray(),
            d => d.GetProperty("message").GetString() == "A passagem de Encerrado para Ativo não é permitida.");
        Assert.Equal(SolicitacaoOeSituacao.AguardandoAnalise, (await SolicitacaoAsync(id2)).Situacao);
    }

    // ── CA3: Outros tipos ───────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA3_devolucao_para_Devolvido_grava_a_NF_e_o_XML_com_o_historico_do_analista_e_da_solicitacao()
    {
        var ciclo = await CicloAsync("BI-2026-000205", _s.Ativo1, c => { c.Status = CicloStatus.EmProcessoDevolucao; c.MotivoDevolucao = "Fim"; });
        var corpo = Simples("620", SolicitacaoOeTipo.Devolucao, ciclo, "SN-1", new JsonObject
        {
            ["statusNovo"] = "DEVOLVIDO", ["dataDevolucao"] = "2026-11-19", ["motivoDevolucao"] = "Fim do contrato",
            ["nfDevolucao"] = new JsonObject { ["numero"] = "1234", ["serie"] = "1", ["dataEmissao"] = "2026-11-19", ["chaveAcesso"] = NfeSamples.Chave },
        });
        corpo["documentos"] = new JsonArray(new JsonObject { ["tipo"] = "NF_DEVOLUCAO_XML", ["conteudo"] = NfeSamples.Xml });
        var id = await ReceberAsync(corpo);
        await Sucesso(await ConfirmarAsync(id), SolicitacaoOeMessages.Confirmada);
        var c = await CicloTestData.CicloAsync(factory, ciclo);
        Assert.Equal((CicloStatus.Devolvido, "1234", NfeSamples.Xml, new DateTime(2026, 11, 19)), (c.Status, c.NfDevolucaoNumero, c.NfDevolucaoXml, c.DataDevolucao));
        var historico = await factory.WithDbAsync(db => db.CicloStatusHistories.AsNoTracking().Where(h => h.CicloId == ciclo).OrderByDescending(h => h.Id).FirstAsync(Ct));
        Assert.Equal((_s.Base.Admin, CicloStatus.Devolvido), (historico.ChangedBy, historico.StatusNovo));
        Assert.Equal("620", JsonNode.Parse(historico.MetadataJson!)!["solicitacaoOe"]!["numeroSolicitacao"]!.GetValue<string>());
    }

    [Fact]
    public async Task CA3_cancelamento_com_NF_exige_a_regularizacao_fiscal_e_com_ela_passa_a_Cancelado()
    {
        var ciclo = await CicloAsync("BI-2026-000206", _s.Ativo1, c => { c.Status = CicloStatus.EmImplantacao; c.DataAtivacao = null; c.NfSaida = "999"; });
        var id = await ReceberAsync(Simples("621", SolicitacaoOeTipo.Cancelamento, ciclo, "SN-1",
            new JsonObject { ["dataCancelamento"] = "2026-11-19", ["motivo"] = "Cancelado no OE" }));
        var sem = await ConfirmarAsync(id);
        Assert.Equal(HttpStatusCode.BadRequest, sem.StatusCode);
        var campos = (await sem.JsonAsync()).AssertError(SolicitacaoOeMessages.RegularizacaoFiscalCodigo, SolicitacaoOeMessages.RegularizacaoFiscal)
            .GetProperty("details").EnumerateArray().Select(d => d.GetProperty("field").GetString()).ToList();
        Assert.Equal(["regularizacao_fiscal", "observacao"], campos);
        Assert.Equal(CicloStatus.EmImplantacao, (await CicloTestData.CicloAsync(factory, ciclo)).Status);

        await Sucesso(await ConfirmarAsync(id, new { versao = 1, ciente_alertas = true, regularizacao_fiscal = true, observacao = "NF cancelada na SEFAZ" }),
            SolicitacaoOeMessages.Confirmada);
        var c = await CicloTestData.CicloAsync(factory, ciclo);
        Assert.Equal((CicloStatus.Cancelado, "Regularização fiscal concluída: NF cancelada na SEFAZ"), (c.Status, c.JustificativaTransicao));
    }

    [Fact]
    public async Task CA3_troca_tecnica_cria_o_ciclo_novo_e_devolve_o_substituido_e_o_cancelamento_do_novo_volta_o_substituido_a_Ativo()
    {
        var substituido = await CicloAsync("BI-2026-000207", _s.Ativo1);
        var troca = Cabecalho("622", 1, SolicitacaoOeTipo.TrocaTecnica, "BU1", "2026-11-20T10:00:00-03:00",
            new JsonObject
            {
                ["numeroSerieNovo"] = "SN-2", ["partNumberNovo"] = "PN-001", ["statusCicloNovo"] = "PENDENTE", ["codigoTerceiros"] = "000100/01",
                ["codigoProjeto"] = "PRJ-1", ["numeroContrato"] = "CT-001", ["dataDevolucaoSubstituida"] = "2026-11-18",
                ["motivoDevolucaoSubstituida"] = "Equipamento com defeito",
            },
            new JsonArray(new JsonObject { ["idCicloOe"] = "OE-SUB", ["numeroSerie"] = "SN-1", ["cicloId"] = substituido, ["papel"] = "SUBSTITUIDO" },
                new JsonObject { ["idCicloOe"] = "OE-NOVO", ["numeroSerie"] = "SN-2", ["papel"] = "NOVO" }),
            new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = "PRJ-1" } });
        var data = await Sucesso(await ConfirmarAsync(await ReceberAsync(troca)), SolicitacaoOeMessages.Confirmada);
        var novoId = data.GetProperty("ciclos").EnumerateArray().Single(c => c.GetProperty("papel").GetString() == "novo").GetProperty("id").GetInt32();
        var novo = await CicloTestData.CicloAsync(factory, novoId);
        var sub = await CicloTestData.CicloAsync(factory, substituido);
        Assert.Equal((true, substituido, _s.Ativo2), (novo.TrocaTecnica, novo.CicloSubstitutoId, novo.AtivoId));
        Assert.Equal((CicloStatus.EmProcessoDevolucao, "Troca técnica", "Equipamento com defeito", new DateTime(2026, 11, 18)),
            (sub.Status, sub.MotivoDevolucao, sub.JustificativaTransicao, sub.DataSolicitacaoDevolucao));
        var resposta = (await EventosAsync()).Single(e => e.Type == SolicitacaoOeEventos.Confirmada).Data;
        Assert.Equal([SolicitacaoOePapelCiclo.Novo, SolicitacaoOePapelCiclo.Substituido],
            resposta["estadosOperacionais"]!.AsObject().Select(p => p.Key).ToList());

        // Cancelamento do ciclo novo (Pendente; o substituído Em processo de devolução, sem NF de devolução): o novo Cancelado e o substituído volta a Ativo.
        var cancelamento = await ReceberAsync(Simples("623", SolicitacaoOeTipo.Cancelamento, novoId, "SN-2",
            new JsonObject { ["dataCancelamento"] = "2026-11-19", ["motivo"] = "Desistência da troca" }));
        await Sucesso(await ConfirmarAsync(cancelamento), SolicitacaoOeMessages.Confirmada);
        Assert.Equal(CicloStatus.Cancelado, (await CicloTestData.CicloAsync(factory, novoId)).Status);
        Assert.Equal(CicloStatus.Ativo, (await CicloTestData.CicloAsync(factory, substituido)).Status);
    }

    [Fact]
    public async Task CA3_retirada_da_cobranca_nao_muda_o_ciclo_e_a_correcao_normaliza_o_numero_de_serie_e_a_mudanca_de_vinculo_troca_a_loja()
    {
        var ciclo = await CicloAsync("BI-2026-000208", _s.Ativo1);
        var versao = (await CicloTestData.CicloAsync(factory, ciclo)).Version;
        var id = await ReceberAsync(Simples("624", SolicitacaoOeTipo.RetiradaCobranca, ciclo, "SN-1", new JsonObject { ["dataRetirada"] = "2026-11-19" }, "Fim da cobrança"));
        var data = await Sucesso(await ConfirmarAsync(id), SolicitacaoOeMessages.Confirmada);
        Assert.Equal(ciclo, data.GetProperty("ciclo_para_iniciar_devolucao").GetInt32());
        Assert.Equal((versao, CicloStatus.Ativo), ((await CicloTestData.CicloAsync(factory, ciclo)).Version, (await CicloTestData.CicloAsync(factory, ciclo)).Status));
        Assert.Contains(await EventosAsync(), e => e.Type == SolicitacaoOeEventos.Confirmada);
        var analise = (await (await Admin().GetAsync($"{Fila}/{id}", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(ciclo, analise.GetProperty("acoes").GetProperty("ciclo_para_iniciar_devolucao").GetInt32());

        var correcao = await ReceberAsync(Simples("625", SolicitacaoOeTipo.CorrecaoDados, ciclo, "SN-1", new JsonObject { ["numeroSerie"] = "abc  123" }));
        await Sucesso(await ConfirmarAsync(correcao), SolicitacaoOeMessages.Confirmada);
        Assert.Equal("ABC 123", await factory.WithDbAsync(db => db.Ativos.Where(a => a.Id == _s.Ativo1).Select(a => a.NumeroSerie).SingleAsync(Ct)));

        var pendente = await CicloAsync("BI-2026-000209", _s.Ativo2, c => { c.Status = CicloStatus.Pendente; c.DataAtivacao = null; });
        var mudanca = await ReceberAsync(Simples("626", SolicitacaoOeTipo.MudancaVinculo, pendente, "SN-2",
            new JsonObject { ["codigoTerceiros"] = "000200/01", ["dataEfetiva"] = "2026-11-19" }));
        await Sucesso(await ConfirmarAsync(mudanca), SolicitacaoOeMessages.Confirmada);
        Assert.Equal(_s.ClienteB, (await CicloTestData.CicloAsync(factory, pendente)).ClienteId);
    }

    // ── CA4: Atomicidade (a transação inteira é provada no SQL Server) ─────────────────────────────────────────────

    [Fact]
    public async Task CA4_falha_na_gravacao_do_evento_da_resposta_nada_e_decidido_503()
    {
        var ciclo = await CicloAsync("BI-2026-000210", _s.Ativo1);
        var id = await ReceberAsync(Simples("630", SolicitacaoOeTipo.RetiradaCobranca, ciclo, "SN-1", new JsonObject { ["dataRetirada"] = "2026-11-19" }, "Fim"));
        factory.EventosFalham.Armado = true;
        factory.EventosFalham.SomenteTipo = SolicitacaoOeEventos.Confirmada;
        var resposta = await ConfirmarAsync(id);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, resposta.StatusCode);
        Assert.Contains("OPERACAO_NAO_REGISTRADA", await resposta.Content.ReadAsStringAsync(Ct));
        var s = await SolicitacaoAsync(id);
        Assert.Equal((SolicitacaoOeSituacao.AguardandoAnalise, (string?)null, (int?)null), (s.Situacao, s.Decisao, s.DecididaPor));
        Assert.DoesNotContain(await EventosAsync(), e => e.Type == SolicitacaoOeEventos.Confirmada);
        Assert.False(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "confirmacao_solicitacao_oe", Ct)));
    }

    // ── CA5: Recusa e dependentes ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA5_recusa_sem_motivo_nao_acontece_e_a_recusa_do_cancelamento_leva_o_estado_atual_do_ciclo()
    {
        var ciclo = await CicloAsync("BI-2026-000211", _s.Ativo1, c => { c.Status = CicloStatus.EmImplantacao; c.DataAtivacao = null; });
        var id = await ReceberAsync(Simples("640", SolicitacaoOeTipo.Cancelamento, ciclo, "SN-1", new JsonObject { ["dataCancelamento"] = "2026-11-19", ["motivo"] = "x" }));
        var sem = await Admin().PostAsJsonAsync($"{Fila}/{id}/recusar", new { versao = 1, motivo = "  " }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, sem.StatusCode);
        (await sem.JsonAsync()).AssertError("VALIDATION_ERROR", SolicitacaoOeMessages.MotivoRecusaObrigatorio);
        Assert.Null((await SolicitacaoAsync(id)).Decisao);

        var versao = (await CicloTestData.CicloAsync(factory, ciclo)).Version;
        await Sucesso(await Admin().PostAsJsonAsync($"{Fila}/{id}/recusar", new { versao = 1, motivo = "Equipamento instalado" }, Ct), SolicitacaoOeMessages.Recusada);
        var c = await CicloTestData.CicloAsync(factory, ciclo);
        Assert.Equal((CicloStatus.EmImplantacao, versao), (c.Status, c.Version));
        var resposta = (await EventosAsync()).Single(e => e.Type == SolicitacaoOeEventos.Recusada).Data;
        Assert.Equal(("RECUSADA", "Equipamento instalado", CicloStatus.EmImplantacao), (resposta["decisao"]!.GetValue<string>(), resposta["motivo"]!.GetValue<string>(),
            resposta["estadosOperacionais"]!["ciclo"]!["status"]!["status"]!.GetValue<string>()));
        var s = await SolicitacaoAsync(id);
        Assert.Equal((SolicitacaoOeSituacao.Recusada, SolicitacaoOeDecisao.Recusada, "Equipamento instalado"), (s.Situacao, s.Decisao, s.MotivoDecisao));

        // Inclusão recusada sem ciclo do Ativo na aplicação: "Sem ciclo na Base Instalada para este Ativo".
        var inclusao = await ReceberAsync(Inclusao("641", "SN-641"));
        await Sucesso(await Admin().PostAsJsonAsync($"{Fila}/{inclusao}/recusar", new { versao = 1, motivo = "Ativo desconhecido" }, Ct), SolicitacaoOeMessages.Recusada);
        var semCiclo = (await EventosAsync()).Last(e => e.Type == SolicitacaoOeEventos.Recusada).Data;
        Assert.Equal((true, SolicitacaoOeMessages.SemCicloNaBaseInstalada), (semCiclo["semCicloNaBaseInstalada"]!.GetValue<bool>(), semCiclo["mensagem"]!.GetValue<string>()));
    }

    [Fact]
    public async Task CA5_recusa_passa_as_dependentes_diretas_a_Em_reanalise_e_a_confirmacao_desbloqueia()
    {
        var c1 = await CicloAsync("BI-2026-000212", _s.Ativo1);
        JsonObject Retirada(string numero, string? dependeDe = null)
        {
            var corpo = Simples(numero, SolicitacaoOeTipo.RetiradaCobranca, c1, "SN-1", new JsonObject { ["dataRetirada"] = "2026-11-19" }, "Fim");
            if (dependeDe is not null) corpo["dependeDe"] = new JsonArray(dependeDe);
            return corpo;
        }
        var s300 = await ReceberAsync(Retirada("300"));
        var s301 = await ReceberAsync(Retirada("301", "300"));
        var s302 = await ReceberAsync(Retirada("302", "301"));
        var data = await Sucesso(await Admin().PostAsJsonAsync($"{Fila}/{s300}/recusar", new { versao = 1, motivo = "Não procede" }, Ct), SolicitacaoOeMessages.Recusada);
        Assert.Equal(["301"], data.GetProperty("reanalise").EnumerateArray().Select(x => x.GetString()).ToList());

        var r301 = await SolicitacaoAsync(s301);
        Assert.Equal((SolicitacaoOeSituacao.EmReanalise, s300), (r301.Situacao, r301.SolicitacaoRecusadaId));
        Assert.StartsWith("Depende da solicitação nº 300, recusada em ", r301.MotivoReanalise);
        Assert.EndsWith(": Não procede", r301.MotivoReanalise);
        var aviso = (await EventosAsync()).Single(e => e.Type == SolicitacaoOeEventos.Reanalise).Data;
        Assert.Equal(("301", "300"), (aviso["numeroSolicitacao"]!.GetValue<string>(), aviso["solicitacaoRecusada"]!["numeroSolicitacao"]!.GetValue<string>()));
        Assert.Equal(SolicitacaoOeSituacao.AguardandoAnalise, (await SolicitacaoAsync(s302)).Situacao);
        var fila = (await (await Admin().GetAsync($"{Fila}?modo=todas&numero=302", Ct)).JsonAsync()).GetProperty("data").GetProperty("itens")[0];
        Assert.Contains(fila.GetProperty("indicadores").EnumerateArray(), i => i.GetProperty("codigo").GetString() == "BLOQUEADA_DEPENDENCIA");

        // A 401 depende da 400: confirmada a 400, a 401 perde "Bloqueada por dependência".
        var s400 = await ReceberAsync(Retirada("400"));
        await ReceberAsync(Retirada("401", "400"));
        await Sucesso(await ConfirmarAsync(s400), SolicitacaoOeMessages.Confirmada);
        fila = (await (await Admin().GetAsync($"{Fila}?modo=todas&numero=401", Ct)).JsonAsync()).GetProperty("data").GetProperty("itens")[0];
        Assert.DoesNotContain(fila.GetProperty("indicadores").EnumerateArray(), i => i.GetProperty("codigo").GetString() == "BLOQUEADA_DEPENDENCIA");
    }

    // ── CA6: Entrega da resposta ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA6_a_confirmacao_de_entrega_do_middleware_marca_Entregue_ao_OE_e_a_assinatura_invalida_nao_muda_nada()
    {
        var ciclo = await CicloAsync("BI-2026-000213", _s.Ativo1);
        var id = await ReceberAsync(Simples("650", SolicitacaoOeTipo.RetiradaCobranca, ciclo, "SN-1", new JsonObject { ["dataRetirada"] = "2026-11-19" }, "Fim"));
        await Sucesso(await ConfirmarAsync(id), SolicitacaoOeMessages.Confirmada);
        var eventId = (await SolicitacaoAsync(id)).RespostaEventoId!;

        // O despachante recebe 202 do middleware: Aceita pelo middleware (a mesma gravação que o Worker faz).
        await factory.WithDbAsync(async db =>
        {
            var store = new Techub.BaseInstalada.Data.Repositories.WebhookDispatchStore(db);
            await store.AtualizarRespostaOeAsync(eventId, entregue: true, Ct);
            return 0;
        });
        Assert.Equal(SolicitacaoOeResposta.AceitaMiddleware, (await SolicitacaoAsync(id)).RespostaSituacao);

        var corpo = new JsonObject { ["eventId"] = eventId, ["resultado"] = "ENTREGUE", ["entregueEm"] = "2026-11-21T09:30:00-03:00" };
        var invalida = await MiddlewareAsync(factory, HttpMethod.Post, "/api/v1/integracoes/oe/entregas", null, corpo, segredo: "outro", tenantNaAssinatura: false);
        Assert.Equal(HttpStatusCode.Unauthorized, invalida.StatusCode);
        Assert.Equal(SolicitacaoOeResposta.AceitaMiddleware, (await SolicitacaoAsync(id)).RespostaSituacao);

        var entregue = await MiddlewareAsync(factory, HttpMethod.Post, "/api/v1/integracoes/oe/entregas", null, corpo, tenantNaAssinatura: false);
        await Sucesso(entregue, SolicitacaoOeMessages.EntregaGravada);
        var s = await SolicitacaoAsync(id);
        Assert.Equal((SolicitacaoOeResposta.EntregueOe, new DateTime(2026, 11, 21, 9, 30, 0)), (s.RespostaSituacao, s.RespostaEntregueEm));
        var analise = (await (await Admin().GetAsync($"{Fila}/{id}", Ct)).JsonAsync()).GetProperty("data").GetProperty("resposta");
        Assert.Equal("Entregue ao OE", analise.GetProperty("rotulo").GetString());

        // Evento que não é resposta: recusado sem mudar nada.
        var outro = await MiddlewareAsync(factory, HttpMethod.Post, "/api/v1/integracoes/oe/entregas", null,
            new JsonObject { ["eventId"] = Guid.NewGuid().ToString(), ["resultado"] = "ENTREGUE", ["entregueEm"] = "2026-11-21T09:30:00-03:00" }, tenantNaAssinatura: false);
        Assert.Equal(HttpStatusCode.NotFound, outro.StatusCode);

        // A falha definitiva da entrega ao middleware (dado preparado no teste até a ABI-16): Falha na entrega, e a solicitação continua Confirmada.
        var id2 = await ReceberAsync(Simples("651", SolicitacaoOeTipo.RetiradaCobranca, ciclo, "SN-1", new JsonObject { ["dataRetirada"] = "2026-11-19" }, "Fim"));
        await Sucesso(await ConfirmarAsync(id2), SolicitacaoOeMessages.Confirmada);
        var evento2 = (await SolicitacaoAsync(id2)).RespostaEventoId!;
        await factory.WithDbAsync(async db =>
        {
            await new Techub.BaseInstalada.Data.Repositories.WebhookDispatchStore(db).AtualizarRespostaOeAsync(evento2, entregue: false, Ct);
            return 0;
        });
        Assert.Equal((SolicitacaoOeResposta.FalhaEntrega, SolicitacaoOeSituacao.Confirmada),
            ((await SolicitacaoAsync(id2)).RespostaSituacao, (await SolicitacaoAsync(id2)).Situacao));
    }

    // ── CA7: Conflito de versão ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA7_consulta_conciliacao_consistente_e_nao_consistente_regularizacao_e_isolamento_por_Tenant()
    {
        var ciclo = await CicloAsync("BI-2026-000214", _s.Ativo1);
        JsonObject Retirada(int versao)
        {
            var corpo = Simples("100", SolicitacaoOeTipo.RetiradaCobranca, ciclo, "SN-1", new JsonObject { ["dataRetirada"] = "2026-11-19" }, "Fim");
            corpo["versao"] = versao;
            return corpo;
        }
        var id = await ReceberAsync(Retirada(1));
        await Sucesso(await ConfirmarAsync(id), SolicitacaoOeMessages.Confirmada);
        Assert.Equal(HttpStatusCode.Conflict, (await EnviarAsync(factory, Retirada(2))).StatusCode); // a versão 2 de uma decidida: Conflito de versão

        // A mesma Nº 100 no Tenant BU2 (dado preparado no teste: Inclusão em conflito).
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, SolicitacoesOeTestData.Inclusao("100", tenant: "BU2", projeto: "PRJ-3"))).StatusCode);
        await AlterarAsync(factory, "100", s =>
        {
            s.Situacao = SolicitacaoOeSituacao.ConflitoVersao;
            s.Decisao = SolicitacaoOeDecisao.Confirmada;
            s.VersaoDecidida = 1;
            s.ConflitoSituacao = SolicitacaoOeConflito.EmConciliacao;
        }, _s.Base.Bu2);

        const string Rota = "/api/v1/integracoes/oe/solicitacoes/100";
        Assert.Equal(HttpStatusCode.BadRequest, (await MiddlewareAsync(factory, HttpMethod.Get, Rota, null)).StatusCode);
        var consulta = await Sucesso(await MiddlewareAsync(factory, HttpMethod.Get, Rota, "BU1"), SolicitacaoOeMessages.ConsultaRealizada);
        Assert.Equal(("CONFLITO_VERSAO", 1, "CONFIRMADA", "RETIRADA_COBRANCA"), (consulta.GetProperty("situacao").GetString(),
            consulta.GetProperty("versaoDecidida").GetInt32(), consulta.GetProperty("decisao").GetString(), consulta.GetProperty("tipoOperacao").GetString()));
        Assert.Equal(ciclo, consulta.GetProperty("estadosOperacionais").GetProperty("ciclo").GetProperty("identificacao").GetProperty("id").GetInt32());
        var t2 = await Sucesso(await MiddlewareAsync(factory, HttpMethod.Get, Rota, "BU2"), SolicitacaoOeMessages.ConsultaRealizada);
        Assert.Equal("INCLUSAO_CICLO", t2.GetProperty("tipoOperacao").GetString());

        const string Conciliacoes = "/api/v1/integracoes/oe/conciliacoes";
        JsonObject Resultado(string resultado) => new()
        {
            ["numeroSolicitacao"] = "100", ["versaoDecidida"] = 1, ["versaoVigenteOe"] = 2, ["resultado"] = resultado,
            ["divergencias"] = resultado == "NAO_CONSISTENTE"
                ? new JsonArray(new JsonObject { ["campo"] = "dataImplantacao", ["valorBaseInstalada"] = "2026-06-01", ["valorProposto"] = "2026-06-05" })
                : null,
        };
        // Assinatura inválida: recusa, e o conflito não muda.
        Assert.Equal(HttpStatusCode.Unauthorized, (await MiddlewareAsync(factory, HttpMethod.Post, Conciliacoes, "BU1", Resultado("CONSISTENTE"), segredo: "x")).StatusCode);
        Assert.Equal(SolicitacaoOeConflito.EmConciliacao, (await SolicitacaoAsync(id)).ConflitoSituacao);

        // Não consistente: Pendente de regularização, e a análise mostra a data da aplicação e a proposta.
        await Sucesso(await MiddlewareAsync(factory, HttpMethod.Post, Conciliacoes, "BU1", Resultado("NAO_CONSISTENTE")), SolicitacaoOeMessages.ConciliacaoGravada);
        var analise = (await (await Admin().GetAsync($"{Fila}/{id}", Ct)).JsonAsync()).GetProperty("data");
        var divergencia = analise.GetProperty("conflito").GetProperty("divergencias")[0];
        Assert.Equal(("PENDENTE_REGULARIZACAO", "dataImplantacao", "01/06/2026", "05/06/2026"), (analise.GetProperty("conflito").GetProperty("situacao").GetString(),
            divergencia.GetProperty("campo").GetString(), divergencia.GetProperty("na_base_instalada").GetString(), divergencia.GetProperty("proposto").GetString()));
        Assert.True(analise.GetProperty("acoes").GetProperty("pode_regularizar").GetBoolean());
        // A repetição do mesmo resultado não muda nada.
        var repetida = await Sucesso(await MiddlewareAsync(factory, HttpMethod.Post, Conciliacoes, "BU1", Resultado("NAO_CONSISTENTE")), SolicitacaoOeMessages.ConciliacaoRepetida);
        Assert.True(repetida.GetProperty("repetida").GetBoolean());

        // Regularização: só consultar = 403; sem justificativa = recusa; com = Em conciliação e o evento conciliacao.regularizada.
        await factory.GrantAsync("Operador", false, true, false, false, SolicitacaoOeMessages.Module);
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1)
            .PostAsJsonAsync($"{Fila}/{id}/regularizar", new { justificativa = "x" }, Ct)).StatusCode);
        var sem = await Admin().PostAsJsonAsync($"{Fila}/{id}/regularizar", new { justificativa = "" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, sem.StatusCode);
        Assert.Equal(SolicitacaoOeConflito.PendenteRegularizacao, (await SolicitacaoAsync(id)).ConflitoSituacao);
        await Sucesso(await Admin().PostAsJsonAsync($"{Fila}/{id}/regularizar", new { justificativa = "Data corrigida na Base Instalada" }, Ct),
            SolicitacaoOeMessages.Regularizada);
        var s = await SolicitacaoAsync(id);
        Assert.Equal((SolicitacaoOeConflito.EmConciliacao, SolicitacaoOeSituacao.ConflitoVersao, _s.Base.Admin, "Data corrigida na Base Instalada"),
            (s.ConflitoSituacao, s.Situacao, s.RegularizadaPor, s.RegularizacaoJustificativa));
        Assert.Contains(await EventosAsync(), e => e.Type == SolicitacaoOeEventos.Regularizada && e.Data["justificativa"]!.GetValue<string>() == "Data corrigida na Base Instalada");

        // Consistente (no Tenant BU2): só a Nº 100 do BU2 fica Conciliada e volta a Confirmada; a do BU1 não muda.
        await Sucesso(await MiddlewareAsync(factory, HttpMethod.Post, Conciliacoes, "BU2", Resultado("CONSISTENTE")), SolicitacaoOeMessages.ConciliacaoGravada);
        var doisTenants = await SolicitacoesAsync(factory, "100");
        var bu2 = doisTenants.Single(x => x.BusinessUnitId == _s.Base.Bu2);
        Assert.Equal((SolicitacaoOeConflito.Conciliado, SolicitacaoOeSituacao.Confirmada, 1), (bu2.ConflitoSituacao, bu2.Situacao, bu2.VersaoDecidida));
        Assert.Equal(SolicitacaoOeConflito.EmConciliacao, doisTenants.Single(x => x.BusinessUnitId == _s.Base.Bu1).ConflitoSituacao);

        // Consistente no BU1: Conciliado e volta a Confirmada, a decisão da versão 1 não muda.
        await Sucesso(await MiddlewareAsync(factory, HttpMethod.Post, Conciliacoes, "BU1", Resultado("CONSISTENTE")), SolicitacaoOeMessages.ConciliacaoGravada);
        s = await SolicitacaoAsync(id);
        Assert.Equal((SolicitacaoOeConflito.Conciliado, SolicitacaoOeSituacao.Confirmada, 1, SolicitacaoOeDecisao.Confirmada),
            (s.ConflitoSituacao, s.Situacao, s.VersaoDecidida, s.Decisao));
    }
}
