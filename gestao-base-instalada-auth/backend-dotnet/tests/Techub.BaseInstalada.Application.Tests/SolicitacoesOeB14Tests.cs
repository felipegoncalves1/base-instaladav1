using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Bloco B14 (ABI-03/ABI-04), as peças puras: a situação da resposta ao OE depois de cada entrega ao middleware, a trilha adiada até o fim da transação
/// da confirmação, os metadados da solicitação nos eventos, os ciclos gravados com a decisão e as regras da decisão.
/// </summary>
public sealed class SolicitacoesOeB14Tests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(SolicitacaoOeResposta.AguardandoEntrega, true, SolicitacaoOeResposta.AceitaMiddleware)]
    [InlineData(SolicitacaoOeResposta.FalhaEntrega, true, SolicitacaoOeResposta.AceitaMiddleware)] // o reenvio manual que dá certo
    [InlineData(SolicitacaoOeResposta.EntregueOe, true, null)] // o middleware já confirmou a entrega ao OE
    [InlineData(SolicitacaoOeResposta.AguardandoEntrega, false, SolicitacaoOeResposta.FalhaEntrega)]
    [InlineData(SolicitacaoOeResposta.AceitaMiddleware, false, null)] // outra assinatura já aceitou: não volta atrás
    [InlineData(null, true, null)]
    public void Situacao_da_resposta_depois_da_entrega_ao_middleware(string? atual, bool entregue, string? esperada) =>
        Assert.Equal(esperada, SolicitacaoOeResposta.DepoisDaEntrega(atual, entregue));

    [Fact]
    public async Task Trilha_adiada_grava_tudo_na_confirmacao_e_so_os_erros_quando_a_transacao_e_desfeita()
    {
        var gravados = new List<string>();
        var trilha = new TrilhaAdiada();
        Assert.False(trilha.Adiando);
        trilha.Iniciar();
        trilha.Adiar(AuditResult.Success, _ => { gravados.Add("criacao_ciclo"); return Task.CompletedTask; });
        trilha.Adiar(AuditResult.Error, _ => { gravados.Add("tentativa_transicao_invalida"); return Task.CompletedTask; });
        await trilha.ConcluirAsync(confirmada: false, Ct);
        Assert.Equal(["tentativa_transicao_invalida"], gravados);
        Assert.False(trilha.Adiando);

        gravados.Clear();
        trilha.Iniciar();
        trilha.Adiar(AuditResult.Success, _ => { gravados.Add("criacao_ciclo"); return Task.CompletedTask; });
        await trilha.ConcluirAsync(confirmada: true, Ct);
        Assert.Equal(["criacao_ciclo"], gravados);
        Assert.Throws<InvalidOperationException>(() => trilha.Adiar(AuditResult.Success, _ => Task.CompletedTask));
    }

    [Fact]
    public async Task Eventos_da_confirmacao_levam_o_Numero_e_a_versao_da_solicitacao_nos_metadados()
    {
        var store = new GuardaStore();
        var bu = new BusinessUnitContext();
        bu.Activate(1);
        var contexto = new DomainEventContexto();
        var service = new DomainEventService(store, new FakeRequestContext(), bu, new FixedClock(DateTime.Now),
            Microsoft.Extensions.Options.Options.Create(new AppEnvironmentOptions()),
            Microsoft.Extensions.Options.Options.Create(new DomainEventOptions()),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<DomainEventService>.Instance, contexto);

        contexto.Ligar(new JsonObject { ["numeroSolicitacao"] = "12345678901", ["versao"] = 2, ["codigoTenant"] = "T1" });
        await service.AddAsync(new DomainEventRequest("ciclo.criado", "ciclo", 7) { BusinessUnitId = 1 }, Ct);
        contexto.Desligar();
        await service.AddAsync(new DomainEventRequest("ciclo.alterado", "ciclo", 7) { BusinessUnitId = 1 }, Ct);

        var comSolicitacao = JsonNode.Parse(store.Eventos[0].MetadataJson)!["solicitacaoOe"]!;
        // O Nº vai inteiro (sem a máscara que trataria 11 dígitos como CPF), nos metadados gravados e no envelope.
        Assert.Equal(("12345678901", 2), (comSolicitacao["numeroSolicitacao"]!.GetValue<string>(), comSolicitacao["versao"]!.GetValue<int>()));
        Assert.Equal("T1", JsonNode.Parse(store.Eventos[0].PayloadJson)!["metadata"]!["solicitacaoOe"]!["codigoTenant"]!.GetValue<string>());
        Assert.Null(JsonNode.Parse(store.Eventos[1].MetadataJson)!["solicitacaoOe"]);
    }

    [Fact]
    public void Ciclos_gravados_com_a_decisao_sao_lidos_pelo_papel()
    {
        var s = new SolicitacaoOe
        {
            DecisaoEstadoJson = """{"ciclos":[{"papel":"novo","cicloId":12},{"papel":"substituido","cicloId":7}],"estadosOperacionais":{}}""",
        };
        Assert.Equal([("novo", 12), ("substituido", 7)], SolicitacaoOeDecisaoService.CiclosDaDecisao(s));
        Assert.Empty(SolicitacaoOeDecisaoService.CiclosDaDecisao(new SolicitacaoOe()));
    }

    [Theory]
    [InlineData(SolicitacaoOeSituacao.AguardandoAnalise, true)]
    [InlineData(SolicitacaoOeSituacao.EmReanalise, true)]
    [InlineData(SolicitacaoOeSituacao.AguardandoCorrecaoOe, false)]
    [InlineData(SolicitacaoOeSituacao.Confirmada, false)]
    [InlineData(SolicitacaoOeSituacao.Recusada, false)]
    [InlineData(SolicitacaoOeSituacao.ConflitoVersao, false)]
    public void So_Aguardando_analise_ou_Em_reanalise_pode_ser_decidida(string situacao, bool pode) =>
        Assert.Equal(pode, SolicitacaoOeDecisao.PodeDecidir(situacao));

    [Fact]
    public void Mensagens_da_decisao_e_os_tipos_de_resposta()
    {
        Assert.Equal("Esta versão foi substituída pela versão 3.", SolicitacaoOeMessages.VersaoSubstituida(3));
        Assert.Equal("Solicitação já decidida por Ana em 21/11/2026 09:30.", SolicitacaoOeMessages.JaDecididaPor("Ana", new DateTime(2026, 11, 21, 9, 30, 0)));
        Assert.Equal("Depende da solicitação nº 300, recusada em 21/11/2026: Não procede",
            SolicitacaoOeMessages.MotivoReanalise("300", new DateTime(2026, 11, 21, 15, 0, 0), "Não procede"));
        Assert.All(SolicitacaoOeEventos.Todos, t => Assert.True(DomainEventCatalog.IsKnown(t), t));
        Assert.True(SolicitacaoOeEventos.EhResposta("conciliacao.confirmada"));
        Assert.False(SolicitacaoOeEventos.EhResposta("ciclo.criado"));
        Assert.Equal("O Ativo está Baixado.", $"O Ativo está {SolicitacaoOeAvaliador.AtivoRotulo("BAIXADO")}.");
        Assert.Equal("nº 12 · série 1 · emissão 19/11/2026 · chave 3526", SolicitacaoOeAvaliador.FormatarNf("12", "1", new DateTime(2026, 11, 19), "3526"));
    }

    private sealed class GuardaStore : IDomainEventStore
    {
        public List<Domain.Eventos.DomainEvent> Eventos { get; } = [];

        public Task<(string? Code, string? Name)?> FindBusinessUnitAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
            Task.FromResult<(string? Code, string? Name)?>(("T1", "Tenant 1"));

        public Task<string?> FindUserNameAsync(int userId, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);

        public Task AppendAsync(Domain.Eventos.DomainEvent domainEvent, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public void Add(Domain.Eventos.DomainEvent domainEvent) => Eventos.Add(domainEvent);
    }
}
