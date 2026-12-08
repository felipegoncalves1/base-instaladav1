using System.Net;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Leituras da Base Instalada comparadas ao BaseInstaladaController/Service do Node: listagem, detalhe (histórico e versão),
/// histórico paginado, timeline, ciclos por ativo, projetos com equipamentos, visão do projeto e o lookup de ciclos substituíveis.
/// </summary>
public sealed class CiclosLeituraApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly string[] ListKeys =
    [
        "id", "business_unit_id", "ciclo_codigo", "ativo_id", "cliente_id", "projeto_id", "contrato_id", "id_pricing",
        "numero_serial_logico", "status", "status_operacional", "situacao", "monitoramento", "motivo_monitoramento", "troca_tecnica",
        "ciclo_substituto_id", "data_inicio", "data_fim", "created_at", "updated_at", "nf_saida", "parcela_total", "parcela_atual",
        "valor_amortizacao", "ativo_descricao", "numero_serie", "patrimonio", "fabricante_nome", "modelo_nome",
        // AJ-BI-01: a loja (Cliente) no lugar da Localidade.
        "cliente_razao_social", "codigo_projeto", "projeto_nome", "numero_contrato", "tipo_contrato", "cliente_nome_fantasia", "cliente_codigo_terceiros",
        "cliente_cidade", "cliente_uf", "ciclo_substituido_codigo", "ciclo_substituido_ativo_descricao", "ciclo_substituido_numero_serie",
        // Bloco B11: o Aditivo do ciclo (ABI-13) e os pontos do painel "Conferência para o OE" (ABI-10).
        "aditivo_id", "numero_aditivo", "pendencias_oe",
    ];

    private static readonly string[] DetailKeys =
    [
        "id", "business_unit_id", "ciclo_codigo", "ativo_id", "cliente_id", "projeto_id", "contrato_id", "id_pricing",
        "numero_serial_logico", "status", "status_operacional", "situacao", "monitoramento", "motivo_monitoramento", "nf_saida", "nf_saida_serie",
        "filial_saida_id", "data_nf_saida", "chave_acesso_nf_saida", "observacao_fiscal", "xml_nf", "nf_devolucao", "troca_tecnica",
        "ciclo_substituto_id", "observacao", "localizacao", "valor_amortizacao", "parcela_total", "parcela_atual", "saldo_residual", "data_inicio",
        "data_fim", "created_at", "updated_at", "ativo_descricao", "numero_serie", "patrimonio", "ativo_status", "codigo_terceiros", "fabricante_nome",
        "modelo_nome", "cliente_razao_social", "cliente_cnpj", "cliente_codigo_terceiros", "codigo_projeto", "projeto_nome", "projeto_status", "numero_contrato", "tipo_contrato",
        "contrato_status", "cliente_nome_fantasia", "cliente_cidade", "cliente_uf", "filial_saida_codigo", "filial_saida_nome",
        "filial_saida_status", "ciclo_substituido_codigo", "ciclo_substituido_ativo_descricao", "ciclo_substituido_numero_serie",
        // AJ-BI-03 (bloco B02): a NF de devolução e a filial de entrada com a situação
        "nf_devolucao_numero", "nf_devolucao_serie", "nf_devolucao_data_emissao", "nf_devolucao_chave_acesso", "nf_devolucao_xml",
        "nf_devolucao_filial_entrada_id", "nf_devolucao_filial_entrada_codigo", "nf_devolucao_filial_entrada_nome", "nf_devolucao_filial_entrada_status",
        "nf_devolucao_observacao",
        // Bloco B11: o Aditivo do ciclo (ABI-13) e a Data de Implantação (ABI-10).
        "aditivo_id", "numero_aditivo", "data_ativacao",
        // Bloco B12: a movimentação (ABI-08/ABI-09), os ciclos que nasceram deste, o substituto da troca técnica (ABI-17) e a Troca de Endereço em andamento.
        "ciclo_origem_id", "ciclo_origem_codigo", "motivo_movimentacao", "data_saida_localidade_origem", "ciclos_derivados", "substituido_por_id",
        "substituido_por_codigo", "troca_endereco", "historico", "version",
    ];

    private CicloSeed _s = null!;
    private int _c1, _c2, _c3;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        var b = _s.Base;
        _c1 = await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000001", _s.Ativo1, c =>
        {
            c.ClienteId = _s.Cliente; c.ProjetoId = b.ProjetoAtivo; c.ContratoId = b.Contrato; c.LocalidadeId = _s.Localidade; c.FilialSaidaId = _s.Filial;
            c.Status = "ATIVO"; c.ValorAmortizacao = 1500m; c.ParcelaTotal = 12; c.ParcelaAtual = 3; c.NfSaida = "NF-10"; c.IdPricing = "PRC-1";
            c.NfSaidaSerie = "7"; c.ChaveAcessoNfSaida = "3526" + new string('5', 40);
        });
        _c2 = await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000002", _s.Ativo2, c =>
        {
            c.Monitoramento = false; c.MotivoMonitoramento = "REDE"; c.LocalidadeId = _s.LocalidadeExcluida; c.TrocaTecnica = true; c.CicloSubstitutoId = _c1;
            c.DataInicio = new DateTime(2026, 7, 1);
        });
        _c3 = await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2025-000003", _s.Ativo3, c =>
        {
            c.ProjetoId = b.ProjetoInativo; c.Status = "DEVOLVIDO"; c.Situacao = "ENCERRADO"; c.DataInicio = new DateTime(2025, 3, 1);
            c.DataFim = new DateTime(2026, 2, 1);
        });
        await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000004", _s.Ativo3, c => c.DeletedAt = new DateTime(2026, 8, 1)); // excluído
        await CicloTestData.AddCicloAsync(factory, b.Bu2, "BI-2026-000005", _s.Ativo1); // outra BU
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private async Task<JsonElement> GetDataAsync(string url, string message, HttpClient? client = null)
    {
        var response = await (client ?? Admin()).GetAsync(url, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.JsonAsync()).AssertSuccess(message);
    }

    private async Task<HttpClient> AnaRestritaAsync(params int[] projetos)
    {
        await factory.GrantAsync("Operador", false, true, false, false, "base_instalada");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1, projetos);
        return factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
    }

    private static string[] Codigos(JsonElement page) =>
        page.GetProperty("data").EnumerateArray().Select(c => c.GetProperty("ciclo_codigo").GetString()!).ToArray();

    // ── Listagem ─────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Listagem_tem_as_colunas_do_Node_sim_nao_e_as_juncoes()
    {
        var page = await GetDataAsync("/api/v1/base-instalada", "Ciclos listados com sucesso.");

        Assert.Equal(["data", "total", "page", "pageSize"], page.Keys());
        Assert.Equal((3, 1, 10), (page.GetProperty("total").GetInt32(), page.GetProperty("page").GetInt32(), page.GetProperty("pageSize").GetInt32()));
        Assert.Equal(["BI-2025-000003", "BI-2026-000001", "BI-2026-000002"], Codigos(page)); // ciclo_codigo crescente
        var c1 = page.GetProperty("data")[1];
        Assert.Equal(ListKeys, c1.Keys());
        Assert.Equal(("SIM", "NAO"), (c1.GetProperty("monitoramento").GetString(), c1.GetProperty("troca_tecnica").GetString()));
        Assert.Equal("2026-06-01T03:00:00.000Z", c1.GetProperty("data_inicio").GetString());
        Assert.Equal(("Notebook 1", "Cliente Alfa", "PRJ-1", "Projeto Ativo", "CT-001"), (c1.GetProperty("ativo_descricao").GetString(),
            c1.GetProperty("cliente_razao_social").GetString(), c1.GetProperty("codigo_projeto").GetString(), c1.GetProperty("projeto_nome").GetString(),
            c1.GetProperty("numero_contrato").GetString()));
        Assert.Equal(("Sede Alfa", "000100/01", "Campinas", "SP"), (c1.GetProperty("cliente_nome_fantasia").GetString(),
            c1.GetProperty("cliente_codigo_terceiros").GetString(), c1.GetProperty("cliente_cidade").GetString(), c1.GetProperty("cliente_uf").GetString()));
        // Campos que o Node passou a selecionar em 29/11 (DECIMAL como texto, fabricante e modelo pelo ativo).
        Assert.Equal(("NF-10", 12, 3, "1500.00", "Dell", "Latitude"), (c1.GetProperty("nf_saida").GetString(), c1.GetProperty("parcela_total").GetInt32(),
            c1.GetProperty("parcela_atual").GetInt32(), c1.GetProperty("valor_amortizacao").GetString(), c1.GetProperty("fabricante_nome").GetString(),
            c1.GetProperty("modelo_nome").GetString()));

        var c2 = page.GetProperty("data")[2];
        Assert.Equal(JsonValueKind.Null, c2.GetProperty("valor_amortizacao").ValueKind);
        Assert.Equal(JsonValueKind.Null, c2.GetProperty("nf_saida").ValueKind);
        Assert.Equal(("NAO", "REDE", "SIM"), (c2.GetProperty("monitoramento").GetString(), c2.GetProperty("motivo_monitoramento").GetString(),
            c2.GetProperty("troca_tecnica").GetString()));
        Assert.Equal(JsonValueKind.Null, c2.GetProperty("cliente_nome_fantasia").ValueKind); // sem loja: a Localidade gravada não aparece (AJ-BI-01)
        Assert.Equal(("BI-2026-000001", "Notebook 1", "SN-1"), (c2.GetProperty("ciclo_substituido_codigo").GetString(),
            c2.GetProperty("ciclo_substituido_ativo_descricao").GetString(), c2.GetProperty("ciclo_substituido_numero_serie").GetString()));
    }

    [Theory]
    [InlineData("status=PENDENTE", new[] { "BI-2026-000002" })]
    [InlineData("situacao=ENCERRADO", new[] { "BI-2025-000003" })]
    [InlineData("search=alfa", new[] { "BI-2026-000001" })]
    [InlineData("search=PRJ-2", new[] { "BI-2025-000003" })]
    [InlineData("search=CT-001", new[] { "BI-2026-000001" })]
    [InlineData("numero_serie=SN-3", new[] { "BI-2025-000003" })]
    [InlineData("patrimonio=PAT", new[] { "BI-2026-000001" })]
    [InlineData("ciclo_codigo=2025", new[] { "BI-2025-000003" })]
    [InlineData("data_inicio=2026-06-15", new[] { "BI-2026-000002" })]
    [InlineData("data_fim=2026-12-31", new[] { "BI-2025-000003" })]
    [InlineData("ativo_id=abc&projeto_id=0", new[] { "BI-2025-000003", "BI-2026-000001", "BI-2026-000002" })]
    [InlineData("sort=data_inicio", new[] { "BI-2025-000003", "BI-2026-000001", "BI-2026-000002" })]
    [InlineData("sort=status", new[] { "BI-2026-000001", "BI-2025-000003", "BI-2026-000002" })]
    [InlineData("sort=invalido&pageSize=2&page=2", new[] { "BI-2026-000002" })]
    public async Task Listagem_filtra_e_ordena_como_o_Node(string query, string[] expected)
    {
        var page = await GetDataAsync($"/api/v1/base-instalada?{query}", "Ciclos listados com sucesso.");
        Assert.Equal(expected, Codigos(page));
    }

    [Fact]
    public async Task Listagem_aceita_os_filtros_fiscais_que_o_Node_passou_a_repassar()
    {
        async Task<string[]> Lista(string query) => Codigos(await GetDataAsync($"/api/v1/base-instalada?{query}", "Ciclos listados com sucesso."));

        Assert.Equal(["BI-2026-000001"], await Lista("nf_saida=nf-1"));
        Assert.Equal(["BI-2026-000001"], await Lista("nf_saida_serie=7"));
        Assert.Equal(["BI-2026-000001"], await Lista($"filial_id={_s.Filial}"));
        Assert.Equal(["BI-2026-000001"], await Lista("chave_acesso=3526"));
        Assert.Empty(await Lista("nf_saida=NF-99"));
        Assert.Empty(await Lista($"filial_id={_s.FilialInativa}"));
        // Vazio, 0 ou não numérico = sem filtro (o `if (params.x)` do Node).
        Assert.Equal(3, (await Lista("nf_saida=&filial_id=abc&chave_acesso=")).Length);
        Assert.Equal(3, (await Lista("filial_id=0")).Length);

        // ciclos-por-ativo não lê os filtros fiscais (o controller do Node não os repassa).
        var agrupado = await GetDataAsync("/api/v1/base-instalada/ciclos-por-ativo?nf_saida=NF-99", "Ativos com ciclos listados com sucesso.");
        Assert.Equal(3, agrupado.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Listagem_com_projeto_restrito_ve_os_ciclos_sem_projeto()
    {
        var ana = await AnaRestritaAsync(_s.Base.ProjetoAtivo);
        var page = await GetDataAsync("/api/v1/base-instalada", "Ciclos listados com sucesso.", ana);
        Assert.Equal(["BI-2026-000001", "BI-2026-000002"], Codigos(page)); // o do projeto inativo some
    }

    [Fact]
    public async Task Listagem_sem_projeto_permitido_responde_vazio_e_sem_permissao_403()
    {
        var semPermissao = await factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1).GetAsync("/api/v1/base-instalada", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, semPermissao.StatusCode);

        var ana = await AnaRestritaAsync();
        var page = await GetDataAsync("/api/v1/base-instalada?page=3", "Ciclos listados com sucesso.", ana);
        Assert.Equal("""{"data":[],"total":0,"page":3,"pageSize":10}""", page.GetRawText());
    }

    // ── Detalhe e histórico ──────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Detalhe_tem_decimal_como_texto_historico_e_version_por_ultimo()
    {
        await CicloTestData.AddAuditAsync(factory, _c1, "criacao_ciclo", new DateTime(2026, 6, 1, 10, 0, 0), newValues: new { status = "PENDENTE" },
            actorUserId: _s.Base.Felipe);
        await CicloTestData.AddAuditAsync(factory, _c1, "transicao_status_ciclo", new DateTime(2026, 6, 2, 9, 0, 0), new { status = "PENDENTE" },
            new { status = "ATIVO" });

        var detail = await GetDataAsync($"/api/v1/base-instalada/{_c1}", "Ciclo encontrado.");

        Assert.Equal(DetailKeys, detail.Keys());
        Assert.Equal("1500.00", detail.GetProperty("valor_amortizacao").GetString()); // DECIMAL como o mysql2 entrega
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("saldo_residual").ValueKind);
        Assert.Equal((12, 3), (detail.GetProperty("parcela_total").GetInt32(), detail.GetProperty("parcela_atual").GetInt32()));
        Assert.Equal(("Dell", "Latitude", "ATIVO"), (detail.GetProperty("fabricante_nome").GetString(), detail.GetProperty("modelo_nome").GetString(),
            detail.GetProperty("ativo_status").GetString()));
        Assert.Equal(("11222333000181", "ATIVO", "ATIVO"), (detail.GetProperty("cliente_cnpj").GetString(), detail.GetProperty("projeto_status").GetString(),
            detail.GetProperty("contrato_status").GetString()));
        Assert.Equal(("SP01", "São Paulo", "ATIVO"), (detail.GetProperty("filial_saida_codigo").GetString(), detail.GetProperty("filial_saida_nome").GetString(),
            detail.GetProperty("filial_saida_status").GetString()));
        Assert.Equal(1, detail.GetProperty("version").GetInt32()); // bloco B10 (ABI-14): a versão do ciclo começa em 1

        var historico = detail.GetProperty("historico").EnumerateArray().ToList();
        Assert.Equal(["transicao_status_ciclo", "criacao_ciclo"], historico.Select(h => h.GetProperty("action").GetString()));
        Assert.Equal(["id", "action", "result", "data_hora", "usuario", "old_values", "new_values"], historico[0].Keys());
        Assert.Equal("Sistema", historico[0].GetProperty("usuario").GetString());
        Assert.Equal("Usuário felipe.teste", historico[1].GetProperty("usuario").GetString());
        Assert.Equal("""{"status":"ATIVO"}""", historico[0].GetProperty("new_values").GetRawText()); // objeto, não texto
        Assert.Equal(JsonValueKind.Null, historico[1].GetProperty("old_values").ValueKind);
        Assert.Equal("2026-06-02T12:00:00.000Z", historico[0].GetProperty("data_hora").GetString());
    }

    [Fact]
    public async Task Detalhe_404_403_e_isolamento_por_BU()
    {
        foreach (var id in new[] { "abc", "999999" })
        {
            var response = await Admin().GetAsync($"/api/v1/base-instalada/{id}", Ct);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            (await response.JsonAsync()).AssertError("NOT_FOUND", "Ciclo não encontrado.");
        }
        var outraBu = await factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu2).GetAsync($"/api/v1/base-instalada/{_c1}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, outraBu.StatusCode);

        var ana = await AnaRestritaAsync(_s.Base.ProjetoInativo);
        var proibido = await ana.GetAsync($"/api/v1/base-instalada/{_c1}", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, proibido.StatusCode);
        (await proibido.JsonAsync()).AssertError("projeto-fora-do-contexto", "O registro é de um Projeto fora do contexto da sessão."); // AJ-BI-02 (CTX-03)
        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync($"/api/v1/base-instalada/{_c2}", Ct)).StatusCode); // sem projeto
    }

    [Fact]
    public async Task Historico_paginado_mais_recente_primeiro_ou_crescente()
    {
        for (var i = 1; i <= 3; i++)
            await CicloTestData.AddAuditAsync(factory, _c1, $"acao_{i}", new DateTime(2026, 6, i, 8, 0, 0), result: i == 2 ? "ERROR" : "SUCCESS");
        await CicloTestData.AddAuditAsync(factory, _c2, "outra", new DateTime(2026, 6, 9));

        var page = await GetDataAsync($"/api/v1/base-instalada/{_c1}/historico?pageSize=2", "Histórico do ciclo obtido com sucesso.");
        Assert.Equal(["data", "total", "page", "pageSize", "ciclo_id", "ciclo_codigo"], page.Keys());
        Assert.Equal((3, 1, 2, _c1, "BI-2026-000001"), (page.GetProperty("total").GetInt32(), page.GetProperty("page").GetInt32(),
            page.GetProperty("pageSize").GetInt32(), page.GetProperty("ciclo_id").GetInt32(), page.GetProperty("ciclo_codigo").GetString()));
        Assert.Equal(["acao_3", "acao_2"], page.GetProperty("data").EnumerateArray().Select(h => h.GetProperty("action").GetString()));
        Assert.Equal("ERROR", page.GetProperty("data")[1].GetProperty("result").GetString()); // todas as ações e resultados

        var asc = await GetDataAsync($"/api/v1/base-instalada/{_c1}/historico?sort=asc&page=2&pageSize=2", "Histórico do ciclo obtido com sucesso.");
        Assert.Equal(["acao_3"], asc.GetProperty("data").EnumerateArray().Select(h => h.GetProperty("action").GetString()));

        var missing = await Admin().GetAsync("/api/v1/base-instalada/0/historico", Ct);
        (await missing.JsonAsync()).AssertError("NOT_FOUND", "Ciclo não encontrado.");
    }

    // ── Timeline ─────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Timeline_monta_eventos_duracoes_e_resumo()
    {
        await CicloTestData.AddAuditAsync(factory, _c1, "criacao_ciclo", new DateTime(2026, 6, 1, 10, 0, 0), newValues: new { status = "PENDENTE" },
            actorUserId: _s.Base.Felipe);
        await CicloTestData.AddAuditAsync(factory, _c1, "transicao_status_ciclo", new DateTime(2026, 6, 3, 12, 30, 0), new { status = "PENDENTE" },
            new { status = "ATIVO", motivo = "ok" });
        await CicloTestData.AddAuditAsync(factory, _c1, "edicao_ciclo", new DateTime(2026, 6, 4, 8, 0, 0), new { status = "ATIVO" },
            new { valor_amortizacao = 1500, saldo_residual = (string?)null });
        await CicloTestData.AddAuditAsync(factory, _c1, "edicao_ciclo", new DateTime(2026, 6, 5, 8, 0, 0), new { status = "ATIVO" }, new { status_operacional = "BACKUP" });
        await CicloTestData.AddAuditAsync(factory, _c1, "edicao_ciclo", new DateTime(2026, 6, 6, 8, 0, 0), result: "ERROR"); // ignorado
        await CicloTestData.AddAuditAsync(factory, _c1, "acesso_negado", new DateTime(2026, 6, 7, 8, 0, 0)); // fora das ações

        var data = await GetDataAsync($"/api/v1/base-instalada/{_c1}/timeline", "Timeline do ciclo obtida com sucesso.");

        Assert.Equal(["ciclo", "timeline", "resumo"], data.Keys()); // sem "limitacao" quando há eventos
        Assert.Equal($$"""{"id":{{_c1}},"ciclo_codigo":"BI-2026-000001","status_atual":"ATIVO","situacao":"ATIVO","data_inicio":"2026-06-01","data_fim":null}""",
            data.GetProperty("ciclo").GetRawText());
        var eventos = data.GetProperty("timeline").EnumerateArray().ToList();
        Assert.Equal(["CRIACAO", "ALTERACAO_STATUS", "ALTERACAO_FINANCEIRA", "ALTERACAO_STATUS_OPERACIONAL"],
            eventos.Select(e => e.GetProperty("tipo").GetString()));
        Assert.Equal(["id", "tipo", "titulo", "descricao", "data_hora", "usuario", "status_anterior", "status_novo", "duracao_status_anterior", "metadados"],
            eventos[0].Keys());
        Assert.Equal(("evt-1", "Ciclo criado com status PENDENTE", "Usuário felipe.teste"), (eventos[0].GetProperty("id").GetString(),
            eventos[0].GetProperty("descricao").GetString(), eventos[0].GetProperty("usuario").GetString()));
        Assert.Equal("PENDENTE → ATIVO", eventos[1].GetProperty("descricao").GetString());
        Assert.Equal("""{"dias":2,"horas":2,"minutos":30,"texto":"2 dias 2h 30min"}""", eventos[1].GetProperty("duracao_status_anterior").GetRawText());
        Assert.Equal("""{"camposAlterados":["status"],"motivo":"ok"}""", eventos[1].GetProperty("metadados").GetRawText());
        Assert.Equal("Amortização: 1500, Saldo residual: removido", eventos[2].GetProperty("descricao").GetString());
        Assert.Equal("""{"valor_amortizacao":1500,"saldo_residual":null}""", eventos[2].GetProperty("metadados").GetRawText());
        Assert.Equal("→ BACKUP", eventos[3].GetProperty("descricao").GetString());
        Assert.Equal("BACKUP", eventos[3].GetProperty("status_novo").GetString());

        var resumo = data.GetProperty("resumo");
        Assert.Equal(["duracao_total", "situacao", "duracao_por_status", "periodos_status"], resumo.Keys());
        var periodos = resumo.GetProperty("periodos_status").EnumerateArray().ToList();
        Assert.Equal("""{"status":"PENDENTE","inicio":"2026-06-01T13:00:00.000Z","fim":"2026-06-03T15:30:00.000Z","vigente":false,"inicio_formatado":"01/06/2026 13:00","fim_formatado":"03/06/2026 15:30"}""",
            periodos[0].GetRawText());
        Assert.Equal(("ATIVO", true, "Vigente"), (periodos[1].GetProperty("status").GetString(), periodos[1].GetProperty("vigente").GetBoolean(),
            periodos[1].GetProperty("fim_formatado").GetString()));
        Assert.True(resumo.GetProperty("duracao_por_status")[1].GetProperty("em_aberto").GetBoolean());
    }

    [Fact]
    public async Task Timeline_sem_historico_tem_limitacao()
    {
        var data = await GetDataAsync($"/api/v1/base-instalada/{_c3}/timeline", "Timeline do ciclo obtida com sucesso.");
        Assert.Equal(["ciclo", "timeline", "resumo", "limitacao"], data.Keys());
        Assert.Equal("Histórico detalhado ainda não disponível para este ciclo.", data.GetProperty("limitacao").GetString());
        Assert.Equal(("2025-03-01", "2026-02-01"), (data.GetProperty("ciclo").GetProperty("data_inicio").GetString(),
            data.GetProperty("ciclo").GetProperty("data_fim").GetString()));
        Assert.Equal("""{"dias":337,"horas":0,"minutos":0,"texto":"337 dias"}""", data.GetProperty("resumo").GetProperty("duracao_total").GetRawText());
    }

    // ── Ciclos por ativo, projetos e visão do projeto ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Ciclos_por_ativo_agrupa_com_status_e_projeto_atuais_e_todos_os_ciclos()
    {
        await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2024-000006", _s.Ativo1, c =>
        {
            c.Status = "DEVOLVIDO"; c.Situacao = "ENCERRADO"; c.DataInicio = new DateTime(2024, 1, 1); c.ProjetoId = _s.Base.ProjetoInativo;
        });

        var page = await GetDataAsync("/api/v1/base-instalada/ciclos-por-ativo", "Ativos com ciclos listados com sucesso.");
        Assert.Equal(3, page.GetProperty("total").GetInt32());
        var grupo = page.GetProperty("data")[0];
        Assert.Equal(["ativo_id", "descricao", "numero_serie", "numero_serie_logico", "patrimonio", "status_ativo", "tipo_ativo", "fabricante", "modelo",
            "total_ciclos", "status_atual", "projeto_id_atual", "projeto_codigo_atual", "projeto_nome_atual", "ciclos"], grupo.Keys());
        Assert.Equal((_s.Ativo1, "Notebook 1", "Notebook", "Dell", "Latitude", 2), (grupo.GetProperty("ativo_id").GetInt32(),
            grupo.GetProperty("descricao").GetString(), grupo.GetProperty("tipo_ativo").GetString(), grupo.GetProperty("fabricante").GetString(),
            grupo.GetProperty("modelo").GetString(), grupo.GetProperty("total_ciclos").GetInt32()));
        Assert.Equal(("ATIVO", "PRJ-1"), (grupo.GetProperty("status_atual").GetString(), grupo.GetProperty("projeto_codigo_atual").GetString()));
        var ciclos = grupo.GetProperty("ciclos").EnumerateArray().ToList();
        Assert.Equal(["BI-2026-000001", "BI-2024-000006"], ciclos.Select(c => c.GetProperty("ciclo_codigo").GetString())); // início decrescente
        Assert.Equal(["id", "ciclo_codigo", "ativo_id", "status", "status_operacional", "situacao", "monitoramento", "troca_tecnica", "nf_saida",
            "nf_devolucao", "valor_amortizacao", "parcela_total", "parcela_atual", "saldo_residual", "data_inicio", "data_fim", "cliente_id", "projeto_id",
            "contrato_id", "ciclo_substituto_id", "observacao", "created_at", "updated_at", "cliente_razao_social", "codigo_projeto",
            "projeto_nome", "numero_contrato", "tipo_contrato", "cliente_nome_fantasia", "cliente_codigo_terceiros", "cliente_cidade", "cliente_uf",
            "ciclo_substituido_codigo", "ciclo_substituido_ativo_descricao", "ciclo_substituido_numero_serie", "aditivo_id", "numero_aditivo", "data_ativacao",
            "ciclo_origem_id", "motivo_movimentacao", "data_saida_localidade_origem"], // bloco B12 (ABI-08/ABI-09)
            ciclos[0].Keys());
        Assert.Equal(("1500.00", "SIM"), (ciclos[0].GetProperty("valor_amortizacao").GetString(), ciclos[0].GetProperty("monitoramento").GetString()));

        // Filtro escolhe os ativos; os ciclos de cada ativo vêm todos.
        var devolvidos = await GetDataAsync("/api/v1/base-instalada/ciclos-por-ativo?status=DEVOLVIDO&pageSize=1&page=2", "Ativos com ciclos listados com sucesso.");
        Assert.Equal(2, devolvidos.GetProperty("total").GetInt32());
        Assert.Equal(_s.Ativo3, devolvidos.GetProperty("data")[0].GetProperty("ativo_id").GetInt32());
        Assert.Equal("DEVOLVIDO", devolvidos.GetProperty("data")[0].GetProperty("status_atual").GetString()); // sem ciclo ATIVO: o mais recente
    }

    [Fact]
    public async Task Busca_unica_cobre_os_mesmos_campos_na_lista_no_agrupado_por_ativo_e_na_exportacao()
    {
        await factory.WithDbAsync(async db =>
        {
            var ativo = await db.Ativos.SingleAsync(a => a.Id == _s.Ativo1, Ct);
            (ativo.CodigoTerceiros, ativo.NumeroSerieLogico) = ("EXT-777", "LOG-555");
            return await db.SaveChangesAsync(Ct);
        });

        async Task<string[]> Lista(string termo) =>
            Codigos(await GetDataAsync($"/api/v1/base-instalada?search={Uri.EscapeDataString(termo)}", "Ciclos listados com sucesso."));
        async Task<int[]> Agrupado(string termo) =>
            (await GetDataAsync($"/api/v1/base-instalada/ciclos-por-ativo?search={Uri.EscapeDataString(termo)}", "Ativos com ciclos listados com sucesso."))
            .GetProperty("data").EnumerateArray().Select(g => g.GetProperty("ativo_id").GetInt32()).Order().ToArray();

        // Campos que o agrupado por ativo não olhava (loja, Projeto e Contrato) e os novos nos dois (série lógica, Código de Terceiros do Ativo,
        // modelo e fabricante).
        foreach (var (termo, ciclos, ativos) in new (string, string[], int[])[]
                 {
                     ("sede alfa", ["BI-2026-000001"], [_s.Ativo1]),       // Nome Fantasia da loja
                     ("000100", ["BI-2026-000001"], [_s.Ativo1]),          // Código de Terceiros da loja
                     ("projeto ativo", ["BI-2026-000001"], [_s.Ativo1]),   // nome do Projeto
                     ("PRJ-2", ["BI-2025-000003"], [_s.Ativo3]),           // código do Projeto
                     ("ct-001", ["BI-2026-000001"], [_s.Ativo1]),          // Contrato
                     ("log-555", ["BI-2026-000001"], [_s.Ativo1]),         // número de série lógico
                     ("ext-777", ["BI-2026-000001"], [_s.Ativo1]),         // Código de Terceiros do Ativo
                     ("monitor", ["BI-2025-000003"], [_s.Ativo3]),         // descrição do Ativo
                     ("SN-2", ["BI-2026-000002"], [_s.Ativo2]),            // número de série
                     ("dell", ["BI-2025-000003", "BI-2026-000001", "BI-2026-000002"], [_s.Ativo1, _s.Ativo2, _s.Ativo3]), // fabricante
                     ("LATITUDE", ["BI-2025-000003", "BI-2026-000001", "BI-2026-000002"], [_s.Ativo1, _s.Ativo2, _s.Ativo3]), // modelo
                     ("nada-casa", [], []),
                 })
        {
            Assert.Equal(ciclos, await Lista(termo));
            Assert.Equal(ativos.Order().ToArray(), await Agrupado(termo));
        }

        // A exportação usa a mesma busca.
        var response = await Admin().GetAsync("/api/v1/base-instalada/export?search=log-555", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var workbook = new XLWorkbook(new MemoryStream(await response.Content.ReadAsByteArrayAsync(Ct)));
        Assert.Equal(2, workbook.Worksheet(1).LastRowUsed()!.RowNumber());
        Assert.Equal("BI-2026-000001", workbook.Worksheet(1).Cell(2, 1).GetString());
    }

    [Fact]
    public async Task Projetos_ativos_conta_ciclos_nao_encerrados_com_cnpjs_e_nomes_dos_clientes()
    {
        await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000007", _s.Ativo2, c =>
        {
            c.ProjetoId = _s.Base.ProjetoAtivo; c.Status = "EM_IMPLANTACAO"; c.Monitoramento = false;
        });

        var projetos = (await GetDataAsync("/api/v1/base-instalada/projetos-ativos", "Projetos com equipamentos ativos.")).EnumerateArray().ToList();

        var projeto = Assert.Single(projetos); // o projeto inativo só tem ciclo DEVOLVIDO
        Assert.Equal(["id", "codigo_projeto", "nome_projeto", "projeto_status", "cnpjs", "clientes_nomes", "contagem"], projeto.Keys());
        Assert.Equal("""["11222333000181","22333444000172"]""", projeto.GetProperty("cnpjs").GetRawText());
        Assert.Equal("Cliente Alfa | cliente beta", projeto.GetProperty("clientes_nomes").GetString());
        // Projeto com 2 clientes vinculados: cada ciclo conta uma vez (COUNT(DISTINCT c.id) do Node desde 29/11).
        Assert.Equal("""{"pendente":0,"em_implantacao":1,"ativo":1,"em_processo_devolucao":0,"total":2}""", projeto.GetProperty("contagem").GetRawText());

        var ana = await AnaRestritaAsync(_s.Base.ProjetoInativo);
        Assert.Empty((await GetDataAsync("/api/v1/base-instalada/projetos-ativos", "Projetos com equipamentos ativos.", ana)).EnumerateArray());
    }

    [Fact]
    public async Task Visao_do_projeto_resumo_e_erros()
    {
        await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000007", _s.Ativo1, c =>
        {
            c.ProjetoId = _s.Base.ProjetoAtivo; c.Status = "EM_IMPLANTACAO"; c.Monitoramento = false;
        });

        var data = await GetDataAsync($"/api/v1/base-instalada/projetos/{_s.Base.ProjetoAtivo}/overview", "Overview do projeto carregado.");
        Assert.Equal(["project", "summary"], data.Keys());
        Assert.Equal(["id", "codigo_projeto", "nome_projeto", "status", "segmento", "data_inicio", "data_fim", "business_unit_id"],
            data.GetProperty("project").Keys());
        Assert.Equal("""{"totalAtivos":1,"totalCiclos":2,"ciclosAtivos":1,"pendentes":0,"emImplantacao":1,"emDevolucao":0,"devolvidos":0,"semMonitoramento":1,"clientes":2,"contratos":1}""",
            data.GetProperty("summary").GetRawText());

        foreach (var invalido in new[] { "abc", "0" })
        {
            var response = await Admin().GetAsync($"/api/v1/base-instalada/projetos/{invalido}/overview", Ct);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Empty((await response.JsonAsync()).AssertError("BAD_REQUEST", "ID do projeto inválido.").GetProperty("details").EnumerateArray());
        }
        var outraBu = await Admin().GetAsync($"/api/v1/base-instalada/projetos/{_s.Base.ProjetoOutraBu}/overview", Ct);
        (await outraBu.JsonAsync()).AssertError("NOT_FOUND", "Projeto não encontrado ou não pertence à BU ativa.");
        var ana = await AnaRestritaAsync(_s.Base.ProjetoInativo);
        var proibido = await ana.GetAsync($"/api/v1/base-instalada/projetos/{_s.Base.ProjetoAtivo}/overview", Ct);
        (await proibido.JsonAsync()).AssertError("projeto-fora-do-contexto", "O registro é de um Projeto fora do contexto da sessão."); // AJ-BI-02 (CTX-03)
    }

    [Fact]
    public async Task Lookup_de_ciclos_substituiveis()
    {
        // Bloco B12 (ABI-17): só os ciclos Ativos sem substituto — o BI-2026-000001 já foi substituído pelo BI-2026-000002 (Pendente, troca técnica), que
        // não está Ativo.
        Assert.Empty((await GetDataAsync("/api/v1/lookups/ciclos-substituiveis", "Lookup ciclos substituíveis.")).EnumerateArray());
        // O ciclo novo Cancelado pela desistência não conta como substituto; o ciclo Ativo sem loja também aparece.
        await factory.WithDbAsync(async db =>
        {
            var substituto = await db.BaseInstaladaCiclos.IgnoreQueryFilters().SingleAsync(c => c.Id == _c2, Ct);
            (substituto.Status, substituto.Situacao) = ("CANCELADO", "ENCERRADO");
            return await db.SaveChangesAsync(Ct);
        });
        await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000007", _s.Ativo3, c =>
        {
            c.Status = "ATIVO";
            c.ProjetoId = _s.Base.ProjetoAtivo;
        });
        var itens = (await GetDataAsync("/api/v1/lookups/ciclos-substituiveis", "Lookup ciclos substituíveis.")).EnumerateArray().ToList();
        Assert.Equal(["BI-2026-000007", "BI-2026-000001"], itens.Select(i => i.GetProperty("meta").GetProperty("ciclo_codigo").GetString()));
        Assert.Equal("BI-2026-000001 — Notebook 1 — SN: SN-1 — Cliente Alfa", itens[1].GetProperty("label").GetString());
        Assert.Equal(["ciclo_codigo", "ativo_descricao", "numero_serie", "patrimonio", "cliente_nome", "codigo_projeto", "nome_projeto", "numero_contrato",
            "loja_nome", "status", "situacao"], itens[1].GetProperty("meta").Keys());
        // AJ-BI-01: a loja (Código de Terceiros — Nome Fantasia) no lugar da Localidade; o ciclo sem loja fica sem.
        Assert.Equal("000100/01 — Sede Alfa", itens[1].GetProperty("meta").GetProperty("loja_nome").GetString());
        Assert.Equal(JsonValueKind.Null, itens[0].GetProperty("meta").GetProperty("loja_nome").ValueKind);

        var filtrado = await GetDataAsync($"/api/v1/lookups/ciclos-substituiveis?search=SN-3&ativo_id={_s.Ativo3}", "Lookup ciclos substituíveis.");
        Assert.Single(filtrado.EnumerateArray());
        var ana = await AnaRestritaAsync();
        var semAcesso = await GetDataAsync("/api/v1/lookups/ciclos-substituiveis", "Lookup ciclos substituíveis — sem acesso.", ana);
        Assert.Empty(semAcesso.EnumerateArray());
    }
}
