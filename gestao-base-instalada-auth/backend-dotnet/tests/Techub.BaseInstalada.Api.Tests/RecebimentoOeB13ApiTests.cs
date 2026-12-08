using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using static Techub.BaseInstalada.Api.Tests.SolicitacoesOeTestData;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B13 — ABI-01 (Recebimento das Solicitações de Conciliação do OE), pelos critérios de aceite: a configuração da integração só do administrador
/// global, a credencial técnica da rota de entrada, a gravação (empresa do Tenant, situação da empresa, estrutura), a idempotência e as versões, as
/// dependências e a desistência, e a recusa por estrutura. A atomicidade da gravação com o evento (transação do SQL Server) está na suíte SqlServer.
/// </summary>
public sealed class RecebimentoOeB13ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await HabilitarAsync(factory);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonElement> Expect(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private Task<List<Domain.Auditoria.AuditLog>> AuditAsync(string action) =>
        factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync(Ct));

    private Task<int> ContarSolicitacoesAsync() => factory.WithDbAsync(db => db.SolicitacoesOe.CountAsync(Ct));

    private Task SituacaoDaEmpresaAsync(int buId, string status) =>
        factory.WithDbAsync(async db =>
        {
            (await db.BusinessUnits.SingleAsync(b => b.Id == buId, Ct)).Status = status;
            return await db.SaveChangesAsync(Ct);
        });

    // ── CA1: Habilitação ────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_administrador_global_habilita_gera_chave_e_segredo_uma_vez_e_a_trilha_nao_grava_os_valores()
    {
        _s = await factory.ResetAsync(); // sem a configuração do InitializeAsync
        await factory.GrantGlobalAdminAsync(_s.Admin);
        var admin = factory.ClientFor(_s.Admin, "admin", _s.Bu1);

        var antes = (await Expect(await admin.GetAsync("/api/v1/integracoes/oe/configuracao", Ct), HttpStatusCode.OK))
            .AssertSuccess("Configuração da integração com o OE.");
        Assert.False(antes.GetProperty("habilitada").GetBoolean());
        Assert.False(antes.GetProperty("credenciais_geradas").GetBoolean());
        Assert.Equal("02:00", antes.GetProperty("horario_estado_diario").GetString());

        var habilitada = (await Expect(await admin.PutAsync("/api/v1/integracoes/oe/configuracao",
            Http.Body("""{"habilitada":true,"horario_estado_diario":"03:30"}"""), Ct), HttpStatusCode.OK))
            .AssertSuccess(SolicitacaoOeMessages.CredenciaisGeradas);
        var chave = habilitada.GetProperty("credenciais").GetProperty("chave_acesso").GetString()!;
        var segredo = habilitada.GetProperty("credenciais").GetProperty("segredo_assinatura").GetString()!;
        Assert.StartsWith("oe_", chave, StringComparison.Ordinal);
        Assert.Equal(64, segredo.Length);
        Assert.True(habilitada.GetProperty("configuracao").GetProperty("habilitada").GetBoolean());

        // Aparecem uma vez: a consulta e a gravação seguinte não mostram de novo.
        var depois = await (await admin.GetAsync("/api/v1/integracoes/oe/configuracao", Ct)).Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain(chave, depois, StringComparison.Ordinal);
        Assert.DoesNotContain(segredo, depois, StringComparison.Ordinal);
        Assert.Contains("\"credenciais_geradas\":true", depois, StringComparison.Ordinal);
        var regravada = (await Expect(await admin.PutAsync("/api/v1/integracoes/oe/configuracao", Http.Body("""{"habilitada":true}"""), Ct),
            HttpStatusCode.OK)).AssertSuccess(SolicitacaoOeMessages.ConfiguracaoGravada);
        Assert.Equal(JsonValueKind.Null, regravada.GetProperty("credenciais").ValueKind);

        // Guardados: a chave só em SHA-256 e o segredo cifrado (nenhum dos dois em texto puro).
        var configs = await factory.WithDbAsync(db => db.SystemConfigs.Where(c => c.ConfigKey.StartsWith("OE_")).ToListAsync(Ct));
        Assert.All(configs, c => Assert.DoesNotContain(chave, c.ConfigValue, StringComparison.Ordinal));
        Assert.All(configs, c => Assert.DoesNotContain(segredo, c.ConfigValue, StringComparison.Ordinal));
        Assert.Equal(IntegracaoOeCredencial.Hash(chave), configs.Single(c => c.ConfigKey == IntegracaoOeConfiguracao.ChaveHash).ConfigValue);

        // A chamada com a chave e o segredo gerados é aceita.
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, Inclusao("10"), chave, segredo)).StatusCode);

        // Trilha da habilitação e da geração, sem os valores.
        var trilha = (await AuditAsync("alteracao_configuracao_integracao_oe")).Concat(await AuditAsync("geracao_credenciais_integracao_oe")).ToList();
        Assert.Equal(3, trilha.Count);
        Assert.All(trilha, a => Assert.DoesNotContain(chave, (a.OldValues ?? "") + a.NewValues, StringComparison.Ordinal));
        Assert.All(trilha, a => Assert.DoesNotContain(segredo, (a.OldValues ?? "") + a.NewValues, StringComparison.Ordinal));

        // Gerar de novo invalida a chave anterior.
        var novas = (await Expect(await admin.PostAsync("/api/v1/integracoes/oe/configuracao/credenciais", null, Ct), HttpStatusCode.OK))
            .AssertSuccess(SolicitacaoOeMessages.CredenciaisGeradas).GetProperty("credenciais");
        Assert.NotEqual(chave, novas.GetProperty("chave_acesso").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(factory, Inclusao("11"), chave, segredo)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, Inclusao("11"), novas.GetProperty("chave_acesso").GetString(),
            novas.GetProperty("segredo_assinatura").GetString())).StatusCode);

        // Horário inválido.
        (await Expect(await admin.PutAsync("/api/v1/integracoes/oe/configuracao", Http.Body("""{"habilitada":true,"horario_estado_diario":"24:00"}"""), Ct),
            HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", SolicitacaoOeMessages.HorarioInvalido);
    }

    [Fact]
    public async Task CA1_quem_tem_integracoes_alterar_e_nao_e_administrador_global_e_negado_com_a_trilha()
    {
        await factory.GrantAdminAsync("integracoes");
        var admin = factory.ClientFor(_s.Admin, "admin", _s.Bu1); // Administrador da empresa, não administrador global
        foreach (var resposta in new[]
                 {
                     await admin.GetAsync("/api/v1/integracoes/oe/configuracao", Ct),
                     await admin.PutAsync("/api/v1/integracoes/oe/configuracao", Http.Body("""{"habilitada":true}"""), Ct),
                     await admin.PostAsync("/api/v1/integracoes/oe/configuracao/credenciais", null, Ct),
                 })
            (await Expect(resposta, HttpStatusCode.Forbidden)).AssertError("GLOBAL_ADMIN_REQUIRED", "Acesso restrito ao administrador global.");
        Assert.Equal(3, (await AuditAsync("acesso_negado")).Count(a => a.Entity == "admin_global"));
    }

    [Fact]
    public async Task CA1_mesma_chave_e_assinatura_valem_para_os_Tenants_T1_e_T2()
    {
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, Inclusao("500", tenant: "BU1"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, Inclusao("501", tenant: "BU2", projeto: "PRJ-3"))).StatusCode);
        var gravadas = await SolicitacoesAsync(factory);
        Assert.Equal([(_s.Bu1, "500"), (_s.Bu2, "501")], gravadas.Select(s => (s.BusinessUnitId, s.NumeroSolicitacao)));
    }

    // ── CA2: Credencial ─────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_sem_chave_chave_errada_assinatura_invalida_ou_carimbo_vencido_recusa_sem_gravar_e_registra_a_tentativa()
    {
        var corpo = Inclusao("100");
        var respostas = new[]
        {
            await EnviarAsync(factory, corpo, chave: null),
            await EnviarAsync(factory, corpo, chave: "oe_outra"),
            await EnviarAsync(factory, corpo, assinatura: "sha256=" + new string('0', 64)),
            await EnviarAsync(factory, corpo, segredo: "outro-segredo"),
            await EnviarAsync(factory, corpo, carimbo: Carimbo(factory, -301)),
            await EnviarAsync(factory, corpo, carimbo: Carimbo(factory, 301)),
            await EnviarAsync(factory, corpo, semCarimbo: true),
            await EnviarAsync(factory, corpo, semAssinatura: true),
        };
        foreach (var resposta in respostas)
            (await Expect(resposta, HttpStatusCode.Unauthorized)).AssertError(SolicitacaoOeMessages.CredencialInvalidaCodigo, SolicitacaoOeMessages.CredencialInvalida);
        Assert.Equal(0, await ContarSolicitacoesAsync());

        var tentativas = await AuditAsync(SolicitacaoOeRecebimento.AcaoCredencialRecusada);
        Assert.Equal(respostas.Length, tentativas.Count);
        Assert.Contains(tentativas, t => t.OldValues!.Contains(IntegracaoOeCredencial.SemChave, StringComparison.Ordinal));
        Assert.Contains(tentativas, t => t.OldValues!.Contains(IntegracaoOeCredencial.ChaveErrada, StringComparison.Ordinal));
        Assert.Contains(tentativas, t => t.OldValues!.Contains(IntegracaoOeCredencial.AssinaturaInvalida, StringComparison.Ordinal));
        Assert.Contains(tentativas, t => t.OldValues!.Contains(IntegracaoOeCredencial.CarimboForaDoPrazo, StringComparison.Ordinal));

        // Dentro da janela (4 minutos e 59 segundos) passa.
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, corpo, carimbo: Carimbo(factory, -299))).StatusCode);
    }

    [Fact]
    public async Task CA2_integracao_desabilitada_recusa_com_a_mensagem_da_historia()
    {
        await HabilitarAsync(factory, habilitada: false);
        (await Expect(await EnviarAsync(factory, Inclusao("100")), HttpStatusCode.ServiceUnavailable))
            .AssertError(SolicitacaoOeMessages.DesabilitadaCodigo, "Integração com o OE desabilitada na aplicação de Base Instalada");
        Assert.Equal(0, await ContarSolicitacoesAsync());
    }

    // ── CA3: Gravação ───────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA3_inclusao_valida_fica_Aguardando_analise_com_itens_dados_propostos_e_a_abertura_do_OE()
    {
        var corpo = Inclusao("100", serie: "sn  novo 1");
        corpo["valoresAnterioresOe"] = new JsonObject { ["status"] = null };
        var data = (await Expect(await EnviarAsync(factory, corpo), HttpStatusCode.Created)).AssertSuccess(SolicitacaoOeMessages.Recebida);
        Assert.Equal(["numeroSolicitacao", "versao", "codigoTenant", "resultado", "situacao", "situacaoVersao", "versaoVigente", "recebidaEm", "indicadores"],
            data.Keys());
        Assert.Equal(("100", "GRAVADA", "AGUARDANDO_ANALISE", "VIGENTE"), (data.GetProperty("numeroSolicitacao").GetString(),
            data.GetProperty("resultado").GetString(), data.GetProperty("situacao").GetString(), data.GetProperty("situacaoVersao").GetString()));

        var s = Assert.Single(await SolicitacoesAsync(factory, "100"));
        Assert.Equal((_s.Bu1, SolicitacaoOeTipo.InclusaoCiclo, SolicitacaoOeSituacao.AguardandoAnalise, 1), (s.BusinessUnitId, s.TipoOperacao, s.Situacao,
            s.VersaoVigente));
        Assert.Equal(new DateTime(2026, 11, 20, 10, 0, 0), s.AbertaEm); // horário de São Paulo
        Assert.Equal(("PRJ-1", "PN-1", "SN NOVO 1", "OE-100"), (s.ProjetoCodigo, s.ModeloPartNumber, s.NumeroSerieProposto, s.IdCicloOe));
        var versao = Assert.Single(await VersoesAsync(factory, s.Id));
        Assert.Equal("sn  novo 1", JsonNode.Parse(versao.DadosPropostosJson)!["numeroSerie"]!.GetValue<string>()); // como chegou
        Assert.Contains("\"status\":null", versao.ValoresAnterioresJson, StringComparison.Ordinal);
        Assert.Contains("PRJ-1", versao.CadastrosJson, StringComparison.Ordinal);
        Assert.Equal(201, versao.RespostaStatus);
        var item = Assert.Single(await factory.WithDbAsync(db => db.SolicitacaoOeItens.Where(i => i.SolicitacaoId == s.Id).ToListAsync(Ct)));
        Assert.Equal(("OE-100", "SN NOVO 1", 1), (item.IdCicloOe, item.NumeroSerie, item.Versao));

        // Trilha do recebimento e registro em integration_logs.
        var trilha = Assert.Single(await AuditAsync(SolicitacaoOeRecebimento.AcaoTrilha));
        Assert.Equal((_s.Bu1, s.Id, "SUCCESS"), (trilha.BusinessUnitId, trilha.RecordId, trilha.Result));
        Assert.Contains("\"resultado\":\"gravada\"", trilha.NewValues, StringComparison.Ordinal);
        Assert.Contains("\"empresa\":\"BU1\"", trilha.NewValues, StringComparison.Ordinal);
        var log = Assert.Single(await factory.WithDbAsync(db => db.IntegrationLogs.Where(l => l.FlowType == SolicitacaoOeRecebimento.FlowType).ToListAsync(Ct)));
        Assert.Equal((_s.Bu1, 201, "GRAVADA", "BU1:100:1"), (log.BusinessUnitId, log.HttpStatus, log.Status, log.IdempotencyKey));
    }

    [Fact]
    public async Task CA3_Tenant_sem_empresa_e_recusado_com_a_mensagem()
    {
        (await Expect(await EnviarAsync(factory, Inclusao("100", tenant: "X9")), HttpStatusCode.UnprocessableEntity))
            .AssertError(SolicitacaoOeMessages.EmpresaNaoEncontradaCodigo, "Empresa não encontrada para o Tenant X9");
        Assert.Equal(0, await ContarSolicitacoesAsync());
        var recusa = Assert.Single(await AuditAsync(SolicitacaoOeRecebimento.AcaoTrilha));
        Assert.Equal("ERROR", recusa.Result);
        Assert.Contains("\"resultado\":\"recusada\"", recusa.NewValues, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(EmpresaStatus.Bloqueada, "Empresa Bloqueada na Base Instalada")]
    [InlineData(EmpresaStatus.Inativa, "Empresa Inativa na Base Instalada")]
    [InlineData(EmpresaStatus.Encerrada, "Empresa Encerrada na Base Instalada")]
    public async Task CA3_empresa_que_nao_esta_Ativa_recusa_com_422_EMPRESA_NAO_ATIVA_sem_gravar(string situacao, string mensagem)
    {
        await SituacaoDaEmpresaAsync(_s.Bu1, situacao);
        (await Expect(await EnviarAsync(factory, Inclusao("100")), HttpStatusCode.UnprocessableEntity))
            .AssertError(SolicitacaoOeMessages.EmpresaNaoAtivaCodigo, mensagem);
        Assert.Equal(0, await ContarSolicitacoesAsync());
        Assert.Equal(422, (await factory.WithDbAsync(db => db.IntegrationLogs.SingleAsync(Ct))).HttpStatus);
    }

    [Fact]
    public async Task CA3_recusada_por_empresa_Bloqueada_e_gravada_como_primeiro_recebimento_depois_da_reativacao()
    {
        await SituacaoDaEmpresaAsync(_s.Bu1, EmpresaStatus.Bloqueada);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await EnviarAsync(factory, Inclusao("100"))).StatusCode);
        await SituacaoDaEmpresaAsync(_s.Bu1, EmpresaStatus.Ativa);
        var data = (await Expect(await EnviarAsync(factory, Inclusao("100")), HttpStatusCode.Created)).AssertSuccess(SolicitacaoOeMessages.Recebida);
        Assert.Equal(("GRAVADA", "AGUARDANDO_ANALISE"), (data.GetProperty("resultado").GetString(), data.GetProperty("situacao").GetString()));
        Assert.Single(await SolicitacoesAsync(factory, "100"));
    }

    [Fact]
    public async Task CA3_devolucao_para_Devolvido_sem_o_XML_da_NF_e_recusada_com_o_campo_que_falta()
    {
        var corpo = Cabecalho("100", 1, SolicitacaoOeTipo.Devolucao, "BU1", "2026-11-20T10:00:00-03:00",
            new JsonObject
            {
                ["statusNovo"] = "DEVOLVIDO", ["motivoDevolucao"] = "Fim do contrato", ["dataDevolucao"] = "2026-11-19",
                ["nfDevolucao"] = new JsonObject { ["numero"] = "123", ["serie"] = "1", ["dataEmissao"] = "2026-11-19", ["chaveAcesso"] = new string('1', 44) },
            },
            Item("OE-1", "SN-1"));
        var erro = (await Expect(await EnviarAsync(factory, corpo), HttpStatusCode.BadRequest))
            .AssertError(SolicitacaoOeMessages.EstruturaInvalidaCodigo, SolicitacaoOeMessages.EstruturaInvalida);
        var detalhe = Assert.Single(erro.GetProperty("details").EnumerateArray());
        Assert.Equal("documentos", detalhe.GetProperty("field").GetString());
        Assert.Contains("XML da NF de devolução", detalhe.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, await ContarSolicitacoesAsync());

        // Com o XML legível, é gravada; com um XML ilegível, o campo do documento.
        corpo["documentos"] = new JsonArray(new JsonObject { ["tipo"] = "NF_DEVOLUCAO_XML", ["conteudo"] = "<nfe><x>" });
        var ilegivel = (await Expect(await EnviarAsync(factory, corpo), HttpStatusCode.BadRequest)).GetProperty("error").GetProperty("details");
        Assert.Contains(ilegivel.EnumerateArray(), d => d.GetProperty("field").GetString() == "documentos[0].conteudo");
        corpo["documentos"] = new JsonArray(new JsonObject { ["tipo"] = "NF_DEVOLUCAO_XML", ["nomeArquivo"] = "nf.xml", ["conteudo"] = "<nfeProc><NFe/></nfeProc>" });
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, corpo)).StatusCode);
    }

    [Fact]
    public async Task CA3_estrutura_confere_cabecalho_tipo_e_campos_obrigatorios_de_cada_tipo_com_todos_os_erros()
    {
        var corpo = new JsonObject
        {
            ["versao"] = 0, ["tipoOperacao"] = "INVENTADO", ["codigoTenant"] = "BU1", ["abertaEm"] = "ontem", ["itens"] = new JsonArray(),
            ["dadosPropostos"] = new JsonObject(), ["cadastros"] = new JsonObject(),
        };
        var detalhes = (await Expect(await EnviarAsync(factory, corpo), HttpStatusCode.BadRequest)).GetProperty("error").GetProperty("details")
            .EnumerateArray().Select(d => d.GetProperty("field").GetString()).ToList();
        foreach (var campo in new[] { "numeroSolicitacao", "versao", "tipoOperacao", "responsavelOe", "abertaEm", "versaoRegistradaEm", "itens" })
            Assert.Contains(campo, detalhes);

        // Campos do tipo: Inclusão em Ativo exige Contrato, loja e Data de Implantação.
        var ativo = Inclusao("100");
        ativo["dadosPropostos"]!["status"] = "ATIVO";
        var doTipo = (await Expect(await EnviarAsync(factory, ativo), HttpStatusCode.BadRequest)).GetProperty("error").GetProperty("details")
            .EnumerateArray().Select(d => d.GetProperty("field").GetString()).ToList();
        Assert.Equal(["dadosPropostos.numeroContrato", "dadosPropostos.codigoTerceiros", "dadosPropostos.dataImplantacao"], doTipo);

        // Desistência sem a solicitação relacionada e sem justificativa.
        var desistencia = Cabecalho("201", 1, SolicitacaoOeTipo.DesistenciaTrocaEndereco, "BU1", "2026-11-20T10:00:00-03:00", new JsonObject(), Item("OE-1", "SN-1"));
        var daDesistencia = (await Expect(await EnviarAsync(factory, desistencia), HttpStatusCode.BadRequest)).GetProperty("error").GetProperty("details")
            .EnumerateArray().Select(d => d.GetProperty("field").GetString()).ToList();
        Assert.Equal(["solicitacaoRelacionada", "justificativa"], daDesistencia);

        // Corpo que não é JSON.
        using var request = new HttpRequestMessage(HttpMethod.Post, Rota) { Content = Http.Body("{\"a\":1,\"a\":2}") };
        var carimbo = Carimbo(factory);
        request.Headers.Add(IntegracaoOeCabecalhos.ChaveAcesso, Chave);
        request.Headers.Add(IntegracaoOeCabecalhos.CarimboTempo, carimbo);
        request.Headers.Add(IntegracaoOeCabecalhos.Assinatura, IntegracaoOeCredencial.Assinar(carimbo, "{\"a\":1,\"a\":2}", Segredo));
        var duplicado = await Expect(await factory.CreateClient().SendAsync(request, Ct), HttpStatusCode.BadRequest);
        Assert.Equal("corpo", duplicado.GetProperty("error").GetProperty("details")[0].GetProperty("field").GetString());
        Assert.Equal(0, await ContarSolicitacoesAsync());
        Assert.Equal(4, (await factory.WithDbAsync(db => db.IntegrationLogs.Where(l => l.Status == "RECUSADA").CountAsync(Ct))));
    }

    // ── CA4: Idempotência e versões ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA4_mesma_solicitacao_e_versao_de_novo_nao_grava_segundo_registro_e_a_resposta_e_a_mesma()
    {
        var primeira = await (await EnviarAsync(factory, Inclusao("100"))).JsonAsync();
        var segunda = await EnviarAsync(factory, Inclusao("100"));
        Assert.Equal(HttpStatusCode.Created, segunda.StatusCode);
        Assert.Equal(primeira.GetProperty("data").GetRawText(), (await segunda.JsonAsync()).GetProperty("data").GetRawText());
        var s = Assert.Single(await SolicitacoesAsync(factory, "100"));
        Assert.Single(await VersoesAsync(factory, s.Id));
        Assert.Contains((await AuditAsync(SolicitacaoOeRecebimento.AcaoTrilha)).Select(a => a.NewValues!), v => v.Contains("\"resultado\":\"repetida\"", StringComparison.Ordinal));
        Assert.Equal(["GRAVADA", "REPETIDA"],
            await factory.WithDbAsync(db => db.IntegrationLogs.OrderBy(l => l.Id).Select(l => l.Status).ToListAsync(Ct)));
    }

    [Fact]
    public async Task CA4_versao_2_fica_vigente_a_1_Substituida_e_a_abertura_nao_muda_versao_atrasada_e_gravada_Substituida()
    {
        await EnviarAsync(factory, Inclusao("100", versao: 1, abertaEm: "2026-11-20T10:00:00-03:00"));
        var v2 = (await Expect(await EnviarAsync(factory, Inclusao("100", versao: 2, abertaEm: "2026-11-22T09:00:00-03:00", serie: "SN-V2")),
            HttpStatusCode.Created)).GetProperty("data");
        Assert.Equal(("VIGENTE", 2), (v2.GetProperty("situacaoVersao").GetString(), v2.GetProperty("versaoVigente").GetInt32()));
        var s = Assert.Single(await SolicitacoesAsync(factory, "100"));
        Assert.Equal((2, new DateTime(2026, 11, 20, 10, 0, 0), "SN-V2"), (s.VersaoVigente, s.AbertaEm, s.NumeroSerie));
        Assert.Equal([(1, "SUBSTITUIDA"), (2, "VIGENTE")], (await VersoesAsync(factory, s.Id)).Select(v => (v.Versao, v.SituacaoVersao)));

        // Com a versão 4 vigente, a versão 3 que chega atrasada é gravada já Substituída, e a 4 continua vigente.
        await EnviarAsync(factory, Inclusao("100", versao: 4));
        var atrasada = (await Expect(await EnviarAsync(factory, Inclusao("100", versao: 3)), HttpStatusCode.Created)).GetProperty("data");
        Assert.Equal(("SUBSTITUIDA", "GRAVADA_SUBSTITUIDA", 4), (atrasada.GetProperty("situacaoVersao").GetString(),
            atrasada.GetProperty("resultado").GetString(), atrasada.GetProperty("versaoVigente").GetInt32()));
        s = Assert.Single(await SolicitacoesAsync(factory, "100"));
        Assert.Equal(4, s.VersaoVigente);
        Assert.Equal([(1, "SUBSTITUIDA"), (2, "SUBSTITUIDA"), (3, "SUBSTITUIDA"), (4, "VIGENTE")],
            (await VersoesAsync(factory, s.Id)).Select(v => (v.Versao, v.SituacaoVersao)));
    }

    [Fact]
    public async Task CA4_versao_nova_depois_do_pedido_de_correcao_volta_a_Aguardando_analise()
    {
        await EnviarAsync(factory, Inclusao("100"));
        await AlterarAsync(factory, "100", s => s.Situacao = SolicitacaoOeSituacao.AguardandoCorrecaoOe);
        await EnviarAsync(factory, Inclusao("100", versao: 2));
        Assert.Equal(SolicitacaoOeSituacao.AguardandoAnalise, Assert.Single(await SolicitacoesAsync(factory, "100")).Situacao);
    }

    [Fact]
    public async Task CA4_versao_nova_de_solicitacao_Confirmada_fica_em_Conflito_de_versao_sem_mudar_a_decisao_e_responde_409()
    {
        await EnviarAsync(factory, Inclusao("100"));
        // Dado preparado no teste (a confirmação é da ABI-04): Confirmada na versão 1.
        await AlterarAsync(factory, "100", s =>
        {
            s.Situacao = SolicitacaoOeSituacao.Confirmada;
            s.VersaoDecidida = 1;
            s.DecididaPor = _s.Admin;
            s.DecididaEm = new DateTime(2026, 11, 21, 9, 0, 0);
        });

        var conflito = await Expect(await EnviarAsync(factory, Inclusao("100", versao: 2)), HttpStatusCode.Conflict);
        var erro = conflito.AssertError(SolicitacaoOeMessages.JaDecididaCodigo, "Solicitação já decidida na aplicação de Base Instalada");
        Assert.Equal(1, erro.GetProperty("details")[0].GetProperty("versaoDecidida").GetInt32());

        var s = Assert.Single(await SolicitacoesAsync(factory, "100"));
        Assert.Equal((SolicitacaoOeSituacao.ConflitoVersao, SolicitacaoOeConflito.EmConciliacao, 1, 2, _s.Admin),
            (s.Situacao, s.ConflitoSituacao, s.VersaoDecidida, s.VersaoVigente, s.DecididaPor));
        Assert.Equal([(1, "SUBSTITUIDA"), (2, "CONFLITO_VERSAO")], (await VersoesAsync(factory, s.Id)).Select(v => (v.Versao, v.SituacaoVersao)));

        // A repetição da versão 2 recebe o mesmo 409; nunca vira solicitação independente.
        var repetida = await Expect(await EnviarAsync(factory, Inclusao("100", versao: 2)), HttpStatusCode.Conflict);
        Assert.Equal(1, repetida.GetProperty("error").GetProperty("details")[0].GetProperty("versaoDecidida").GetInt32());
        Assert.Single(await SolicitacoesAsync(factory, "100"));
        Assert.Contains((await AuditAsync(SolicitacaoOeRecebimento.AcaoTrilha)).Select(a => a.NewValues!),
            v => v.Contains("gravada em conflito de versão", StringComparison.Ordinal));

        // Aparece na fila (padrão), com o indicador Em conciliação.
        await factory.GrantAdminAsync(SolicitacaoOeMessages.Module);
        var fila = (await (await factory.ClientFor(_s.Admin, "admin", _s.Bu1).GetAsync("/api/v1/solicitacoes-oe?modo=todas", Ct)).JsonAsync())
            .GetProperty("data");
        var linha = Assert.Single(fila.GetProperty("itens").EnumerateArray());
        Assert.Equal("CONFLITO_VERSAO", linha.GetProperty("situacao").GetString());
        Assert.Contains(linha.GetProperty("indicadores").EnumerateArray(), i => i.GetProperty("codigo").GetString() == "EM_CONCILIACAO");
    }

    // ── CA5: Dependências e desistência ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA5_dependente_de_solicitacao_nao_recebida_e_gravada_Bloqueada_por_dependencia()
    {
        var corpo = Inclusao("101");
        corpo["dependeDe"] = new JsonArray("100");
        var data = (await Expect(await EnviarAsync(factory, corpo), HttpStatusCode.Created)).GetProperty("data");
        Assert.Equal(["BLOQUEADA_DEPENDENCIA"], data.GetProperty("indicadores").EnumerateArray().Select(i => i.GetString()));
        var s = Assert.Single(await SolicitacoesAsync(factory, "101"));
        var dependencia = Assert.Single(await factory.WithDbAsync(db => db.SolicitacaoOeDependencias.Where(d => d.SolicitacaoId == s.Id).ToListAsync(Ct)));
        Assert.Equal((SolicitacaoOeDependenciaTipo.Dependencia, "100"), (dependencia.Tipo, dependencia.NumeroSolicitacao));
    }

    private static JsonObject TrocaEndereco(string numero) =>
        Cabecalho(numero, 1, SolicitacaoOeTipo.TrocaEndereco, "BU1", "2026-11-20T10:00:00-03:00",
            new JsonObject
            {
                ["codigoTerceirosDestino"] = "200/1", ["dataSaidaLocalidadeOrigem"] = "2026-11-19", ["idCicloOeDestino"] = "OE-D1",
                ["statusDestino"] = "PENDENTE",
            },
            Item("OE-O1", "SN-1", papel: "ORIGEM"),
            new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = "PRJ-1" } });

    private static JsonObject Desistencia(string numero, string relacionada)
    {
        var corpo = Cabecalho(numero, 1, SolicitacaoOeTipo.DesistenciaTrocaEndereco, "BU1", "2026-11-21T10:00:00-03:00", new JsonObject(), Item("OE-O1", "SN-1"),
            new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = "PRJ-1" } });
        corpo["solicitacaoRelacionada"] = relacionada;
        corpo["justificativa"] = "Cliente desistiu";
        return corpo;
    }

    [Fact]
    public async Task CA5_desistencia_deixa_a_Troca_de_Endereco_relacionada_Obsoleta()
    {
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, TrocaEndereco("200"))).StatusCode);
        var troca = Assert.Single(await SolicitacoesAsync(factory, "200"));
        Assert.Equal(("000200/01", false), (troca.LojaCodigoTerceiros, troca.Obsoleta));
        var desistencia = (await Expect(await EnviarAsync(factory, Desistencia("201", "200")), HttpStatusCode.Created)).GetProperty("data");
        Assert.Empty(desistencia.GetProperty("indicadores").EnumerateArray());
        Assert.True(Assert.Single(await SolicitacoesAsync(factory, "200")).Obsoleta);
    }

    [Fact]
    public async Task CA5_desistencia_antes_da_Troca_de_Endereco_fica_Bloqueada_e_a_Troca_ja_entra_Obsoleta()
    {
        var desistencia = (await Expect(await EnviarAsync(factory, Desistencia("201", "200")), HttpStatusCode.Created)).GetProperty("data");
        Assert.Equal(["BLOQUEADA_DEPENDENCIA"], desistencia.GetProperty("indicadores").EnumerateArray().Select(i => i.GetString()));
        var troca = (await Expect(await EnviarAsync(factory, TrocaEndereco("200")), HttpStatusCode.Created)).GetProperty("data");
        Assert.Equal(["OBSOLETA"], troca.GetProperty("indicadores").EnumerateArray().Select(i => i.GetString()));
        Assert.True(Assert.Single(await SolicitacoesAsync(factory, "200")).Obsoleta);

        // Na fila, a desistência deixa de estar bloqueada (a Troca de Endereço chegou) e a Troca aparece Obsoleta.
        await factory.GrantAdminAsync(SolicitacaoOeMessages.Module);
        var itens = (await (await factory.ClientFor(_s.Admin, "admin", _s.Bu1).GetAsync("/api/v1/solicitacoes-oe?modo=todas", Ct)).JsonAsync())
            .GetProperty("data").GetProperty("itens").EnumerateArray().ToDictionary(i => i.GetProperty("numero_solicitacao").GetString()!,
                i => i.GetProperty("indicadores").EnumerateArray().Select(x => x.GetProperty("codigo").GetString()).ToList());
        Assert.DoesNotContain("BLOQUEADA_DEPENDENCIA", itens["201"]);
        Assert.Contains("OBSOLETA", itens["200"]);
    }

    [Fact]
    public async Task CA5_dependente_de_solicitacao_Recusada_entra_Em_reanalise_com_o_motivo_e_o_aviso_de_reanalise()
    {
        await EnviarAsync(factory, Inclusao("300"));
        // Dado preparado no teste (a recusa é da ABI-04).
        await AlterarAsync(factory, "300", s =>
        {
            s.Situacao = SolicitacaoOeSituacao.Recusada;
            s.VersaoDecidida = 1;
            s.MotivoDecisao = "Ativo informado não corresponde ao ciclo.";
        });
        var corpo = Inclusao("302");
        corpo["dependeDe"] = new JsonArray("300");
        var data = (await Expect(await EnviarAsync(factory, corpo), HttpStatusCode.Created)).GetProperty("data");
        Assert.Equal("EM_REANALISE", data.GetProperty("situacao").GetString());
        Assert.Empty(data.GetProperty("indicadores").EnumerateArray()); // a recusada já está decidida: não bloqueia

        var recusada = Assert.Single(await SolicitacoesAsync(factory, "300"));
        var s = Assert.Single(await SolicitacoesAsync(factory, "302"));
        Assert.Equal((SolicitacaoOeSituacao.EmReanalise, "Ativo informado não corresponde ao ciclo.", recusada.Id, SolicitacaoOeResposta.AguardandoEntrega),
            (s.Situacao, s.MotivoReanalise, s.SolicitacaoRecusadaId, s.RespostaSituacao));

        // O aviso de reanálise ao OE (conciliacao.reanalise) foi registrado no outbox, sem máscara.
        var evento = Assert.Single(await factory.WithDbAsync(db => db.DomainEvents.Where(e => e.EventType == "conciliacao.reanalise").ToListAsync(Ct)));
        Assert.Equal((evento.EventId, "solicitacao_oe", (int?)s.Id), (s.RespostaEventoId, evento.AggregateType, evento.AggregateId));
        var dados = JsonNode.Parse(evento.PayloadJson)!["data"]!;
        Assert.Equal(("302", "EM_REANALISE", "Ativo informado não corresponde ao ciclo.", "300"), (dados["numeroSolicitacao"]!.GetValue<string>(),
            dados["situacao"]!.GetValue<string>(), dados["motivo"]!.GetValue<string>(), dados["solicitacaoRecusada"]!["numeroSolicitacao"]!.GetValue<string>()));
        Assert.Equal(_s.Bu1, evento.BusinessUnitId);
    }

    // ── CA6: Recusa por estrutura ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA6_versao_recusada_por_estrutura_e_gravada_quando_chega_corrigida_sem_a_resposta_da_recusa()
    {
        var invalida = Inclusao("100");
        invalida["dadosPropostos"]!.AsObject().Remove("partNumber");
        Assert.Equal(HttpStatusCode.BadRequest, (await EnviarAsync(factory, invalida)).StatusCode);
        Assert.Equal(0, await ContarSolicitacoesAsync());
        var corrigida = (await Expect(await EnviarAsync(factory, Inclusao("100")), HttpStatusCode.Created)).GetProperty("data");
        Assert.Equal(("GRAVADA", "AGUARDANDO_ANALISE"), (corrigida.GetProperty("resultado").GetString(), corrigida.GetProperty("situacao").GetString()));
    }

    [Fact]
    public async Task CA6_mesmo_Numero_e_versao_em_outro_Tenant_e_gravado_e_nao_repetido()
    {
        await EnviarAsync(factory, Inclusao("100", tenant: "BU1"));
        var t2 = (await Expect(await EnviarAsync(factory, Inclusao("100", tenant: "BU2", projeto: "PRJ-3")), HttpStatusCode.Created)).GetProperty("data");
        Assert.Equal(("GRAVADA", "BU2"), (t2.GetProperty("resultado").GetString(), t2.GetProperty("codigoTenant").GetString()));
        Assert.Equal([_s.Bu1, _s.Bu2], (await SolicitacoesAsync(factory, "100")).Select(s => s.BusinessUnitId));
    }
}
