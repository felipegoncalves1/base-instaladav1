using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Data.Auditing;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Bloco B14 em SQL Server real (ABI-03, ABI-04): a migration <c>B14_DecisaoSolicitacoesOe</c> (colunas, o CHECK da decisão e a FK da regularização), a
/// confirmação numa só transação — a falha do evento da resposta ou da operação desfaz os cadastros criados, a operação e a decisão, e a trilha adiada
/// não registra o que não aconteceu —, a recusa com a passagem das dependentes a Em reanálise na mesma transação e as consultas da análise traduzidas
/// para o SQL Server.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SolicitacoesOeB14Tests(SqlServerFixture fixture)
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

    private sealed record Cenario(int Bu, int User, int Projeto, string CodigoProjeto, int Contrato, string NumeroContrato, int Loja, string CodigoLoja,
        int Modelo, string PartNumber);

    /// <summary>Empresa, usuário, Projeto Ativo (desde 2026-01-01), Contrato, loja com Vínculo de Cliente e um Modelo com Part Number.</summary>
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
            c.VinculosClientes.Add(VinculoCliente.Create(bu, loja.Id, projeto.Id, null, new DateTime(2026, 1, 1), null));
            var fabricante = await c.SaveAsync(new Domain.Cadastros.Fabricante().Preencher(bu, $"Fab {TestData.Unique()}", null));
            var tipo = await c.SaveAsync(new Domain.Cadastros.TipoAtivo().Preencher(bu, $"Tipo {TestData.Unique()}", null));
            var pn = $"PN-{TestData.Unique()}";
            var modelo = await c.SaveAsync(Domain.Cadastros.ModeloAtivo.Create(bu, fabricante.Id, null, tipo.Id, "Modelo", pn, $"PRD-{TestData.Unique()}", null));
            await c.SaveChangesAsync(Ct);
            return new Cenario(bu, user, projeto.Id, projeto.CodigoProjeto, contrato.Id, contrato.NumeroContrato, loja.Id, loja.CodigoTerceiros!, modelo.Id, pn);
        });
    }

    /// <summary>Uma solicitação recebida (dado preparado no teste: a versão 1 vigente, com os itens e as dependências), Aguardando análise.</summary>
    private static Task<int> SolicitacaoAsync(SqlServerTestDatabase db, Cenario s, string numero, string tipo, JsonObject dados, JsonObject cadastros,
        int? cicloId = null, string serie = "SN", params string[] dependeDe) => db.WithDbAsync(async c =>
    {
        var abertaEm = new DateTime(2026, 11, 20, 10, 0, 0);
        var sol = await c.SaveAsync(new SolicitacaoOe
        {
            BusinessUnitId = s.Bu, NumeroSolicitacao = numero, TipoOperacao = tipo, VersaoVigente = 1, AbertaEm = abertaEm, ResponsavelOeNome = "Fulano",
            ResponsavelOeLogin = "fulano", ProjetoCodigo = SolicitacaoOeLeitor.Texto(dados["codigoProjeto"]) ?? s.CodigoProjeto, CicloId = cicloId,
        });
        var versao = await c.SaveAsync(new SolicitacaoOeVersao
        {
            BusinessUnitId = s.Bu, SolicitacaoId = sol.Id, NumeroSolicitacao = numero, Versao = 1, TipoOperacao = tipo, ResponsavelOeNome = "Fulano",
            ResponsavelOeLogin = "fulano", VersaoRegistradaEm = abertaEm, RecebidaEm = abertaEm, DadosPropostosJson = dados.ToJsonString(),
            CadastrosJson = cadastros.ToJsonString(), RespostaStatus = 201, Justificativa = tipo == SolicitacaoOeTipo.RetiradaCobranca ? "Fim" : null,
        });
        c.SolicitacaoOeItens.Add(new SolicitacaoOeItem
        {
            BusinessUnitId = s.Bu, SolicitacaoId = sol.Id, VersaoId = versao.Id, Versao = 1, Ordem = 1, IdCicloOe = $"OE-{numero}", CicloId = cicloId,
            NumeroSerie = serie,
        });
        foreach (var d in dependeDe)
            c.SolicitacaoOeDependencias.Add(new SolicitacaoOeDependencia
            {
                BusinessUnitId = s.Bu, SolicitacaoId = sol.Id, VersaoId = versao.Id, Versao = 1, NumeroSolicitacao = d,
            });
        await c.SaveChangesAsync(Ct);
        return sol.Id;
    });

    private static async Task<T> NaRequisicaoAsync<T>(IServiceProvider services, Cenario s, Func<IServiceProvider, Task<T>> acao)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().Activate(s.Bu);
        scope.ServiceProvider.GetRequiredService<TestUser>().Id = s.User;
        scope.ServiceProvider.GetRequiredService<OperationalScopeContext>().Set(TestData.Global(s.User, s.Bu));
        return await acao(scope.ServiceProvider);
    }

    private static SolicitacaoOeConfirmarInput Ciente => new() { Versao = 1, CienteAlertas = true };

    [Fact]
    public async Task Migration_B14_cria_as_colunas_da_decisao_com_o_CHECK_confiavel_e_a_FK_da_regularizacao()
    {
        var db = Db;
        Assert.Equal(10, await Scalar<int>(db.ConnectionString, """
            SELECT COUNT(*) FROM sys.columns WHERE [object_id] = OBJECT_ID(N'dbo.oe_solicitacoes') AND [name] IN (N'decisao', N'decisao_estado_json',
                N'resposta_entregue_em', N'conflito_versao_oe', N'conflito_divergencias_json', N'conflito_resultado_json', N'conflito_atualizado_em',
                N'regularizada_por', N'regularizada_em', N'regularizacao_justificativa')
            """));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString,
            "SELECT COUNT(*) FROM sys.check_constraints WHERE [name] = N'CK_oe_solicitacoes_decisao' AND [is_not_trusted] = 0 AND [is_disabled] = 0"));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString,
            "SELECT COUNT(*) FROM sys.foreign_keys WHERE [name] = N'oe_solicitacoes_regularizada_por_foreign' AND [is_not_trusted] = 0"));
        var s = await SeedAsync(db);
        var id = await SolicitacaoAsync(db, s, $"M{TestData.Unique()}", SolicitacaoOeTipo.RetiradaCobranca, new JsonObject { ["dataRetirada"] = "2026-11-19" }, []);
        var check = await Assert.ThrowsAsync<SqlException>(() => ExecAsync(db.ConnectionString, $"UPDATE [dbo].[oe_solicitacoes] SET [decisao] = N'OUTRA' WHERE [id] = {id}"));
        Assert.Equal(547, check.Number);
    }

    [Fact]
    public async Task Confirmacao_da_Inclusao_e_uma_transacao_so_a_falha_do_evento_da_resposta_ou_da_operacao_desfaz_os_cadastros_e_a_decisao()
    {
        var db = Db;
        var s = await SeedAsync(db);
        var chave = TestData.Unique();
        var (projeto, contrato, loja, serie) = ($"N{chave}", $"CT-N{chave}", $"{Random.Shared.Next(100000, 999999)}/04", $"SN-{chave}");
        var dados = new JsonObject
        {
            ["numeroSerie"] = serie, ["partNumber"] = s.PartNumber, ["codigoProjeto"] = projeto, ["numeroContrato"] = contrato, ["codigoTerceiros"] = loja,
            ["status"] = "ATIVO", ["dataImplantacao"] = "2026-11-05",
        };
        var cadastros = new JsonObject
        {
            ["projeto"] = new JsonObject { ["codigo"] = projeto, ["nome"] = $"Projeto {chave}", ["dataInicio"] = "2026-01-01" },
            ["contrato"] = new JsonObject { ["numero"] = contrato, ["tipo"] = "CONTRATO" },
            ["loja"] = new JsonObject
            {
                ["codigoTerceiros"] = loja, ["razaoSocial"] = $"Loja Nova {chave}", ["nomeFantasia"] = "Loja Nova", ["cnpj"] = "11444777000161",
                ["endereco"] = new JsonObject { ["logradouro"] = $"Rua {chave}", ["numero"] = "10", ["bairro"] = "Centro", ["cidade"] = "Campinas", ["uf"] = "SP", ["cep"] = "13010000" },
            },
        };
        var id = await SolicitacaoAsync(db, s, $"I{chave}", SolicitacaoOeTipo.InclusaoCiclo, dados, cadastros, serie: serie);

        async Task NadaGravado()
        {
            Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[projetos] WHERE [codigo_projeto] = N'{projeto}'"));
            Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[contratos] WHERE [numero_contrato] = N'{contrato}'"));
            Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[clientes] WHERE [codigo_terceiros] = N'{loja}'"));
            Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[ativos] WHERE [numero_serie] = N'{serie}'"));
            Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[base_instalada_ciclos] WHERE [business_unit_id] = {s.Bu}"));
            Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[vinculos_clientes] WHERE [business_unit_id] = {s.Bu} AND [cliente_id] <> {s.Loja}"));
            Assert.Equal("AGUARDANDO_ANALISE|", await Scalar<string>(db.ConnectionString,
                $"SELECT [situacao] + N'|' + ISNULL([decisao], N'') FROM [dbo].[oe_solicitacoes] WHERE [id] = {id}"));
            // A trilha adiada não registra a inclusão que foi desfeita (o Contrato grava a trilha fora da transação, depois de gravar).
            Assert.Equal(0, await Scalar<int>(db.ConnectionString,
                $"SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'criacao_contrato' AND [new_values] LIKE N'%{contrato}%'"));
            Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[domain_events] WHERE [business_unit_id] = {s.Bu}"));
        }

        foreach (var tipo in new[] { SolicitacaoOeEventos.Confirmada, "ciclo.criado" })
        {
            await using var falhando = Falhando(db, tipo);
            await Assert.ThrowsAsync<OperationNotRecordedException>(() => NaRequisicaoAsync(falhando, s,
                sp => sp.GetRequiredService<SolicitacaoOeDecisaoService>().ConfirmarAsync(id, Ciente, Ct)));
            await NadaGravado();
        }

        var confirmada = await NaRequisicaoAsync(db.Services, s, sp => sp.GetRequiredService<SolicitacaoOeDecisaoService>().ConfirmarAsync(id, Ciente, Ct));
        Assert.True(confirmada.IsSuccess, confirmada.Error?.Message);
        Assert.Equal("CONFIRMADA|CONFIRMADA|AGUARDANDO_ENTREGA", await Scalar<string>(db.ConnectionString,
            $"SELECT [situacao] + N'|' + [decisao] + N'|' + [resposta_situacao] FROM [dbo].[oe_solicitacoes] WHERE [id] = {id}"));
        Assert.Equal("INTEGRACAO", await Scalar<string>(db.ConnectionString, $"SELECT [origem] FROM [dbo].[projetos] WHERE [codigo_projeto] = N'{projeto}'"));
        Assert.Equal("INTEGRACAO", await Scalar<string>(db.ConnectionString, $"SELECT [origem] FROM [dbo].[clientes] WHERE [codigo_terceiros] = N'{loja}'"));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, $"""
            SELECT COUNT(*) FROM [dbo].[base_instalada_ciclos] k JOIN [dbo].[ativos] a ON a.[id] = k.[ativo_id]
            WHERE a.[numero_serie] = N'{serie}' AND k.[status] = N'ATIVO' AND k.[data_ativacao] = '2026-11-05'
            """));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString,
            $"SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'criacao_contrato' AND [new_values] LIKE N'%{contrato}%'"));
        // Os eventos da operação e dos cadastros levam o Nº nos metadados; um só evento de resposta.
        Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"""
            SELECT COUNT(*) FROM [dbo].[domain_events] WHERE [business_unit_id] = {s.Bu} AND [event_type] <> N'{SolicitacaoOeEventos.Confirmada}'
                AND [metadata_json] NOT LIKE N'%"numeroSolicitacao":"I{chave}"%'
            """));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString,
            $"SELECT COUNT(*) FROM [dbo].[domain_events] WHERE [business_unit_id] = {s.Bu} AND [event_type] = N'{SolicitacaoOeEventos.Confirmada}'"));

        // A análise da solicitação confirmada (eventos, trilha e respostas) traduzida para o SQL Server.
        var analise = await NaRequisicaoAsync(db.Services, s, sp => sp.GetRequiredService<SolicitacaoOeAnaliseService>().AnaliseAsync(id, null, null, Ct));
        Assert.True(analise.IsSuccess, analise.Error?.Message);
        Assert.Equal(SolicitacaoOeResposta.AguardandoEntrega, analise.Value.Resposta!.Situacao);
        Assert.Contains(analise.Value.Historico, h => h.Tipo == "confirmacao_solicitacao_oe");
        Assert.Contains(analise.Value.Historico, h => h.Tipo == SolicitacaoOeEventos.Confirmada);
    }

    [Fact]
    public async Task Recusa_passa_as_dependentes_a_Em_reanalise_na_mesma_transacao_e_a_falha_do_aviso_desfaz_tudo()
    {
        var db = Db;
        var s = await SeedAsync(db);
        var ciclo = await db.WithDbAsync(async c =>
        {
            var k = TestData.Ciclo(s.Bu, await db.AtivoAsync(s.Bu, $"SN-{TestData.Unique()}"));
            (k.ClienteId, k.ProjetoId, k.ContratoId, k.DataAtivacao, k.Monitoramento) = (s.Loja, s.Projeto, s.Contrato, new DateTime(2026, 6, 1), true);
            return (await c.SaveAsync(k)).Id;
        });
        var chave = TestData.Unique();
        var dados = new JsonObject { ["dataRetirada"] = "2026-11-19" };
        var recusada = await SolicitacaoAsync(db, s, $"R{chave}", SolicitacaoOeTipo.RetiradaCobranca, dados, [], ciclo);
        var dependente = await SolicitacaoAsync(db, s, $"D{chave}", SolicitacaoOeTipo.RetiradaCobranca, dados, [], ciclo, "SN", $"R{chave}");
        var entrada = new SolicitacaoOeRecusarInput { Versao = 1, Motivo = "Não procede" };

        await using (var falhando = Falhando(db, SolicitacaoOeEventos.Reanalise))
            await Assert.ThrowsAsync<OperationNotRecordedException>(() => NaRequisicaoAsync(falhando, s,
                sp => sp.GetRequiredService<SolicitacaoOeDecisaoService>().RecusarAsync(recusada, entrada, Ct)));
        Assert.Equal("AGUARDANDO_ANALISE|AGUARDANDO_ANALISE", await Scalar<string>(db.ConnectionString,
            $"SELECT STRING_AGG([situacao], N'|') WITHIN GROUP (ORDER BY [id]) FROM [dbo].[oe_solicitacoes] WHERE [id] IN ({recusada}, {dependente})"));

        var r = await NaRequisicaoAsync(db.Services, s, sp => sp.GetRequiredService<SolicitacaoOeDecisaoService>().RecusarAsync(recusada, entrada, Ct));
        Assert.True(r.IsSuccess, r.Error?.Message);
        Assert.Equal("RECUSADA|EM_REANALISE", await Scalar<string>(db.ConnectionString,
            $"SELECT STRING_AGG([situacao], N'|') WITHIN GROUP (ORDER BY [id]) FROM [dbo].[oe_solicitacoes] WHERE [id] IN ({recusada}, {dependente})"));
        Assert.Equal(recusada, await Scalar<int>(db.ConnectionString, $"SELECT [solicitacao_recusada_id] FROM [dbo].[oe_solicitacoes] WHERE [id] = {dependente}"));
        Assert.Equal(2, await Scalar<int>(db.ConnectionString, $"""
            SELECT COUNT(*) FROM [dbo].[domain_events] WHERE [business_unit_id] = {s.Bu}
                AND [event_type] IN (N'{SolicitacaoOeEventos.Recusada}', N'{SolicitacaoOeEventos.Reanalise}')
            """));

        // A consulta do resumo (as próximas a analisar) e da fila no SQL Server, com a reanálise.
        var resumo = await NaRequisicaoAsync(db.Services, s, sp => sp.GetRequiredService<SolicitacaoOeQueryService>().ResumoAsync(Ct));
        Assert.Equal(1, resumo.EmReanalise);
        Assert.Equal([$"D{chave}"], resumo.Proximas.Select(p => p.NumeroSolicitacao).ToList());
    }
}
