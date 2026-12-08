using System.Text.Json;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Comum;
using Techub.BaseInstalada.Application.Eventos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Peças transversais da etapa 3: catálogo de eventos (gerado do Node) e modo estrito, comparação de campos dos eventos,
/// leitura de valores do corpo com a semântica do JavaScript, datas DATE do Node e regras de escopo por projeto.
/// </summary>
public sealed class TransversaisTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ── Catálogo e DomainEventService ──

    [Fact]
    public void Catalogo_tem_55_eventos_com_os_do_Vinculo_de_Cliente_das_movimentacoes_e_da_reanalise_e_sem_os_retirados_nos_blocos_B08_e_B10()
    {
        // 59 do Node + vinculo_cliente.criado/.alterado/.encerrado (bloco B07, CLI-04 [proposta]) − os 5 retirados no bloco B08: localidade.criada e
        // localidade.alterada (CLI-07) e projeto.cliente_vinculado, projeto.cliente_desvinculado e projeto.clientes_sincronizados (AJ-PRJ-01)
        // − os 12 de ciclo retirados no bloco B10 (ABI-14) + base_instalada.estado_ciclos e base_instalada.carga_inicial (ABI-15) + os 7 das operações com
        // dois ciclos do bloco B12 (ABI-08, ABI-09, ABI-17) + o aviso de reanálise ao OE do bloco B13 (ABI-01: conciliacao.reanalise) + as respostas
        // do bloco B14 (ABI-04: conciliacao.confirmada, conciliacao.recusada e conciliacao.regularizada) + o pedido de correção ao OE do bloco B15
        // (ABI-05: conciliacao.correcao_solicitada).
        Assert.Equal(59, DomainEventCatalog.Entries.Count);
        var correcao = DomainEventCatalog.Find("conciliacao.correcao_solicitada")!;
        Assert.Equal(("solicitacao_oe", true), (correcao.AggregateType, correcao.RequiresBusinessUnit));
        Assert.Equal("AGUARDANDO_CORRECAO_OE", correcao.DataExample!["situacao"]!.GetValue<string>());
        var reanalise = DomainEventCatalog.Find("conciliacao.reanalise")!;
        Assert.Equal(("solicitacao_oe", true), (reanalise.AggregateType, reanalise.RequiresBusinessUnit));
        Assert.Equal(["integration"], reanalise.Origins);
        Assert.Equal("EM_REANALISE", reanalise.DataExample!["situacao"]!.GetValue<string>());
        foreach (var tipo in new[] { "ciclo.troca_endereco_iniciada", "ciclo.troca_endereco_concluida", "ciclo.troca_endereco_desistida",
                     "ciclo.troca_endereco_convertida_devolucao", "ciclo.mudanca_vinculo_registrada", "ciclo.troca_tecnica_registrada",
                     "ciclo.troca_tecnica_desistida" })
        {
            var movimentacao = DomainEventCatalog.Find(tipo)!;
            Assert.Equal(("ciclo", true), (movimentacao.AggregateType, movimentacao.RequiresBusinessUnit));
            Assert.Equal(2, movimentacao.DataExample!["estadosOperacionais"]!.AsObject().Count);
        }
        foreach (var retirado in new[] { "localidade.criada", "localidade.alterada", "projeto.cliente_vinculado", "projeto.cliente_desvinculado",
                     "projeto.clientes_sincronizados", "ciclo.pendente_criado", "ciclo.em_implantacao", "ciclo.ativado", "ciclo.devolucao_solicitada",
                     "ciclo.devolvido", "ciclo.nf_envio_alterada", "ciclo.nf_devolucao_alterada", "ciclo.troca_tecnica_vinculada",
                     "ciclo.troca_tecnica_iniciada", "ciclo.troca_tecnica_alterada", "ciclo.troca_tecnica_removida", "ciclo.localidade_alterada" })
            Assert.False(DomainEventCatalog.IsKnown(retirado));
        // ABI-14: a passagem de status continua em ciclo.status_alterado; os eventos do estado diário e da carga inicial (ABI-15) entram.
        foreach (var tipo in new[] { "ciclo.status_alterado", "ciclo.criado", "ciclo.alterado", "ciclo.encerrado", "ciclo.cancelado",
                     "base_instalada.estado_ciclos", "base_instalada.carga_inicial" })
            Assert.True(DomainEventCatalog.IsKnown(tipo));
        Assert.Equal(5, DomainEventCatalog.Find("ciclo.status_alterado")!.DataExample!["estadoOperacional"]!["controle"]!["versao"]!.GetValue<int>());
        foreach (var tipo in new[] { "vinculo_cliente.criado", "vinculo_cliente.alterado", "vinculo_cliente.encerrado" })
        {
            var vinculo = DomainEventCatalog.Find(tipo)!;
            Assert.Equal(("vinculo_cliente", true), (vinculo.AggregateType, vinculo.RequiresBusinessUnit));
            Assert.Equal(["api", "ui"], vinculo.Origins);
        }
        Assert.Equal("integracao.escopo_contratado_recebido", DomainEventCatalog.Entries[0].EventType);
        var projeto = DomainEventCatalog.Find("projeto.alterado")!;
        Assert.True(projeto.RequiresBusinessUnit);
        Assert.Equal(["api", "ui"], projeto.Origins);
        Assert.Equal(20, projeto.DataExample!["projetoId"]!.GetValue<int>());
        Assert.False(DomainEventCatalog.Find("modelo_ativo.part_number_alterado")!.RequiresBusinessUnit);
        Assert.True(DomainEventCatalog.IsKnown("fabricante.codigo_terceiros_alterado"));
        Assert.False(DomainEventCatalog.IsKnown("projeto.inventado"));
        var tipos = DomainEventCatalog.ListEventTypes();
        Assert.Equal(tipos.Order(StringComparer.Ordinal), tipos);
    }

    private static (DomainEventService Service, FakeDomainEventStore Store) Events(bool strict)
    {
        var store = new FakeDomainEventStore();
        var bu = new BusinessUnitContext();
        bu.Activate(1);
        return (Fakes.DomainEvents(store, bu, new FixedClock(new DateTime(2026, 11, 26, 10, 0, 0)), strict), store);
    }

    [Fact]
    public async Task Modo_estrito_recusa_tipo_fora_do_catalogo_e_operacional_sem_BU()
    {
        var (strict, store) = Events(strict: true);

        Assert.Null(await strict.RecordAsync(new DomainEventRequest("projeto.inventado", "projeto", 1) { BusinessUnitId = 1 }, Ct));
        Assert.Null(await strict.RecordAsync(new DomainEventRequest("projeto.alterado", "projeto", 1), Ct));
        Assert.NotNull(await strict.RecordAsync(new DomainEventRequest("modelo_ativo.alterado", "modelo_ativo", 1), Ct)); // não exige BU
        Assert.Single(store.Events);
    }

    [Fact]
    public async Task Sem_modo_estrito_grava_mesmo_fora_do_catalogo_e_monta_o_envelope()
    {
        var (service, store) = Events(strict: false);

        var id = await service.RecordAsync(new DomainEventRequest("projeto.inventado", "projeto", 7)
        {
            BusinessUnitId = 1, ActorUserId = 5, ProjetoId = 7, CorrelationId = "corr-integracao", Payload = new JsonObject { ["x"] = 1 },
        }, Ct);

        var evento = Assert.Single(store.Events);
        Assert.Equal(id, evento.EventId);
        Assert.Equal(7, evento.ProjetoId);
        Assert.Equal("corr-integracao", evento.CorrelationId);
        var envelope = JsonNode.Parse(evento.PayloadJson)!.AsObject();
        Assert.Equal(["eventId", "eventType", "schemaVersion", "occurredAt", "sourceSystem", "businessUnit", "aggregate", "correlationId",
            "causationId", "triggeredBy", "data", "metadata"], envelope.Select(p => p.Key));
        Assert.Equal("2026-11-26T13:00:00.000Z", envelope["occurredAt"]!.GetValue<string>());
        Assert.Equal("""{"type":"user","id":5,"name":"Ana"}""", envelope["triggeredBy"]!.ToJsonString());
    }

    [Fact]
    public async Task Falha_ao_gravar_nao_derruba_o_caso_de_uso()
    {
        var store = new ThrowingStore();
        var bu = new BusinessUnitContext();
        bu.Activate(1);
        var service = new DomainEventService(store, new FakeRequestContext(), bu, new FixedClock(DateTime.Now),
            Microsoft.Extensions.Options.Options.Create(new Abstractions.AppEnvironmentOptions()),
            Microsoft.Extensions.Options.Options.Create(new DomainEventOptions()),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<DomainEventService>.Instance);

        Assert.Null(await service.RecordAsync(new DomainEventRequest("projeto.alterado", "projeto", 1) { BusinessUnitId = 1 }, Ct));
    }

    private sealed class ThrowingStore : IDomainEventStore
    {
        public Task<(string? Code, string? Name)?> FindBusinessUnitAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("banco fora do ar");

        public Task<string?> FindUserNameAsync(int userId, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);

        public Task AppendAsync(Domain.Eventos.DomainEvent domainEvent, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public void Add(Domain.Eventos.DomainEvent domainEvent) { }
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData(" TRUE ", true)]
    [InlineData("1", false)]
    [InlineData(null, false)]
    public void Variavel_do_modo_estrito(string? value, bool expected) => Assert.Equal(expected, DomainEventOptions.ParseStrictMode(value));

    // ── FieldChanges ──

    [Fact]
    public void Datas_sao_comparadas_pela_data_de_calendario()
    {
        var before = new Dictionary<string, object?> { ["data_inicio"] = "2026-06-01T03:00:00.000Z", ["data_fim"] = null, ["nome"] = "A" };
        var after = new Dictionary<string, object?> { ["data_inicio"] = "2026-06-01", ["data_fim"] = "", ["nome"] = "A" };

        var changes = FieldChanges.Compute(before, after, ["data_inicio", "data_fim", "nome"],
            new FieldChangeOptions { DateFields = ["data_inicio", "data_fim"] });

        Assert.Empty(changes); // o Node acusaria data_inicio (meia-noite local × meia-noite UTC)
        var mudou = FieldChanges.Compute(before, new Dictionary<string, object?> { ["data_inicio"] = "2026-06-02" }, ["data_inicio"],
            new FieldChangeOptions { DateFields = ["data_inicio"] });
        Assert.Equal("""[{"field":"data_inicio","oldValue":"2026-06-01T03:00:00.000Z","newValue":"2026-06-02"}]""", FieldChanges.ToJson(mudou).ToJsonString());
    }

    [Fact]
    public void Campos_numericos_e_inteiros_de_tamanhos_diferentes()
    {
        var changes = FieldChanges.Compute(
            new Dictionary<string, object?> { ["valor"] = "1000.00", ["fabricante_id"] = 3 },
            new Dictionary<string, object?> { ["valor"] = 1000, ["fabricante_id"] = 3L, ["ausente_antes"] = "x" },
            ["valor", "fabricante_id", "ausente_antes", "nao_enviado"], new FieldChangeOptions { NumericFields = ["valor"] });

        var change = Assert.Single(changes);
        Assert.Equal("ausente_antes", change.Field);
        Assert.Null(change.OldValue);
    }

    [Fact]
    public void Campos_booleanos_comparados_como_booleano()
    {
        // fase5-correcoes.test.ts do Node: 1 no banco e true no envio não é alteração; 1 → false é.
        var opts = new FieldChangeOptions { BooleanFields = ["monitoramento"] };
        var antes = new Dictionary<string, object?> { ["monitoramento"] = 1 };
        Assert.Empty(FieldChanges.Compute(antes, new Dictionary<string, object?> { ["monitoramento"] = true }, ["monitoramento"], opts));
        Assert.Empty(FieldChanges.Compute(antes, new Dictionary<string, object?> { ["monitoramento"] = "SIM" }, ["monitoramento"], opts));
        Assert.Empty(FieldChanges.Compute(new Dictionary<string, object?> { ["monitoramento"] = 0 },
            new Dictionary<string, object?> { ["monitoramento"] = "NAO" }, ["monitoramento"], opts));
        var mudou = FieldChanges.Compute(antes, new Dictionary<string, object?> { ["monitoramento"] = false }, ["monitoramento"], opts);
        Assert.Equal("""[{"field":"monitoramento","oldValue":1,"newValue":false}]""", FieldChanges.ToJson(mudou).ToJsonString());
        // Sem a opção, continua a igualdade estrita (1 !== true).
        Assert.Single(FieldChanges.Compute(antes, new Dictionary<string, object?> { ["monitoramento"] = true }, ["monitoramento"]));
        // Valor que não é booleano fica como está.
        Assert.Single(FieldChanges.Compute(antes, new Dictionary<string, object?> { ["monitoramento"] = "talvez" }, ["monitoramento"], opts));
    }

    // ── NodeCompat (valores do corpo) e NodeDates ──

    private static JsonElement? Json(string raw) => JsonDocument.Parse(raw).RootElement.Clone();

    [Theory]
    [InlineData("null", false)]
    [InlineData("0", false)]
    [InlineData("\"\"", false)]
    [InlineData("false", false)]
    [InlineData("\"0\"", true)]
    [InlineData("[]", true)]
    [InlineData("-1", true)]
    public void Verdade_do_JavaScript(string raw, bool expected) => Assert.Equal(expected, NodeCompat.IsTruthy(Json(raw)));

    [Theory]
    [InlineData("12", 12)]
    [InlineData("\" 12 \"", 12)]
    [InlineData("\"12abc\"", null)]
    [InlineData("1.5", null)]
    [InlineData("true", 1)]
    [InlineData("null", null)]
    public void Number_de_um_valor_JSON(string raw, int? expected) => Assert.Equal(expected, NodeCompat.ToNumber(Json(raw)));

    [Theory]
    [InlineData("\"12abc\"", 12)]
    [InlineData("12.9", 12)]
    [InlineData("\"abc\"", null)]
    [InlineData("null", null)]
    [InlineData("[7]", 7)]
    public void ParseInt_de_um_valor_JSON(string raw, int? expected) => Assert.Equal(expected, NodeCompat.ParseInt(Json(raw)));

    [Fact]
    public void Datas_DATE_como_o_Node()
    {
        Assert.True(NodeDates.FimAntesDoInicio("2026-06-02", "2026-06-01"));
        Assert.False(NodeDates.FimAntesDoInicio("2026-06-01", null));
        Assert.True(NodeDates.FimAntesDoInicio("abc", "2026-01-01")); // comparação de texto, como o `dataFim < dataInicio` do Node
        Assert.Equal(new DateTime(2026, 6, 1), NodeDates.ParseForStorage("2026-06-01T03:00:00.000Z"));
        Assert.Equal(new DateTime(2026, 6, 1), NodeDates.ParseForStorage("2026-6-1"));
        Assert.Null(NodeDates.ParseForStorage(""));
        Assert.Throws<FormatException>(() => NodeDates.ParseForStorage("31/12/2026")); // erro de banco no Node → 500 de fallback
        Assert.Null(NodeDates.ParseFilter("abc"));
        Assert.Equal("2026-06-01", NodeDates.ToDateStr(new DateTime(2026, 6, 1)));
    }

    // ── Escopo por projeto ──

    [Fact]
    public void Regras_do_escopo_por_projeto()
    {
        var context = new OperationalScopeContext();
        Assert.Null(context.ProjectRestriction()); // sem escopo (processo de sistema): sem restrição
        Assert.True(context.CanAccessProject(9));

        context.Set(new OperationalScope(1, 1, 1, true, [], [], AccessModes.GlobalBu));
        Assert.Null(context.ProjectRestriction());
        Assert.False(context.HasNoProjectAccess());

        context.Set(new OperationalScope(1, 1, 1, false, [3, 4], [], AccessModes.ProjectRestricted));
        Assert.Equal([3, 4], context.ProjectRestriction()!);
        Assert.True(context.CanAccessProject(4));
        Assert.False(context.CanAccessProject(5));

        context.Set(new OperationalScope(1, 1, 1, false, [], [], AccessModes.ProjectRestricted));
        Assert.True(context.HasNoProjectAccess());
    }

    [Fact]
    public void Projetos_do_contexto_das_telas_que_seguem_o_Projeto_ativo_bloco_B09()
    {
        var context = new OperationalScopeContext();
        Assert.Null(context.ProjetosDoContexto()); // sem escopo (processo de sistema): sem restrição
        Assert.Null(context.ProjetoAtivo());

        // "Todos os Projetos": a abrangência — a empresa toda (nulo) ou os Projetos selecionados.
        context.Set(new OperationalScope(1, 1, 1, true, [], [], AccessModes.GlobalBu));
        Assert.Null(context.ProjetosDoContexto());
        context.Set(new OperationalScope(1, 1, 1, false, [3, 4], [], AccessModes.ProjectRestricted));
        Assert.Equal([3, 4], context.ProjetosDoContexto()!);

        // Com Projeto ativo, só ele — também para quem tem a empresa toda.
        context.Set(new OperationalScope(1, 1, 1, true, [], [], AccessModes.GlobalBu) { ActiveProjectId = 7 });
        Assert.Equal([7], context.ProjetosDoContexto()!);
        Assert.Equal(7, context.ProjetoAtivo());
        Assert.True(context.ProjetoNoContexto(7, ProjetoContextoModo.ProjetoAtivo));
        Assert.False(context.ProjetoNoContexto(8, ProjetoContextoModo.ProjetoAtivo));
        Assert.True(context.ProjetoNoContexto(8, ProjetoContextoModo.Abrangencia)); // as telas da abrangência não olham o Projeto ativo
    }
}
