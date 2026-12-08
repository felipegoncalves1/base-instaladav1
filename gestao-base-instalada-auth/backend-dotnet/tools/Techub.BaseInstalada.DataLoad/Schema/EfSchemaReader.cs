using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Techub.BaseInstalada.Data;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.DataLoad.Schema;

/// <summary>
/// Estrutura do destino lida, sem conexão, do <b>modelo da migration de base</b> (<see cref="BaseMigrationId"/> — o mesmo esquema de
/// <c>InitialCreate</c> + <c>AddCicloCodigoSequence</c>, igual ao banco do Node): tabelas, colunas (tipo, nulo, identidade, computada, padrão),
/// chave primária, FKs, índices únicos (com filtro) e CHECKs. Desde o bloco B01 o modelo atual do EF tem colunas que o MySQL não tem; a carga
/// copia para o banco na versão da base e as migrations posteriores (com as conversões de dados) rodam depois, no <c>database update</c>.
/// </summary>
public static class EfSchemaReader
{
    /// <summary>A última migration do esquema igual ao do Node: o destino da carga fica nela (README, "Carga dos dados").</summary>
    public const string BaseMigrationId = "20261129195149_AddCicloCodigoSequence";

    /// <summary>As tabelas do esquema da migration de base (o <c>TargetModel</c> dela; provider SQL Server, sem abrir conexão).</summary>
    public static IReadOnlyList<TableSchema> ReadBaseInstalada()
    {
        using var context = OfflineContext();
        return Read(BaseModel(context));
    }

    /// <summary>
    /// As migrations do EF que o destino precisa ter aplicadas: da primeira até a de base, inclusive (lidas do assembly do Data, sem conexão).
    /// Destino com migrations posteriores = recusa (a carga é antes delas).
    /// </summary>
    public static IReadOnlyList<string> ReadMigrations()
    {
        using var context = OfflineContext();
        var all = context.Database.GetMigrations().ToList();
        if (!all.Contains(BaseMigrationId, StringComparer.Ordinal))
            throw new InvalidOperationException($"Migration de base {BaseMigrationId} não encontrada no assembly do Data.");
        return all.Where(m => string.CompareOrdinal(m, BaseMigrationId) <= 0).ToList();
    }

    /// <summary>As migrations do assembly posteriores à de base (aplicadas pelo <c>dotnet ef database update</c> depois da carga).</summary>
    public static IReadOnlyList<string> ReadLaterMigrations()
    {
        using var context = OfflineContext();
        return context.Database.GetMigrations().Where(m => string.CompareOrdinal(m, BaseMigrationId) > 0).ToList();
    }

    /// <summary>O modelo-alvo da migration de base (o do arquivo <c>.Designer.cs</c>), finalizado e inicializado como o Migrator do EF faz.</summary>
    private static IModel BaseModel(BaseInstaladaDbContext context)
    {
        var assembly = context.GetService<IMigrationsAssembly>();
        if (!assembly.Migrations.TryGetValue(BaseMigrationId, out var type))
            throw new InvalidOperationException($"Migration de base {BaseMigrationId} não encontrada no assembly do Data.");
        var migration = assembly.CreateMigration(type, context.Database.ProviderName!);
        var model = migration.TargetModel ?? throw new InvalidOperationException($"A migration {BaseMigrationId} não tem o modelo-alvo.");
        if (model is IMutableModel mutable) model = mutable.FinalizeModel();
        return context.GetService<IModelRuntimeInitializer>().Initialize(model, designTime: true, validationLogger: null);
    }

    private static BaseInstaladaDbContext OfflineContext()
    {
        var options = new DbContextOptionsBuilder<BaseInstaladaDbContext>().UseSqlServer("Server=nao-usado;Database=nao-usado").Options;
        var businessUnit = new BusinessUnitContext();
        businessUnit.RunAsSystemProcess();
        return new BaseInstaladaDbContext(options, businessUnit);
    }

    public static IReadOnlyList<TableSchema> Read(IModel model)
    {
        var tables = new List<TableSchema>();
        foreach (var table in model.GetRelationalModel().Tables.Where(t => t.Schema is null or "dbo").OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            var store = StoreObjectIdentifier.Table(table.Name, table.Schema);
            var columns = table.Columns.Select(column =>
            {
                var property = column.PropertyMappings.First().Property;
                var identity = property.GetValueGenerationStrategy(store) == Microsoft.EntityFrameworkCore.Metadata.SqlServerValueGenerationStrategy.IdentityColumn;
                return new ColumnSchema(column.Name, column.StoreType, column.IsNullable, identity, column.ComputedColumnSql is not null,
                    column.DefaultValueSql is not null || column.DefaultValue is not null);
            }).ToList();
            var foreignKeys = table.ForeignKeyConstraints
                .Select(fk => new ForeignKeySchema(fk.Name, fk.Columns.Select(c => c.Name).ToList(), fk.PrincipalTable.Name,
                    fk.PrincipalColumns.Select(c => c.Name).ToList(), string.Equals(fk.PrincipalTable.Name, table.Name, StringComparison.Ordinal)))
                .OrderBy(fk => fk.Name, StringComparer.Ordinal).ToList();
            var unique = table.Indexes.Where(i => i.IsUnique)
                .Select(i => new UniqueIndexSchema(i.Name, i.Columns.Select(c => c.Name).ToList(), i.Filter))
                .OrderBy(i => i.Name, StringComparer.Ordinal).ToList();
            var checks = table.CheckConstraints.Select(c => new CheckSchema(c.Name ?? c.ModelName, c.Sql)).OrderBy(c => c.Name, StringComparer.Ordinal).ToList();
            var primaryKey = table.PrimaryKey?.Columns.Select(c => c.Name).ToList() ?? [];
            tables.Add(new TableSchema(table.Name, columns, primaryKey, foreignKeys, unique, checks));
        }
        return tables;
    }
}
