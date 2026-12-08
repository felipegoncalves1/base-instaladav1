using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.EstadoDiario;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.EstadoDiario;
using Techub.BaseInstalada.Domain.Webhooks;
using Techub.Core.Application.Abstractions;
using static Techub.BaseInstalada.Api.Tests.SolicitacoesOeTestData;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B15 — ABI-15 (Estado diário dos ciclos e carga inicial), pelos critérios de aceite: a rotina diária (os ciclos enviados, os lotes de até 500,
/// a integração desabilitada, a execução em andamento, o reenvio do mesmo lote, só as empresas Ativas, a base na última execução Concluída sem falhas
/// com os ciclos dos lotes com falha) e a carga inicial (a verificação com a lista em CSV, a data "Ciclos encerrados desde", só as empresas Ativas e a
/// permissão <c>integracoes</c> alterar). O critério do script de importação está em <c>RunnerTests</c> (ferramenta de carga do .NET).
/// </summary>
public sealed class EstadoDiarioB15ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;
    private const string Rota = "/api/v1/integracoes/oe/estado-diario";
    private static readonly DateTimeOffset Hoje = new(2026, 12, 7, 10, 0, 0, TimeSpan.FromHours(-3));

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        factory.Time.Set(Hoje);
        await factory.GrantAdminAsync(EstadoDiarioMessages.Module, "webhook_events");
        await HabilitarAsync(factory);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? bu = null) => factory.ClientFor(_s.Base.Admin, "admin", bu ?? _s.Base.Bu1);

    /// <summary>A rotina diária como o Worker a chama (escopo de processo de sistema, sem usuário).</summary>
    private async Task<int> RotinaAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().RunAsSystemProcess();
        return await scope.ServiceProvider.GetRequiredService<EstadoDiarioService>().RotinaDiariaAsync(Ct);
    }

    /// <summary>Ciclos gravados direto no banco, de uma vez, com o instante da gravação (o <c>updated_at</c>) no relógio informado.</summary>
    private async Task<List<int>> CiclosAsync(int bu, int quantidade, string status, string prefixo, DateTimeOffset? gravadoEm = null,
        Action<BaseInstaladaCiclo, int>? ajustar = null)
    {
        factory.Time.Set(gravadoEm ?? Hoje);
        try
        {
            return await factory.WithDbAsync(async db =>
            {
                var ciclos = Enumerable.Range(1, quantidade).Select(i =>
                {
                    var c = new BaseInstaladaCiclo
                    {
                        BusinessUnitId = bu, CicloCodigo = $"{prefixo}-{i:000000}", AtivoId = _s.Ativo1, DataInicio = new DateTime(2026, 6, 1), Status = status,
                        Situacao = CicloStateMachine.SituacaoOf(status), ProjetoId = bu == _s.Base.Bu1 ? _s.Base.ProjetoAtivo : null,
                        ClienteId = bu == _s.Base.Bu1 ? _s.Cliente : null, ContratoId = bu == _s.Base.Bu1 ? _s.Base.Contrato : null,
                        DataAtivacao = status == CicloStatus.Pendente ? null : new DateTime(2026, 6, 1),
                    };
                    ajustar?.Invoke(c, i);
                    return c;
                }).ToList();
                db.BaseInstaladaCiclos.AddRange(ciclos);
                await db.SaveChangesAsync(Ct);
                return ciclos.Select(c => c.Id).ToList();
            });
        }
        finally
        {
            factory.Time.Set(Hoje);
        }
    }

    private Task<int> ExecucaoAsync(int bu, string situacao, DateTime iniciadaEm, string tipo = EstadoDiarioTipo.Diaria) =>
        factory.WithDbAsync(async db =>
        {
            var e = new EstadoDiarioExecucao
            {
                BusinessUnitId = bu, Tipo = tipo, Situacao = situacao, IniciadaEm = iniciadaEm,
                ConcluidaEm = situacao == EstadoDiarioSituacao.EmAndamento ? null : iniciadaEm.AddMinutes(5),
            };
            db.EstadoDiarioExecucoes.Add(e);
            await db.SaveChangesAsync(Ct);
            return e.Id;
        });

    private Task<List<EstadoDiarioExecucao>> ExecucoesAsync() =>
        factory.WithDbAsync(db => db.EstadoDiarioExecucoes.IgnoreQueryFilters().AsNoTracking().OrderBy(e => e.Id).ToListAsync(Ct));

    private Task<List<(string EventId, int? Bu, JsonNode Data)>> EventosAsync(string tipo = EstadoDiarioMessages.EventoEstado) =>
        factory.WithDbAsync(async db => (await db.DomainEvents.AsNoTracking().Where(e => e.EventType == tipo).OrderBy(e => e.Id).ToListAsync(Ct))
            .Select(e => (e.EventId, e.BusinessUnitId, JsonNode.Parse(e.PayloadJson)!["data"]!)).ToList());

    private Task SituacaoDaEmpresaAsync(int bu, string status) =>
        factory.WithDbAsync(async db =>
        {
            (await db.BusinessUnits.IgnoreQueryFilters().SingleAsync(b => b.Id == bu, Ct)).Status = status;
            return await db.SaveChangesAsync(Ct);
        });

    // ── CA1: Rotina diária ──────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_1200_nao_finais_e_30_Encerrados_ontem_vao_em_3_lotes_e_o_historico_registra_Concluida()
    {
        await SituacaoDaEmpresaAsync(_s.Base.Bu2, EmpresaStatus.Bloqueada); // só a empresa do teste
        await ExecucaoAsync(_s.Base.Bu1, EstadoDiarioSituacao.Concluida, new DateTime(2026, 12, 5, 2, 0, 0));
        // Encerrados antes da base (não mudaram desde a última execução Concluída): ficam fora.
        await CiclosAsync(_s.Base.Bu1, 5, CicloStatus.Encerrado, "ANTIGO", new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(-3)));
        await CiclosAsync(_s.Base.Bu1, 1200, CicloStatus.Ativo, "ATIVO", new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.FromHours(-3)));
        await CiclosAsync(_s.Base.Bu1, 30, CicloStatus.Encerrado, "ONTEM", new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.FromHours(-3)));

        Assert.Equal(1, await RotinaAsync());
        var execucao = (await ExecucoesAsync()).Last();
        Assert.Equal((EstadoDiarioTipo.Diaria, EstadoDiarioSituacao.Concluida, 1230, 3, new DateTime(2026, 12, 5, 2, 0, 0)),
            (execucao.Tipo, execucao.Situacao, execucao.CiclosEnviados, execucao.TotalLotes, execucao.BaseEm));
        var eventos = await EventosAsync();
        Assert.Equal([500, 500, 230], eventos.Select(e => e.Data["ciclos"]!.AsArray().Count).ToList());
        Assert.All(eventos, e => Assert.Equal((execucao.Id, 3, "BU1"), (e.Data["execucaoId"]!.GetValue<int>(), e.Data["totalLotes"]!.GetValue<int>(),
            e.Data["codigoTenant"]!.GetValue<string>())));
        Assert.Equal([1, 2, 3], eventos.Select(e => e.Data["lote"]!.GetValue<int>()).ToList());
        Assert.Equal($"{execucao.Id}-2", eventos[1].Data["chaveIdempotencia"]!.GetValue<string>());
        Assert.Equal("2026-12-07", eventos[0].Data["dataReferencia"]!.GetValue<string>());
        // O estado operacional na estrutura da ABI-14.
        Assert.NotNull(eventos[0].Data["ciclos"]![0]!["identificacao"]!["cicloCodigo"]);
        Assert.Equal(3, await factory.WithDbAsync(db => db.EstadoDiarioLotes.CountAsync(l => l.ExecucaoId == execucao.Id, Ct)));

        // Já rodou hoje: não roda de novo no mesmo dia.
        Assert.Equal(0, await RotinaAsync());
        var historico = (await (await Admin().GetAsync(Rota, Ct)).JsonAsync()).AssertSuccess(EstadoDiarioMessages.Historico);
        var primeira = historico.GetProperty("itens")[0];
        Assert.Equal(("Diária", "Concluída", 1230, 3, 0), (primeira.GetProperty("tipo_rotulo").GetString(), primeira.GetProperty("situacao_rotulo").GetString(),
            primeira.GetProperty("ciclos_enviados").GetInt32(), primeira.GetProperty("total_lotes").GetInt32(), primeira.GetProperty("lotes_com_falha").GetInt32()));
    }

    [Fact]
    public async Task CA1_integracao_desabilitada_a_rotina_nao_roda_e_em_andamento_o_executar_agora_recusa()
    {
        await CiclosAsync(_s.Base.Bu1, 3, CicloStatus.Ativo, "A");
        await HabilitarAsync(factory, habilitada: false);
        Assert.Equal(0, await RotinaAsync());
        Assert.Empty(await ExecucoesAsync());

        await HabilitarAsync(factory);
        await ExecucaoAsync(_s.Base.Bu1, EstadoDiarioSituacao.EmAndamento, Hoje.DateTime.AddMinutes(-10), EstadoDiarioTipo.Manual);
        var recusa = await Admin().PostAsync($"{Rota}/executar", null, Ct);
        Assert.Equal(HttpStatusCode.Conflict, recusa.StatusCode);
        (await recusa.JsonAsync()).AssertError(EstadoDiarioMessages.EmAndamentoCodigo, "Já há execução em andamento");
        Assert.Single(await ExecucoesAsync());

        // A execução Em andamento há mais de 6 horas é dada como interrompida (Falhou) e a nova roda.
        await factory.WithDbAsync(async db =>
        {
            (await db.EstadoDiarioExecucoes.IgnoreQueryFilters().SingleAsync(Ct)).IniciadaEm = Hoje.DateTime.AddHours(-7);
            return await db.SaveChangesAsync(Ct);
        });
        var executada = (await (await Admin().PostAsync($"{Rota}/executar", null, Ct)).JsonAsync()).AssertSuccess(EstadoDiarioMessages.Executada);
        Assert.Equal(("MANUAL", "CONCLUIDA", 3, "Usuário admin"), (executada.GetProperty("tipo").GetString(), executada.GetProperty("situacao").GetString(),
            executada.GetProperty("ciclos_enviados").GetInt32(), executada.GetProperty("usuario").GetString()));
        Assert.Equal(EstadoDiarioSituacao.Falhou, (await ExecucoesAsync())[0].Situacao);
    }

    [Fact]
    public async Task CA1_o_lote_reenviado_depois_da_falha_leva_o_mesmo_evento_a_mesma_execucao_e_o_mesmo_lote()
    {
        await CiclosAsync(_s.Base.Bu1, 2, CicloStatus.Ativo, "A");
        var executada = (await (await Admin().PostAsync($"{Rota}/executar", null, Ct)).JsonAsync()).AssertSuccess(EstadoDiarioMessages.Executada);
        var execucaoId = executada.GetProperty("id").GetInt32();
        var evento = (await EventosAsync()).Single();

        // A entrega do lote ao middleware esgota as tentativas: a execução fica Concluída com falhas.
        var entrega = await factory.WithDbAsync(async db =>
        {
            var assinatura = new WebhookSubscription
            {
                BusinessUnitId = _s.Base.Bu1, Name = "Middleware", EventType = EstadoDiarioMessages.EventoEstado, TargetUrl = "https://middleware.exemplo/bi",
                SecretEncrypted = "x",
            };
            db.WebhookSubscriptions.Add(assinatura);
            await db.SaveChangesAsync(Ct);
            var domainEventId = await db.DomainEvents.Where(e => e.EventId == evento.EventId).Select(e => e.Id).SingleAsync(Ct);
            var d = new WebhookDelivery
            {
                SubscriptionId = assinatura.Id, BusinessUnitId = _s.Base.Bu1, DomainEventId = domainEventId, EventId = evento.EventId,
                EventType = EstadoDiarioMessages.EventoEstado, PayloadJson = "{}", Status = "DEAD_LETTER", AttemptsCount = 5, LastError = "HTTP 503",
                IdempotencyKey = $"{evento.EventId}_{assinatura.Id}",
            };
            db.WebhookDeliveries.Add(d);
            await db.SaveChangesAsync(Ct);
            await new Techub.BaseInstalada.Data.Repositories.WebhookDispatchStore(db).AtualizarLoteEstadoAsync(evento.EventId, entregue: false, Ct);
            return d.Id;
        });
        var execucao = (await ExecucoesAsync()).Single();
        Assert.Equal((EstadoDiarioSituacao.ConcluidaComFalhas, 1), (execucao.Situacao, execucao.LotesComFalha));

        // Reenviar: a mesma entrega volta à fila, com o mesmo evento — nenhum evento novo; o conteúdo leva a mesma execução e o mesmo lote.
        var reenvio = await Admin().PostAsync($"/api/v1/webhooks/deliveries/{entrega}/retry", null, Ct);
        Assert.Equal(HttpStatusCode.OK, reenvio.StatusCode);
        var d2 = await factory.WithDbAsync(db => db.WebhookDeliveries.AsNoTracking().SingleAsync(x => x.Id == entrega, Ct));
        Assert.Equal(("PENDING", evento.EventId), (d2.Status, d2.EventId));
        var mesmo = (await EventosAsync()).Single();
        Assert.Equal((evento.EventId, execucaoId, 1, $"{execucaoId}-1"), (mesmo.EventId, mesmo.Data["execucaoId"]!.GetValue<int>(), mesmo.Data["lote"]!.GetValue<int>(),
            mesmo.Data["chaveIdempotencia"]!.GetValue<string>()));

        // Entregue no reenvio: o lote passa a Entregue e a execução volta a Concluída.
        await factory.WithDbAsync(async db =>
        {
            await new Techub.BaseInstalada.Data.Repositories.WebhookDispatchStore(db).AtualizarLoteEstadoAsync(evento.EventId, entregue: true, Ct);
            return 0;
        });
        execucao = (await ExecucoesAsync()).Single();
        Assert.Equal((EstadoDiarioSituacao.Concluida, 0), (execucao.Situacao, execucao.LotesComFalha));
    }

    [Fact]
    public async Task CA1_so_a_empresa_Ativa_entra_na_rotina_e_a_Bloqueada_e_a_Inativa_ficam_fora()
    {
        await CiclosAsync(_s.Base.Bu1, 2, CicloStatus.Ativo, "T1");
        await CiclosAsync(_s.Base.Bu2, 3, CicloStatus.Ativo, "T2");
        await SituacaoDaEmpresaAsync(_s.Base.Bu2, EmpresaStatus.Bloqueada);
        Assert.Equal(1, await RotinaAsync());
        Assert.All(await ExecucoesAsync(), e => Assert.Equal(_s.Base.Bu1, e.BusinessUnitId));
        var eventos = await EventosAsync();
        Assert.Equal(_s.Base.Bu1, Assert.Single(eventos).Bu);
        Assert.Equal(2, eventos[0].Data["ciclos"]!.AsArray().Count);

        // No dia seguinte, com a T2 Inativa: nenhum ciclo da T2.
        factory.Time.Set(Hoje.AddDays(1));
        await SituacaoDaEmpresaAsync(_s.Base.Bu2, EmpresaStatus.Inativa);
        Assert.Equal(1, await RotinaAsync());
        Assert.DoesNotContain(await EventosAsync(), e => e.Bu == _s.Base.Bu2);
        Assert.DoesNotContain(await ExecucoesAsync(), e => e.BusinessUnitId == _s.Base.Bu2);
    }

    [Fact]
    public async Task CA1_depois_da_execucao_Concluida_com_falhas_a_base_e_a_ultima_sem_falhas_e_o_ciclo_do_lote_falho_vai_de_novo()
    {
        await SituacaoDaEmpresaAsync(_s.Base.Bu2, EmpresaStatus.Bloqueada);
        var antigo = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(-3));
        var encerrado = (await CiclosAsync(_s.Base.Bu1, 1, CicloStatus.Encerrado, "ENC", antigo)).Single();
        var outroEncerrado = (await CiclosAsync(_s.Base.Bu1, 1, CicloStatus.Encerrado, "ENC2", antigo)).Single();
        await CiclosAsync(_s.Base.Bu1, 1, CicloStatus.Ativo, "ATV", antigo);
        await ExecucaoAsync(_s.Base.Bu1, EstadoDiarioSituacao.Concluida, new DateTime(2026, 12, 4, 2, 0, 0)); // a última sem falhas
        var ontem = await ExecucaoAsync(_s.Base.Bu1, EstadoDiarioSituacao.ConcluidaComFalhas, new DateTime(2026, 12, 6, 2, 0, 0));
        await factory.WithDbAsync(async db =>
        {
            db.EstadoDiarioLotes.AddRange(
                new EstadoDiarioLote { BusinessUnitId = _s.Base.Bu1, ExecucaoId = ontem, Lote = 1, TotalLotes = 2, EventId = Guid.NewGuid().ToString(),
                    QuantidadeCiclos = 1, CicloIdsJson = $"[{outroEncerrado}]", SituacaoEntrega = EstadoDiarioEntrega.Entregue },
                new EstadoDiarioLote { BusinessUnitId = _s.Base.Bu1, ExecucaoId = ontem, Lote = 2, TotalLotes = 2, EventId = Guid.NewGuid().ToString(),
                    QuantidadeCiclos = 1, CicloIdsJson = $"[{encerrado}]", SituacaoEntrega = EstadoDiarioEntrega.FalhaEntrega });
            return await db.SaveChangesAsync(Ct);
        });

        Assert.Equal(1, await RotinaAsync());
        var hoje = (await ExecucoesAsync()).Last();
        Assert.Equal(new DateTime(2026, 12, 4, 2, 0, 0), hoje.BaseEm);
        var enviados = (await EventosAsync()).SelectMany(e => e.Data["ciclos"]!.AsArray()).Select(c => c!["identificacao"]!["id"]!.GetValue<int>()).ToList();
        Assert.Contains(encerrado, enviados); // o Encerrado do lote 2 com falha vai de novo
        Assert.DoesNotContain(outroEncerrado, enviados); // o do lote entregue (e não alterado desde a base) não
        Assert.Equal(2, enviados.Count);
    }

    // ── CA2: Carga inicial ──────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_verificacao_mostra_Data_de_Implantacao_ausente_50_com_a_lista_em_CSV()
    {
        // 50 ciclos Ativos sem Data de Implantação, cada um com o seu Ativo (sem "mais de um ciclo vigente").
        var ativos = await factory.WithDbAsync(async db =>
        {
            var novos = Enumerable.Range(1, 50).Select(i => new Techub.BaseInstalada.Domain.Ativos.Ativo
            {
                BusinessUnitId = _s.Base.Bu1, Descricao = $"Ativo {i}", NumeroSerie = $"SN-CARGA-{i:000}", Status = "ATIVO",
            }).ToList();
            db.Ativos.AddRange(novos);
            await db.SaveChangesAsync(Ct);
            return novos.Select(a => a.Id).ToList();
        });
        await CiclosAsync(_s.Base.Bu1, 50, CicloStatus.Ativo, "SEMDATA", ajustar: (c, i) =>
        {
            c.DataAtivacao = null;
            c.AtivoId = ativos[i - 1];
        });

        var resposta = await Admin().GetAsync($"{Rota}/carga-inicial/verificacao?encerrados_desde=2026-01-01", Ct);
        var v = (await resposta.JsonAsync()).AssertSuccess(EstadoDiarioMessages.Verificacao);
        var item = v.GetProperty("verificacoes").EnumerateArray().Single(x => x.GetProperty("codigo").GetString() == "DATA_IMPLANTACAO_AUSENTE");
        Assert.Equal(("Data de Implantação ausente", 50), (item.GetProperty("verificacao").GetString(), item.GetProperty("ciclos").GetInt32()));
        Assert.Equal((50, 1), (v.GetProperty("ciclos_a_enviar").GetInt32(), v.GetProperty("lotes").GetInt32()));

        var csv = await Admin().GetAsync($"{Rota}/carga-inicial/verificacao/export?encerrados_desde=2026-01-01", Ct);
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        var linhas = Encoding.UTF8.GetString(await csv.Content.ReadAsByteArrayAsync(Ct)).TrimStart('﻿').Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("Ciclo;Status;Projeto;Contrato;Loja;Número de série;Verificação;Mensagem", linhas[0]);
        Assert.Equal(50, linhas.Count(l => l.Contains("Data de Implantação ausente", StringComparison.Ordinal)));

        Assert.Equal(HttpStatusCode.BadRequest, (await Admin().GetAsync($"{Rota}/carga-inicial/verificacao", Ct)).StatusCode);
    }

    [Fact]
    public async Task CA2_a_carga_envia_os_nao_finais_e_os_finais_com_encerramento_cancelamento_ou_devolucao_desde_a_data()
    {
        var naoFinais = await CiclosAsync(_s.Base.Bu1, 2, CicloStatus.Ativo, "NF");
        var encerradoDepois = (await CiclosAsync(_s.Base.Bu1, 1, CicloStatus.Encerrado, "E1", ajustar: (c, _) => c.DataEncerramento = new DateTime(2026, 3, 1))).Single();
        var encerradoAntes = (await CiclosAsync(_s.Base.Bu1, 1, CicloStatus.Encerrado, "E2", ajustar: (c, _) => c.DataEncerramento = new DateTime(2025, 12, 1))).Single();
        var canceladoDepois = (await CiclosAsync(_s.Base.Bu1, 1, CicloStatus.Cancelado, "C1", ajustar: (c, _) => c.DataCancelamento = new DateTime(2026, 2, 1))).Single();
        var devolvidoDepois = (await CiclosAsync(_s.Base.Bu1, 1, CicloStatus.Encerrado, "D1", ajustar: (c, _) =>
        {
            c.DataEncerramento = new DateTime(2025, 12, 20);
            c.DataDevolucao = new DateTime(2026, 1, 5);
        })).Single();

        var carga = (await (await Admin().PostAsJsonAsync($"{Rota}/carga-inicial", new { encerrados_desde = "2026-01-01" }, Ct)).JsonAsync())
            .AssertSuccess(EstadoDiarioMessages.CargaExecutada);
        Assert.Equal(("CARGA_INICIAL", "CONCLUIDA", 5), (carga.GetProperty("tipo").GetString(), carga.GetProperty("situacao").GetString(),
            carga.GetProperty("ciclos_enviados").GetInt32()));
        var evento = Assert.Single(await EventosAsync(EstadoDiarioMessages.EventoCarga));
        Assert.Empty(await EventosAsync());
        var enviados = evento.Data["ciclos"]!.AsArray().Select(c => c!["identificacao"]!["id"]!.GetValue<int>()).ToList();
        Assert.Equal(naoFinais.Concat([encerradoDepois, canceladoDepois, devolvidoDepois]).Order().ToList(), enviados);
        Assert.DoesNotContain(encerradoAntes, enviados);
        Assert.Equal("2026-01-01", evento.Data["encerradosDesde"]!.GetValue<string>());

        // A carga pode ser repetida (outra execução, os mesmos ciclos); não gera Solicitação de Conciliação.
        Assert.Equal(HttpStatusCode.OK, (await Admin().PostAsJsonAsync($"{Rota}/carga-inicial", new { encerrados_desde = "2026-01-01" }, Ct)).StatusCode);
        Assert.Equal(2, (await EventosAsync(EstadoDiarioMessages.EventoCarga)).Count);
        Assert.False(await factory.WithDbAsync(db => db.SolicitacoesOe.AnyAsync(Ct)));
    }

    [Fact]
    public async Task CA2_so_a_empresa_Ativa_entra_na_carga_e_sem_integracoes_alterar_a_aplicacao_nega()
    {
        await CiclosAsync(_s.Base.Bu1, 2, CicloStatus.Ativo, "T1");
        await CiclosAsync(_s.Base.Bu2, 3, CicloStatus.Ativo, "T2");
        await SituacaoDaEmpresaAsync(_s.Base.Bu2, EmpresaStatus.Encerrada);
        Assert.Equal(HttpStatusCode.OK, (await Admin().PostAsJsonAsync($"{Rota}/carga-inicial", new { encerrados_desde = "2026-01-01" }, Ct)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().RunAsSystemProcess();
            var t2 = await scope.ServiceProvider.GetRequiredService<EstadoDiarioService>().ExecutarAsync(_s.Base.Bu2, EstadoDiarioTipo.CargaInicial,
                new DateTime(2026, 1, 1), Ct);
            Assert.True(t2.IsFailure);
            Assert.Equal(("EMPRESA_NAO_ATIVA", "Empresa Encerrada na Base Instalada"), (t2.Error!.Code, t2.Error.Message));
        }
        var evento = Assert.Single(await EventosAsync(EstadoDiarioMessages.EventoCarga));
        Assert.Equal((_s.Base.Bu1, 2), (evento.Bu, evento.Data["ciclos"]!.AsArray().Count));

        // Só consultar em integracoes: o histórico abre, a carga e o "Executar agora" são negados (403 com a negação).
        await factory.GrantAsync("Operador", false, true, false, false, EstadoDiarioMessages.Module);
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync(Rota, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.PostAsJsonAsync($"{Rota}/carga-inicial", new { encerrados_desde = "2026-01-01" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.PostAsync($"{Rota}/executar", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.GetAsync($"{Rota}/carga-inicial/verificacao?encerrados_desde=2026-01-01", Ct)).StatusCode);
        Assert.True(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "acesso_negado_operacional" && a.Entity == EstadoDiarioMessages.Module, Ct)));
    }
}
