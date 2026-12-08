using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Data;
using Techub.Core.Application.Abstractions;
using Techub.Core.Data;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Ambiente da suíte: a variável <see cref="Variable"/> aponta para um SQL Server (o login precisa poder criar e apagar banco — <c>dbcreator</c>, ou
/// <c>CREATE ANY DATABASE</c> + dono do banco criado). Sem ela, os testes são ignorados (<see cref="Assert.SkipUnless"/>). O valor nunca é escrito em
/// lugar nenhum.
/// </summary>
public static partial class SqlServerTestEnvironment
{
    public const string Variable = "BI_SQLSERVER_TEST_CONNECTION";
    public const string Prefix = "bi_tests_";
    public const string Collation = "Latin1_General_100_CI_AI";
    public const string SkipReason = "Defina BI_SQLSERVER_TEST_CONNECTION (SQL Server de testes; a suíte cria e apaga o próprio banco) para rodar.";

    public static string? ServerConnectionString => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } value ? value : null;

    public static bool IsConfigured => ServerConnectionString is not null;

    /// <summary>Nome único do banco dedicado: <c>bi_tests_&lt;yyyyMMddHHmmss&gt;_&lt;8 hex&gt;</c>.</summary>
    public static string NewDatabaseName(DateTime utcNow) =>
        $"{Prefix}{utcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}_{Guid.NewGuid():N}"[..(Prefix.Length + 14 + 1 + 8)];

    /// <summary>Só nomes gerados por <see cref="NewDatabaseName"/> podem ser criados/apagados pela suíte (proteção contra apagar outro banco).</summary>
    public static bool IsDedicatedName(string name) => DedicatedName().IsMatch(name);

    /// <summary>A connection string do servidor apontando para o banco dedicado (recusa qualquer outro nome).</summary>
    public static string ForDatabase(string serverConnectionString, string database)
    {
        if (!IsDedicatedName(database)) throw new InvalidOperationException($"Nome de banco não dedicado à suíte: {database}");
        return new SqlConnectionStringBuilder(serverConnectionString) { InitialCatalog = database, ApplicationName = "Techub.BaseInstalada.SqlServer.Tests" }
            .ConnectionString;
    }

    /// <summary>A connection string do servidor no <c>master</c> (para criar e apagar o banco dedicado).</summary>
    public static string ForMaster(string serverConnectionString) =>
        new SqlConnectionStringBuilder(serverConnectionString) { InitialCatalog = "master", Pooling = false }.ConnectionString;

    [GeneratedRegex("^bi_tests_[0-9]{14}_[0-9a-f]{8}$")]
    private static partial Regex DedicatedName();
}

/// <summary>Usuário da requisição nos testes (ajustável por escopo).</summary>
public sealed class TestUser : ICurrentUser
{
    public int? Id { get; set; }
    public bool IsAuthenticated => Id is not null;
    public string? Login => Id is null ? null : $"user{Id}";
    public string? Name => "Teste";
    public string? Email => null;
}

public sealed class TestRequestContext : IRequestContext
{
    public string? RequestId => "req_sqlserver_tests";
    public string? CorrelationId => "req_sqlserver_tests";
    public string? IpAddress => "127.0.0.1";
    public string? UserAgent => "xunit-sqlserver";
    public string? Method => "POST";
    public string? Path => "/tests";
}

/// <summary>
/// Um banco dedicado criado a partir das migrations do EF (<c>CREATE DATABASE ... COLLATE Latin1_General_100_CI_AI</c> + <c>Migrate</c>) e apagado no
/// <see cref="DisposeAsync"/> (<c>SINGLE_USER WITH ROLLBACK IMMEDIATE</c> + <c>DROP DATABASE</c>), com o contêiner de serviços da aplicação (Application +
/// Data sobre esse banco).
/// </summary>
public sealed class SqlServerTestDatabase : IAsyncDisposable
{
    private SqlServerTestDatabase(string name, string connectionString, ServiceProvider services)
    {
        Name = name;
        ConnectionString = connectionString;
        Services = services;
    }

    public string Name { get; }
    public string ConnectionString { get; }
    public ServiceProvider Services { get; }

    /// <summary>
    /// Banco dedicado com as migrations aplicadas: todas, ou só até <paramref name="targetMigration"/> (ex.: a migration de base da carga do MySQL,
    /// para provar o caminho de recarga — carga no esquema da base e as migrations posteriores depois, por <see cref="MigrateAsync"/>).
    /// </summary>
    public static async Task<SqlServerTestDatabase> CreateAsync(Action<IServiceCollection>? configure = null, CancellationToken cancellationToken = default,
        string? targetMigration = null)
    {
        var server = SqlServerTestEnvironment.ServerConnectionString ?? throw new InvalidOperationException(SqlServerTestEnvironment.SkipReason);
        var name = SqlServerTestEnvironment.NewDatabaseName(DateTime.UtcNow);
        await using (var master = new SqlConnection(SqlServerTestEnvironment.ForMaster(server)))
        {
            await master.OpenAsync(cancellationToken);
            await using var create = new SqlCommand($"CREATE DATABASE [{name}] COLLATE {SqlServerTestEnvironment.Collation}", master);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }
        var connectionString = SqlServerTestEnvironment.ForDatabase(server, name);
        var services = BuildServices(connectionString, configure);
        try
        {
            await using var scope = services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().RunAsSystemProcess();
            var context = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
            if (targetMigration is null) await context.Database.MigrateAsync(cancellationToken);
            else await context.GetService<IMigrator>().MigrateAsync(targetMigration, cancellationToken);
        }
        catch
        {
            await DropAsync(server, name);
            throw;
        }
        return new SqlServerTestDatabase(name, connectionString, services);
    }

    /// <summary>Aplica as migrations pendentes (todas ou até <paramref name="targetMigration"/>), como o <c>dotnet ef database update</c>.</summary>
    public async Task MigrateAsync(string? targetMigration = null, CancellationToken cancellationToken = default)
    {
        await using var scope = Scope();
        var context = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
        if (targetMigration is null) await context.Database.MigrateAsync(cancellationToken);
        else await context.GetService<IMigrator>().MigrateAsync(targetMigration, cancellationToken);
    }

    /// <summary>Os serviços da aplicação sobre o banco (o que a Api/Worker registram, menos o HTTP): o <paramref name="configure"/> troca peças.</summary>
    public static ServiceProvider BuildServices(string connectionString, Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IClock>(new SystemClock());
        services.AddSingleton(TimeProvider.System);
        services.AddApplication();
        services.AddDataServices();
        services.AddDbContext<BaseInstaladaDbContext>((sp, options) => options
            .UseSqlServer(connectionString)
            .AddInterceptors(sp.TechubInterceptors()));
        services.AddScoped<TestUser>();
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<TestUser>());
        services.AddScoped<IRequestContext, TestRequestContext>();
        services.Configure<AppEnvironmentOptions>(o => o.Name = "test");
        services.Configure<DomainEventOptions>(o => o.StrictMode = false);
        configure?.Invoke(services);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    /// <summary>Escopo de "requisição": BU ativa (ou processo de sistema), usuário e, se informado, o escopo operacional.</summary>
    public AsyncServiceScope Scope(int? businessUnitId = null, int? userId = null, OperationalScope? operationalScope = null)
    {
        var scope = Services.CreateAsyncScope();
        var bu = scope.ServiceProvider.GetRequiredService<BusinessUnitContext>();
        if (businessUnitId is { } id) bu.Activate(id);
        else bu.RunAsSystemProcess();
        scope.ServiceProvider.GetRequiredService<TestUser>().Id = userId;
        if (operationalScope is not null) scope.ServiceProvider.GetRequiredService<OperationalScopeContext>().Set(operationalScope);
        return scope;
    }

    public async Task<T> WithDbAsync<T>(Func<BaseInstaladaDbContext, Task<T>> action)
    {
        await using var scope = Scope();
        return await action(scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>());
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        SqlConnection.ClearAllPools();
        if (SqlServerTestEnvironment.ServerConnectionString is { } server) await DropAsync(server, Name);
    }

    private static async Task DropAsync(string server, string name)
    {
        if (!SqlServerTestEnvironment.IsDedicatedName(name)) return;
        await using var master = new SqlConnection(SqlServerTestEnvironment.ForMaster(server));
        await master.OpenAsync();
        // SINGLE_USER derruba conexões que sobraram (no Azure SQL não existe: lá só o DROP, com os pools já limpos).
        await using var drop = new SqlCommand($"""
            IF DB_ID(N'{name}') IS NOT NULL
            BEGIN
                BEGIN TRY ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; END TRY BEGIN CATCH END CATCH;
                DROP DATABASE [{name}];
            END
            """, master);
        await drop.ExecuteNonQueryAsync();
    }
}

/// <summary>Banco compartilhado pelos testes da coleção (criado só se a variável estiver definida).</summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private SqlServerTestDatabase? _database;

    public SqlServerTestDatabase Database => _database ?? throw new InvalidOperationException(SqlServerTestEnvironment.SkipReason);

    public async ValueTask InitializeAsync()
    {
        if (SqlServerTestEnvironment.IsConfigured) _database = await SqlServerTestDatabase.CreateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null) await _database.DisposeAsync();
    }
}

/// <summary>Uma coleção só: os testes rodam em sequência sobre o mesmo banco dedicado.</summary>
[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server real";
}
