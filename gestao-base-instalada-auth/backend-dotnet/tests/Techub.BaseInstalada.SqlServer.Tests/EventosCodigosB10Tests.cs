using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Ativos;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Data.Auditing;
using Techub.BaseInstalada.Data.Migrations;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Bloco B10 em SQL Server real: ABI-14 — a operação desfeita por erro posterior na mesma transação não deixa evento, e a falha na gravação do evento
/// desfaz a operação inteira (inclusive nas gravações em duas etapas: a inclusão do ciclo e a edição do Ativo); ABI-12 — a migration
/// <c>B10_EventosVersaoCodigosAtivo</c> com dados antigos (banco até a B08): converte com o relatório vazio e deixa os CHECKs confiáveis; com pendência,
/// nada converte, o banco recusa as gravações novas fora das regras e, corrigido o registro, a conversão pela aplicação roda.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EventosCodigosB10Tests(SqlServerFixture fixture)
{
    private const string B08 = "20261201131347_B08_ConversaoLocalidades";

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

    [Fact]
    public void Chave_da_marca_igual_na_migration_e_na_aplicacao() =>
        Assert.Contains($"N'{AtivoConversaoService.MarcaConfigKey}'", B10_EventosVersaoCodigosAtivo.ConversaoSql, StringComparison.Ordinal);

    // ── ABI-14 ──────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ABI_14_passagem_de_status_desfeita_por_erro_posterior_na_mesma_transacao_nao_deixa_evento()
    {
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        var user = await db.UserAsync();
        var ativo = await db.AtivoAsync(bu);
        var cicloId = await db.WithDbAsync(async c => (await c.SaveAsync(TestData.Ciclo(bu, ativo))).Id);

        await using (var scope = db.Scope(bu, user, TestData.Global(user, bu)))
        {
            var ciclos = scope.ServiceProvider.GetRequiredService<CicloService>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var resultado = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var transicao = await ciclos.TransicionarAsync(cicloId, new TransicionarStatusInput
                {
                    Status = CicloStatus.EmProcessoDevolucao, Motivo = new Optional<string?>("Fim do uso"),
                }, ct);
                Assert.True(transicao.IsSuccess, transicao.IsFailure ? transicao.Error.Message : null);
                return Result.Failure(Error.Validation("Erro posterior na mesma transação."));
            }, Ct);
            Assert.True(resultado.IsFailure);
        }

        var ciclo = await db.WithDbAsync(c => c.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == cicloId, Ct));
        Assert.Equal((CicloStatus.Ativo, 1), (ciclo.Status, ciclo.Version));
        Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[domain_events] WHERE [ciclo_id] = {cicloId}"));
        Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[ciclo_status_history] WHERE [ciclo_id] = {cicloId}"));
    }

    /// <summary>A gravação do evento falha sempre (o outbox real por baixo para as consultas do envelope).</summary>
    private sealed class FalhandoStore(DomainEventStore inner) : IDomainEventStore
    {
        public Task<(string? Code, string? Name)?> FindBusinessUnitAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
            inner.FindBusinessUnitAsync(businessUnitId, cancellationToken);

        public Task<string?> FindUserNameAsync(int userId, CancellationToken cancellationToken = default) => inner.FindUserNameAsync(userId, cancellationToken);

        public Task AppendAsync(DomainEvent domainEvent, CancellationToken cancellationToken = default) => inner.AppendAsync(domainEvent, cancellationToken);

        public void Add(DomainEvent domainEvent) => throw new InvalidOperationException("Falha simulada na gravação do evento.");
    }

    [Fact]
    public async Task ABI_14_falha_na_gravacao_do_evento_desfaz_a_inclusao_do_ciclo_e_a_edicao_do_ativo()
    {
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        var user = await db.UserAsync();
        var ativo = await db.AtivoAsync(bu, $"SN-{TestData.Unique()}");
        // Bloco B11 (ABI-10): o ciclo Pendente nasce com Projeto — sem ele a inclusão pararia na validação, antes do evento.
        var projeto = await db.WithDbAsync(async c => (await c.SaveAsync(new Projeto
        {
            BusinessUnitId = bu, CodigoProjeto = $"P{TestData.Unique()}", NomeProjeto = $"P {TestData.Unique()}", DataInicio = new DateTime(2026, 1, 1),
        })).Id);
        await using var falhando = SqlServerTestDatabase.BuildServices(db.ConnectionString, services =>
        {
            services.AddScoped<DomainEventStore>();
            services.AddScoped<IDomainEventStore>(sp => new FalhandoStore(sp.GetRequiredService<DomainEventStore>()));
        });

        async Task NaRequisicao(Func<IServiceProvider, Task> acao)
        {
            await using var scope = falhando.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<Techub.Core.Application.Abstractions.BusinessUnitContext>().Activate(bu);
            scope.ServiceProvider.GetRequiredService<TestUser>().Id = user;
            scope.ServiceProvider.GetRequiredService<OperationalScopeContext>().Set(TestData.Global(user, bu));
            await acao(scope.ServiceProvider);
        }

        // Inclusão do ciclo (gravada em duas etapas na transação: o ciclo, para ter o id, e depois o evento): nada fica.
        await NaRequisicao(sp => Assert.ThrowsAsync<OperationNotRecordedException>(() => sp.GetRequiredService<CicloService>().CreateAsync(
            new CreateCicloInput
            {
                AtivoId = System.Text.Json.JsonSerializer.SerializeToElement(ativo), Monitoramento = System.Text.Json.JsonSerializer.SerializeToElement("SIM"),
                ProjetoId = new Optional<System.Text.Json.JsonElement?>(System.Text.Json.JsonSerializer.SerializeToElement(projeto)),
            }, Ct)));
        Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[base_instalada_ciclos] WHERE [ativo_id] = {ativo}"));

        // Edição do Ativo (a edição e depois o evento, na mesma transação): a descrição volta.
        var antes = await db.WithDbAsync(c => c.Ativos.IgnoreQueryFilters().Where(a => a.Id == ativo).Select(a => a.Descricao).SingleAsync(Ct));
        await NaRequisicao(sp => Assert.ThrowsAsync<OperationNotRecordedException>(() => sp.GetRequiredService<AtivoService>().UpdateAsync(ativo,
            new UpdateAtivoInput { Descricao = new Optional<string?>("Descrição nova") }, Ct)));
        Assert.Equal(antes, await db.WithDbAsync(c => c.Ativos.IgnoreQueryFilters().Where(a => a.Id == ativo).Select(a => a.Descricao).SingleAsync(Ct)));
        Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[domain_events] WHERE [aggregate_type] = N'ativo' AND [aggregate_id] = {ativo}"));
    }

    // ── ABI-12: migration com dados antigos ─────────────────────────────────────────────────────────────────────────

    /// <summary>A conversão pela Api é registrada só na Api (AddApplicationAdministration): aqui, à mão.</summary>
    private static void ComConversao(IServiceCollection services) => services.AddScoped<AtivoConversaoService>();

    private sealed record Legado(int Bu, int Inativo, int Descartado, int Manutencao, int CicloVigente, int CicloEncerrado, int Normalizar, int Contrato);

    /// <summary>Banco na B08 com Ativos nos status antigos (o CHECK da B08 ainda aceita), um número de série a normalizar e um Contrato com espaços.</summary>
    private static async Task<Legado> SeedLegadoAsync(SqlServerTestDatabase db, string numeroContrato) => await db.WithDbAsync(async c =>
    {
        var bu = new Domain.Acesso.BusinessUnit { Name = $"BU {TestData.Unique()}", Code = $"B{TestData.Unique()}" };
        c.BusinessUnits.Add(bu);
        await c.SaveChangesAsync(Ct);
        var projeto = await c.SaveAsync(new Projeto { BusinessUnitId = bu.Id, CodigoProjeto = "PRJ10", NomeProjeto = $"P {TestData.Unique()}", DataInicio = new DateTime(2026, 1, 1) });
        // O Contrato e os ciclos vão por SQL: o banco está na B08 e o modelo do EF já tem as colunas do bloco B11 (contrato_pai_id, aditivo_id).
        var contrato = await Scalar<int>(db.ConnectionString, $"""
            INSERT INTO [dbo].[contratos] ([business_unit_id], [projeto_id], [numero_contrato]) OUTPUT INSERTED.[id]
            VALUES ({bu.Id}, {projeto.Id}, N'{numeroContrato.Replace("'", "''", StringComparison.Ordinal)}')
            """);
        Ativo Novo(string serie, string status) => new() { BusinessUnitId = bu.Id, Descricao = serie, NumeroSerie = serie, Status = status };
        var inativo = Novo("INAT-1", AtivoStatus.Inativo);
        var descartado = Novo("DESC-1", AtivoStatus.Descartado);
        var manutencao = Novo("MAN-1", AtivoStatus.EmManutencao);
        var normalizar = Novo("  abc   123 ", AtivoStatus.Ativo);
        c.Ativos.AddRange(inativo, descartado, manutencao, normalizar);
        await c.SaveChangesAsync(Ct);
        Task<int> CicloAsync(string codigo, string status, string situacao) => Scalar<int>(db.ConnectionString, $"""
            INSERT INTO [dbo].[base_instalada_ciclos] ([business_unit_id], [ciclo_codigo], [ativo_id], [status], [situacao], [data_inicio], [version])
            OUTPUT INSERTED.[id] VALUES ({bu.Id}, N'{codigo}', {manutencao.Id}, N'{status}', N'{situacao}', '2026-11-30', 1)
            """);
        var vigente = await CicloAsync($"BI-2026-{TestData.Unique()}", CicloStatus.Ativo, CicloSituacao.Ativo);
        var encerrado = await CicloAsync($"BI-2025-{TestData.Unique()}", CicloStatus.Encerrado, CicloSituacao.Encerrado);
        return new Legado(bu.Id, inativo.Id, descartado.Id, manutencao.Id, vigente, encerrado, normalizar.Id, contrato);
    });

    [Fact]
    public async Task ABI_12_migration_com_o_relatorio_vazio_converte_os_status_e_as_normalizacoes_e_o_banco_passa_a_recusar_o_que_esta_fora()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(ComConversao, Ct, targetMigration: B08);
        var d = await SeedLegadoAsync(db, " CT-10 ");
        await db.MigrateAsync(cancellationToken: Ct);

        var ativos = await db.WithDbAsync(c => c.Ativos.IgnoreQueryFilters().AsNoTracking().Where(a => a.BusinessUnitId == d.Bu)
            .ToDictionaryAsync(a => a.Id, Ct));
        Assert.Equal(("BAIXADO", "BAIXADO", "ATIVO"), (ativos[d.Inativo].Status, ativos[d.Descartado].Status, ativos[d.Manutencao].Status));
        Assert.Equal("ABC 123", ativos[d.Normalizar].NumeroSerie);
        var vigente = await db.WithDbAsync(c => c.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == d.CicloVigente, Ct));
        var encerrado = await db.WithDbAsync(c => c.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == d.CicloEncerrado, Ct));
        // A versão do ciclo: 1 (gravado) + 1 (a versão passa a começar em 1) + 1 (a manutenção no status operacional).
        Assert.Equal((CicloStatusOperacional.EmManutencao, 3), (vigente.StatusOperacional, vigente.Version));
        Assert.Equal(((string?)null, 2), (encerrado.StatusOperacional, encerrado.Version));
        Assert.Equal("CT-10", await db.WithDbAsync(c => c.Contratos.IgnoreQueryFilters().Where(x => x.Id == d.Contrato).Select(x => x.NumeroContrato).SingleAsync(Ct)));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] = N'ATIVOS_CONVERSAO_ABI12'"));
        Assert.Equal(4, await Scalar<int>(db.ConnectionString, "SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'conversao_ativo'"));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, "SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'conversao_ciclo'"));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, "SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'conversao_contrato'"));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, "SELECT COUNT(*) FROM [dbo].[permissions] WHERE [module_name] = N'ativos_reversao_baixa'"));
        // Os CHECKs novos conferidos de novo (confiáveis) e recusando as gravações novas fora das regras.
        Assert.Equal(0, await Scalar<int>(db.ConnectionString, "SELECT COUNT(*) FROM sys.check_constraints WHERE [name] IN (N'CK_ativos_status', N'chk_ativos_numero_serie_tamanho', N'chk_contratos_numero_tamanho') AND [is_not_trusted] = 1"));
        var status = await Assert.ThrowsAsync<SqlException>(() => ExecAsync(db.ConnectionString, $"UPDATE [dbo].[ativos] SET [status] = N'INATIVO' WHERE [id] = {d.Inativo}"));
        Assert.Equal(547, status.Number);
        var contrato = await Assert.ThrowsAsync<SqlException>(() => ExecAsync(db.ConnectionString,
            $"UPDATE [dbo].[contratos] SET [numero_contrato] = N'{new string('C', 51)}' WHERE [id] = {d.Contrato}"));
        Assert.Equal(547, contrato.Number);

        // A versão nova dos ciclos começa em 1 (padrão da coluna).
        Assert.Equal("((1))", await Scalar<string>(db.ConnectionString,
            "SELECT dc.[definition] FROM sys.default_constraints dc WHERE dc.[name] = N'DF_base_instalada_ciclos_version'"));
    }

    [Fact]
    public async Task ABI_12_migration_com_pendencia_nao_converte_e_a_conversao_pela_aplicacao_roda_depois_da_correcao()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(ComConversao, Ct, targetMigration: B08);
        var d = await SeedLegadoAsync(db, new string('C', 60));
        await db.MigrateAsync(cancellationToken: Ct);

        // Nada convertido; o CHECK do Contrato fica sem conferir a linha antiga, mas recusa a gravação nova fora da regra.
        Assert.Equal(0, await Scalar<int>(db.ConnectionString, "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] = N'ATIVOS_CONVERSAO_ABI12'"));
        Assert.Equal("INATIVO", await db.WithDbAsync(c => c.Ativos.IgnoreQueryFilters().Where(a => a.Id == d.Inativo).Select(a => a.Status).SingleAsync(Ct)));
        Assert.Equal(new string('C', 60), await db.WithDbAsync(c => c.Contratos.IgnoreQueryFilters().Where(x => x.Id == d.Contrato).Select(x => x.NumeroContrato).SingleAsync(Ct)));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, "SELECT COUNT(*) FROM sys.check_constraints WHERE [name] = N'chk_contratos_numero_tamanho' AND [is_not_trusted] = 1"));
        var novo = await Assert.ThrowsAsync<SqlException>(() => ExecAsync(db.ConnectionString,
            $"INSERT INTO [dbo].[ativos] ([business_unit_id], [descricao], [status]) VALUES ({d.Bu}, N'Novo', N'EM_MANUTENCAO')"));
        Assert.Equal(547, novo.Number);
        // A linha antiga continua editável nos outros campos (o CHECK só olha a coluna alterada).
        await ExecAsync(db.ConnectionString, $"UPDATE [dbo].[ativos] SET [descricao] = N'Editado' WHERE [id] = {d.Inativo}");

        await using (var scope = db.Scope(userId: null))
        {
            var conversao = scope.ServiceProvider.GetRequiredService<AtivoConversaoService>();
            var relatorio = await conversao.RelatorioAsync(Ct);
            Assert.Equal([("Contrato", d.Contrato, "NUMERO_CONTRATO_TAMANHO")], relatorio.Itens.Select(i => (i.Cadastro, i.Id, i.Motivos[0])));
            Assert.True((await conversao.ConverterAsync(Ct)).IsFailure);
        }

        await ExecAsync(db.ConnectionString, $"UPDATE [dbo].[contratos] SET [numero_contrato] = N'CT-CORRIGIDO' WHERE [id] = {d.Contrato}"); // pela tela
        await using (var scope = db.Scope(userId: null))
        {
            var resultado = await scope.ServiceProvider.GetRequiredService<AtivoConversaoService>().ConverterAsync(Ct);
            Assert.True(resultado.IsSuccess, resultado.IsFailure ? resultado.Error.Message : null);
            Assert.Equal((0, 1, 2, 1, 1), (resultado.Value.ContratosNormalizados, resultado.Value.AtivosNormalizados, resultado.Value.AtivosBaixados,
                resultado.Value.AtivosAtivados, resultado.Value.CiclosEmManutencao));
        }
        var ativos = await db.WithDbAsync(c => c.Ativos.IgnoreQueryFilters().AsNoTracking().Where(a => a.BusinessUnitId == d.Bu).ToDictionaryAsync(a => a.Id, Ct));
        Assert.Equal(("BAIXADO", "BAIXADO", "ATIVO", "ABC 123"), (ativos[d.Inativo].Status, ativos[d.Descartado].Status, ativos[d.Manutencao].Status,
            ativos[d.Normalizar].NumeroSerie));
        Assert.Equal(CicloStatusOperacional.EmManutencao, await db.WithDbAsync(c => c.BaseInstaladaCiclos.IgnoreQueryFilters()
            .Where(x => x.Id == d.CicloVigente).Select(x => x.StatusOperacional).SingleAsync(Ct)));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] = N'ATIVOS_CONVERSAO_ABI12'"));
    }
}
