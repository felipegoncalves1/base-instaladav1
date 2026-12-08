using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Eventos;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>Consulta dos eventos de domínio (listagem, detalhe e por agregado), comparada ao DomainEventsController/DomainEventService do Node.</summary>
public sealed class EventosDominioApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;
    private int _comProjeto, _semProjeto, _outroProjeto, _outraBu, _semBu, _comEmail;

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await factory.GrantAdminAsync("eventos_dominio");
        (_comProjeto, _semProjeto, _outroProjeto, _outraBu, _semBu, _comEmail) = await factory.WithDbAsync(async db =>
        {
            DomainEvent Evento(int? bu, string tipo, string agregado, int? agregadoId, DateTime quando, int? projeto = null, string source = "WEB_APP",
                string status = "RECORDED", string payload = "{}") => new()
            {
                EventId = Guid.NewGuid().ToString(), EventType = tipo, AggregateType = agregado, AggregateId = agregadoId, BusinessUnitId = bu,
                ProjetoId = projeto, ClienteId = 7, ActorUserId = _s.Admin, Source = source, Status = status, PayloadJson = payload,
                MetadataJson = """{"requestId":"req_1","email":"ana.silva@techub.com.br"}""", OccurredAt = quando, CorrelationId = "corr-1",
            };
            var comProjeto = Evento(_s.Bu1, "ciclo.criado", "ciclo", 10, new DateTime(2026, 11, 1, 10, 0, 0), _s.ProjetoAtivo);
            var semProjeto = Evento(_s.Bu1, "cliente.alterado", "cliente", 7, new DateTime(2026, 11, 2, 10, 0, 0), source: "API", status: "PROCESSED");
            var outroProjeto = Evento(_s.Bu1, "ciclo.alterado", "ciclo", 10, new DateTime(2026, 11, 3, 10, 0, 0), _s.ProjetoInativo);
            var outraBu = Evento(_s.Bu2, "ciclo.criado", "ciclo", 10, new DateTime(2026, 11, 4, 10, 0, 0));
            var semBu = Evento(null, "usuario.aprovado", "usuario", 3, new DateTime(2026, 11, 5, 10, 0, 0));
            var comEmail = Evento(_s.Bu1, "ciclo.encerrado", "ciclo", 11, new DateTime(2026, 11, 30, 18, 0, 0), _s.ProjetoAtivo,
                payload: """{"data":{"email":"joao.souza@cliente.com.br","senha":"x","valor":1.5}}""");
            db.DomainEvents.AddRange(comProjeto, semProjeto, outroProjeto, outraBu, semBu, comEmail);
            await db.SaveChangesAsync(Ct);
            return (comProjeto.Id, semProjeto.Id, outroProjeto.Id, outraBu.Id, semBu.Id, comEmail.Id);
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Admin, "admin", _s.Bu1);

    private static async Task<JsonElement> GetAsync(HttpClient client, string url, HttpStatusCode status = HttpStatusCode.OK)
    {
        var response = await client.GetAsync(url, Ct);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private static int[] Ids(JsonElement list) => list.EnumerateArray().Select(e => e.GetProperty("id").GetInt32()).ToArray();

    [Fact]
    public async Task Lista_da_BU_ativa_com_filtros_e_paginacao_do_Node()
    {
        var pagina = (await GetAsync(Admin(), "/api/v1/domain-events")).AssertSuccess("Eventos de domínio listados.");
        Assert.Equal(["data", "total", "page", "pageSize"], pagina.Keys());
        Assert.Equal((4, 1, 20), (pagina.GetProperty("total").GetInt32(), pagina.GetProperty("page").GetInt32(), pagina.GetProperty("pageSize").GetInt32()));
        Assert.Equal([_comEmail, _outroProjeto, _semProjeto, _comProjeto], Ids(pagina.GetProperty("data"))); // só a BU 1 (sem o de BU nula), por ocorrência
        Assert.Equal(["id", "event_id", "event_type", "schema_version", "aggregate_type", "aggregate_id", "business_unit_id", "cliente_id", "projeto_id",
            "contrato_id", "ativo_id", "ciclo_id", "localidade_id", "actor_user_id", "actor_type", "source", "occurred_at", "status"], pagina.GetProperty("data")[0].Keys());

        async Task<int[]> Filtro(string query) => Ids((await GetAsync(Admin(), $"/api/v1/domain-events?{query}")).AssertSuccess("Eventos de domínio listados.").GetProperty("data"));
        Assert.Equal([_comEmail, _outroProjeto, _comProjeto], await Filtro("eventType=ciclo."));
        Assert.Equal([_semProjeto], await Filtro("aggregateType=cliente"));
        Assert.Equal([_outroProjeto, _comProjeto], await Filtro("aggregateId=10"));
        Assert.Equal([_outroProjeto, _comProjeto], await Filtro("aggregateId=0x0A")); // Number("0x0A") = 10
        Assert.Equal([_comEmail, _outroProjeto, _semProjeto, _comProjeto], await Filtro("aggregateId=0&clienteId=abc")); // 0 e NaN = sem filtro
        Assert.Empty(await Filtro("aggregateId=10.5"));
        Assert.Equal([_comEmail, _comProjeto], await Filtro($"projetoId={_s.ProjetoAtivo}"));
        Assert.Equal([_semProjeto], await Filtro("source=API&status=PROCESSED"));
        Assert.Equal([_outroProjeto, _semProjeto], await Filtro("occurredAtFrom=2026-11-02&occurredAtTo=2026-11-03T10:00"));
        Assert.Equal([_comEmail, _outroProjeto, _semProjeto, _comProjeto], await Filtro("occurredAtFrom=ontem"));

        var segunda = (await GetAsync(Admin(), "/api/v1/domain-events?page=2&pageSize=3")).AssertSuccess("Eventos de domínio listados.");
        Assert.Equal([_comProjeto], Ids(segunda.GetProperty("data")));
        Assert.Equal((4, 2, 3), (segunda.GetProperty("total").GetInt32(), segunda.GetProperty("page").GetInt32(), segunda.GetProperty("pageSize").GetInt32()));
        // page/pageSize como o Node ecoa (Number da query) e limite de 100; o banco usa o parseInt do Knex.
        var fracao = (await GetAsync(Admin(), "/api/v1/domain-events?page=1.5&pageSize=500")).AssertSuccess("Eventos de domínio listados.");
        Assert.Equal(("1.5", "100", 0), (fracao.GetProperty("page").GetRawText(), fracao.GetProperty("pageSize").GetRawText(), fracao.GetProperty("data").GetArrayLength()));
        var invalida = (await GetAsync(Admin(), "/api/v1/domain-events?page=abc&pageSize=-1")).AssertSuccess("Eventos de domínio listados.");
        Assert.Equal((1, 20), (invalida.GetProperty("page").GetInt32(), invalida.GetProperty("pageSize").GetInt32()));
    }

    [Fact]
    public async Task Lista_com_acesso_restrito_mostra_os_projetos_permitidos_e_os_sem_projeto()
    {
        await factory.GrantAsync("Operador", false, true, false, false, "eventos_dominio");
        await factory.RestrictProjectsAsync(_s.Ana, _s.Bu1, _s.ProjetoAtivo);
        var ana = factory.ClientFor(_s.Ana, "ana", _s.Bu1);
        var data = (await GetAsync(ana, "/api/v1/domain-events")).AssertSuccess("Eventos de domínio listados.");
        Assert.Equal([_comEmail, _semProjeto, _comProjeto], Ids(data.GetProperty("data")));
        Assert.Equal(3, data.GetProperty("total").GetInt32());
        // Por agregado (Node de 30/11): o mesmo escopo da listagem — projeto liberado ou sem projeto (antes, todos da BU).
        Assert.Equal([_comProjeto], Ids((await GetAsync(ana, "/api/v1/domain-events/entity/ciclo/10")).AssertSuccess("Eventos da entidade carregados.")));
        Assert.Equal([_semProjeto], Ids((await GetAsync(ana, "/api/v1/domain-events/entity/cliente/7")).AssertSuccess("Eventos da entidade carregados.")));

        await factory.WithDbAsync(async db =>
        {
            db.UserProjectAccesses.RemoveRange(await db.UserProjectAccesses.IgnoreQueryFilters().Where(u => u.UserId == _s.Ana && u.ProjetoId != null).ToListAsync(Ct));
            return await db.SaveChangesAsync(Ct);
        });
        Assert.Equal("""{"data":[],"total":0,"page":1,"pageSize":20}""",
            (await GetAsync(ana, "/api/v1/domain-events")).AssertSuccess("Eventos de domínio listados.").GetRawText());

        // Detalhe no acesso restrito: evento de projeto fora do escopo = 403; sem projeto passa.
        (await GetAsync(ana, $"/api/v1/domain-events/{_comProjeto}", HttpStatusCode.Forbidden))
            .AssertError("DOMAIN_EVENT_ACCESS_DENIED", "Acesso não autorizado a este evento.");
        (await GetAsync(ana, $"/api/v1/domain-events/{_semProjeto}")).AssertSuccess("Evento carregado.");
        // Por agregado sem projeto liberado: nada (nem o evento sem projeto), como a listagem.
        Assert.Empty((await GetAsync(ana, "/api/v1/domain-events/entity/ciclo/10")).AssertSuccess("Eventos da entidade carregados.").EnumerateArray());
        Assert.Empty((await GetAsync(ana, "/api/v1/domain-events/entity/cliente/7")).AssertSuccess("Eventos da entidade carregados.").EnumerateArray());
    }

    [Fact]
    public async Task Detalhe_com_payload_mascarado_e_erros_do_Node()
    {
        var evento = (await GetAsync(Admin(), $"/api/v1/domain-events/{_comEmail}")).AssertSuccess("Evento carregado.");
        Assert.Equal(["id", "event_id", "event_type", "schema_version", "aggregate_type", "aggregate_id", "business_unit_id", "cliente_id", "projeto_id",
            "contrato_id", "ativo_id", "ciclo_id", "localidade_id", "actor_user_id", "actor_type", "source", "correlation_id", "causation_id", "payload_json",
            "metadata_json", "occurred_at", "created_at", "updated_at", "processed_at", "status", "error_message"], evento.Keys());
        // payload_json/metadata_json: texto, mascarado de novo (JSON.stringify(sanitizePayload(JSON.parse(x)))).
        Assert.Equal("""{"data":{"email":"jo***@c***.com.br","senha":"***MASKED***","valor":1.5}}""", evento.GetProperty("payload_json").GetString());
        Assert.Equal("""{"requestId":"req_1","email":"an***@t***.com.br"}""", evento.GetProperty("metadata_json").GetString());
        Assert.Equal("2026-11-30T21:00:00.000Z", evento.GetProperty("occurred_at").GetString());
        var gravado = await factory.WithDbAsync(db => db.DomainEvents.SingleAsync(e => e.Id == _comEmail, Ct));
        Assert.Contains("joao.souza@cliente.com.br", gravado.PayloadJson); // o banco não muda

        (await GetAsync(Admin(), "/api/v1/domain-events/999999", HttpStatusCode.NotFound)).AssertError("DOMAIN_EVENT_NOT_FOUND", "Evento não encontrado.");
        (await GetAsync(Admin(), "/api/v1/domain-events/99999999999999999999", HttpStatusCode.NotFound)).AssertError("DOMAIN_EVENT_NOT_FOUND", "Evento não encontrado.");
        (await GetAsync(Admin(), $"/api/v1/domain-events/{_outraBu}", HttpStatusCode.Forbidden))
            .AssertError("DOMAIN_EVENT_ACCESS_DENIED", "Acesso não autorizado a este evento.");
        Assert.Equal(_semBu, (await GetAsync(Admin(), $"/api/v1/domain-events/{_semBu}")).AssertSuccess("Evento carregado.").GetProperty("id").GetInt32());
        // :id(\d+): outro texto não é a rota.
        (await GetAsync(Admin(), "/api/v1/domain-events/abc", HttpStatusCode.NotFound)).AssertError("ROUTE_NOT_FOUND", "Rota não encontrada.");

        // JSON gravado inválido: 500 com a mensagem e o código da rota (o Node repassava o texto técnico).
        await factory.WithDbAsync(async db =>
        {
            (await db.DomainEvents.SingleAsync(e => e.Id == _semProjeto, Ct)).PayloadJson = "{quebrado";
            return await db.SaveChangesAsync(Ct);
        });
        (await GetAsync(Admin(), $"/api/v1/domain-events/{_semProjeto}", HttpStatusCode.InternalServerError))
            .AssertError("DOMAIN_EVENT_DETAIL_ERROR", "Erro ao carregar evento.");
    }

    [Fact]
    public async Task Por_agregado_da_BU_ativa_e_permissao_do_Node()
    {
        var eventos = (await GetAsync(Admin(), "/api/v1/domain-events/entity/ciclo/10")).AssertSuccess("Eventos da entidade carregados.");
        Assert.Equal([_outroProjeto, _comProjeto], Ids(eventos)); // sem o da BU 2
        Assert.Equal("{}", eventos[0].GetProperty("payload_json").GetString()); // como gravado
        Assert.Equal(26, eventos[0].Keys().Length);
        // Id que não é inteiro positivo: 200 com lista vazia, sem ir ao banco (antes o Node respondia 500 com o texto do driver).
        foreach (var id in new[] { "abc", "0", "-10", "1.5", "10abc" })
            Assert.Equal("[]", (await GetAsync(Admin(), $"/api/v1/domain-events/entity/ciclo/{id}")).AssertSuccess("Eventos da entidade carregados.").GetRawText());
        Assert.Equal([_outroProjeto, _comProjeto], Ids((await GetAsync(Admin(), "/api/v1/domain-events/entity/ciclo/10.0")).AssertSuccess("Eventos da entidade carregados.")));
        Assert.Empty((await GetAsync(Admin(), "/api/v1/domain-events/entity/cliente/10")).AssertSuccess("Eventos da entidade carregados.").EnumerateArray());

        var ana = factory.ClientFor(_s.Ana, "ana", _s.Bu1); // Operador sem eventos_dominio
        foreach (var url in new[] { "/api/v1/domain-events", $"/api/v1/domain-events/{_comProjeto}", "/api/v1/domain-events/entity/ciclo/10" })
        {
            var response = await ana.GetAsync(url, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("eventos_dominio", (await response.JsonAsync()).GetProperty("error").GetProperty("details")[0].GetProperty("moduleName").GetString());
        }
    }
}
