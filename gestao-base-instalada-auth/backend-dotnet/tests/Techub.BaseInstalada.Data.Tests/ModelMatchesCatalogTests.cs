using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Data.Tests;

/// <summary>
/// Trava do mapeamento: o modelo do EF (provider SQL Server, sem conexão) tem exatamente as tabelas, colunas (tipo, nulo,
/// identity), PKs, FKs (colunas, tabela, ON DELETE) e índices (único, colunas, filtro) do catálogo do Node — a base — mais as mudanças das
/// migrations do .NET posteriores à base (Schema/dotnet-evolucoes.json, desde o bloco B01: o Node está congelado). Cada migration nova do
/// .NET que muda o esquema acrescenta a sua entrada nesse arquivo (ver docs/arquitetura.md).
/// </summary>
public sealed class ModelMatchesCatalogTests
{
    /// <summary>
    /// Catálogo do Node (cópia do catalog.json de 27/11: 41 tabelas, 538 colunas, 36 migrations) + o overlay OPCIONAL de
    /// migrations ainda não aplicadas (Schema/catalog-overlay.json, a mesma lista de tools/catalog-to-ef/pending): só entra
    /// o que o catálogo ainda não tem. Hoje não há overlay (tudo aplicado no batch 24).
    /// </summary>
    private static readonly Lazy<JsonDocument> Catalog = new(() =>
    {
        var catalog = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Schema", "catalog.snapshot.json")))!.AsObject();
        ApplyDotnetEvolutions(catalog);
        var overlayPath = Path.Combine(AppContext.BaseDirectory, "Schema", "catalog-overlay.json");
        if (!File.Exists(overlayPath)) return JsonDocument.Parse(catalog.ToJsonString());
        var overlay = JsonNode.Parse(File.ReadAllText(overlayPath))!.AsObject();
        var tables = catalog["tables"]!.AsArray();
        foreach (var (tableName, columns) in overlay["addColumns"]!.AsObject())
        {
            var table = tables.Single(t => t!["name"]!.GetValue<string>() == tableName)!["columns"]!.AsArray();
            foreach (var column in columns!.AsArray())
                if (table.All(c => c!["name"]!.GetValue<string>() != column!["name"]!.GetValue<string>()))
                    table.Add(column!.DeepClone());
        }
        foreach (var table in overlay["addTables"]!.AsArray())
            if (tables.All(t => t!["name"]!.GetValue<string>() != table!["name"]!.GetValue<string>()))
                tables.Add(table!.DeepClone());
        return JsonDocument.Parse(catalog.ToJsonString());
    });

    /// <summary>
    /// Mudanças das migrations do .NET depois da base (Schema/dotnet-evolucoes.json), na ordem: tabelas novas, colunas alteradas (trocadas pelo
    /// nome) e acrescentadas, índices retirados (pelo nome, desde o bloco B05) e acrescentados, FKs acrescentadas.
    /// </summary>
    private static void ApplyDotnetEvolutions(JsonObject catalog)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Schema", "dotnet-evolucoes.json");
        if (!File.Exists(path)) return;
        var tables = catalog["tables"]!.AsArray();
        foreach (var migration in JsonNode.Parse(File.ReadAllText(path))!["migrations"]!.AsArray())
        {
            foreach (var table in migration!["addTables"]?.AsArray() ?? new JsonArray())
                tables.Add(table!.DeepClone());
            foreach (var (tableName, changes) in migration["tables"]?.AsObject() ?? new JsonObject())
            {
                var table = tables.Single(t => t!["name"]!.GetValue<string>() == tableName)!.AsObject();
                var columns = table["columns"]!.AsArray();
                foreach (var column in changes!["alterColumns"]?.AsArray() ?? new JsonArray())
                {
                    var name = column!["name"]!.GetValue<string>();
                    var index = columns.Select((c, i) => (c, i)).Single(x => x.c!["name"]!.GetValue<string>() == name).i;
                    columns[index] = column.DeepClone();
                }
                foreach (var column in changes["addColumns"]?.AsArray() ?? new JsonArray()) columns.Add(column!.DeepClone());
                var indexes = table["indexes"]!.AsArray();
                foreach (var dropped in changes["dropIndexes"]?.AsArray() ?? new JsonArray())
                {
                    var name = dropped!.GetValue<string>();
                    indexes.Remove(indexes.Single(i => i!["name"]!.GetValue<string>() == name));
                }
                foreach (var index in changes["addIndexes"]?.AsArray() ?? new JsonArray()) indexes.Add(index!.DeepClone());
                foreach (var fk in changes["addForeignKeys"]?.AsArray() ?? new JsonArray()) table["foreignKeys"]!.AsArray().Add(fk!.DeepClone());
            }
        }
    }

    private static readonly Lazy<IRelationalModel> Model = new(() =>
    {
        var options = new DbContextOptionsBuilder<BaseInstaladaDbContext>().UseSqlServer("Server=nao-usado;Database=nao-usado").Options;
        var businessUnit = new BusinessUnitContext();
        businessUnit.RunAsSystemProcess();
        using var context = new BaseInstaladaDbContext(options, businessUnit);
        return context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
    });

    private static IEnumerable<JsonElement> Tables => Catalog.Value.RootElement.GetProperty("tables").EnumerateArray();

    public static TheoryData<string> TableNames()
    {
        var data = new TheoryData<string>();
        foreach (var t in Tables) data.Add(t.GetProperty("name").GetString()!);
        return data;
    }

    [Fact]
    public void Mesmo_conjunto_de_tabelas()
    {
        var expected = Tables.Select(t => t.GetProperty("name").GetString()!).Order().ToList();
        var actual = Model.Value.Tables.Select(t => t.Name).Order().ToList();
        Assert.Equal(expected, actual);
    }

    [Theory]
    [MemberData(nameof(TableNames))]
    public void Tabela_igual_ao_catalogo(string tableName)
    {
        var catalog = Tables.Single(t => t.GetProperty("name").GetString() == tableName);
        var table = Model.Value.FindTable(tableName, null) ?? throw new Xunit.Sdk.XunitException($"Tabela {tableName} não mapeada.");
        var problems = new List<string>();

        // Colunas
        var catalogColumns = catalog.GetProperty("columns").EnumerateArray().ToList();
        foreach (var col in catalogColumns)
        {
            var name = col.GetProperty("name").GetString()!;
            var column = table.FindColumn(name);
            if (column is null) { problems.Add($"coluna {name} ausente"); continue; }
            var expectedType = SqlServerType(col);
            if (!string.Equals(column.StoreType, expectedType, StringComparison.OrdinalIgnoreCase))
                problems.Add($"{name}: tipo {column.StoreType} (catálogo {expectedType})");
            var generated = col.TryGetProperty("generated", out var g) && g.ValueKind == JsonValueKind.Object;
            var nullable = col.GetProperty("nullable").GetBoolean() || generated;
            if (column.IsNullable != nullable) problems.Add($"{name}: nulo {column.IsNullable} (catálogo {nullable})");
            var identity = column.PropertyMappings.First().Property.ValueGenerated == ValueGenerated.OnAdd
                           && column.PropertyMappings.First().Property.GetValueGenerationStrategy() == Microsoft.EntityFrameworkCore.Metadata.SqlServerValueGenerationStrategy.IdentityColumn;
            if (identity != col.GetProperty("autoIncrement").GetBoolean()) problems.Add($"{name}: identity {identity}");
            if (generated && column.ComputedColumnSql is null) problems.Add($"{name}: deveria ser computada");
        }
        if (table.Columns.Count() != catalogColumns.Count)
            problems.Add($"colunas: modelo {table.Columns.Count()} x catálogo {catalogColumns.Count}");

        // PK
        var pk = catalog.GetProperty("primaryKey").EnumerateArray().Select(c => c.GetString()!).ToList();
        if (table.PrimaryKey is null || !table.PrimaryKey.Columns.Select(c => c.Name).SequenceEqual(pk))
            problems.Add($"PK {string.Join(",", table.PrimaryKey?.Columns.Select(c => c.Name) ?? [])} (catálogo {string.Join(",", pk)})");

        // FKs (RESTRICT do MySQL = NO ACTION no SQL Server)
        foreach (var fk in catalog.GetProperty("foreignKeys").EnumerateArray())
        {
            var name = fk.GetProperty("name").GetString()!;
            var constraint = table.ForeignKeyConstraints.SingleOrDefault(c => c.Name == name);
            if (constraint is null) { problems.Add($"FK {name} ausente"); continue; }
            var columns = fk.GetProperty("columns").EnumerateArray().Select(c => c.GetString()!).ToList();
            if (!constraint.Columns.Select(c => c.Name).SequenceEqual(columns)) problems.Add($"FK {name}: colunas");
            if (constraint.PrincipalTable.Name != fk.GetProperty("referencedTable").GetString()) problems.Add($"FK {name}: tabela");
            var expectedDelete = fk.GetProperty("onDelete").GetString() switch
            {
                "CASCADE" => ReferentialAction.Cascade,
                "SET NULL" => ReferentialAction.SetNull,
                _ => ReferentialAction.NoAction,
            };
            var actualDelete = constraint.OnDeleteAction == ReferentialAction.Restrict ? ReferentialAction.NoAction : constraint.OnDeleteAction;
            if (actualDelete != expectedDelete) problems.Add($"FK {name}: ON DELETE {constraint.OnDeleteAction} (catálogo {expectedDelete})");
        }
        if (table.ForeignKeyConstraints.Count() != catalog.GetProperty("foreignKeys").GetArrayLength()) problems.Add("quantidade de FKs");

        // Índices (nome, único, colunas; as colunas geradas do MySQL viram filtro no SQL Server)
        foreach (var idx in catalog.GetProperty("indexes").EnumerateArray())
        {
            var name = idx.GetProperty("name").GetString()!;
            var index = table.Indexes.SingleOrDefault(i => i.Name == name);
            if (index is null) { problems.Add($"índice {name} ausente"); continue; }
            if (index.IsUnique != idx.GetProperty("unique").GetBoolean()) problems.Add($"índice {name}: único");
            var generatedColumns = catalogColumns.Where(c => c.TryGetProperty("generated", out var gg) && gg.ValueKind == JsonValueKind.Object)
                .Select(c => c.GetProperty("name").GetString()!).ToHashSet();
            var expectedColumns = idx.GetProperty("columns").EnumerateArray().Select(c => c.GetString()!).ToList();
            var withoutGenerated = expectedColumns.Where(c => !generatedColumns.Contains(c)).ToList();
            var actualColumns = index.Columns.Select(c => c.Name).ToList();
            if (!actualColumns.SequenceEqual(expectedColumns) && !actualColumns.SequenceEqual(withoutGenerated))
                problems.Add($"índice {name}: colunas {string.Join(",", actualColumns)} (catálogo {string.Join(",", expectedColumns)})");
            if (expectedColumns.Count != withoutGenerated.Count && index.Filter is null)
                problems.Add($"índice {name}: coluna gerada sem o filtro equivalente");
        }
        if (table.Indexes.Count() != catalog.GetProperty("indexes").GetArrayLength()) problems.Add("quantidade de índices");

        Assert.True(problems.Count == 0, $"{tableName}: {string.Join("; ", problems)}");
    }

    [Fact]
    public void Defaults_tem_o_nome_DF_tabela_coluna()
    {
        var unnamed = Model.Value.Tables.SelectMany(t => t.Columns)
            .Where(c => c.DefaultValue is not null || c.DefaultValueSql is not null)
            .Where(c => c.PropertyMappings.First().Property.GetDefaultConstraintName() != $"DF_{c.Table.Name}_{c.Name}")
            .Select(c => $"{c.Table.Name}.{c.Name}")
            .ToList();
        Assert.Empty(unnamed);
    }

    /// <summary>Mesmo mapeamento de tipos do generators/mssql.ts do Node.</summary>
    private static string SqlServerType(JsonElement col)
    {
        var type = col.GetProperty("type").GetString();
        var unsigned = col.GetProperty("unsigned").GetBoolean();
        int? length = col.TryGetProperty("length", out var l) ? l.GetInt32() : null;
        int? precision = col.TryGetProperty("precision", out var p) ? p.GetInt32() : null;
        int? scale = col.TryGetProperty("scale", out var s) ? s.GetInt32() : null;
        return type switch
        {
            "boolean" => "bit",
            "tinyint" => unsigned ? "tinyint" : "smallint",
            "smallint" => unsigned ? "int" : "smallint",
            "mediumint" or "integer" => "int",
            "bigint" => "bigint",
            "decimal" => $"decimal({Math.Min(precision ?? 18, 38)},{Math.Min(scale ?? 0, 38)})",
            "float" => "real",
            "double" => "float",
            "char" => (length ?? 1) <= 4000 ? $"nchar({length ?? 1})" : "nvarchar(max)",
            "string" => (length ?? 255) <= 4000 ? $"nvarchar({length ?? 255})" : "nvarchar(max)",
            "uuid" => "uniqueidentifier",
            "enum" => $"nvarchar({Math.Max(1, col.GetProperty("values").EnumerateArray().Max(v => v.GetString()!.Length))})",
            "date" => "date",
            "datetime" or "timestamp" => $"datetime2({precision ?? 0})",
            "time" => $"time({precision ?? 0})",
            "blob" or "mediumblob" or "longblob" => "varbinary(max)",
            _ => "nvarchar(max)",
        };
    }
}
