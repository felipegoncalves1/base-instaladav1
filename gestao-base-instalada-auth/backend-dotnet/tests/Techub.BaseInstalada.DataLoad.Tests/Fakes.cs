using System.Globalization;
using System.Runtime.CompilerServices;
using Techub.BaseInstalada.DataLoad.Planning;
using Techub.BaseInstalada.DataLoad.Schema;
using Techub.BaseInstalada.DataLoad.Source;
using Techub.BaseInstalada.DataLoad.Target;

namespace Techub.BaseInstalada.DataLoad.Tests;

/// <summary>Origem em memória: cada tabela com o esquema (colunas do MySQL) e as linhas (valores na ordem das colunas, nos tipos do MySqlConnector).</summary>
internal sealed class MemorySource : ISourceDatabase
{
    public Dictionary<string, (SourceTable Schema, List<object?[]> Rows)> Tables { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int Reads { get; private set; }

    public MemorySource Add(string table, SourceColumn[] columns, params object?[][] rows)
    {
        Tables[table] = (new SourceTable(table, columns), rows.ToList());
        return this;
    }

    public Task<IReadOnlyList<SourceTable>> ReadSchemaAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<SourceTable>>(Tables.Values.Select(t => t.Schema).ToList());

    public Task<long> CountAsync(string table, CancellationToken cancellationToken = default) => Task.FromResult((long)Tables[table].Rows.Count);

    public async IAsyncEnumerable<object?[]> ReadRowsAsync(string table, IReadOnlyList<string> columns, IReadOnlyList<string> orderBy,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Reads++;
        var (schema, rows) = Tables[table];
        var positions = columns.Select(c => schema.Columns.ToList().FindIndex(s => s.Name.Equals(c, StringComparison.OrdinalIgnoreCase))).ToArray();
        var order = orderBy.Count > 0 ? schema.Columns.ToList().FindIndex(s => s.Name.Equals(orderBy[0], StringComparison.OrdinalIgnoreCase)) : -1;
        IEnumerable<object?[]> ordered = order >= 0 ? rows.OrderBy(r => Convert.ToInt64(r[order], CultureInfo.InvariantCulture)) : rows;
        foreach (var row in ordered)
        {
            await Task.Yield();
            yield return positions.Select(p => row[p]).ToArray();
        }
    }

    public Task<TableAggregates> AggregateAsync(string table, IReadOnlyList<string> keyColumns, CancellationToken cancellationToken = default)
    {
        var (schema, rows) = Tables[table];
        var sums = keyColumns.ToDictionary(k => k, k =>
        {
            var p = schema.Columns.ToList().FindIndex(s => s.Name.Equals(k, StringComparison.OrdinalIgnoreCase));
            return rows.Where(r => r[p] is not null).Sum(r => Convert.ToInt64(r[p], CultureInfo.InvariantCulture));
        });
        return Task.FromResult(new TableAggregates(rows.Count, sums));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>
/// Destino em memória: guarda as linhas gravadas por tabela (dicionário coluna → valor), aplica as atualizações adiadas pela chave, registra as chamadas
/// (ordem da exclusão, carga, reseed, SEQUENCE) e calcula a SEQUENCE com a mesma regra do script.
/// </summary>
internal sealed class MemoryTarget(IReadOnlyList<TableSchema> schema) : ITargetDatabase
{
    public Dictionary<string, List<Dictionary<string, object?>>> Rows { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Calls { get; } = [];
    public List<string> AppliedMigrations { get; } = ["20261126182703_InitialCreate", "20261129195149_AddCicloCodigoSequence"];
    public bool MigrationsTable { get; set; } = true;
    public bool Sequence { get; set; } = true;
    public List<string> MissingTables { get; } = [];

    /// <summary>Altera um valor ao ler de volta (simula um conteúdo que não chegou igual).</summary>
    public Func<string, string, object?, object?>? Corrupt { get; set; }

    /// <summary>Falha na carga desta tabela.</summary>
    public string? FailOn { get; set; }

    /// <summary>Confere as FKs do esquema ao gravar cada tabela (como o SqlBulkCopy com <c>CheckConstraints</c>): valor sem a linha do pai = exceção.</summary>
    public bool EnforceForeignKeys { get; set; }

    public MemoryTarget Seed(string table, params Dictionary<string, object?>[] rows)
    {
        Rows[table] = rows.ToList();
        return this;
    }

    public Task<TargetState> ReadStateAsync(IReadOnlyList<TableSchema> tables, CancellationToken cancellationToken = default)
    {
        Calls.Add("state");
        var counts = tables.Where(t => !MissingTables.Contains(t.Name))
            .ToDictionary(t => t.Name, t => (long)(Rows.TryGetValue(t.Name, out var rows) ? rows.Count : 0), StringComparer.OrdinalIgnoreCase);
        return Task.FromResult(new TargetState(MigrationsTable, MigrationsTable ? AppliedMigrations : [], Sequence, MissingTables, [], counts));
    }

    public Task DeleteAllAsync(IReadOnlyList<string> tablesInDeleteOrder, CancellationToken cancellationToken = default)
    {
        Calls.Add("delete:" + string.Join(",", tablesInDeleteOrder));
        foreach (var table in tablesInDeleteOrder) Rows.Remove(table);
        return Task.CompletedTask;
    }

    public async Task<long> LoadTableAsync(TableLoadRequest request, IAsyncEnumerable<object?[]> rows, CancellationToken cancellationToken = default)
    {
        Calls.Add("load:" + request.Table);
        if (FailOn == request.Table) throw new InvalidOperationException("The INSERT statement conflicted with the FOREIGN KEY constraint");
        var stored = new List<Dictionary<string, object?>>();
        await foreach (var row in rows.WithCancellation(cancellationToken))
            stored.Add(request.Columns.Select((c, i) => (c, row[i])).ToDictionary(x => x.c, x => x.Item2, StringComparer.OrdinalIgnoreCase));
        foreach (var deferred in request.DeferredValues())
        {
            var target = stored.Single(r => request.PrimaryKey.Select((k, i) => Equals(r[k], deferred.KeyValues[i])).All(x => x));
            target[deferred.Column] = deferred.Value;
        }
        if (EnforceForeignKeys) CheckForeignKeys(request.Table, stored);
        Rows[request.Table] = stored;
        return stored.Count;
    }

    private void CheckForeignKeys(string table, List<Dictionary<string, object?>> stored)
    {
        static long Id(object? value) => Convert.ToInt64(value, CultureInfo.InvariantCulture);
        foreach (var fk in schema.Single(t => t.Name.Equals(table, StringComparison.OrdinalIgnoreCase)).ForeignKeys)
        {
            var parents = fk.IsSelfReference ? stored : Rows.GetValueOrDefault(fk.PrincipalTable) ?? [];
            foreach (var row in stored)
            {
                var values = fk.Columns.Select(c => row.GetValueOrDefault(c)).ToArray();
                if (values.Any(v => v is null)) continue;
                if (!parents.Any(p => fk.PrincipalColumns.Select((c, i) => Id(p.GetValueOrDefault(c)) == Id(values[i])).All(x => x)))
                    throw new InvalidOperationException($"The INSERT statement conflicted with the FOREIGN KEY constraint \"{fk.Name}\".");
            }
        }
    }

    public Task ReseedIdentityAsync(string table, CancellationToken cancellationToken = default)
    {
        Calls.Add("reseed:" + table);
        return Task.CompletedTask;
    }

    public Task<SequenceAdjustment> AdjustCicloSequenceAsync(CancellationToken cancellationToken = default)
    {
        Calls.Add("sequence");
        var codes = Rows.TryGetValue(CicloCodigoSequencePlan.CicloTable, out var rows)
            ? rows.Select(r => r.GetValueOrDefault(CicloCodigoSequencePlan.CodigoColumn) as string)
            : [];
        var next = CicloCodigoSequencePlan.NextValue(codes);
        return Task.FromResult(new SequenceAdjustment(next, next));
    }

    public Task<TableAggregates> AggregateAsync(string table, IReadOnlyList<string> keyColumns, CancellationToken cancellationToken = default)
    {
        var rows = Rows.GetValueOrDefault(table) ?? [];
        var sums = keyColumns.ToDictionary(k => k,
            k => rows.Where(r => r.GetValueOrDefault(k) is not null).Sum(r => Convert.ToInt64(r[k], CultureInfo.InvariantCulture)));
        return Task.FromResult(new TableAggregates(rows.Count, sums));
    }

    public async IAsyncEnumerable<object?[]> ReadRowsAsync(string table, IReadOnlyList<string> columns, IReadOnlyList<string> orderBy,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var row in (Rows.GetValueOrDefault(table) ?? []).AsEnumerable().Reverse()) // outra ordem: o hash não depende dela
        {
            await Task.Yield();
            yield return columns.Select(c => Corrupt is { } corrupt ? corrupt(table, c, row.GetValueOrDefault(c)) : row.GetValueOrDefault(c)).ToArray();
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public IReadOnlyList<TableSchema> Schema => schema;
}

/// <summary>Esquema pequeno, com os casos que importam: identidade, FK, FK para a própria tabela, computada, CHECK IN/ISJSON, índice único filtrado.</summary>
internal static class SampleSchema
{
    public static readonly string[] Migrations = ["20261126182703_InitialCreate", "20261129195149_AddCicloCodigoSequence"];

    public static IReadOnlyList<TableSchema> Tables() =>
    [
        new TableSchema("base_instalada_ciclos",
        [
            new ColumnSchema("id", "int", false, IsIdentity: true),
            new ColumnSchema("business_unit_id", "int", false),
            new ColumnSchema("ciclo_codigo", "nvarchar(50)", false),
            new ColumnSchema("ciclo_substituto_id", "int", true),
            new ColumnSchema("situacao", "nvarchar(20)", false, HasDefault: true),
            new ColumnSchema("monitoramento", "bit", false, HasDefault: true),
            new ColumnSchema("valor_amortizacao", "decimal(14,2)", true),
            new ColumnSchema("data_inicio", "date", false),
            new ColumnSchema("metadata_json", "nvarchar(max)", true),
            new ColumnSchema("created_at", "datetime2(0)", true, HasDefault: true),
            new ColumnSchema("deleted_at", "datetime2(0)", true),
            new ColumnSchema("single_active_cycle_key", "smallint", true, IsComputed: true),
        ], ["id"],
        [
            new ForeignKeySchema("fk_ciclos_bu", ["business_unit_id"], "business_units", ["id"], false),
            new ForeignKeySchema("fk_ciclos_substituto", ["ciclo_substituto_id"], "base_instalada_ciclos", ["id"], true),
        ],
        [
            new UniqueIndexSchema("base_instalada_ciclos_ciclo_codigo_unique", ["ciclo_codigo"], null),
            new UniqueIndexSchema("ux_single_active", ["business_unit_id", "ciclo_codigo"], "[deleted_at] IS NULL AND [situacao] = N'ATIVO'"),
        ],
        [
            new CheckSchema("CK_situacao", "[situacao] IN (N'ATIVO', N'ENCERRADO')"),
            new CheckSchema("CK_metadata_json", "ISJSON([metadata_json]) = 1"),
        ]),
        new TableSchema("business_units",
        [
            new ColumnSchema("id", "int", false, IsIdentity: true),
            new ColumnSchema("code", "nvarchar(10)", false),
            new ColumnSchema("name", "nvarchar(100)", false),
        ], ["id"], [], [new UniqueIndexSchema("business_units_code_unique", ["code"], null)], []),
        new TableSchema("user_preferences",
        [
            new ColumnSchema("user_id", "int", false),
            new ColumnSchema("theme", "nvarchar(20)", false, HasDefault: true),
        ], ["user_id"], [], [], [new CheckSchema("CK_theme", "[theme] IN (N'light', N'dark', N'system')")]),
    ];

    private static SourceColumn Int(string name, bool nullable = false) => new(name, "int", "int unsigned", nullable);

    /// <summary>A origem MySQL equivalente (com a tabela de controle do Knex e a coluna gerada).</summary>
    public static MemorySource Source(params object?[][] ciclos) => new MemorySource()
        .Add("business_units", [Int("id"), new SourceColumn("code", "varchar", "varchar(10)", false, 10), new SourceColumn("name", "varchar", "varchar(100)", false, 100)],
            [1u, "BU1", "Unidade Alfa"], [2u, "BU2", "Unidade Beta"])
        .Add("base_instalada_ciclos",
        [
            Int("id"), Int("business_unit_id"), new SourceColumn("ciclo_codigo", "varchar", "varchar(50)", false, 50), Int("ciclo_substituto_id", true),
            new SourceColumn("situacao", "enum", "enum('ATIVO','ENCERRADO')", false, 9), new SourceColumn("monitoramento", "tinyint", "tinyint(1)", false),
            new SourceColumn("valor_amortizacao", "decimal", "decimal(14,2)", true, null, 14, 2), new SourceColumn("data_inicio", "date", "date", false),
            new SourceColumn("metadata_json", "json", "json", true), new SourceColumn("created_at", "timestamp", "timestamp", true),
            new SourceColumn("deleted_at", "timestamp", "timestamp", true), new SourceColumn("single_active_cycle_key", "tinyint", "tinyint", true, IsGenerated: true),
        ], ciclos)
        .Add("user_preferences", [Int("user_id"), new SourceColumn("theme", "enum", "enum('light','dark','system')", false, 6)], [5u, "dark"])
        .Add("knex_migrations", [Int("id"), new SourceColumn("name", "varchar", "varchar(255)", true, 255)], [1u, "20260525123900_create_initial_schema.ts"]);

    /// <summary>Ciclo da origem nos tipos do MySqlConnector (id, bu, código, substituto, situação, monitoramento, valor, início, json, criado, excluído, gerada).</summary>
    public static object?[] Ciclo(uint id, string codigo, uint? substituto = null, sbyte monitoramento = 0, decimal? valor = 1500.00m, string situacao = "ATIVO",
        object? json = null, object? createdAt = null, object? deletedAt = null) =>
        [id, 1u, codigo, substituto, situacao, monitoramento, valor, new MySqlConnector.MySqlDateTime(2026, 11, 30, 0, 0, 0, 0), json,
            createdAt ?? new MySqlConnector.MySqlDateTime(2026, 11, 30, 22, 30, 0, 0), deletedAt, (sbyte)1];
}
