using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.PendenciasIntegracao;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Webhooks;
using static Techub.BaseInstalada.Api.Tests.SolicitacoesOeTestData;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B15 — ABI-16 (Pendências de integração da aplicação), pelos critérios de aceite: as entregas com falha (a resposta ao OE esgotada, com o
/// ciclo, as tentativas e o último erro; Reenviar; a aba some sem <c>webhook_events</c> consultar), a ciência (observação obrigatória; o item sai da
/// lista padrão e aparece no filtro "Com ciência"), as recusas no recebimento e as importações com erro, os contadores e a abrangência (o filtro de
/// Projeto, os "Projetos selecionados" e o item sem Projeto só para quem vê todos).
/// </summary>
public sealed class PendenciasIntegracaoB15ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;
    private int _p2;
    private int _assinatura;
    private const string Rota = "/api/v1/integracoes/pendencias";

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        await factory.GrantAdminAsync(SolicitacaoOeMessages.Module, "webhook_events", "eventos_dominio", "integracoes");
        await HabilitarAsync(factory);
        (_p2, _assinatura) = await factory.WithDbAsync(async db =>
        {
            var p2 = new Projeto { BusinessUnitId = _s.Base.Bu1, CodigoProjeto = "PRJ-20", NomeProjeto = "Projeto Dois", DataInicio = new DateTime(2026, 1, 1) };
            db.Projetos.Add(p2);
            var assinatura = new WebhookSubscription
            {
                BusinessUnitId = _s.Base.Bu1, Name = "Middleware", EventType = "*", TargetUrl = "https://middleware.exemplo/bi", SecretEncrypted = "x",
            };
            db.WebhookSubscriptions.Add(assinatura);
            await db.SaveChangesAsync(Ct);
            return (p2.Id, assinatura.Id);
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? projetoAtivo = null) => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1, projetoAtivo);

    private static async Task<JsonElement> Dados(HttpResponseMessage resposta)
    {
        var corpo = await resposta.Content.ReadAsStringAsync(Ct);
        Assert.True(resposta.StatusCode == HttpStatusCode.OK, corpo);
        return JsonDocument.Parse(corpo).RootElement.GetProperty("data").Clone();
    }

    private static List<int> Ids(JsonElement lista) => lista.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetInt32()).ToList();

    private Task<int> CicloAsync(string codigo, int projeto) =>
        CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, codigo, _s.Ativo1, c =>
        {
            c.ProjetoId = projeto;
            c.Status = CicloStatus.Ativo;
            c.DataAtivacao = new DateTime(2026, 6, 1);
        });

    /// <summary>Um evento de domínio (do ciclo, se informado) gravado direto, com a situação.</summary>
    private Task<int> EventoAsync(string tipo, int? ciclo, string status = "RECORDED", string? erro = null) =>
        factory.WithDbAsync(async db =>
        {
            var e = new DomainEvent
            {
                EventId = Guid.NewGuid().ToString(), EventType = tipo, AggregateType = ciclo is null ? "base_instalada" : "ciclo", AggregateId = ciclo,
                BusinessUnitId = _s.Base.Bu1, CicloId = ciclo, PayloadJson = """{"data":{}}""", MetadataJson = "{}", Status = status, ErrorMessage = erro,
                OccurredAt = new DateTime(2026, 12, 1, 10, 0, 0),
            };
            db.DomainEvents.Add(e);
            await db.SaveChangesAsync(Ct);
            return e.Id;
        });

    /// <summary>A entrega do evento com falha (FAILED ou DEAD_LETTER).</summary>
    private Task<int> EntregaAsync(int eventoId, string status = "DEAD_LETTER", int tentativas = 5, string erro = "HTTP 503") =>
        factory.WithDbAsync(async db =>
        {
            var e = await db.DomainEvents.AsNoTracking().SingleAsync(x => x.Id == eventoId, Ct);
            var d = new WebhookDelivery
            {
                SubscriptionId = _assinatura, BusinessUnitId = _s.Base.Bu1, DomainEventId = e.Id, EventId = e.EventId, EventType = e.EventType, PayloadJson = "{}",
                Status = status, AttemptsCount = tentativas, LastError = erro, IdempotencyKey = $"{e.EventId}_{_assinatura}",
            };
            db.WebhookDeliveries.Add(d);
            await db.SaveChangesAsync(Ct);
            return d.Id;
        });

    // ── CA1: Entregas ───────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_entrega_esgotada_da_conciliacao_confirmada_aparece_com_o_ciclo_e_reenviar_volta_a_fila_e_sem_permissao_a_aba_some()
    {
        // A resposta ao OE de uma solicitação confirmada (o caminho da ABI-04).
        var ciclo = await CicloAsync("BI-2026-000501", _s.Base.ProjetoAtivo);
        var corpo = Cabecalho("800", 1, SolicitacaoOeTipo.RetiradaCobranca, "BU1", "2026-11-20T10:00:00-03:00", new JsonObject { ["dataRetirada"] = "2026-11-19" },
            Item("OE-800", "SN-1", ciclo), new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = "PRJ-1" } });
        corpo["justificativa"] = "Fim";
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, corpo)).StatusCode);
        var solicitacao = (await SolicitacoesAsync(factory, "800")).Single().Id;
        Assert.Equal(HttpStatusCode.OK, (await Admin().PostAsJsonAsync($"/api/v1/solicitacoes-oe/{solicitacao}/confirmar", new { versao = 1, ciente_alertas = true }, Ct))
            .StatusCode);
        var resposta = await factory.WithDbAsync(db => db.DomainEvents.AsNoTracking().SingleAsync(e => e.EventType == SolicitacaoOeEventos.Confirmada, Ct));
        var entrega = await EntregaAsync(resposta.Id, tentativas: 5, erro: "HTTP 503");

        var aba = await Dados(await Admin().GetAsync($"{Rota}/entregas", Ct));
        var item = aba.GetProperty("itens").EnumerateArray().Single();
        Assert.Equal((entrega, "conciliacao.confirmada", "BI-2026-000501", 5, "HTTP 503", "800"), (item.GetProperty("id").GetInt32(),
            item.GetProperty("event_type").GetString(), item.GetProperty("ciclo_codigo").GetString(), item.GetProperty("tentativas").GetInt32(),
            item.GetProperty("ultimo_erro").GetString(), item.GetProperty("numero_solicitacao").GetString()));

        // Reenviar (a rota dos webhooks): a entrega volta à fila de envio e sai da aba.
        Assert.Equal(HttpStatusCode.OK, (await Admin().PostAsync($"/api/v1/webhooks/deliveries/{entrega}/retry", null, Ct)).StatusCode);
        Assert.Equal("PENDING", await factory.WithDbAsync(db => db.WebhookDeliveries.Where(d => d.Id == entrega).Select(d => d.Status).SingleAsync(Ct)));
        Assert.Empty(Ids(await Dados(await Admin().GetAsync($"{Rota}/entregas", Ct))));

        // Sem webhook_events consultar: a aba Entregas com falha não aparece (o contador é nulo) e a rota nega.
        await factory.GrantAsync("Operador", false, true, false, false, "eventos_dominio");
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        var resumo = await Dados(await ana.GetAsync($"{Rota}/resumo", Ct));
        Assert.Equal(JsonValueKind.Null, resumo.GetProperty("contadores").GetProperty("entregas").ValueKind);
        Assert.Equal(0, resumo.GetProperty("contadores").GetProperty("eventos").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.GetAsync($"{Rota}/entregas", Ct)).StatusCode);
    }

    // ── CA2: Ciência ────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_ciencia_sem_observacao_e_recusada_e_com_observacao_o_item_sai_da_lista_padrao_e_aparece_em_Com_ciencia()
    {
        var ciclo = await CicloAsync("BI-2026-000502", _s.Base.ProjetoAtivo);
        var evento = await EventoAsync("ciclo.alterado", ciclo, "ERROR", "Falha ao montar a entrega");
        Assert.Equal([evento], Ids(await Dados(await Admin().GetAsync($"{Rota}/eventos", Ct))));

        var sem = await Admin().PostAsJsonAsync($"{Rota}/eventos/{evento}/ciencia", new { observacao = "  " }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, sem.StatusCode);
        (await sem.JsonAsync()).AssertError("VALIDATION_ERROR", PendenciasIntegracaoMessages.ObservacaoObrigatoria);
        Assert.Equal([evento], Ids(await Dados(await Admin().GetAsync($"{Rota}/eventos", Ct))));

        var com = await Dados(await Admin().PostAsJsonAsync($"{Rota}/eventos/{evento}/ciencia", new { observacao = "Evento antigo, sem efeito no OE" }, Ct));
        Assert.Equal("Evento antigo, sem efeito no OE", com.GetProperty("observacao").GetString());
        Assert.Empty(Ids(await Dados(await Admin().GetAsync($"{Rota}/eventos", Ct))));
        var comCiencia = await Dados(await Admin().GetAsync($"{Rota}/eventos?com_ciencia=true", Ct));
        var item = comCiencia.GetProperty("itens").EnumerateArray().Single();
        Assert.Equal(("Evento antigo, sem efeito no OE", "Usuário admin"), (item.GetProperty("ciencia").GetProperty("observacao").GetString(),
            item.GetProperty("ciencia").GetProperty("usuario").GetString()));
        Assert.NotEqual(JsonValueKind.Null, item.GetProperty("ciencia").GetProperty("em").ValueKind);
        // A ciência não reenvia nem apaga: o evento continua com erro; a segunda ciência é recusada.
        Assert.Equal("ERROR", await factory.WithDbAsync(db => db.DomainEvents.Where(e => e.Id == evento).Select(e => e.Status).SingleAsync(Ct)));
        Assert.Equal(HttpStatusCode.Conflict, (await Admin().PostAsJsonAsync($"{Rota}/eventos/{evento}/ciencia", new { observacao = "de novo" }, Ct)).StatusCode);
        Assert.True(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == PendenciasIntegracaoMessages.AcaoCiencia, Ct)));
    }

    // ── CA3: Solicitações recusadas no recebimento e importações ───────────────────────────────────────────────────

    [Fact]
    public async Task CA3_recusa_por_estrutura_invalida_mostra_o_numero_a_versao_e_o_motivo_e_o_item_de_importacao_leva_a_importacao()
    {
        var invalida = Cabecalho("900", 3, SolicitacaoOeTipo.MudancaStatus, "BU1", "2026-11-20T10:00:00-03:00", new JsonObject(), Item("OE-900", "SN-1"));
        Assert.Equal(HttpStatusCode.BadRequest, (await EnviarAsync(factory, invalida)).StatusCode);
        var recebimentos = await Dados(await Admin().GetAsync($"{Rota}/recebimentos", Ct));
        var recusa = recebimentos.GetProperty("itens").EnumerateArray().Single();
        Assert.Equal(("900", 3, 400), (recusa.GetProperty("numero_solicitacao").GetString(), recusa.GetProperty("versao").GetInt32(),
            recusa.GetProperty("http_status").GetInt32()));
        Assert.False(string.IsNullOrWhiteSpace(recusa.GetProperty("motivo").GetString()));
        // A ciência da recusa (integracoes alterar).
        Assert.Equal(HttpStatusCode.OK, (await Admin().PostAsJsonAsync($"{Rota}/recebimentos/{recusa.GetProperty("id").GetInt32()}/ciencia",
            new { observacao = "O OE reenviou corrigida" }, Ct)).StatusCode);
        Assert.Empty(Ids(await Dados(await Admin().GetAsync($"{Rota}/recebimentos", Ct))));

        var importacao = await factory.WithDbAsync(async db =>
        {
            var imp = new IntegrationImport { BusinessUnitId = _s.Base.Bu1, FlowType = "ESCOPO_CONTRATADO", SourceSystem = "PROTHEUS", ExternalId = "LOTE-7", Status = "PROCESSADO_COM_ERROS" };
            db.IntegrationImports.Add(imp);
            await db.SaveChangesAsync(Ct);
            db.EscopoContratadoItens.Add(new EscopoContratadoItem
            {
                BusinessUnitId = _s.Base.Bu1, IntegrationImportId = imp.Id, ExternalItemId = "IT-1", ProjetoId = _s.Base.ProjetoAtivo, PartNumber = "PN-X",
                Status = "ERRO", ErrorMessage = "Modelo sem Código do Produto.",
            });
            await db.SaveChangesAsync(Ct);
            return imp.Id;
        });
        var importacoes = await Dados(await Admin().GetAsync($"{Rota}/importacoes", Ct));
        var itemImportacao = importacoes.GetProperty("itens").EnumerateArray().Single();
        Assert.Equal((importacao, "Modelo sem Código do Produto.", "LOTE-7"), (itemImportacao.GetProperty("importacao_id").GetInt32(),
            itemImportacao.GetProperty("mensagem").GetString(), itemImportacao.GetProperty("importacao_externa").GetString()));
    }

    // ── CA4: Contadores ─────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA4_tres_entregas_e_dois_eventos_sem_ciencia_os_contadores_mostram_3_e_2_e_o_menu_5()
    {
        var ciclo = await CicloAsync("BI-2026-000503", _s.Base.ProjetoAtivo);
        for (var i = 0; i < 3; i++) await EntregaAsync(await EventoAsync("ciclo.alterado", ciclo), i == 0 ? "FAILED" : "DEAD_LETTER");
        await EntregaAsync(await EventoAsync("ciclo.alterado", ciclo), "DELIVERED"); // entregue: não é pendência
        await EventoAsync("ciclo.criado", ciclo, "ERROR", "x");
        await EventoAsync("ciclo.criado", ciclo, "IGNORED", "sem envelope");
        await EventoAsync("ciclo.criado", ciclo, "PROCESSED");
        var resumo = await Dados(await Admin().GetAsync($"{Rota}/resumo", Ct));
        var contadores = resumo.GetProperty("contadores");
        Assert.Equal((3, 2, 5), (contadores.GetProperty("entregas").GetInt32(), contadores.GetProperty("eventos").GetInt32(), contadores.GetProperty("total").GetInt32()));
        Assert.True(resumo.GetProperty("integracao_habilitada").GetBoolean());
        Assert.Equal(JsonValueKind.Null, resumo.GetProperty("ultima_execucao_estado_diario").ValueKind);
        Assert.Equal(0, resumo.GetProperty("solicitacoes_atrasadas").GetInt32());
    }

    // ── CA5: Abrangência ────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA5_filtro_de_Projeto_projetos_selecionados_e_o_item_sem_Projeto_so_para_quem_ve_todos()
    {
        var c1 = await CicloAsync("BI-2026-000504", _s.Base.ProjetoAtivo);
        var c2 = await CicloAsync("BI-2026-000505", _p2);
        var e1 = await EntregaAsync(await EventoAsync("ciclo.alterado", c1));
        var e2 = await EntregaAsync(await EventoAsync("ciclo.alterado", c2));

        // P1 e P2 na abrangência, Projeto ativo P1: a tela começa com o filtro do P1 (o Projeto ativo vem no resumo); limpando, as duas.
        var resumo = await Dados(await Admin(_s.Base.ProjetoAtivo).GetAsync($"{Rota}/resumo", Ct));
        Assert.Equal(_s.Base.ProjetoAtivo, resumo.GetProperty("projeto_ativo_id").GetInt32());
        Assert.Equal([e1], Ids(await Dados(await Admin(_s.Base.ProjetoAtivo).GetAsync($"{Rota}/entregas?projeto_id={_s.Base.ProjetoAtivo}", Ct))));
        Assert.Equal([e2, e1], Ids(await Dados(await Admin(_s.Base.ProjetoAtivo).GetAsync($"{Rota}/entregas", Ct))));
        // O filtro de ciclo e de Ativo.
        Assert.Equal([e2], Ids(await Dados(await Admin().GetAsync($"{Rota}/entregas?ciclo=BI-2026-000505", Ct))));
        Assert.Equal(2, Ids(await Dados(await Admin().GetAsync($"{Rota}/entregas?ativo=SN-1", Ct))).Count);

        // "Projetos selecionados" P1: não vê a entrega do ciclo do P2 nem a recusa sem Projeto; a ciência do item do P2 é negada.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await EnviarAsync(factory, Cabecalho("901", 1, SolicitacaoOeTipo.MudancaStatus, "BU1", "2026-11-20T10:00:00-03:00", new JsonObject(), Item("OE-901", "SN-1"))))
            .StatusCode);
        await factory.GrantAsync("Operador", false, true, true, false, "webhook_events", "integracoes");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1, _s.Base.ProjetoAtivo);
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        Assert.Equal([e1], Ids(await Dados(await ana.GetAsync($"{Rota}/entregas", Ct))));
        Assert.Empty(Ids(await Dados(await ana.GetAsync($"{Rota}/recebimentos", Ct))));
        var negada = await ana.PostAsJsonAsync($"{Rota}/entregas/{e2}/ciencia", new { observacao = "x" }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, negada.StatusCode);
        Assert.Equal("projeto-fora-do-contexto", (await negada.JsonAsync()).GetProperty("error").GetProperty("code").GetString());

        // O administrador global vê a recusa sem Projeto.
        await factory.GrantGlobalAdminAsync(_s.Base.Felipe);
        var global = factory.ClientFor(_s.Base.Felipe, "felipe.teste", _s.Base.Bu1);
        Assert.Single(Ids(await Dados(await global.GetAsync($"{Rota}/recebimentos", Ct))));
    }

    // ── Busca única do cabeçalho ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Busca_unica_em_cada_aba_pelas_colunas_dela_sem_esvaziar_a_aba_a_que_nao_se_aplica()
    {
        var c1 = await CicloAsync("BI-2026-000511", _s.Base.ProjetoAtivo); // Ativo SN-1
        var c2 = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000512", _s.Ativo2, c =>
        {
            c.ProjetoId = _p2;
            c.Status = CicloStatus.Ativo;
        });
        var ev1 = await EventoAsync("ciclo.alterado", c1);
        var e1 = await EntregaAsync(ev1);
        var e2 = await EntregaAsync(await EventoAsync("ativo.baixado", c2));
        var erro1 = await EventoAsync("ciclo.criado", c1, "ERROR", "x");
        var erro2 = await EventoAsync("contrato.alterado", null, "ERROR", "y"); // sem ciclo nem Projeto (o administrador vê todos)
        var eventId1 = await factory.WithDbAsync(db => db.DomainEvents.Where(e => e.Id == ev1).Select(e => e.EventId).SingleAsync(Ct));

        async Task<List<int>> Aba(string aba, string query) => Ids(await Dados(await Admin().GetAsync($"{Rota}/{aba}?{query}", Ct)));

        // Entregas: tipo e ID do evento, código do ciclo e número de série do Ativo derivados do evento.
        Assert.Equal([e1], await Aba("entregas", "busca=alterado"));
        Assert.Equal([e2], await Aba("entregas", "busca=BAIXADO"));
        Assert.Equal([e1], await Aba("entregas", $"busca={eventId1[..13]}"));
        Assert.Equal([e2], await Aba("entregas", "busca=000512"));
        Assert.Equal([e2], await Aba("entregas", "busca=sn-2"));
        Assert.Equal([e2, e1], await Aba("entregas", "busca=bi-2026-0005"));
        Assert.Equal([e1], await Aba("entregas", "busca=bi-2026&ciclo=BI-2026-000511")); // junto com o filtro antigo (igualdade)
        Assert.Empty(await Aba("entregas", "busca=nada-casa"));
        Assert.Equal(1, (await Dados(await Admin().GetAsync($"{Rota}/entregas?busca=000512", Ct))).GetProperty("total").GetInt32());

        // Eventos: as mesmas colunas.
        Assert.Equal([erro1], await Aba("eventos", "busca=000511"));
        Assert.Equal([erro1], await Aba("eventos", "busca=SN-1"));
        Assert.Equal([erro2], await Aba("eventos", "busca=contrato"));

        // Importações: ID externo e sistema de origem da importação, ID externo do item, Part Number e código do Projeto.
        var (item1, item2) = await factory.WithDbAsync(async db =>
        {
            var lote7 = new IntegrationImport { BusinessUnitId = _s.Base.Bu1, FlowType = "ESCOPO_CONTRATADO", SourceSystem = "PROTHEUS", ExternalId = "LOTE-7", Status = "PROCESSADO_COM_ERROS" };
            var lote8 = new IntegrationImport { BusinessUnitId = _s.Base.Bu1, FlowType = "ESCOPO_CONTRATADO", SourceSystem = "SAP", ExternalId = "LOTE-8", Status = "PROCESSADO_COM_ERROS" };
            db.IntegrationImports.AddRange(lote7, lote8);
            await db.SaveChangesAsync(Ct);
            var i1 = new EscopoContratadoItem
            {
                BusinessUnitId = _s.Base.Bu1, IntegrationImportId = lote7.Id, ExternalItemId = "IT-1", ProjetoId = _s.Base.ProjetoAtivo, PartNumber = "PN-X",
                Status = "ERRO", ErrorMessage = "Modelo sem Código do Produto.",
            };
            var i2 = new EscopoContratadoItem
            {
                BusinessUnitId = _s.Base.Bu1, IntegrationImportId = lote8.Id, ExternalItemId = "IT-2", ProjetoId = _p2, PartNumber = "PN-Y", Status = "ERRO",
                ErrorMessage = "Loja sem Código de Terceiros.",
            };
            db.EscopoContratadoItens.AddRange(i1, i2);
            await db.SaveChangesAsync(Ct);
            return (i1.Id, i2.Id);
        });
        Assert.Equal([item1], await Aba("importacoes", "busca=lote-7"));
        Assert.Equal([item2], await Aba("importacoes", "busca=sap"));
        Assert.Equal([item2], await Aba("importacoes", "busca=it-2"));
        Assert.Equal([item1], await Aba("importacoes", "busca=pn-x"));
        Assert.Equal([item2], await Aba("importacoes", "busca=prj-20"));
        Assert.Empty(await Aba("importacoes", "busca=nada-casa"));

        // Recebimentos: o Nº (e a versão e o tipo) do resumo do pedido. O filtro "ciclo" esvazia a aba (a recusa não tem ciclo); a busca não.
        foreach (var numero in new[] { "900", "777" })
            Assert.Equal(HttpStatusCode.BadRequest, (await EnviarAsync(factory, Cabecalho(numero, 2, SolicitacaoOeTipo.MudancaStatus, "BU1",
                "2026-11-20T10:00:00-03:00", new JsonObject(), Item($"OE-{numero}", "SN-1")))).StatusCode);
        var recebimentos = (await Dados(await Admin().GetAsync($"{Rota}/recebimentos", Ct))).GetProperty("itens").EnumerateArray()
            .ToDictionary(r => r.GetProperty("numero_solicitacao").GetString()!, r => r.GetProperty("id").GetInt32());
        Assert.Equal([recebimentos["900"]], await Aba("recebimentos", "busca=900"));
        Assert.Equal([recebimentos["777"]], await Aba("recebimentos", "busca=777"));
        Assert.Empty(await Aba("recebimentos", "ciclo=BI-2026-000511"));
        Assert.Empty(await Aba("recebimentos", "busca=nada-casa"));
    }
}
