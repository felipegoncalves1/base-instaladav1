using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.BaseInstalada.Data.Auditing;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Bloco B13 em SQL Server real (ABI-01, ABI-02): a migration <c>B13_SolicitacoesConciliacaoOe</c> (tabelas, CHECKs, o índice único da idempotência e o
/// módulo <c>solicitacoes_oe</c>), o recebimento numa transação (a falha do aviso de reanálise desfaz a solicitação, a versão, os itens e as
/// dependências) e as consultas da fila traduzidas para o SQL Server (abrangência, indicadores calculados, ordem com as atrasadas primeiro, contadores e
/// o aviso no ciclo).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SolicitacoesOeB13Tests(SqlServerFixture fixture)
{
    private const string ChaveCripto = "000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f";
    private const string Chave = "oe_chave-sqlserver";
    private const string Segredo = "segredo-sqlserver";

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

    /// <summary>Serviços com a chave de criptografia dos segredos (e, se pedido, o outbox que falha).</summary>
    private static ServiceProvider Servicos(SqlServerTestDatabase db, bool eventoFalha = false) =>
        SqlServerTestDatabase.BuildServices(db.ConnectionString, services =>
        {
            services.Configure<WebhookCryptoOptions>(o => o.EncryptionKey = ChaveCripto);
            if (eventoFalha)
            {
                services.AddScoped<DomainEventStore>();
                services.AddScoped<IDomainEventStore>(sp => new FalhandoStore(sp.GetRequiredService<DomainEventStore>()));
            }
        });

    private sealed class FalhandoStore(DomainEventStore inner) : IDomainEventStore
    {
        public Task<(string? Code, string? Name)?> FindBusinessUnitAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
            inner.FindBusinessUnitAsync(businessUnitId, cancellationToken);

        public Task<string?> FindUserNameAsync(int userId, CancellationToken cancellationToken = default) => inner.FindUserNameAsync(userId, cancellationToken);

        public Task AppendAsync(DomainEvent domainEvent, CancellationToken cancellationToken = default) => inner.AppendAsync(domainEvent, cancellationToken);

        public void Add(DomainEvent domainEvent) => throw new InvalidOperationException("Falha simulada na gravação do evento.");
    }

    /// <summary>A integração habilitada com a chave e o segredo conhecidos (como a tela grava).</summary>
    private static async Task HabilitarAsync(SqlServerTestDatabase db, ServiceProvider servicos)
    {
        var cifrado = servicos.GetRequiredService<WebhookSecretCrypto>().Encrypt(Segredo);
        foreach (var (chave, valor) in new[]
                 {
                     (IntegracaoOeConfiguracao.ChaveHabilitada, "true"), (IntegracaoOeConfiguracao.ChaveHash, IntegracaoOeCredencial.Hash(Chave)),
                     (IntegracaoOeConfiguracao.ChaveSegredo, cifrado),
                 })
            await ExecAsync(db.ConnectionString, $"""
                IF EXISTS (SELECT 1 FROM [dbo].[system_configs] WHERE [config_key] = N'{chave}')
                    UPDATE [dbo].[system_configs] SET [config_value] = N'{valor}' WHERE [config_key] = N'{chave}';
                ELSE
                    INSERT INTO [dbo].[system_configs] ([config_key], [config_value]) VALUES (N'{chave}', N'{valor}');
                """);
    }

    private static async Task<SolicitacaoOeRespostaRecebimento> ReceberAsync(ServiceProvider servicos, JsonObject corpo)
    {
        await using var scope = servicos.CreateAsyncScope();
        var texto = corpo.ToJsonString();
        var carimbo = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        return await scope.ServiceProvider.GetRequiredService<SolicitacaoOeRecebimentoService>().ReceberAsync(
            new SolicitacaoOeChamada(texto, Chave, IntegracaoOeCredencial.Assinar(carimbo, texto, Segredo), carimbo, null), Ct);
    }

    private static JsonObject Corpo(string numero, string tenant, string tipo, JsonObject dados, JsonArray itens, string projeto,
        string abertaEm = "2026-11-20T10:00:00-03:00") => new()
    {
        ["numeroSolicitacao"] = numero, ["versao"] = 1, ["tipoOperacao"] = tipo, ["codigoTenant"] = tenant,
        ["responsavelOe"] = new JsonObject { ["nome"] = "Fulano", ["login"] = "fulano" }, ["abertaEm"] = abertaEm, ["versaoRegistradaEm"] = abertaEm,
        ["itens"] = itens, ["dadosPropostos"] = dados, ["cadastros"] = new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = projeto } },
    };

    private static JsonObject Inclusao(string numero, string tenant, string projeto, string serie, string abertaEm = "2026-11-20T10:00:00-03:00") =>
        Corpo(numero, tenant, SolicitacaoOeTipo.InclusaoCiclo,
            new JsonObject { ["numeroSerie"] = serie, ["partNumber"] = $"PN-{serie}", ["codigoProjeto"] = projeto, ["status"] = "PENDENTE" },
            [new JsonObject { ["idCicloOe"] = $"OE-{numero}", ["numeroSerie"] = serie }], projeto, abertaEm);

    private static JsonObject Encerramento(string numero, string tenant, int ciclo, string serie, string projeto, string abertaEm) =>
        Corpo(numero, tenant, SolicitacaoOeTipo.Encerramento, new JsonObject { ["dataEncerramento"] = "2026-11-19", ["motivo"] = "Fim" },
            [new JsonObject { ["idCicloOe"] = $"OE-C{ciclo}", ["numeroSerie"] = serie, ["cicloId"] = ciclo }], projeto, abertaEm);

    private static async Task<string> TenantAsync(SqlServerTestDatabase db, int bu) =>
        await Scalar<string>(db.ConnectionString, $"SELECT [code] FROM [dbo].[business_units] WHERE [id] = {bu}");

    [Fact]
    public async Task Migration_B13_cria_as_tabelas_com_CHECKs_o_indice_unico_da_idempotencia_e_o_modulo_solicitacoes_oe()
    {
        var db = Db;
        Assert.Equal(4, await Scalar<int>(db.ConnectionString,
            "SELECT COUNT(*) FROM sys.tables WHERE [name] IN (N'oe_solicitacoes', N'oe_solicitacao_versoes', N'oe_solicitacao_itens', N'oe_solicitacao_dependencias')"));
        Assert.Equal(0, await Scalar<int>(db.ConnectionString,
            "SELECT COUNT(*) FROM sys.check_constraints WHERE [name] LIKE N'CK[_]oe[_]%' AND ([is_not_trusted] = 1 OR [is_disabled] = 1)"));
        // 10 do B13 + o CHECK da decisão (CK_oe_solicitacoes_decisao, bloco B14) + os 4 das execuções e dos lotes do estado diário (bloco B15).
        Assert.Equal(15, await Scalar<int>(db.ConnectionString, "SELECT COUNT(*) FROM sys.check_constraints WHERE [name] LIKE N'CK[_]oe[_]%'"));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, "SELECT COUNT(*) FROM [dbo].[permissions] WHERE [module_name] = N'solicitacoes_oe'"));

        var bu = await db.BusinessUnitAsync();
        var id = await db.WithDbAsync(async c =>
        {
            var s = new SolicitacaoOe
            {
                BusinessUnitId = bu, NumeroSolicitacao = "1", TipoOperacao = SolicitacaoOeTipo.InclusaoCiclo, VersaoVigente = 1,
                AbertaEm = new DateTime(2026, 11, 20, 10, 0, 0), ResponsavelOeNome = "F", ResponsavelOeLogin = "f",
            };
            c.SolicitacoesOe.Add(s);
            await c.SaveChangesAsync(Ct);
            c.SolicitacaoOeVersoes.Add(new SolicitacaoOeVersao
            {
                BusinessUnitId = bu, SolicitacaoId = s.Id, NumeroSolicitacao = "1", Versao = 1, TipoOperacao = SolicitacaoOeTipo.InclusaoCiclo,
                ResponsavelOeNome = "F", ResponsavelOeLogin = "f", VersaoRegistradaEm = s.AbertaEm, RecebidaEm = s.AbertaEm, RespostaStatus = 201,
            });
            await c.SaveChangesAsync(Ct);
            return s.Id;
        });

        // A mesma versão de novo (empresa, Nº e versão) e a mesma solicitação na empresa: o banco recusa a segunda linha.
        var versao = await Assert.ThrowsAsync<SqlException>(() => ExecAsync(db.ConnectionString, $"""
            INSERT INTO [dbo].[oe_solicitacao_versoes] ([business_unit_id], [solicitacao_id], [numero_solicitacao], [versao], [tipo_operacao],
                [responsavel_oe_nome], [responsavel_oe_login], [versao_registrada_em], [recebida_em], [dados_propostos_json], [cadastros_json],
                [resposta_status], [resposta_json])
            VALUES ({bu}, {id}, N'1', 1, N'INCLUSAO_CICLO', N'F', N'f', SYSDATETIME(), SYSDATETIME(), N'{"{}"}', N'{"{}"}', 201, N'{"{}"}');
            """));
        Assert.Contains(versao.Number, new[] { 2601, 2627 });
        var solicitacao = await Assert.ThrowsAsync<SqlException>(() => ExecAsync(db.ConnectionString, $"""
            INSERT INTO [dbo].[oe_solicitacoes] ([business_unit_id], [numero_solicitacao], [tipo_operacao], [versao_vigente], [aberta_em],
                [responsavel_oe_nome], [responsavel_oe_login])
            VALUES ({bu}, N'1', N'INCLUSAO_CICLO', 1, SYSDATETIME(), N'F', N'f');
            """));
        Assert.Contains(solicitacao.Number, new[] { 2601, 2627 });
        // Situação fora da lista: CHECK.
        var check = await Assert.ThrowsAsync<SqlException>(() => ExecAsync(db.ConnectionString,
            $"UPDATE [dbo].[oe_solicitacoes] SET [situacao] = N'OUTRA' WHERE [id] = {id}"));
        Assert.Equal(547, check.Number);
    }

    [Fact]
    public async Task Recebimento_grava_numa_transacao_e_a_falha_do_aviso_de_reanalise_desfaz_tudo()
    {
        var db = Db;
        await using var servicos = Servicos(db);
        await HabilitarAsync(db, servicos);
        var bu = await db.BusinessUnitAsync();
        var tenant = await TenantAsync(db, bu);

        var primeira = await ReceberAsync(servicos, Inclusao("300", tenant, "P1", "SN-300"));
        Assert.Equal(201, primeira.Status);
        var repetida = await ReceberAsync(servicos, Inclusao("300", tenant, "P1", "SN-300"));
        Assert.Equal((201, primeira.Data!.ToJsonString()), (repetida.Status, repetida.Data!.ToJsonString()));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString,
            $"SELECT COUNT(*) FROM [dbo].[oe_solicitacao_versoes] WHERE [business_unit_id] = {bu} AND [numero_solicitacao] = N'300'"));

        // A 300 recusada (dado preparado no teste — ABI-04); a 302 depende dela: com o outbox falhando, nada da 302 fica.
        await ExecAsync(db.ConnectionString, $"""
            UPDATE [dbo].[oe_solicitacoes] SET [situacao] = N'RECUSADA', [versao_decidida] = 1, [motivo_decisao] = N'Ativo divergente'
            WHERE [business_unit_id] = {bu} AND [numero_solicitacao] = N'300';
            """);
        var dependente = Inclusao("302", tenant, "P1", "SN-302");
        dependente["dependeDe"] = new JsonArray("300");
        await using (var falhando = Servicos(db, eventoFalha: true))
            await Assert.ThrowsAsync<OperationNotRecordedException>(() => ReceberAsync(falhando, dependente));
        // Só a 300 (e a versão, o item dela) existe na empresa: nenhuma linha da 302 em nenhuma das quatro tabelas.
        Assert.Equal((1, 1, 1, 0), (
            await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[oe_solicitacoes] WHERE [business_unit_id] = {bu}"),
            await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[oe_solicitacao_versoes] WHERE [business_unit_id] = {bu}"),
            await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[oe_solicitacao_itens] WHERE [business_unit_id] = {bu}"),
            await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[oe_solicitacao_dependencias] WHERE [business_unit_id] = {bu}")));

        // Sem a falha: Em reanálise, com o aviso no outbox e a referência à resposta.
        var gravada = await ReceberAsync(servicos, dependente);
        Assert.Equal("EM_REANALISE", gravada.Data!["situacao"]!.GetValue<string>());
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, $"""
            SELECT COUNT(*) FROM [dbo].[oe_solicitacoes] s
            JOIN [dbo].[domain_events] e ON e.[event_id] = s.[resposta_evento_id] AND e.[event_type] = N'conciliacao.reanalise' AND e.[aggregate_id] = s.[id]
            WHERE s.[business_unit_id] = {bu} AND s.[numero_solicitacao] = N'302' AND s.[situacao] = N'EM_REANALISE' AND s.[resposta_situacao] = N'AGUARDANDO_ENTREGA'
            """));
    }

    [Fact]
    public async Task Fila_traduzida_para_o_SQL_Server_abrangencia_indicadores_ordem_contadores_e_aviso_no_ciclo()
    {
        var db = Db;
        await using var servicos = Servicos(db);
        await HabilitarAsync(db, servicos);
        var bu = await db.BusinessUnitAsync();
        var tenant = await TenantAsync(db, bu);
        var user = await db.UserAsync();
        var (p1, p2) = await db.WithDbAsync(async c =>
        {
            var a = await c.SaveAsync(new Projeto { BusinessUnitId = bu, CodigoProjeto = $"A{TestData.Unique()}", NomeProjeto = $"A {TestData.Unique()}", DataInicio = new DateTime(2020, 1, 1) });
            var b = await c.SaveAsync(new Projeto { BusinessUnitId = bu, CodigoProjeto = $"B{TestData.Unique()}", NomeProjeto = $"B {TestData.Unique()}", DataInicio = new DateTime(2020, 1, 1) });
            return (a, b);
        });
        var serie = $"SN-{TestData.Unique()}";
        var ativo = await db.AtivoAsync(bu, serie);
        var ciclo = await db.WithDbAsync(async c =>
        {
            var novo = TestData.Ciclo(bu, ativo);
            novo.ProjetoId = p1.Id;
            return (await c.SaveAsync(novo)).Id;
        });
        // A abertura das solicitações é antes da última alteração do ciclo (gravado agora): "Alterada na Base Instalada" na do ciclo.
        Assert.Equal(201, (await ReceberAsync(servicos, Inclusao("1", tenant, p1.CodigoProjeto, $"{serie}-N", "2026-11-10T10:00:00-03:00"))).Status);
        Assert.Equal(201, (await ReceberAsync(servicos, Inclusao("2", tenant, p2.CodigoProjeto, $"{serie}-M", "2026-11-09T10:00:00-03:00"))).Status);
        Assert.Equal(201, (await ReceberAsync(servicos, Encerramento("3", tenant, ciclo, serie, p1.CodigoProjeto, "2099-01-01T10:00:00-03:00"))).Status);
        var dependente = Inclusao("4", tenant, p1.CodigoProjeto, $"{serie}-D", "2026-11-11T10:00:00-03:00");
        dependente["dependeDe"] = new JsonArray("1");
        Assert.Equal(201, (await ReceberAsync(servicos, dependente)).Status);
        Assert.Equal(201, (await ReceberAsync(servicos, Encerramento("5", tenant, ciclo, serie, p1.CodigoProjeto, "2026-11-12T10:00:00-03:00"))).Status);

        async Task<SolicitacaoOeFilaDto> FilaAsync(OperationalScope escopo, SolicitacaoOeFilaQuery query)
        {
            await using var scope = db.Scope(bu, user, escopo);
            return await scope.ServiceProvider.GetRequiredService<SolicitacaoOeQueryService>().ListAsync(query, Ct);
        }

        // Abrangência: só P1 (a do P2 fica fora); todos: as cinco, com as atrasadas (abertas em novembro) primeiro e a mais antiga primeiro.
        var restrita = await FilaAsync(TestData.Restricted(user, bu, p1.Id), new SolicitacaoOeFilaQuery { Modo = "todas" });
        Assert.Equal(["1", "4", "5", "3"], restrita.Itens.Select(i => i.NumeroSolicitacao));
        var todas = await FilaAsync(TestData.Global(user, bu), new SolicitacaoOeFilaQuery { Modo = "todas" });
        Assert.Equal(["2", "1", "4", "5", "3"], todas.Itens.Select(i => i.NumeroSolicitacao));
        Assert.Equal((5, 4), (todas.Contadores.AguardandoAnalise, todas.Contadores.Atrasadas));

        // Indicadores calculados no SQL Server (mesma regra no filtro e na linha).
        var porNumero = todas.Itens.ToDictionary(i => i.NumeroSolicitacao, i => i.Indicadores.Select(x => x.Codigo).ToList());
        Assert.Contains(SolicitacaoOeIndicador.BloqueadaDependencia, porNumero["4"]);
        Assert.Contains(SolicitacaoOeIndicador.CadastroAusente, porNumero["1"]); // o Ativo e o Modelo propostos não existem
        Assert.Contains(SolicitacaoOeIndicador.AlteradaNaBaseInstalada, porNumero["5"]);
        Assert.DoesNotContain(SolicitacaoOeIndicador.AlteradaNaBaseInstalada, porNumero["3"]); // aberta depois da alteração
        foreach (var (indicador, esperado) in new[]
                 {
                     (SolicitacaoOeIndicador.BloqueadaDependencia, new[] { "4" }), (SolicitacaoOeIndicador.AlteradaNaBaseInstalada, ["5"]),
                     (SolicitacaoOeIndicador.Atrasada, ["2", "1", "4", "5"]),
                 })
            Assert.Equal(esperado, (await FilaAsync(TestData.Global(user, bu), new SolicitacaoOeFilaQuery { Modo = "todas", Indicador = indicador }))
                .Itens.Select(i => i.NumeroSolicitacao));

        // Filtros (ciclo, número de série, Projeto) e os grupos.
        Assert.Equal(["5", "3"], (await FilaAsync(TestData.Global(user, bu), new SolicitacaoOeFilaQuery
        {
            Modo = "todas", Ciclo = await Scalar<string>(db.ConnectionString, $"SELECT [ciclo_codigo] FROM [dbo].[base_instalada_ciclos] WHERE [id] = {ciclo}"),
        })).Itens.Select(i => i.NumeroSolicitacao));
        Assert.Equal(["5", "3"], (await FilaAsync(TestData.Global(user, bu), new SolicitacaoOeFilaQuery { Modo = "todas", NumeroSerie = serie.ToLowerInvariant() }))
            .Itens.Select(i => i.NumeroSolicitacao));
        var porProjeto = await FilaAsync(TestData.Global(user, bu), new SolicitacaoOeFilaQuery());
        Assert.Equal(2, porProjeto.Grupos.Count);
        Assert.Equal(4, porProjeto.Grupos.Single(g => g.Titulo.StartsWith(p1.CodigoProjeto, StringComparison.Ordinal)).Total);

        // O aviso no ciclo (as não decididas do ciclo e do Ativo dele).
        await using (var scope = db.Scope(bu, user, TestData.Global(user, bu)))
        {
            var avisos = (await scope.ServiceProvider.GetRequiredService<SolicitacaoOeQueryService>().DoCicloAsync(ciclo, Ct)).Value;
            Assert.Equal(["5", "3"], avisos.Select(a => a.NumeroSolicitacao));
        }
    }

    [Fact]
    public async Task Busca_unica_da_fila_traduzida_para_o_SQL_Server_sem_acento_inclusive_pelos_itens_da_versao_vigente()
    {
        var db = Db;
        await using var servicos = Servicos(db);
        await HabilitarAsync(db, servicos);
        var bu = await db.BusinessUnitAsync();
        var tenant = await TenantAsync(db, bu);
        var user = await db.UserAsync();
        var u = TestData.Unique();
        var serie = $"SN-{u}";
        var ativo = await db.AtivoAsync(bu, serie);
        var outroAtivo = await db.AtivoAsync(bu, $"{serie}-X");
        var (projeto, loja, ciclo, cicloDoItem) = await db.WithDbAsync(async c =>
        {
            var p = await c.SaveAsync(new Projeto { BusinessUnitId = bu, CodigoProjeto = $"Q{u}", NomeProjeto = $"Projetão {u}", DataInicio = new DateTime(2020, 1, 1) });
            var l = await c.SaveAsync(Domain.Clientes.Cliente.Create(bu, $"Comércio Ágil {u}", $"Fantasia {u}", "11222333000181", "Rua A", $"{u}/01", null));
            var a = TestData.Ciclo(bu, ativo);
            var b = TestData.Ciclo(bu, outroAtivo);
            (a.ProjetoId, b.ProjetoId) = (p.Id, p.Id);
            return (p, l, await c.SaveAsync(a), await c.SaveAsync(b));
        });
        Assert.Equal(201, (await ReceberAsync(servicos, Inclusao("1", tenant, projeto.CodigoProjeto, $"{serie}-N"))).Status);
        Assert.Equal(201, (await ReceberAsync(servicos, Encerramento("2", tenant, ciclo.Id, serie, projeto.CodigoProjeto, "2026-11-12T10:00:00-03:00"))).Status);
        Assert.Equal(201, (await ReceberAsync(servicos, Inclusao("3", tenant, projeto.CodigoProjeto, $"{serie}-T"))).Status);
        await db.WithDbAsync(async c =>
        {
            var lista = await c.SolicitacoesOe.Where(s => s.BusinessUnitId == bu).ToListAsync(Ct);
            var s1 = lista.Single(s => s.NumeroSolicitacao == "1");
            (s1.NumeroContrato, s1.LojaNome) = ($"CT-{u}", $"Loja São João {u}");
            lista.Single(s => s.NumeroSolicitacao == "2").LojaCodigoTerceiros = loja.CodigoTerceiros;
            // A 3: o cabeçalho com outros identificadores; o item da versão vigente com o ciclo do outro Ativo — a busca casa pelo item.
            var s3 = lista.Single(s => s.NumeroSolicitacao == "3");
            (s3.IdCicloOe, s3.NumeroSerie, s3.NumeroSerieProposto) = ($"CAB-{u}", $"CAB-{u}", $"CAB-{u}");
            (await c.SolicitacaoOeItens.SingleAsync(i => i.SolicitacaoId == s3.Id, Ct)).CicloId = cicloDoItem.Id;
            return await c.SaveChangesAsync(Ct);
        });

        async Task<List<string>> Buscar(string busca)
        {
            await using var scope = db.Scope(bu, user, TestData.Global(user, bu));
            var fila = await scope.ServiceProvider.GetRequiredService<SolicitacaoOeQueryService>()
                .ListAsync(new SolicitacaoOeFilaQuery { Modo = "todas", Busca = busca }, Ct);
            Assert.Equal(fila.Total, fila.Contadores.AguardandoAnalise); // os contadores do topo seguem a busca
            return fila.Itens.Select(i => i.NumeroSolicitacao).Order().ToList();
        }

        Assert.Equal(["1"], await Buscar($"ct-{u}"));                 // Contrato
        Assert.Equal(["1"], await Buscar($"sao joao {u}"));           // nome da loja, sem acento
        Assert.Equal(["1"], await Buscar($"{serie}-n"));              // número de série (cabeçalho, proposto e item)
        Assert.Equal(["2"], await Buscar($"{u}/01"));                 // Código de Terceiros da loja
        Assert.Equal(["2"], await Buscar($"fantasia {u}"));           // Nome Fantasia do Cliente da loja
        Assert.Equal(["2"], await Buscar($"comercio agil {u}"));      // Razão Social do Cliente da loja, sem acento
        Assert.Equal(["2"], await Buscar(ciclo.CicloCodigo));         // código do ciclo do cabeçalho
        Assert.Equal(["3"], await Buscar(cicloDoItem.CicloCodigo));   // código do ciclo do item da versão vigente
        Assert.Equal(["3"], await Buscar($"{serie}-t"));              // número de série do item
        Assert.Equal(["3"], await Buscar("oe-3"));                    // ID do Ciclo no OE do item
        Assert.Equal(["1", "2", "3"], await Buscar($"projetao {u}")); // nome do Projeto, sem acento
        Assert.Equal(["1", "2", "3"], await Buscar(projeto.CodigoProjeto));
        Assert.Empty(await Buscar("%"));                              // curinga escapado
        Assert.Empty(await Buscar("_"));
    }
}
