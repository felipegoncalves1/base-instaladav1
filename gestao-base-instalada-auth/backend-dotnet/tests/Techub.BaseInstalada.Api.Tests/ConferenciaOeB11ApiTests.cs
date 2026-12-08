using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B11 — ABI-10: campos obrigatórios por status, Data de Implantação informada, coerência das datas e o painel "Conferência para o OE" com o
/// filtro "Com pendência para o OE" (que segue a abrangência, e não o Projeto ativo). Hoje = 15/11/2026 (São Paulo).
/// </summary>
public sealed class ConferenciaOeB11ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        factory.Time.Set(new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.FromHours(-3)));
    }

    public ValueTask DisposeAsync()
    {
        factory.Time.Set(null);
        return ValueTask.CompletedTask;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private Task<int> CicloAsync(string codigo, int ativo, string status, Action<BaseInstaladaCiclo>? configure = null) =>
        CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, codigo, ativo, c =>
        {
            c.Status = status;
            c.Situacao = CicloStateMachine.SituacaoOf(status);
            c.ClienteId = _s.Cliente;
            c.ProjetoId = _s.Base.ProjetoAtivo;
            c.ContratoId = _s.Base.Contrato;
            c.DataInicio = new DateTime(2026, 1, 10);
            if (status is CicloStatus.Ativo or CicloStatus.Devolvido) c.DataAtivacao = new DateTime(2026, 3, 1);
            configure?.Invoke(c);
        });

    private async Task<string> RecusaDaTransicaoAsync(int id, object body)
    {
        var response = await Admin().PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status", body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return (await response.JsonAsync()).GetProperty("message").GetString()!;
    }

    private async Task<JsonElement> PainelAsync(int id, HttpClient? client = null)
    {
        var response = await (client ?? Admin()).GetAsync($"/api/v1/base-instalada/{id}/conferencia-oe", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.JsonAsync()).AssertSuccess("Conferência para o OE do ciclo.");
    }

    private static string[] Verificacoes(JsonElement painel) =>
        painel.GetProperty("pendencias").EnumerateArray().Select(p => p.GetProperty("verificacao").GetString()!).ToArray();

    private Task<int> AtivoSemSerieAsync() => factory.WithDbAsync(async db =>
    {
        var ativo = new Ativo { BusinessUnitId = _s.Base.Bu1, Descricao = "Sem série", Status = AtivoStatus.Ativo };
        db.Ativos.Add(ativo);
        await db.SaveChangesAsync(Ct);
        return ativo.Id;
    });

    // ── 1. Campos por status ─────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_campos_obrigatorios_por_status_de_destino()
    {
        var semContrato = await CicloAsync("BI-2026-000101", _s.Ativo1, CicloStatus.EmImplantacao, c => c.ContratoId = null);
        Assert.Equal("Contrato é obrigatório para Ativo.", await RecusaDaTransicaoAsync(semContrato, new { status = "ATIVO", data_evento = "2026-11-10" }));

        var semSerie = await CicloAsync("BI-2026-000102", await AtivoSemSerieAsync(), CicloStatus.EmImplantacao);
        Assert.Equal("Número de série do Ativo é obrigatório para Ativo.",
            await RecusaDaTransicaoAsync(semSerie, new { status = "ATIVO", data_evento = "2026-11-10" }));

        // Sem Data de Implantação: recusa, sem assumir a data de hoje.
        var completo = await CicloAsync("BI-2026-000103", _s.Ativo2, CicloStatus.EmImplantacao);
        Assert.Equal("Data de Implantação é obrigatória para Ativo.", await RecusaDaTransicaoAsync(completo, new { status = "ATIVO" }));
        Assert.Null((await CicloTestData.CicloAsync(factory, completo)).DataAtivacao);

        // Pendente com Ativo e Projeto, sem loja: a passagem a Em implantação é aceita (a loja não é exigida em Em implantação).
        var pendente = await CicloAsync("BI-2026-000104", _s.Ativo3, CicloStatus.Pendente, c => { c.ClienteId = null; c.ContratoId = null; });
        var aceita = await Admin().PostJsonAsync($"/api/v1/base-instalada/{pendente}/transicionar-status", new { status = "EM_IMPLANTACAO" });
        Assert.Equal(HttpStatusCode.OK, aceita.StatusCode);
        Assert.Equal(CicloStatus.EmImplantacao, (await CicloTestData.CicloAsync(factory, pendente)).Status);
    }

    // ── 2. Datas ─────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_coerencia_das_datas_na_passagem_inclusao_e_edicao()
    {
        var comEnvio = await CicloAsync("BI-2026-000201", _s.Ativo1, CicloStatus.EmImplantacao, c => c.DataNfSaida = new DateTime(2026, 11, 10));
        Assert.Equal("A Data de Implantação não pode ser anterior à Data de Envio.",
            await RecusaDaTransicaoAsync(comEnvio, new { status = "ATIVO", data_evento = "2026-11-09" }));
        Assert.Equal("A Data de Implantação não pode ser futura.", await RecusaDaTransicaoAsync(comEnvio, new { status = "ATIVO", data_evento = "2026-11-16" }));

        var implantado = await CicloAsync("BI-2026-000202", _s.Ativo2, CicloStatus.Ativo); // Data de Implantação 01/03/2026
        Assert.Equal("A data de saída não pode ser anterior à Data de Implantação.", await RecusaDaTransicaoAsync(implantado, new
        {
            status = "DEVOLVIDO", motivo = "fim", data_evento = "2026-02-28", nf_devolucao_numero = "1", nf_devolucao_xml = "<x/>",
        }));
        Assert.Equal("A data do encerramento não pode ser futura.",
            await RecusaDaTransicaoAsync(implantado, new { status = "ENCERRADO", motivo = "fim", data_evento = "2026-12-01" }));

        // Inclusão: a Data de Envio não futura; em Ativo, a Data de Implantação não anterior à de Envio.
        var inclusao = await Admin().PostJsonAsync("/api/v1/base-instalada", new
        {
            ativo_id = _s.Ativo3, monitoramento = "SIM", projeto_id = _s.Base.ProjetoAtivo, status = "ATIVO", cliente_id = _s.Cliente,
            contrato_id = _s.Base.Contrato, data_nf_saida = "2026-11-20", data_ativacao = "2026-11-12",
        });
        Assert.Equal(HttpStatusCode.BadRequest, inclusao.StatusCode);
        var detalhes = (await inclusao.JsonAsync()).AssertError("VALIDATION_ERROR", "A Data de Envio não pode ser futura.").GetProperty("details");
        Assert.Equal([("data_nf_saida", "A Data de Envio não pode ser futura."), ("data_ativacao", "A Data de Implantação não pode ser anterior à Data de Envio.")],
            detalhes.EnumerateArray().Select(d => (d.GetProperty("field").GetString(), d.GetProperty("message").GetString())));

        // Edição: a Data de Implantação do ciclo de Ativo em diante é corrigível (o link do painel), com as mesmas regras.
        var patch = await Admin().PatchAsync($"/api/v1/base-instalada/{implantado}", Http.Body("""{"data_ativacao":"2026-03-05"}"""), Ct);
        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        Assert.Equal(new DateTime(2026, 3, 5), (await CicloTestData.CicloAsync(factory, implantado)).DataAtivacao);
        var futura = await Admin().PatchAsync($"/api/v1/base-instalada/{implantado}", Http.Body("""{"data_ativacao":"2026-11-30"}"""), Ct);
        (await futura.JsonAsync()).AssertError("VALIDATION_ERROR", "A Data de Implantação não pode ser futura.");
        var vazia = await Admin().PatchAsync($"/api/v1/base-instalada/{implantado}", Http.Body("""{"data_ativacao":null}"""), Ct);
        (await vazia.JsonAsync()).AssertError("VALIDATION_ERROR", "Data de Implantação é obrigatória para Ativo.");
        var envioDepois = await Admin().PatchAsync($"/api/v1/base-instalada/{implantado}", Http.Body("""{"data_nf_saida":"2026-04-01"}"""), Ct);
        (await envioDepois.JsonAsync()).AssertError("VALIDATION_ERROR", "A Data de Implantação não pode ser anterior à Data de Envio.");
        var pendente = await CicloAsync("BI-2026-000203", _s.Ativo3, CicloStatus.Pendente);
        var antesDoAtivo = await Admin().PatchAsync($"/api/v1/base-instalada/{pendente}", Http.Body("""{"data_ativacao":"2026-11-01"}"""), Ct);
        (await antesDoAtivo.JsonAsync()).AssertError("VALIDATION_ERROR", "A Data de Implantação é informada na passagem a Ativo.");
    }

    // ── 3. Painel e filtro ───────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA3_painel_mostra_os_pontos_com_mensagem_e_link_para_corrigir()
    {
        // Ciclo Ativo importado sem Data de Implantação.
        var importado = await CicloAsync("BI-2026-000301", _s.Ativo1, CicloStatus.Ativo, c => c.DataAtivacao = null);
        var painel = await PainelAsync(importado);
        Assert.Equal(["ciclo_id", "ciclo_codigo", "status", "projeto_id", "projeto_codigo", "pendencias", "total"], painel.Keys());
        Assert.Equal(["Data de Implantação ausente"], Verificacoes(painel));
        var ponto = painel.GetProperty("pendencias")[0];
        Assert.Equal(["codigo", "verificacao", "mensagem", "link"], ponto.Keys());
        Assert.Equal($$"""{"tipo":"ciclo","id":{{importado}},"projeto_id":{{_s.Base.ProjetoAtivo}}}""", ponto.GetProperty("link").GetRawText());

        // Ciclo Ativo com Contrato vencido.
        await factory.WithDbAsync(async db =>
        {
            (await db.Contratos.SingleAsync(c => c.Id == _s.Base.Contrato, Ct)).DataFim = new DateTime(2026, 10, 31);
            return await db.SaveChangesAsync(Ct);
        });
        painel = await PainelAsync(importado);
        Assert.Equal(["Data de Implantação ausente", "Contrato não Ativo ou vencido"], Verificacoes(painel));
        Assert.Equal("O Contrato CT-001 venceu em 31/10/2026.", painel.GetProperty("pendencias")[1].GetProperty("mensagem").GetString());
        Assert.Equal($$"""{"tipo":"contrato","id":{{_s.Base.Contrato}},"projeto_id":null}""", painel.GetProperty("pendencias")[1].GetProperty("link").GetRawText());

        // Ciclo Ativo cuja loja não tem Código de Terceiros (com vínculo vigente).
        var semCodigo = await factory.WithDbAsync(async db =>
        {
            var loja = Cliente.Create(_s.Base.Bu1, "Rede Sem Código", "Loja Sem Código", "44555666000154", "Rua S", null, null);
            db.Clientes.Add(loja);
            await db.SaveChangesAsync(Ct);
            db.VinculosClientes.Add(VinculoCliente.Create(_s.Base.Bu1, loja.Id, _s.Base.ProjetoAtivo, null, new DateTime(2020, 1, 1), null));
            await db.SaveChangesAsync(Ct);
            return loja.Id;
        });
        var cicloSemCodigo = await CicloAsync("BI-2026-000302", _s.Ativo2, CicloStatus.Ativo, c => c.ClienteId = semCodigo);
        Assert.Contains("Loja sem Código de Terceiros", Verificacoes(await PainelAsync(cicloSemCodigo)));

        // O ciclo final não tem pendência para o OE.
        var encerrado = await CicloAsync("BI-2026-000303", _s.Ativo3, CicloStatus.Encerrado, c => c.DataAtivacao = null);
        Assert.Equal(0, (await PainelAsync(encerrado)).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task CA3_filtro_com_pendencia_mostra_os_ciclos_com_o_numero_de_pontos()
    {
        var a = await CicloAsync("BI-2026-000401", _s.Ativo1, CicloStatus.Ativo, c => c.DataAtivacao = null);           // 1 ponto
        var b = await CicloAsync("BI-2026-000402", _s.Ativo2, CicloStatus.Ativo, c => { c.DataAtivacao = null; c.ContratoId = null; }); // 2 pontos
        var c3 = await CicloAsync("BI-2026-000403", _s.AtivoInativo, CicloStatus.Pendente);                               // Ativo Baixado: 1 ponto
        await CicloAsync("BI-2026-000404", _s.Ativo3, CicloStatus.Ativo);                                                  // sem pendência

        var response = await Admin().GetAsync("/api/v1/base-instalada?pendencia_oe=1", Ct);
        var page = (await response.JsonAsync()).AssertSuccess("Ciclos listados com sucesso.");
        Assert.Equal(3, page.GetProperty("total").GetInt32());
        var linhas = page.GetProperty("data").EnumerateArray().ToDictionary(l => l.GetProperty("id").GetInt32(), l => l.GetProperty("pendencias_oe").GetInt32());
        Assert.Equal(new Dictionary<int, int> { [a] = 1, [b] = 2, [c3] = 1 }, linhas);
        // A coluna é a mesma contagem do painel.
        foreach (var (id, pontos) in linhas) Assert.Equal(pontos, (await PainelAsync(id)).GetProperty("total").GetInt32());

        // Sem o filtro, a consulta traz todos, com a coluna.
        var todos = (await (await Admin().GetAsync("/api/v1/base-instalada", Ct)).JsonAsync()).AssertSuccess("Ciclos listados com sucesso.");
        Assert.Equal(4, todos.GetProperty("total").GetInt32());
        Assert.Contains(todos.GetProperty("data").EnumerateArray(), l => l.GetProperty("pendencias_oe").GetInt32() == 0);
    }

    [Fact]
    public async Task CA3_filtro_e_painel_seguem_a_abrangencia_e_nao_o_Projeto_ativo()
    {
        var p2 = await factory.WithDbAsync(async db =>
        {
            var projeto = new Domain.Projetos.Projeto { BusinessUnitId = _s.Base.Bu1, CodigoProjeto = "PRJ-B11", NomeProjeto = "Projeto Dois" };
            db.Projetos.Add(projeto);
            await db.SaveChangesAsync(Ct);
            return projeto.Id;
        });
        var doP1 = await CicloAsync("BI-2026-000501", _s.Ativo1, CicloStatus.Ativo, c => c.DataAtivacao = null);
        var doP2 = await CicloAsync("BI-2026-000502", _s.Ativo2, CicloStatus.Ativo, c => { c.ProjetoId = p2; c.ContratoId = null; });
        await factory.GrantAsync("Operador", false, true, false, false, "base_instalada");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1, _s.Base.ProjetoAtivo, p2);
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1, _s.Base.ProjetoAtivo); // Projeto ativo P1

        async Task<int[]> IdsAsync(string query) =>
            (await (await ana.GetAsync($"/api/v1/base-instalada?{query}", Ct)).JsonAsync()).AssertSuccess("Ciclos listados com sucesso.")
                .GetProperty("data").EnumerateArray().Select(l => l.GetProperty("id").GetInt32()).Order().ToArray();

        // A tela começa o filtro de Projeto no Projeto ativo; limpo, o filtro mostra os ciclos dos dois Projetos da abrangência.
        Assert.Equal([doP1], await IdsAsync($"pendencia_oe=1&projeto_id={_s.Base.ProjetoAtivo}"));
        Assert.Equal(new[] { doP1, doP2 }.Order().ToArray(), await IdsAsync("pendencia_oe=1"));
        Assert.Equal([doP2], await IdsAsync($"pendencia_oe=1&projeto_id={p2}"));
        // Sem o filtro, a consulta continua no Projeto ativo (AJ-BI-02).
        Assert.Equal([doP1], await IdsAsync("pageSize=50"));

        // O painel do ciclo do P2 abre (abrangência); o detalhe do ciclo continua seguindo o Projeto ativo.
        Assert.Contains("Contrato ausente", Verificacoes(await PainelAsync(doP2, ana)));
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.GetAsync($"/api/v1/base-instalada/{doP2}", Ct)).StatusCode);

        // Projeto fora da abrangência: o painel recusa com 403 projeto-fora-do-contexto.
        var foraDaAbrangencia = await CicloAsync("BI-2026-000503", _s.Ativo3, CicloStatus.Pendente, c => c.ProjetoId = _s.Base.ProjetoInativo);
        var recusa = await ana.GetAsync($"/api/v1/base-instalada/{foraDaAbrangencia}/conferencia-oe", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, recusa.StatusCode);
        (await recusa.JsonAsync()).AssertError("projeto-fora-do-contexto", "O registro é de um Projeto fora do contexto da sessão.");
    }
}
