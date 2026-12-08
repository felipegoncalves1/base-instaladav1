using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Application.Integracoes;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>Regras da própria suíte (rodam sempre, sem banco): nome dedicado e a recusa de mexer em outro banco.</summary>
public sealed class SqlServerTestEnvironmentTests
{
    [Fact]
    public void Banco_dedicado_com_nome_unico_e_nenhum_outro_nome_aceito()
    {
        var name = SqlServerTestEnvironment.NewDatabaseName(new DateTime(2026, 11, 30, 18, 5, 9, DateTimeKind.Utc));
        Assert.Matches("^bi_tests_20261130180509_[0-9a-f]{8}$", name);
        Assert.NotEqual(name, SqlServerTestEnvironment.NewDatabaseName(new DateTime(2026, 11, 30, 18, 5, 9, DateTimeKind.Utc)));
        Assert.True(SqlServerTestEnvironment.IsDedicatedName(name));
        foreach (var other in new[] { "master", "base_instalada", "bi_tests_", "bi_tests_x; DROP DATABASE y", "BI_TESTS_20261130180509_abcdef12x" })
        {
            Assert.False(SqlServerTestEnvironment.IsDedicatedName(other));
            Assert.Throws<InvalidOperationException>(() => SqlServerTestEnvironment.ForDatabase("Server=srv;Database=master", other));
        }
        var builder = new SqlConnectionStringBuilder(SqlServerTestEnvironment.ForDatabase("Server=srv;Database=master;Integrated Security=true", name));
        Assert.Equal((name, "srv"), (builder.InitialCatalog, builder.DataSource));
        Assert.Equal("master", new SqlConnectionStringBuilder(SqlServerTestEnvironment.ForMaster("Server=srv;Database=x")).InitialCatalog);
    }
}

/// <summary>Migrations, collation e índices únicos com exclusão lógica no SQL Server real.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class MigrationsAndCollationTests(SqlServerFixture fixture)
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

    private static async Task<object?> ScalarAsync(SqlServerTestDatabase db, string sql)
    {
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    [Fact]
    public async Task Migrations_aplicadas_criam_a_estrutura_do_modelo()
    {
        var db = Db;
        await using var scope = db.Scope();
        var context = scope.ServiceProvider.GetRequiredService<Data.BaseInstaladaDbContext>();
        Assert.Equal(context.Database.GetMigrations(), await context.Database.GetAppliedMigrationsAsync(Ct));
        Assert.Empty(await context.Database.GetPendingMigrationsAsync(Ct));
        Assert.False(context.Database.HasPendingModelChanges()); // o snapshot das migrations = o modelo

        Assert.Equal(SqlServerTestEnvironment.Collation, await ScalarAsync(db, "SELECT CAST(DATABASEPROPERTYEX(DB_NAME(), 'Collation') AS nvarchar(128))"));
        // 41 da base + user_sessions (B04) + vinculos_clientes e vinculos_clientes_cobertura (B07) + vinculos_clientes_origens (B08) + as quatro das
        // Solicitações de Conciliação do OE (B13: oe_solicitacoes, oe_solicitacao_versoes, oe_solicitacao_itens, oe_solicitacao_dependencias) + as três do
        // B15 (oe_estado_execucoes, oe_estado_lotes, integracao_pendencias_ciencia)
        Assert.Equal(52, await ScalarAsync(db, "SELECT COUNT(*) FROM sys.tables WHERE name <> N'__EFMigrationsHistory'"));
        // 56 da base + business_units.administrador_user_id (B01) + 3 de user_sessions + refresh_tokens.session_id (B04) + 4 de vinculos_clientes e 2 de
        // vinculos_clientes_cobertura (B07) + 2 de vinculos_clientes_origens (B08) + contratos.contrato_pai_id e base_instalada_ciclos.aditivo_id (B11)
        // + base_instalada_ciclos.ciclo_origem_id (B12) + 11 das tabelas das Solicitações do OE (B13: 3 + 2 + 3 + 3)
        // + oe_solicitacoes.regularizada_por (B14) + 7 do B15 (oe_solicitacoes.correcao_solicitada_por e 2 de cada tabela nova)
        Assert.Equal(91, await ScalarAsync(db, "SELECT COUNT(*) FROM sys.foreign_keys"));
        Assert.Equal(0, await ScalarAsync(db, "SELECT COUNT(*) FROM sys.foreign_keys WHERE is_not_trusted = 1 OR is_disabled = 1"));
        Assert.Equal(20, await ScalarAsync(db, "SELECT COUNT(*) FROM sys.computed_columns")); // + nome_normalizado dos três cadastros simples (B05)
        Assert.Equal(18, await ScalarAsync(db, "SELECT COUNT(*) FROM sys.computed_columns WHERE is_persisted = 1")); // active_loc_key e active_fav_key: virtuais
        Assert.Equal(1, await ScalarAsync(db, "SELECT COUNT(*) FROM sys.sequences WHERE name = N'seq_base_instalada_ciclo_codigo'"));
    }

    [Fact]
    public async Task Busca_sem_caixa_e_sem_acento_pela_collation()
    {
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        var key = TestData.Unique();
        var razao = $"São Paulo Comércio {key} Ltda";
        await db.WithDbAsync(c => c.SaveAsync(new Cliente { BusinessUnitId = bu, RazaoSocial = razao, Cnpj = "", Endereco = $"Rua {key}" }));
        var login = $"jsilva.{key}";
        await db.UserAsync(login);

        await using var scope = db.Scope(bu);
        var context = scope.ServiceProvider.GetRequiredService<Data.BaseInstaladaDbContext>();
        // LIKE do SQL Server (EF.Functions.Like) com Latin1_General_100_CI_AI: "sao paulo comercio" acha "São Paulo Comércio".
        Assert.Equal(1, await context.Clientes.CountAsync(c => EF.Functions.Like(c.RazaoSocial, $"%sao paulo comercio {key}%"), Ct));
        // == sem caixa/acento (os LOWER(x) = LOWER(?) do Node): login AD (item 91). A busca do cliente do cabeçalho pela Razão Social na integração
        // saiu com a AJ-API-01 (bloco B08: a loja é identificada pelo Código de Terceiros; o cliente do cabeçalho não é procurado nem criado).
        Assert.Equal(1, await context.Clientes.CountAsync(c => c.RazaoSocial == razao.ToUpperInvariant().Replace("Ã", "A").Replace("É", "E"), Ct));
        var auth = scope.ServiceProvider.GetRequiredService<IAuthRepository>();
        Assert.Single(await auth.FindActiveUsersByLoginAsync(login.ToUpperInvariant(), Ct));
        Assert.True(await auth.LoginTakenByOtherAsync(login.ToUpperInvariant(), null, Ct));
    }

    [Fact]
    public async Task Indices_unicos_filtrados_valem_so_para_os_nao_excluidos_e_comparam_sem_caixa_acento_e_espacos()
    {
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        await using var scope = db.Scope(bu);
        var context = scope.ServiceProvider.GetRequiredService<Data.BaseInstaladaDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var dell = new Fabricante { BusinessUnitId = bu, Nome = "Dell" };
        context.Fabricantes.Add(dell);
        await unitOfWork.SaveChangesAsync(Ct);
        dell.DeletedAt = new DateTime(2026, 11, 30, 10, 0, 0);
        await unitOfWork.SaveChangesAsync(Ct);
        context.Fabricantes.Add(new Fabricante { BusinessUnitId = bu, Nome = "DELL" }); // o excluído não conta
        await unitOfWork.SaveChangesAsync(Ct);

        // Bloco B05 (CAT-01): o índice é o do nome normalizado (sem os espaços das pontas, internos reduzidos a um), inclusive entre os Inativos.
        foreach (var nome in new[] { "dell", "Déll", "DELL  ", "  dell" })
        {
            context.ChangeTracker.Clear();
            context.Fabricantes.Add(new Fabricante { BusinessUnitId = bu, Nome = nome });
            var violation = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => unitOfWork.SaveChangesAsync(Ct));
            Assert.Equal("ux_fabricantes_bu_nome_normalizado", violation.IndexName);
        }

        // Um ciclo ATIVO por ativo (índice filtrado ux_base_instalada_single_active_cycle): o encerrado não conta.
        context.ChangeTracker.Clear();
        var ativo = await db.AtivoAsync(bu);
        context.BaseInstaladaCiclos.Add(TestData.Ciclo(bu, ativo, situacao: "ENCERRADO"));
        context.BaseInstaladaCiclos.Add(TestData.Ciclo(bu, ativo));
        await unitOfWork.SaveChangesAsync(Ct);
        context.BaseInstaladaCiclos.Add(TestData.Ciclo(bu, ativo));
        var segundoAtivo = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => unitOfWork.SaveChangesAsync(Ct));
        Assert.Equal("ux_base_instalada_single_active_cycle", segundoAtivo.IndexName);

        // Coluna computada PERSISTED (active_unique_key) calculada pelo banco.
        context.ChangeTracker.Clear();
        Assert.Equal((short?)1, await context.Fabricantes.IgnoreQueryFilters().Where(f => f.BusinessUnitId == bu && f.DeletedAt == null)
            .Select(f => EF.Property<short?>(f, "active_unique_key")).SingleAsync(Ct));
    }
}
