using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using static Techub.BaseInstalada.Api.Tests.SolicitacoesOeTestData;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B15 — ABI-05 (Reanálise e pedido de correção ao OE), pelos critérios de aceite: a reanálise (o motivo e o link da recusada, a confirmação como
/// na ABI-04 e a recusa com o evento), o pedido de correção (os obrigatórios, a situação e o evento, a ação só Em reanálise e a abrangência no lugar do
/// Projeto ativo) e a versão corrigida (volta a Aguardando análise com "Nova versão após correção" e a contagem de 3 dias não reinicia).
/// </summary>
public sealed class ReanaliseCorrecaoOeB15ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;
    private int _p2;
    private const string Fila = "/api/v1/solicitacoes-oe";

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        factory.Time.Set(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.FromHours(-3)));
        await factory.GrantAdminAsync(SolicitacaoOeMessages.Module);
        await HabilitarAsync(factory);
        _p2 = await factory.WithDbAsync(async db =>
        {
            var p2 = new Projeto { BusinessUnitId = _s.Base.Bu1, CodigoProjeto = "PRJ-20", NomeProjeto = "Projeto Dois", DataInicio = new DateTime(2026, 1, 1) };
            db.Projetos.Add(p2);
            await db.SaveChangesAsync(Ct);
            return p2.Id;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? projetoAtivo = null) => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1, projetoAtivo);

    private async Task<int> ReceberAsync(JsonObject corpo)
    {
        var resposta = await EnviarAsync(factory, corpo);
        Assert.True(resposta.StatusCode is HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        return (await SolicitacoesAsync(factory, corpo["numeroSolicitacao"]!.GetValue<string>())).Single().Id;
    }

    private static async Task<JsonElement> Sucesso(HttpResponseMessage resposta, string mensagem)
    {
        var corpo = await resposta.Content.ReadAsStringAsync(Ct);
        Assert.True(resposta.StatusCode == HttpStatusCode.OK, corpo);
        return JsonDocument.Parse(corpo).RootElement.Clone().AssertSuccess(mensagem);
    }

    private async Task<JsonElement> AnaliseAsync(int id, HttpClient? cliente = null)
    {
        var resposta = await (cliente ?? Admin()).GetAsync($"{Fila}/{id}", Ct);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await resposta.JsonAsync()).AssertSuccess(SolicitacaoOeMessages.AnaliseCarregada);
    }

    private Task<SolicitacaoOe> SolicitacaoAsync(int id) => factory.WithDbAsync(db => db.SolicitacoesOe.AsNoTracking().SingleAsync(s => s.Id == id, Ct));

    private Task<int> CicloAsync(string codigo, int ativo, int? projeto = null) =>
        CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, codigo, ativo, c =>
        {
            c.ProjetoId = projeto ?? _s.Base.ProjetoAtivo;
            c.ContratoId = projeto is null ? _s.Base.Contrato : null;
            c.ClienteId = _s.Cliente;
            c.Status = CicloStatus.Ativo;
            c.DataAtivacao = new DateTime(2026, 6, 1);
        });

    private static JsonObject Retirada(string numero, int ciclo, string? dependeDe = null, int versao = 1, string projeto = "PRJ-1", string data = "2026-11-19")
    {
        var corpo = Cabecalho(numero, versao, SolicitacaoOeTipo.RetiradaCobranca, "BU1", "2026-12-01T10:00:00-03:00", new JsonObject { ["dataRetirada"] = data },
            Item($"OE-{numero}", "SN-1", ciclo), new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = projeto } });
        corpo["justificativa"] = "Fim da cobrança";
        if (dependeDe is not null) corpo["dependeDe"] = new JsonArray(dependeDe);
        return corpo;
    }

    /// <summary>A nº 300 recusada e a nº 301, que dependia dela, Em reanálise (o caminho da ABI-04).</summary>
    private async Task<(int S300, int S301)> ReanaliseAsync(int? projeto = null, string projetoCodigo = "PRJ-1")
    {
        var ciclo = await CicloAsync("BI-2026-000401", _s.Ativo1, projeto);
        var s300 = await ReceberAsync(Retirada("300", ciclo, projeto: projetoCodigo));
        var s301 = await ReceberAsync(Retirada("301", ciclo, "300", projeto: projetoCodigo));
        await Sucesso(await Admin().PostAsJsonAsync($"{Fila}/{s300}/recusar", new { versao = 1, motivo = "Ciclo errado" }, Ct), SolicitacaoOeMessages.Recusada);
        Assert.Equal(SolicitacaoOeSituacao.EmReanalise, (await SolicitacaoAsync(s301)).Situacao);
        return (s300, s301);
    }

    private Task<HttpResponseMessage> PedirCorrecaoAsync(int id, object corpo, HttpClient? cliente = null) =>
        (cliente ?? Admin()).PostAsJsonAsync($"{Fila}/{id}/pedir-correcao", corpo, Ct);

    // ── CA1: Reanálise ──────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_analise_mostra_o_motivo_e_o_link_da_recusada_e_a_confirmacao_e_como_na_ABI04()
    {
        var (s300, s301) = await ReanaliseAsync();
        var a = await AnaliseAsync(s301);
        Assert.StartsWith("Depende da solicitação nº 300, recusada em ", a.GetProperty("motivo_reanalise").GetString());
        Assert.Equal(s300, a.GetProperty("solicitacao_recusada_id").GetInt32());
        // Em reanálise, a dependência recusada é alerta (o analista decide se a operação continua válida): o Confirmar fica habilitado.
        Assert.Contains(a.GetProperty("verificacoes").EnumerateArray(), v => v.GetProperty("codigo").GetString() == "DEPENDENCIA_RECUSADA"
                                                                              && v.GetProperty("resultado").GetString() == "ALERTA");
        Assert.True(a.GetProperty("pode_confirmar").GetBoolean());
        Assert.True(a.GetProperty("acoes").GetProperty("pode_pedir_correcao").GetBoolean());

        var sem = await Admin().PostAsJsonAsync($"{Fila}/{s301}/confirmar", new { versao = 1 }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, sem.StatusCode);
        (await sem.JsonAsync()).AssertError(SolicitacaoOeMessages.CienciaAlertasCodigo, SolicitacaoOeMessages.CienciaAlertas);
        await Sucesso(await Admin().PostAsJsonAsync($"{Fila}/{s301}/confirmar", new { versao = 1, ciente_alertas = true }, Ct), SolicitacaoOeMessages.Confirmada);
        var s = await SolicitacaoAsync(s301);
        Assert.Equal((SolicitacaoOeSituacao.Confirmada, SolicitacaoOeDecisao.Confirmada), (s.Situacao, s.Decisao));
        Assert.Contains(await CicloTestData.EventsAsync(factory), e => e.Type == SolicitacaoOeEventos.Confirmada && e.Data["numeroSolicitacao"]!.GetValue<string>() == "301");
    }

    [Fact]
    public async Task CA1_recusa_com_motivo_deixa_Recusada_e_registra_conciliacao_recusada()
    {
        var (_, s301) = await ReanaliseAsync();
        await Sucesso(await Admin().PostAsJsonAsync($"{Fila}/{s301}/recusar", new { versao = 1, motivo = "Operação impossível sem a 300" }, Ct),
            SolicitacaoOeMessages.Recusada);
        Assert.Equal(SolicitacaoOeSituacao.Recusada, (await SolicitacaoAsync(s301)).Situacao);
        Assert.Contains(await CicloTestData.EventsAsync(factory), e => e.Type == SolicitacaoOeEventos.Recusada && e.Data["numeroSolicitacao"]!.GetValue<string>() == "301"
                                                                        && e.Data["motivo"]!.GetValue<string>() == "Operação impossível sem a 300");
    }

    // ── CA2: Pedido de correção ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_sem_o_que_corrigir_nao_acontece_e_com_os_obrigatorios_fica_Aguardando_correcao_com_o_evento()
    {
        var (_, s301) = await ReanaliseAsync();
        var sem = await PedirCorrecaoAsync(s301, new { versao = 1, inconsistencia = "O ciclo dependia da 300" });
        Assert.Equal(HttpStatusCode.BadRequest, sem.StatusCode);
        var erro = (await sem.JsonAsync()).GetProperty("error");
        Assert.Contains(erro.GetProperty("details").EnumerateArray(), d => d.GetProperty("field").GetString() == "o_que_corrigir"
                                                                          && d.GetProperty("message").GetString() == SolicitacaoOeMessages.OQueCorrigirObrigatorio);
        Assert.Equal(SolicitacaoOeSituacao.EmReanalise, (await SolicitacaoAsync(s301)).Situacao);
        // Campo afetado que não é da solicitação: recusado.
        Assert.Equal(HttpStatusCode.BadRequest, (await PedirCorrecaoAsync(s301, new
        {
            versao = 1, inconsistencia = "x", o_que_corrigir = "y", campos_afetados = new[] { "numeroSerieNovo" },
        })).StatusCode);

        var data = await Sucesso(await PedirCorrecaoAsync(s301, new
        {
            versao = 1, inconsistencia = "O ciclo dependia da 300", o_que_corrigir = "Informar o ciclo correto", campos_afetados = new[] { "dataRetirada" },
        }), SolicitacaoOeMessages.CorrecaoPedida);
        Assert.Equal(("AGUARDANDO_CORRECAO_OE", "AGUARDANDO_ENTREGA"), (data.GetProperty("situacao").GetString(), data.GetProperty("resposta_situacao").GetString()));
        var s = await SolicitacaoAsync(s301);
        Assert.Equal((SolicitacaoOeSituacao.AguardandoCorrecaoOe, "O ciclo dependia da 300", "Informar o ciclo correto", _s.Base.Admin),
            (s.Situacao, s.CorrecaoInconsistencia, s.CorrecaoOQueCorrigir, s.CorrecaoSolicitadaPor));
        var evento = (await CicloTestData.EventsAsync(factory)).Single(e => e.Type == SolicitacaoOeEventos.CorrecaoSolicitada).Data;
        Assert.Equal(("301", 1, "O ciclo dependia da 300", "Informar o ciclo correto", "admin"), (evento["numeroSolicitacao"]!.GetValue<string>(),
            evento["versao"]!.GetValue<int>(), evento["inconsistencia"]!.GetValue<string>(), evento["oQueCorrigir"]!.GetValue<string>(),
            evento["solicitadaPor"]!["login"]!.GetValue<string>()));
        Assert.Equal(["dataRetirada"], evento["camposAfetados"]!.AsArray().Select(c => c!.GetValue<string>()).ToList());
        Assert.Equal(s.RespostaEventoId, (await factory.WithDbAsync(db => db.DomainEvents.SingleAsync(e => e.EventType == SolicitacaoOeEventos.CorrecaoSolicitada, Ct))).EventId);

        // A análise mostra o pedido (sem "Pedir correção" de novo: a solicitação não está mais Em reanálise).
        var a = await AnaliseAsync(s301);
        Assert.Equal("Informar o ciclo correto", a.GetProperty("pedido_correcao").GetProperty("o_que_corrigir").GetString());
        Assert.False(a.GetProperty("acoes").GetProperty("pode_pedir_correcao").GetBoolean());
        Assert.Contains(a.GetProperty("historico").EnumerateArray(), h => h.GetProperty("tipo").GetString() == "correcao_solicitada_oe");
    }

    [Fact]
    public async Task CA2_Aguardando_analise_sem_reanalise_nao_oferece_o_pedido_e_a_rota_recusa()
    {
        var ciclo = await CicloAsync("BI-2026-000402", _s.Ativo1);
        var id = await ReceberAsync(Retirada("310", ciclo));
        var a = await AnaliseAsync(id);
        Assert.False(a.GetProperty("acoes").GetProperty("pode_pedir_correcao").GetBoolean());
        Assert.True(a.GetProperty("acoes").GetProperty("pode_decidir").GetBoolean());
        var recusada = await PedirCorrecaoAsync(id, new { versao = 1, inconsistencia = "x", o_que_corrigir = "y" });
        Assert.Equal(HttpStatusCode.Conflict, recusada.StatusCode);
        (await recusada.JsonAsync()).AssertError(SolicitacaoOeMessages.PedidoCorrecaoCodigo, SolicitacaoOeMessages.PedidoCorrecaoSoEmReanalise);
        Assert.Equal(SolicitacaoOeSituacao.AguardandoAnalise, (await SolicitacaoAsync(id)).Situacao);

        // Só consultar: 403 com a negação.
        await factory.GrantAsync("Operador", false, true, false, false, SolicitacaoOeMessages.Module);
        Assert.Equal(HttpStatusCode.Forbidden, (await PedirCorrecaoAsync(id, new { versao = 1 }, factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1))).StatusCode);
    }

    [Fact]
    public async Task CA2_Projeto_ativo_P1_e_a_301_do_P2_da_abrangencia_o_pedido_e_gravado()
    {
        var (_, s301) = await ReanaliseAsync(_p2, "PRJ-20");
        await Sucesso(await PedirCorrecaoAsync(s301, new { versao = 1, inconsistencia = "Dependia da 300", o_que_corrigir = "Corrigir o ciclo" },
            Admin(_s.Base.ProjetoAtivo)), SolicitacaoOeMessages.CorrecaoPedida);
        Assert.Equal(SolicitacaoOeSituacao.AguardandoCorrecaoOe, (await SolicitacaoAsync(s301)).Situacao);
    }

    // ── CA3: Versão corrigida ───────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA3_a_versao_2_volta_a_Aguardando_analise_com_nova_versao_apos_correcao_e_continua_Atrasada()
    {
        var (_, s301) = await ReanaliseAsync();
        await Sucesso(await PedirCorrecaoAsync(s301, new { versao = 1, inconsistencia = "Dependia da 300", o_que_corrigir = "Corrigir" }),
            SolicitacaoOeMessages.CorrecaoPedida);
        var abertaEm = (await SolicitacaoAsync(s301)).AbertaEm;
        var ciclo = (await SolicitacaoAsync(s301)).CicloId!.Value;

        // A versão 2 chega (aberta no OE há 6 dias — mais de 3): volta a Aguardando análise, com o indicador, a v1 Substituída e a abertura igual.
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, Retirada("301", ciclo, versao: 2, data: "2026-11-20"))).StatusCode);
        var s = await SolicitacaoAsync(s301);
        Assert.Equal((SolicitacaoOeSituacao.AguardandoAnalise, true, 2, abertaEm), (s.Situacao, s.NovaVersaoAposCorrecao, s.VersaoVigente, s.AbertaEm));
        var versoes = await VersoesAsync(factory, s301);
        Assert.Equal(SolicitacaoOeVersaoSituacao.Substituida, versoes.Single(v => v.Versao == 1).SituacaoVersao);

        var a = await AnaliseAsync(s301);
        var indicadores = a.GetProperty("indicadores").EnumerateArray().Select(i => i.GetProperty("codigo").GetString()).ToList();
        Assert.Contains("NOVA_VERSAO_APOS_CORRECAO", indicadores);
        Assert.Contains("ATRASADA", indicadores);
        // O pedido e a reanálise continuam no histórico.
        Assert.NotNull(a.GetProperty("pedido_correcao").GetProperty("inconsistencia").GetString());
        Assert.Contains(a.GetProperty("historico").EnumerateArray(), h => h.GetProperty("tipo").GetString() == "reanalise_solicitacao_oe");
        var fila = (await (await Admin().GetAsync($"{Fila}?modo=todas&indicador=NOVA_VERSAO_APOS_CORRECAO", Ct)).JsonAsync()).GetProperty("data").GetProperty("itens");
        Assert.Equal(["301"], fila.EnumerateArray().Select(i => i.GetProperty("numero_solicitacao").GetString()).ToList());
    }
}
