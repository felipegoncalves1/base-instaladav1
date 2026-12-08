using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.EstadoDiario;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.PendenciasIntegracao;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Data.Auditing;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.BaseInstalada.Domain.EstadoDiario;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Webhooks;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Bloco B15 em SQL Server real: a migration <c>B15_ReanaliseMovimentacoesEstadoDiarioPendencias</c> (colunas, tabelas, CHECKs e FKs confiáveis, o índice
/// único da execução Em andamento e o da ciência), a confirmação da Troca de Endereço numa só transação com a operação da ABI-08 (a falha da resposta
/// desfaz a origem Em movimentação e o destino — ABI-06), o pedido de correção (ABI-05) com a fila filtrada pelo indicador, a execução do estado diário
/// (ABI-15: lotes e eventos, a leitura em conjunto igual à de um ciclo e a verificação da carga igual ao painel) e as consultas das pendências de
/// integração traduzidas (ABI-16).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class B15Tests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SqlServerTestDatabase Db
    {
        get
        {
            Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
            return fixture.Database;
        }
    }

    private static async Task<T> Scalar<T>(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return (T)Convert.ChangeType((await command.ExecuteScalarAsync())!, typeof(T), CultureInfo.InvariantCulture);
    }

    private static async Task ExecAsync(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private sealed class FalhandoStore(DomainEventStore inner, string tipo) : IDomainEventStore
    {
        public Task<(string? Code, string? Name)?> FindBusinessUnitAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
            inner.FindBusinessUnitAsync(businessUnitId, cancellationToken);

        public Task<string?> FindUserNameAsync(int userId, CancellationToken cancellationToken = default) => inner.FindUserNameAsync(userId, cancellationToken);

        public Task AppendAsync(DomainEvent domainEvent, CancellationToken cancellationToken = default) => inner.AppendAsync(domainEvent, cancellationToken);

        public void Add(DomainEvent domainEvent)
        {
            if (domainEvent.EventType == tipo) throw new InvalidOperationException("Falha simulada na gravação do evento.");
            inner.Add(domainEvent);
        }
    }

    private static ServiceProvider Falhando(SqlServerTestDatabase db, string tipo) =>
        SqlServerTestDatabase.BuildServices(db.ConnectionString, services =>
        {
            services.AddScoped<DomainEventStore>();
            services.AddScoped<IDomainEventStore>(sp => new FalhandoStore(sp.GetRequiredService<DomainEventStore>(), tipo));
        });

    private sealed record Cenario(int Bu, int User, int Projeto, string CodigoProjeto, int Contrato, int Loja, string CodigoLoja, int LojaDestino,
        string CodigoLojaDestino);

    /// <summary>Empresa, usuário, Projeto (desde 2026-01-01), Contrato e duas lojas com Vínculo de Cliente com o Projeto.</summary>
    private static async Task<Cenario> SeedAsync(SqlServerTestDatabase db)
    {
        var bu = await db.BusinessUnitAsync();
        var user = await db.UserAsync();
        return await db.WithDbAsync(async c =>
        {
            var projeto = await c.SaveAsync(new Projeto
            {
                BusinessUnitId = bu, CodigoProjeto = $"P{TestData.Unique()}", NomeProjeto = $"P {TestData.Unique()}", DataInicio = new DateTime(2026, 1, 1),
            });
            var contrato = await c.SaveAsync(new Contrato { BusinessUnitId = bu, ProjetoId = projeto.Id, NumeroContrato = $"CT-{TestData.Unique()}" });
            var loja = await c.SaveAsync(Cliente.Create(bu, $"Loja {TestData.Unique()}", "Loja", "11222333000181", $"Rua {TestData.Unique()}",
                $"{Random.Shared.Next(100000, 999999)}/01", ClienteStatus.Ativo));
            var destino = await c.SaveAsync(Cliente.Create(bu, $"Destino {TestData.Unique()}", "Destino", "22333444000172", $"Rua {TestData.Unique()}",
                $"{Random.Shared.Next(100000, 999999)}/02", ClienteStatus.Ativo));
            c.VinculosClientes.Add(VinculoCliente.Create(bu, loja.Id, projeto.Id, null, new DateTime(2026, 1, 1), null));
            c.VinculosClientes.Add(VinculoCliente.Create(bu, destino.Id, projeto.Id, null, new DateTime(2026, 1, 1), null));
            await c.SaveChangesAsync(Ct);
            return new Cenario(bu, user, projeto.Id, projeto.CodigoProjeto, contrato.Id, loja.Id, loja.CodigoTerceiros!, destino.Id, destino.CodigoTerceiros!);
        });
    }

    private static Task<int> CicloAsync(SqlServerTestDatabase db, Cenario s, string status = CicloStatus.Ativo, Action<BaseInstaladaCiclo>? ajustar = null) =>
        db.WithDbAsync(async c =>
        {
            var k = TestData.Ciclo(s.Bu, await db.AtivoAsync(s.Bu, $"SN-{TestData.Unique()}"));
            (k.ClienteId, k.ProjetoId, k.ContratoId, k.DataAtivacao, k.Monitoramento, k.Status, k.Situacao) =
                (s.Loja, s.Projeto, s.Contrato, new DateTime(2026, 6, 1), true, status, CicloStateMachine.SituacaoOf(status));
            ajustar?.Invoke(k);
            return (await c.SaveAsync(k)).Id;
        });

    /// <summary>Uma solicitação recebida (dado preparado no teste: a versão 1 vigente com os itens), Aguardando análise ou na situação informada.</summary>
    private static Task<int> SolicitacaoAsync(SqlServerTestDatabase db, Cenario s, string numero, string tipo, JsonObject dados, JsonArray itens,
        string situacao = SolicitacaoOeSituacao.AguardandoAnalise, string? dependeDe = null, int? recusada = null) => db.WithDbAsync(async c =>
    {
        var abertaEm = new DateTime(2026, 11, 20, 10, 0, 0);
        var sol = await c.SaveAsync(new SolicitacaoOe
        {
            BusinessUnitId = s.Bu, NumeroSolicitacao = numero, TipoOperacao = tipo, VersaoVigente = 1, AbertaEm = abertaEm, ResponsavelOeNome = "Fulano",
            ResponsavelOeLogin = "fulano", ProjetoCodigo = s.CodigoProjeto, Situacao = situacao, SolicitacaoRecusadaId = recusada,
            CicloId = itens.OfType<JsonObject>().Select(i => SolicitacaoOeLeitor.Inteiro(i["cicloId"])).FirstOrDefault(x => x is not null),
        });
        var versao = await c.SaveAsync(new SolicitacaoOeVersao
        {
            BusinessUnitId = s.Bu, SolicitacaoId = sol.Id, NumeroSolicitacao = numero, Versao = 1, TipoOperacao = tipo, ResponsavelOeNome = "Fulano",
            ResponsavelOeLogin = "fulano", VersaoRegistradaEm = abertaEm, RecebidaEm = abertaEm, DadosPropostosJson = dados.ToJsonString(),
            CadastrosJson = "{}", RespostaStatus = 201, Justificativa = "Fim",
        });
        var ordem = 0;
        foreach (var item in itens.OfType<JsonObject>())
            c.SolicitacaoOeItens.Add(new SolicitacaoOeItem
            {
                BusinessUnitId = s.Bu, SolicitacaoId = sol.Id, VersaoId = versao.Id, Versao = 1, Ordem = ++ordem, IdCicloOe = SolicitacaoOeLeitor.Texto(item["idCicloOe"])!,
                CicloId = SolicitacaoOeLeitor.Inteiro(item["cicloId"]), NumeroSerie = "SN", Papel = SolicitacaoOeLeitor.Texto(item["papel"]),
            });
        if (dependeDe is not null)
            c.SolicitacaoOeDependencias.Add(new SolicitacaoOeDependencia
            {
                BusinessUnitId = s.Bu, SolicitacaoId = sol.Id, VersaoId = versao.Id, Versao = 1, NumeroSolicitacao = dependeDe,
            });
        await c.SaveChangesAsync(Ct);
        return sol.Id;
    });

    private static async Task<T> NaRequisicaoAsync<T>(IServiceProvider services, Cenario s, Func<IServiceProvider, Task<T>> acao)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().Activate(s.Bu);
        scope.ServiceProvider.GetRequiredService<TestUser>().Id = s.User;
        // "Todos os Projetos da empresa", com as permissões das abas das pendências de integração (ABI-16).
        var global = TestData.Global(s.User, s.Bu);
        scope.ServiceProvider.GetRequiredService<OperationalScopeContext>().Set(global with
        {
            Permissions = [.. global.Permissions, .. new[] { "webhook_events", "eventos_dominio", "integracoes" }
                .Select(m => new EffectivePermissionDto(m, null, true, true, true, true))],
        });
        return await acao(scope.ServiceProvider);
    }

    // ── Migration ──────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Migration_B15_cria_colunas_tabelas_CHECKs_e_FKs_confiaveis_e_os_indices_unicos_da_execucao_e_da_ciencia()
    {
        var db = Db;
        Assert.Equal(6, await Scalar<int>(db.ConnectionString, """
            SELECT COUNT(*) FROM sys.columns WHERE [object_id] = OBJECT_ID(N'dbo.oe_solicitacoes') AND [name] IN (N'correcao_inconsistencia',
                N'correcao_o_que_corrigir', N'correcao_campos_json', N'correcao_solicitada_por', N'correcao_solicitada_em', N'nova_versao_apos_correcao')
            """));
        Assert.Equal(3, await Scalar<int>(db.ConnectionString,
            "SELECT COUNT(*) FROM sys.tables WHERE [name] IN (N'oe_estado_execucoes', N'oe_estado_lotes', N'integracao_pendencias_ciencia')"));
        Assert.Equal(5, await Scalar<int>(db.ConnectionString, """
            SELECT COUNT(*) FROM sys.check_constraints WHERE [name] IN (N'CK_oe_estado_execucoes_tipo', N'CK_oe_estado_execucoes_situacao',
                N'CK_oe_estado_lotes_situacao_entrega', N'CK_oe_estado_lotes_lote', N'CK_integracao_pendencias_ciencia_origem') AND [is_not_trusted] = 0
            """));
        Assert.Equal(7, await Scalar<int>(db.ConnectionString, """
            SELECT COUNT(*) FROM sys.foreign_keys WHERE [is_not_trusted] = 0 AND [name] IN (N'oe_solicitacoes_correcao_solicitada_por_foreign',
                N'oe_estado_execucoes_business_unit_id_foreign', N'oe_estado_execucoes_usuario_id_foreign', N'oe_estado_lotes_business_unit_id_foreign',
                N'oe_estado_lotes_execucao_id_foreign', N'integracao_pendencias_ciencia_business_unit_id_foreign',
                N'integracao_pendencias_ciencia_registrada_por_foreign')
            """));
        var s = await SeedAsync(db);
        await ExecAsync(db.ConnectionString,
            $"INSERT INTO [dbo].[oe_estado_execucoes] ([business_unit_id], [tipo], [situacao], [iniciada_em]) VALUES ({s.Bu}, N'MANUAL', N'EM_ANDAMENTO', SYSDATETIME())");
        var duas = await Assert.ThrowsAsync<SqlException>(() => ExecAsync(db.ConnectionString,
            $"INSERT INTO [dbo].[oe_estado_execucoes] ([business_unit_id], [tipo], [situacao], [iniciada_em]) VALUES ({s.Bu}, N'DIARIA', N'EM_ANDAMENTO', SYSDATETIME())"));
        Assert.Equal(2601, duas.Number); // uma execução Em andamento por empresa
        await ExecAsync(db.ConnectionString,
            $"INSERT INTO [dbo].[oe_estado_execucoes] ([business_unit_id], [tipo], [situacao], [iniciada_em]) VALUES ({s.Bu}, N'DIARIA', N'CONCLUIDA', SYSDATETIME())");
        var tipo = await Assert.ThrowsAsync<SqlException>(() => ExecAsync(db.ConnectionString,
            $"INSERT INTO [dbo].[oe_estado_execucoes] ([business_unit_id], [tipo], [situacao], [iniciada_em]) VALUES ({s.Bu}, N'OUTRO', N'CONCLUIDA', SYSDATETIME())"));
        Assert.Equal(547, tipo.Number);
        await ExecAsync(db.ConnectionString, $"""
            INSERT INTO [dbo].[integracao_pendencias_ciencia] ([business_unit_id], [origem], [referencia_id], [observacao], [registrada_por], [registrada_em])
            VALUES ({s.Bu}, N'EVENTO', 1, N'x', {s.User}, SYSDATETIME())
            """);
        var ciencia = await Assert.ThrowsAsync<SqlException>(() => ExecAsync(db.ConnectionString, $"""
            INSERT INTO [dbo].[integracao_pendencias_ciencia] ([business_unit_id], [origem], [referencia_id], [observacao], [registrada_por], [registrada_em])
            VALUES ({s.Bu}, N'EVENTO', 1, N'y', {s.User}, SYSDATETIME())
            """));
        Assert.Equal(2601, ciencia.Number);
    }

    // ── ABI-06: Troca de Endereço numa transação ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Confirmacao_da_Troca_de_Endereco_e_uma_transacao_so_a_falha_da_resposta_desfaz_a_origem_e_o_destino()
    {
        var db = Db;
        var s = await SeedAsync(db);
        var origem = await CicloAsync(db, s);
        var numero = $"T{TestData.Unique()}";
        var id = await SolicitacaoAsync(db, s, numero, SolicitacaoOeTipo.TrocaEndereco,
            new JsonObject
            {
                ["codigoTerceirosDestino"] = s.CodigoLojaDestino, ["dataSaidaLocalidadeOrigem"] = "2026-11-10", ["idCicloOeDestino"] = "OE-D", ["statusDestino"] = "PENDENTE",
            },
            new JsonArray(new JsonObject { ["idCicloOe"] = "OE-O", ["cicloId"] = origem, ["papel"] = "ORIGEM" }, new JsonObject { ["idCicloOe"] = "OE-D", ["papel"] = "DESTINO" }));
        var entrada = new SolicitacaoOeConfirmarInput { Versao = 1, CienteAlertas = true };

        foreach (var tipo in new[] { SolicitacaoOeEventos.Confirmada, "ciclo.troca_endereco_iniciada" })
        {
            await using var falhando = Falhando(db, tipo);
            await Assert.ThrowsAsync<OperationNotRecordedException>(() => NaRequisicaoAsync(falhando, s,
                sp => sp.GetRequiredService<SolicitacaoOeDecisaoService>().ConfirmarAsync(id, entrada, Ct)));
            Assert.Equal("ATIVO", await Scalar<string>(db.ConnectionString, $"SELECT [status] FROM [dbo].[base_instalada_ciclos] WHERE [id] = {origem}"));
            Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[base_instalada_ciclos] WHERE [ciclo_origem_id] = {origem}"));
            Assert.Equal("AGUARDANDO_ANALISE", await Scalar<string>(db.ConnectionString, $"SELECT [situacao] FROM [dbo].[oe_solicitacoes] WHERE [id] = {id}"));
            Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[domain_events] WHERE [business_unit_id] = {s.Bu}"));
        }

        var confirmada = await NaRequisicaoAsync(db.Services, s, sp => sp.GetRequiredService<SolicitacaoOeDecisaoService>().ConfirmarAsync(id, entrada, Ct));
        Assert.True(confirmada.IsSuccess, confirmada.Error?.Message);
        Assert.Equal("EM_MOVIMENTACAO", await Scalar<string>(db.ConnectionString, $"SELECT [status] FROM [dbo].[base_instalada_ciclos] WHERE [id] = {origem}"));
        Assert.Equal($"PENDENTE|{s.LojaDestino}|TROCA_ENDERECO", await Scalar<string>(db.ConnectionString, $"""
            SELECT [status] + N'|' + CAST([cliente_id] AS nvarchar(10)) + N'|' + [motivo_movimentacao] FROM [dbo].[base_instalada_ciclos]
            WHERE [ciclo_origem_id] = {origem}
            """));
        Assert.Equal("CONFIRMADA", await Scalar<string>(db.ConnectionString, $"SELECT [situacao] FROM [dbo].[oe_solicitacoes] WHERE [id] = {id}"));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, $"""
            SELECT COUNT(*) FROM [dbo].[domain_events] WHERE [business_unit_id] = {s.Bu} AND [event_type] = N'ciclo.troca_endereco_iniciada'
                AND [metadata_json] LIKE N'%"numeroSolicitacao":"{numero}"%'
            """));
    }

    // ── ABI-05: pedido de correção ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Pedido_de_correcao_grava_a_situacao_o_pedido_e_o_evento_e_a_fila_filtra_a_versao_corrigida()
    {
        var db = Db;
        var s = await SeedAsync(db);
        var ciclo = await CicloAsync(db, s);
        var chave = TestData.Unique();
        var recusada = await SolicitacaoAsync(db, s, $"R{chave}", SolicitacaoOeTipo.RetiradaCobranca, new JsonObject { ["dataRetirada"] = "2026-11-19" },
            new JsonArray(new JsonObject { ["idCicloOe"] = "OE-R", ["cicloId"] = ciclo }), SolicitacaoOeSituacao.Recusada);
        await ExecAsync(db.ConnectionString, $"UPDATE [dbo].[oe_solicitacoes] SET [decisao] = N'RECUSADA', [versao_decidida] = 1 WHERE [id] = {recusada}");
        var id = await SolicitacaoAsync(db, s, $"D{chave}", SolicitacaoOeTipo.RetiradaCobranca, new JsonObject { ["dataRetirada"] = "2026-11-19" },
            new JsonArray(new JsonObject { ["idCicloOe"] = "OE-D", ["cicloId"] = ciclo }), SolicitacaoOeSituacao.EmReanalise, $"R{chave}", recusada);

        var r = await NaRequisicaoAsync(db.Services, s, sp => sp.GetRequiredService<SolicitacaoOeDecisaoService>().PedirCorrecaoAsync(id,
            new SolicitacaoOePedirCorrecaoInput { Versao = 1, Inconsistencia = "Dependia da recusada", OQueCorrigir = "Informar o ciclo", CamposAfetados = ["dataRetirada"] }, Ct));
        Assert.True(r.IsSuccess, r.Error?.Message);
        Assert.Equal("AGUARDANDO_CORRECAO_OE|Informar o ciclo|AGUARDANDO_ENTREGA", await Scalar<string>(db.ConnectionString,
            $"SELECT [situacao] + N'|' + [correcao_o_que_corrigir] + N'|' + [resposta_situacao] FROM [dbo].[oe_solicitacoes] WHERE [id] = {id}"));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString,
            $"SELECT COUNT(*) FROM [dbo].[domain_events] WHERE [business_unit_id] = {s.Bu} AND [event_type] = N'{SolicitacaoOeEventos.CorrecaoSolicitada}'"));

        // A versão corrigida (dado preparado: o indicador gravado pelo recebimento) na fila filtrada pelo indicador, traduzida para o SQL Server.
        await ExecAsync(db.ConnectionString, $"UPDATE [dbo].[oe_solicitacoes] SET [situacao] = N'AGUARDANDO_ANALISE', [nova_versao_apos_correcao] = 1 WHERE [id] = {id}");
        var fila = await NaRequisicaoAsync(db.Services, s, sp => sp.GetRequiredService<SolicitacaoOeQueryService>().ListAsync(new SolicitacaoOeFilaQuery
        {
            Modo = "todas", Indicador = SolicitacaoOeIndicador.NovaVersaoAposCorrecao,
        }, Ct));
        var item = Assert.Single(fila.Itens);
        Assert.Equal($"D{chave}", item.NumeroSolicitacao);
        Assert.Contains(item.Indicadores, i => i.Codigo == SolicitacaoOeIndicador.NovaVersaoAposCorrecao);
    }

    // ── ABI-15: estado diário ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Execucao_do_estado_diario_grava_os_lotes_e_eventos_e_a_leitura_em_conjunto_e_a_da_carga_conferem_com_as_de_um_ciclo()
    {
        var db = Db;
        var s = await SeedAsync(db);
        var ciclos = new List<int>();
        for (var i = 0; i < 3; i++) ciclos.Add(await CicloAsync(db, s));
        ciclos.Add(await CicloAsync(db, s, CicloStatus.Ativo, k => k.DataAtivacao = null)); // pendência: Data de Implantação ausente
        var encerrado = await CicloAsync(db, s, CicloStatus.Encerrado, k => k.DataEncerramento = new DateTime(2026, 3, 1));

        var r = await NaRequisicaoAsync(db.Services, s, sp => sp.GetRequiredService<EstadoDiarioService>().ExecutarAsync(s.Bu, EstadoDiarioTipo.Manual, null, Ct));
        Assert.True(r.IsSuccess, r.Error?.Message);
        Assert.Equal("CONCLUIDA|4|1", await Scalar<string>(db.ConnectionString, $"""
            SELECT [situacao] + N'|' + CAST([ciclos_enviados] AS nvarchar(10)) + N'|' + CAST([total_lotes] AS nvarchar(10))
            FROM [dbo].[oe_estado_execucoes] WHERE [id] = {r.Value.Id}
            """));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, $"""
            SELECT COUNT(*) FROM [dbo].[oe_estado_lotes] l JOIN [dbo].[domain_events] e ON e.[event_id] = l.[event_id]
            WHERE l.[execucao_id] = {r.Value.Id} AND e.[event_type] = N'{EstadoDiarioMessages.EventoEstado}'
            """));

        // A leitura dos cadastros em conjunto (o lote) é a mesma da leitura de um ciclo (o evento de ciclo).
        await NaRequisicaoAsync(db.Services, s, async sp =>
        {
            var repo = sp.GetRequiredService<ICicloEstadoRepository>();
            var lidos = await sp.GetRequiredService<IEstadoDiarioRepository>().ListCiclosAsync([.. ciclos, encerrado], Ct);
            var conjunto = await repo.ListRelacionadosAsync(lidos, Ct);
            foreach (var c in lidos)
            {
                var um = await repo.FindRelacionadosAsync(c, Ct);
                Assert.Equal(CicloEstadoOperacional.Montar(c, um, TimeSpan.FromHours(-3)).ToJsonString(),
                    CicloEstadoOperacional.Montar(c, conjunto[c.Id], TimeSpan.FromHours(-3)).ToJsonString());
            }
            // A verificação da carga (todas as pendências dos não finais) é a do painel de cada ciclo.
            var hoje = DateTime.Today;
            var todos = await sp.GetRequiredService<ICicloRepository>().ListConferenciaNaoFinaisAsync(s.Bu, hoje, Ct);
            Assert.Equal(ciclos.Order(), todos.Select(d => d.CicloId).Order());
            foreach (var d in todos)
            {
                var painel = await sp.GetRequiredService<ICicloRepository>().FindConferenciaAsync(d.CicloId, s.Bu, hoje, Ct);
                Assert.Equal(CicloConferenciaOe.Avaliar(painel!, hoje).Select(p => p.Codigo), CicloConferenciaOe.Avaliar(d, hoje).Select(p => p.Codigo));
            }
            var verificacao = await sp.GetRequiredService<EstadoDiarioService>().VerificacaoCargaAsync(new EstadoDiarioCargaInput { EncerradosDesde = "2026-01-01" }, Ct);
            Assert.True(verificacao.IsSuccess);
            Assert.Equal(5, verificacao.Value.CiclosAEnviar); // os 4 não finais e o Encerrado depois de 01/01/2026
            Assert.Equal(1, verificacao.Value.Verificacoes.Single(v => v.Codigo == CicloConferenciaOe.DataImplantacaoAusente).Ciclos);
            return 0;
        });
    }

    // ── ABI-16: pendências de integração ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Consultas_das_pendencias_traduzidas_com_o_Projeto_derivado_do_ciclo_e_da_solicitacao_e_a_ciencia()
    {
        var db = Db;
        var s = await SeedAsync(db);
        var ciclo = await CicloAsync(db, s);
        var numero = $"P{TestData.Unique()}";
        var solicitacao = await SolicitacaoAsync(db, s, numero, SolicitacaoOeTipo.RetiradaCobranca, new JsonObject { ["dataRetirada"] = "2026-11-19" },
            new JsonArray(new JsonObject { ["idCicloOe"] = "OE-P", ["cicloId"] = ciclo }), SolicitacaoOeSituacao.Confirmada);
        var (entregaCiclo, entregaResposta, eventoErro) = await db.WithDbAsync(async c =>
        {
            var assinatura = await c.SaveAsync(new WebhookSubscription
            {
                BusinessUnitId = s.Bu, Name = "Middleware", EventType = "*", TargetUrl = "https://middleware.exemplo/bi", SecretEncrypted = "x",
            });
            DomainEvent Evento(string tipo, string agregado, int agregadoId, int? cicloId, string status = "RECORDED") => new()
            {
                EventId = Guid.NewGuid().ToString(), EventType = tipo, AggregateType = agregado, AggregateId = agregadoId, BusinessUnitId = s.Bu, CicloId = cicloId,
                PayloadJson = """{"data":{}}""", MetadataJson = "{}", Status = status, OccurredAt = new DateTime(2026, 12, 1, 10, 0, 0),
            };
            var doCiclo = await c.SaveAsync(Evento("ciclo.alterado", "ciclo", ciclo, ciclo));
            var resposta = await c.SaveAsync(Evento(SolicitacaoOeEventos.Confirmada, SolicitacaoOeEventos.Agregado, solicitacao, null));
            var erro = await c.SaveAsync(Evento("ciclo.criado", "ciclo", ciclo, ciclo, "ERROR"));
            WebhookDelivery Entrega(DomainEvent e) => new()
            {
                SubscriptionId = assinatura.Id, BusinessUnitId = s.Bu, DomainEventId = e.Id, EventId = e.EventId, EventType = e.EventType, PayloadJson = "{}",
                Status = "DEAD_LETTER", AttemptsCount = 5, LastError = "HTTP 503", IdempotencyKey = $"{e.EventId}_{assinatura.Id}",
            };
            var d1 = await c.SaveAsync(Entrega(doCiclo));
            var d2 = await c.SaveAsync(Entrega(resposta));
            return (d1.Id, d2.Id, erro.Id);
        });
        var (codigoCiclo, serie) = await db.WithDbAsync(async c =>
        {
            var k = await c.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == ciclo, Ct);
            return (k.CicloCodigo, await c.Ativos.IgnoreQueryFilters().AsNoTracking().Where(a => a.Id == k.AtivoId).Select(a => a.NumeroSerie).SingleAsync(Ct));
        });

        await NaRequisicaoAsync(db.Services, s, async sp =>
        {
            var servico = sp.GetRequiredService<PendenciasIntegracaoService>();
            var entregas = await servico.EntregasAsync(new PendenciasQuery { ProjetoId = s.Projeto.ToString(CultureInfo.InvariantCulture) }, Ct);
            Assert.Equal([entregaResposta, entregaCiclo], entregas.Itens.Select(e => e.Id).OrderDescending().ToList());
            Assert.All(entregas.Itens, e => Assert.Equal((s.Projeto, ciclo), (e.ProjetoId, e.CicloId)));
            Assert.Equal(numero, entregas.Itens.Single(e => e.Id == entregaResposta).NumeroSolicitacao);
            Assert.Single((await servico.EventosAsync(new PendenciasQuery(), Ct)).Itens);
            Assert.Empty((await servico.ImportacoesAsync(new PendenciasQuery(), Ct)).Itens);
            Assert.Empty((await servico.RecebimentosAsync(new PendenciasQuery(), Ct)).Itens);
            // Busca única: entregas e eventos pelo código do ciclo e pela série do Ativo derivados (os códigos lidos só para os ciclos das linhas) e pelo Nº
            // da solicitação.
            Assert.Equal([entregaResposta, entregaCiclo],
                (await servico.EntregasAsync(new PendenciasQuery { Busca = codigoCiclo.ToLowerInvariant() }, Ct)).Itens.Select(e => e.Id).OrderDescending().ToList());
            Assert.Equal([entregaResposta], (await servico.EntregasAsync(new PendenciasQuery { Busca = numero }, Ct)).Itens.Select(e => e.Id).ToList());
            Assert.Equal([eventoErro], (await servico.EventosAsync(new PendenciasQuery { Busca = serie!.ToLowerInvariant() }, Ct)).Itens.Select(e => e.Id).ToList());
            Assert.Empty((await servico.EventosAsync(new PendenciasQuery { Busca = "nada-casa" }, Ct)).Itens);
            var resumo = await servico.ResumoAsync(Ct);
            Assert.Equal((2, 1), (resumo.Value.Contadores.Entregas, resumo.Value.Contadores.Eventos));
            var ciencia = await servico.RegistrarCienciaAsync(IntegracaoPendenciaOrigem.Evento, eventoErro, new RegistrarCienciaInput { Observacao = "Ciente" }, Ct);
            Assert.True(ciencia.IsSuccess, ciencia.Error?.Message);
            Assert.Empty((await servico.EventosAsync(new PendenciasQuery(), Ct)).Itens);
            Assert.Single((await servico.EventosAsync(new PendenciasQuery { ComCiencia = "true" }, Ct)).Itens);
            return 0;
        });
        // "Projetos selecionados" sem o Projeto do ciclo: nenhuma entrega.
        await using (var restrito = db.Scope(s.Bu, s.User, TestData.Restricted(s.User, s.Bu, s.Projeto + 100000)))
        {
            var nada = await restrito.ServiceProvider.GetRequiredService<PendenciasIntegracaoService>().EntregasAsync(new PendenciasQuery(), Ct);
            Assert.Empty(nada.Itens);
        }

        // Busca única nas importações (LIKE nas colunas da aba e o código do Projeto pela subconsulta) e nos recebimentos (o resumo do pedido), traduzida.
        var itemImportacao = await db.WithDbAsync(async c =>
        {
            var imp = await c.SaveAsync(new IntegrationImport
            {
                BusinessUnitId = s.Bu, FlowType = "ESCOPO_CONTRATADO", SourceSystem = "PROTHEUS", ExternalId = $"LOTE-{numero}", Status = "PROCESSADO_COM_ERROS",
            });
            var item = await c.SaveAsync(new EscopoContratadoItem
            {
                BusinessUnitId = s.Bu, IntegrationImportId = imp.Id, ExternalItemId = "IT-1", ProjetoId = s.Projeto, PartNumber = "PN-X", Status = "ERRO",
                ErrorMessage = "Modelo sem Código do Produto.",
            });
            await c.SaveAsync(new IntegrationLog
            {
                BusinessUnitId = s.Bu, FlowType = SolicitacaoOeRecebimento.FlowType, Endpoint = "/api/v1/integracoes/oe/solicitacoes", Method = "POST",
                Status = SolicitacaoOeRecebimento.Recusada, HttpStatus = 400, RequestSummary = $"numero=R{numero} versao=1 tipo=MUDANCA_STATUS tenant=T",
                ErrorMessage = "Estrutura inválida.", StartedAt = new DateTime(2026, 12, 1, 10, 0, 0),
            });
            return item.Id;
        });
        await NaRequisicaoAsync(db.Services, s, async sp =>
        {
            var servico = sp.GetRequiredService<PendenciasIntegracaoService>();
            Assert.Equal([itemImportacao], (await servico.ImportacoesAsync(new PendenciasQuery { Busca = $"lote-{numero}" }, Ct)).Itens.Select(i => i.Id).ToList());
            Assert.Equal([itemImportacao], (await servico.ImportacoesAsync(new PendenciasQuery { Busca = s.CodigoProjeto.ToLowerInvariant() }, Ct)).Itens
                .Select(i => i.Id).ToList());
            Assert.Empty((await servico.ImportacoesAsync(new PendenciasQuery { Busca = "nada-casa" }, Ct)).Itens);
            Assert.Equal($"R{numero}", Assert.Single((await servico.RecebimentosAsync(new PendenciasQuery { Busca = $"r{numero}" }, Ct)).Itens).NumeroSolicitacao);
            Assert.Empty((await servico.RecebimentosAsync(new PendenciasQuery { Busca = "nada-casa" }, Ct)).Itens);
            return 0;
        });
    }
}
