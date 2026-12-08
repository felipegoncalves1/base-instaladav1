using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B10 — ABI-14 (evento gravado na transação da operação e versão do ciclo) e AJ-ABI-01 (Código do Produto do Modelo nas mensagens ao Novo OE),
/// pelos critérios de aceite. O "desfeito por erro posterior na mesma transação" (CA1, 2º cenário) precisa de transação de verdade: está na suíte em SQL
/// Server real (<c>EventosCodigosB10Tests</c>). Os webhooks 200/409 (CA3) estão nos testes do Worker.
/// </summary>
public sealed class EventosVersaoB10ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;

    public async ValueTask InitializeAsync() => _s = await CicloTestData.SeedAsync(factory);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private HttpClient Felipe() => factory.ClientFor(_s.Base.Felipe, "felipe.teste", _s.Base.Bu1);

    private Task<int> CicloAsync(string codigo, string status, Action<BaseInstaladaCiclo>? configure = null) =>
        CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, codigo, _s.Ativo1, c =>
        {
            c.Status = status;
            c.ClienteId = _s.Cliente;
            c.ProjetoId = _s.Base.ProjetoAtivo;
            c.ContratoId = _s.Base.Contrato;
            configure?.Invoke(c);
        });

    private static async Task<JsonElement> Expect(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    // ── CA1: transação ──────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_passagem_de_status_com_falha_na_gravacao_do_evento_nao_muda_o_ciclo_e_avisa_o_usuario()
    {
        var id = await CicloAsync("BI-2026-000501", CicloStatus.Ativo);
        factory.EventosFalham.Armado = true;

        var resposta = await Expect(await Admin().PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status",
            new { status = "EM_PROCESSO_DEVOLUCAO", motivo = "Fim do uso" }), HttpStatusCode.ServiceUnavailable);
        Assert.Equal(["success", "message", "code"], resposta.Keys());
        Assert.Equal(("Não foi possível registrar a operação. Tente de novo.", "OPERACAO_NAO_REGISTRADA"),
            (resposta.GetProperty("message").GetString(), resposta.GetProperty("code").GetString()));

        var ciclo = await CicloTestData.CicloAsync(factory, id);
        Assert.Equal((CicloStatus.Ativo, 1, (string?)null), (ciclo.Status, ciclo.Version, ciclo.MotivoDevolucao)); // nada mudou
        Assert.Empty(await CicloTestData.EventsAsync(factory));
        Assert.Empty(await factory.WithDbAsync(db => db.CicloStatusHistories.ToListAsync(Ct)));
        Assert.DoesNotContain(await CicloTestData.AuditAsync(factory), a => a.Action == "transicao_status_ciclo");

        // Na rota do envelope (edição), a mesma mensagem com 503; desarmada a falha, a mesma operação grava o ciclo e o evento juntos.
        var edicao = await Expect(await Admin().PatchAsync($"/api/v1/base-instalada/{id}", Http.Body("""{"observacao":"x"}"""), Ct),
            HttpStatusCode.ServiceUnavailable);
        edicao.AssertError("OPERACAO_NAO_REGISTRADA", "Não foi possível registrar a operação. Tente de novo.");
        Assert.Null((await CicloTestData.CicloAsync(factory, id)).Observacao);

        factory.EventosFalham.Armado = false;
        (await Expect(await Admin().PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status",
            new { status = "EM_PROCESSO_DEVOLUCAO", motivo = "Fim do uso" }), HttpStatusCode.OK)).GetProperty("success").GetBoolean();
        Assert.Equal((CicloStatus.EmProcessoDevolucao, 2), ((await CicloTestData.CicloAsync(factory, id)).Status, (await CicloTestData.CicloAsync(factory, id)).Version));
        Assert.Equal(["ciclo.status_alterado"], (await CicloTestData.EventsAsync(factory)).Select(e => e.Type));
    }

    // ── CA2: versão ─────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_alterar_a_observacao_de_um_ciclo_na_versao_4_passa_a_5_e_o_evento_leva_a_5()
    {
        var id = await CicloAsync("BI-2026-000502", CicloStatus.Pendente, c => c.Version = 4);

        (await Expect(await Admin().PatchAsync($"/api/v1/base-instalada/{id}", Http.Body("""{"observacao":"Nova observação","version":4}"""), Ct),
            HttpStatusCode.OK)).AssertSuccess("Ciclo atualizado com sucesso.");

        Assert.Equal(5, (await CicloTestData.CicloAsync(factory, id)).Version);
        var evento = Assert.Single(await CicloTestData.EventsAsync(factory));
        Assert.Equal("ciclo.alterado", evento.Type);
        Assert.Equal(5, evento.Data["estadoOperacional"]!["controle"]!["versao"]!.GetValue<int>());
        Assert.Equal("ALTERACAO", evento.Data["operacao"]!.GetValue<string>());
        // A tela recebe a versão nova no detalhe.
        Assert.Equal(5, (await (await Admin().GetAsync($"/api/v1/base-instalada/{id}", Ct)).JsonAsync()).GetProperty("data").GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task CA2_dois_usuarios_com_o_ciclo_na_versao_5_o_segundo_recebe_ciclo_alterado_e_nada_dele_e_gravado()
    {
        var id = await CicloAsync("BI-2026-000503", CicloStatus.Pendente, c => c.Version = 5);
        factory.Time.Set(new DateTimeOffset(2026, 12, 1, 17, 45, 0, TimeSpan.Zero)); // 14:45 em São Paulo

        (await Expect(await Admin().PatchAsync($"/api/v1/base-instalada/{id}", Http.Body("""{"observacao":"Do primeiro","version":5}"""), Ct),
            HttpStatusCode.OK)).AssertSuccess("Ciclo atualizado com sucesso.");
        var segundo = await Expect(await Felipe().PatchAsync($"/api/v1/base-instalada/{id}",
            Http.Body("""{"observacao":"Do segundo","localizacao":"Sala 2","version":5}"""), Ct), HttpStatusCode.Conflict);
        segundo.AssertError("CONCURRENCY_CONFLICT", "O ciclo foi alterado por Usuário admin em 01/12/2026 14:45. Recarregue antes de salvar.");

        var ciclo = await CicloTestData.CicloAsync(factory, id);
        Assert.Equal(("Do primeiro", (string?)null, 6), (ciclo.Observacao, ciclo.Localizacao, ciclo.Version));
        Assert.Single(await CicloTestData.EventsAsync(factory));

        // As outras rotas de alteração também conferem a versão carregada: a transição (fora do envelope, com o código), o encerramento e o cancelamento.
        var transicao = await Expect(await Felipe().PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status",
            new { status = "CANCELADO", motivo = "x", version = 5 }), HttpStatusCode.Conflict);
        Assert.Equal(("CONCURRENCY_CONFLICT", false), (transicao.GetProperty("code").GetString(), transicao.GetProperty("success").GetBoolean()));
        Assert.StartsWith("O ciclo foi alterado por Usuário admin em ", transicao.GetProperty("message").GetString());
        (await Expect(await Felipe().PostJsonAsync($"/api/v1/base-instalada/{id}/encerrar",
            new { motivoEncerramento = "x", version = 5 }), HttpStatusCode.Conflict)).AssertError("CONCURRENCY_CONFLICT",
            "O ciclo foi alterado por Usuário admin em 01/12/2026 14:45. Recarregue antes de salvar.");
        (await Expect(await Felipe().DeleteAsync($"/api/v1/base-instalada/{id}?version=5", Ct), HttpStatusCode.Conflict))
            .AssertError("CONCURRENCY_CONFLICT", "O ciclo foi alterado por Usuário admin em 01/12/2026 14:45. Recarregue antes de salvar.");
        Assert.Equal((CicloStatus.Pendente, 6), ((await CicloTestData.CicloAsync(factory, id)).Status, (await CicloTestData.CicloAsync(factory, id)).Version));
    }

    // ── CA4: XML e catálogo ─────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA4_XML_da_NF_so_nos_eventos_que_registram_ou_alteram_a_NF()
    {
        const string xmlDevolucao = "<nfeProc><NFe>devolucao</NFe></nfeProc>";
        const string xmlEnvio = "<nfeProc><NFe>envio</NFe></nfeProc>";
        // Ciclo com NF de devolução: a alteração da observação não leva XML (nem no estado operacional).
        var comNf = await CicloAsync("BI-2026-000504", CicloStatus.Devolvido, c =>
        {
            c.NfDevolucaoNumero = "D-1";
            c.NfDevolucaoXml = xmlDevolucao;
            c.XmlNf = xmlEnvio;
        });
        (await Expect(await Admin().PatchAsync($"/api/v1/base-instalada/{comNf}", Http.Body("""{"observacao":"só a observação"}"""), Ct),
            HttpStatusCode.OK)).AssertSuccess("Ciclo atualizado com sucesso.");
        var alteracao = Assert.Single(await CicloTestData.EventsAsync(factory));
        Assert.DoesNotContain("<nfeProc>", alteracao.Data.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal("D-1", alteracao.Data["estadoOperacional"]!["datasDocumentos"]!["nfDevolucao"]!["numero"]!.GetValue<string>()); // só número, série…

        // A passagem a Devolvido leva o XML da NF de devolução.
        var devolvendo = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000505", _s.Ativo2, c =>
        {
            c.Status = CicloStatus.EmProcessoDevolucao;
            c.MotivoDevolucao = "Fim";
        });
        (await Expect(await Admin().PostJsonAsync($"/api/v1/base-instalada/{devolvendo}/transicionar-status",
            new { status = "DEVOLVIDO", motivo = "Fim", nf_devolucao_numero = "D-2", nf_devolucao_xml = xmlDevolucao, data_evento = "2026-11-30" }),
            HttpStatusCode.OK)).GetProperty("success").GetBoolean();
        var devolvido = (await CicloTestData.EventsAsync(factory)).Last();
        Assert.Equal("ciclo.status_alterado", devolvido.Type);
        Assert.Equal(xmlDevolucao, devolvido.Data["nfDevolucaoXml"]!.GetValue<string>());
        Assert.Null(devolvido.Data["xmlNf"]);
        Assert.Equal(("2026-11-30", "D-2"), (devolvido.Data["dataEfetiva"]!.GetValue<string>(),
            devolvido.Data["estadoOperacional"]!["datasDocumentos"]!["nfDevolucao"]!["numero"]!.GetValue<string>()));
        // O estado operacional nunca leva o XML.
        Assert.DoesNotContain("<nfeProc>", devolvido.Data["estadoOperacional"]!.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CA4_catalogo_do_formulario_de_assinatura_sem_os_tipos_de_ciclo_retirados_e_com_os_do_estado_diario()
    {
        await factory.GrantAdminAsync("webhook_events");
        var catalogo = (await (await Admin().GetAsync("/api/v1/webhooks/event-catalog", Ct)).JsonAsync()).GetProperty("data")
            .EnumerateArray().Select(e => e.GetProperty("eventType").GetString()).ToList();
        Assert.DoesNotContain("ciclo.ativado", catalogo);
        Assert.DoesNotContain("ciclo.pendente_criado", catalogo);
        Assert.DoesNotContain("ciclo.localidade_alterada", catalogo);
        Assert.DoesNotContain("ciclo.troca_tecnica_iniciada", catalogo);
        Assert.Contains("base_instalada.estado_ciclos", catalogo);
        Assert.Contains("base_instalada.carga_inicial", catalogo);
        Assert.Contains("ciclo.status_alterado", catalogo);
        Assert.Contains("ciclo.troca_tecnica_registrada", catalogo); // bloco B12 (ABI-17)
        Assert.Contains("conciliacao.reanalise", catalogo); // bloco B13 (ABI-01)
        Assert.Contains("conciliacao.confirmada", catalogo); // bloco B14 (ABI-04)
        Assert.Contains("conciliacao.correcao_solicitada", catalogo); // bloco B15 (ABI-05)
        Assert.Equal(59, catalogo.Count);
    }

    // ── CA5: conteúdo (e AJ-ABI-01) ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA5_e_AJ_ABI_01_passagem_a_Ativo_leva_a_operacao_o_status_anterior_e_o_estado_com_os_cadastros()
    {
        // P1 com datas, CT1 do tipo Contrato, L1 (Cliente Alfa) e o Modelo M1 com Part Number, Código do Produto, Fabricante e Tecnologia.
        await factory.WithDbAsync(async db =>
        {
            var projeto = await db.Projetos.SingleAsync(p => p.Id == _s.Base.ProjetoAtivo, Ct);
            projeto.DataInicio = new DateTime(2026, 1, 1);
            projeto.DataFim = new DateTime(2027, 12, 31);
            var tecnologia = new Tecnologia().Preencher(_s.Base.Bu1, "Wi-Fi", null);
            db.Tecnologias.Add(tecnologia);
            await db.SaveChangesAsync(Ct);
            var ativo = await db.Ativos.SingleAsync(a => a.Id == _s.Ativo1, Ct);
            var modelo = await db.ModelosAtivo.SingleAsync(m => m.Id == ativo.ModeloId, Ct);
            modelo.PartNumber = "PN-001";
            modelo.CodigoTerceiros = "PRD-10";
            modelo.TecnologiaId = tecnologia.Id;
            var loja = await db.Clientes.SingleAsync(c => c.Id == _s.Cliente, Ct);
            loja.Numero = "100";
            loja.Bairro = "Centro";
            loja.Cep = "13010-000";
            return await db.SaveChangesAsync(Ct);
        });
        var id = await CicloAsync("BI-2026-000506", CicloStatus.EmImplantacao);

        (await Expect(await Admin().PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status",
            new { status = "ATIVO", data_evento = "2026-07-20" }), HttpStatusCode.OK)).GetProperty("success").GetBoolean();

        var evento = Assert.Single(await CicloTestData.EventsAsync(factory));
        Assert.Equal("ciclo.status_alterado", evento.Type);
        var data = evento.Data;
        Assert.Equal(("MUDANCA_STATUS", "EM_IMPLANTACAO", "ATIVO"), (data["operacao"]!.GetValue<string>(), data["statusAnterior"]!.GetValue<string>(),
            data["statusNovo"]!.GetValue<string>()));
        var estado = data["estadoOperacional"]!.AsObject();
        Assert.Equal(["identificacao", "ativo", "vinculos", "status", "datasDocumentos", "relacionamentos", "controle", "cadastros"], estado.Select(p => p.Key));
        Assert.Equal(("BI-2026-000506", "BU1"), (estado["identificacao"]!["cicloCodigo"]!.GetValue<string>(),
            estado["identificacao"]!["codigoUnidadeNegocio"]!.GetValue<string>()));
        Assert.Equal(("SN-1", "PN-001", "ATIVO"), (estado["ativo"]!["numeroSerie"]!.GetValue<string>(), estado["ativo"]!["partNumber"]!.GetValue<string>(),
            estado["ativo"]!["status"]!.GetValue<string>()));
        Assert.Equal(("PRJ-1", "CT-001", "000100/01", false), (estado["vinculos"]!["codigoProjeto"]!.GetValue<string>(),
            estado["vinculos"]!["numeroContrato"]!.GetValue<string>(), estado["vinculos"]!["loja"]!["codigoTerceiros"]!.GetValue<string>(),
            estado["vinculos"]!["loja"]!["codigoTerceirosPendente"]!.GetValue<bool>()));
        Assert.Null(estado["vinculos"]!["numeroAditivo"]); // ABI-13 (bloco B11): sem Aditivo no ciclo, vazio
        Assert.Equal(("ATIVO", "2026-07-20", 2), (estado["status"]!["status"]!.GetValue<string>(),
            estado["datasDocumentos"]!["dataImplantacao"]!.GetValue<string>(), estado["controle"]!["versao"]!.GetValue<int>()));

        var cadastros = estado["cadastros"]!;
        Assert.Equal(("Projeto Ativo", "2026-01-01", "2027-12-31"), (cadastros["projeto"]!["nome"]!.GetValue<string>(),
            cadastros["projeto"]!["dataInicio"]!.GetValue<string>(), cadastros["projeto"]!["dataFim"]!.GetValue<string>()));
        Assert.Equal(("CT-001", "CONTRATO"), (cadastros["contrato"]!["numero"]!.GetValue<string>(), cadastros["contrato"]!["tipo"]!.GetValue<string>()));
        var loja = cadastros["loja"]!;
        Assert.Equal(("000100/01", "Cliente Alfa", "Sede Alfa", "11222333000181"), (loja["codigoTerceiros"]!.GetValue<string>(),
            loja["razaoSocial"]!.GetValue<string>(), loja["nomeFantasia"]!.GetValue<string>(), loja["cnpj"]!.GetValue<string>()));
        Assert.Equal("""{"logradouro":"Rua A","numero":"100","complemento":null,"bairro":"Centro","cidade":"Campinas","uf":"SP","cep":"13010-000"}""",
            loja["endereco"]!.ToJsonString());
        var modelo = cadastros["modelo"]!.AsObject();
        Assert.Equal(("Latitude", "Dell", "Wi-Fi", "PN-001"), (modelo["nome"]!.GetValue<string>(), modelo["fabricante"]!.GetValue<string>(),
            modelo["tecnologia"]!.GetValue<string>(), modelo["partNumber"]!.GetValue<string>()));
        // AJ-ABI-01: o Código do Produto no bloco do Modelo, sem o Tipo de Ativo (o Modelo do OE não o tem).
        Assert.Equal("PRD-10", modelo["codigoProduto"]!.GetValue<string>());
        Assert.Equal(["id", "partNumber", "codigoProduto", "nome", "fabricante", "tecnologia"], modelo.Select(p => p.Key));
        Assert.Equal("Notebook 1", cadastros["ativo"]!["descricao"]!.GetValue<string>());
    }

    [Fact]
    public async Task CA5_ciclo_Pendente_de_loja_sem_Codigo_de_Terceiros_leva_o_codigo_vazio_e_a_marca_de_pendente()
    {
        // Dado preparado: a loja convertida sem Código de Terceiros (CLI-07), com Vínculo de Cliente vigente.
        var loja = await factory.WithDbAsync(async db =>
        {
            var c = Cliente.Create(_s.Base.Bu1, "Rede Sem Código", "Loja Norte", "11222333000181", "Rua N", null, null);
            db.Clientes.Add(c);
            await db.SaveChangesAsync(Ct);
            db.VinculosClientes.Add(VinculoCliente.Create(_s.Base.Bu1, c.Id, _s.Base.ProjetoAtivo, null, new DateTime(2020, 1, 1), null));
            await db.SaveChangesAsync(Ct);
            return c.Id;
        });
        var id = await CicloAsync("BI-2026-000507", CicloStatus.Pendente, c => c.ClienteId = loja);

        (await Expect(await Admin().PatchAsync($"/api/v1/base-instalada/{id}", Http.Body("""{"observacao":"x"}"""), Ct), HttpStatusCode.OK))
            .AssertSuccess("Ciclo atualizado com sucesso.");

        var estado = Assert.Single(await CicloTestData.EventsAsync(factory)).Data["estadoOperacional"]!;
        Assert.Equal("""{"codigoTerceiros":null,"codigoTerceirosPendente":true}""", estado["vinculos"]!["loja"]!.ToJsonString());
        Assert.Equal((true, true), (estado["cadastros"]!["loja"]!["codigoTerceirosPendente"]!.GetValue<bool>(),
            estado["cadastros"]!["loja"]!["codigoTerceiros"] is null));
        Assert.Equal("Loja Norte", estado["cadastros"]!["loja"]!["nomeFantasia"]!.GetValue<string>());
    }

    [Fact]
    public async Task CA5_inclusao_encerramento_e_cancelamento_levam_a_operacao_e_o_estado_na_mesma_gravacao()
    {
        // Bloco B11: a inclusão em Pendente exige o Projeto (ABI-10); o encerramento é a passagem para Encerrado e o cancelamento, para Cancelado, com
        // motivo (ABI-07).
        var criado = (await Expect(await Admin().PostJsonAsync("/api/v1/base-instalada",
            new { ativo_id = _s.Ativo2, monitoramento = "SIM", projeto_id = _s.Base.ProjetoAtivo }), HttpStatusCode.Created)).GetProperty("data").GetProperty("id").GetInt32();
        var encerrado = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000508", _s.Ativo3, c => c.Status = CicloStatus.Ativo);
        (await Expect(await Admin().PostJsonAsync($"/api/v1/base-instalada/{encerrado}/encerrar", new { motivoEncerramento = "Fim" }),
            HttpStatusCode.OK)).AssertSuccess("Ciclo encerrado com sucesso.");
        (await Expect(await Admin().DeleteAsync($"/api/v1/base-instalada/{criado}?version=1&motivo=Erro", Ct), HttpStatusCode.OK)).AssertSuccess("Ciclo cancelado com sucesso.");

        var eventos = await CicloTestData.EventsAsync(factory);
        Assert.Equal(["ciclo.criado", "ciclo.encerrado", "ciclo.cancelado"], eventos.Select(e => e.Type));
        Assert.Equal(["INCLUSAO", "MUDANCA_STATUS", "MUDANCA_STATUS"], eventos.Select(e => e.Data["operacao"]!.GetValue<string>()));
        Assert.Equal([1, 2, 2], eventos.Select(e => e.Data["estadoOperacional"]!["controle"]!["versao"]!.GetValue<int>()));
        Assert.Equal(("ATIVO", "PENDENTE"), (eventos[1].Data["statusAnterior"]!.GetValue<string>(), eventos[2].Data["statusAnterior"]!.GetValue<string>()));
        Assert.Equal(("Fim", "CANCELADO"), (eventos[1].Data["estadoOperacional"]!["datasDocumentos"]!["motivoEncerramento"]!.GetValue<string>(),
            eventos[2].Data["estadoOperacional"]!["status"]!["status"]!.GetValue<string>()));
        // A hora real da operação no envelope (occurredAt) e a última mudança de status no estado.
        Assert.NotNull(eventos[1].Data["estadoOperacional"]!["status"]!["ultimaMudancaStatusEm"]);
    }
}
