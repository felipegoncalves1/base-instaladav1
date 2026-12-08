using System.Data;
using System.Runtime.CompilerServices;
using Microsoft.Data.SqlClient;
using Techub.BaseInstalada.DataLoad.Planning;
using Techub.BaseInstalada.DataLoad.Schema;
using Techub.BaseInstalada.DataLoad.Source;

namespace Techub.BaseInstalada.DataLoad.Target;

/// <summary>
/// Destino SQL Server (Microsoft.Data.SqlClient). Gravação com <see cref="SqlBulkCopy"/>: <c>KeepIdentity</c> (os ids do MySQL), <c>CheckConstraints</c>
/// (FKs e CHECKs conferidos — continuam confiáveis, <c>is_not_trusted = 0</c>), <c>KeepNulls</c> (NULL da origem fica NULL mesmo com padrão) e
/// <c>TableLock</c>; uma transação por tabela, em lotes. Nomes sempre entre colchetes e só os do modelo do EF (nunca texto da origem).
/// A connection string vem da variável de ambiente e não é registrada em lugar nenhum.
/// </summary>
public sealed class SqlServerTargetDatabase : ITargetDatabase
{
    private readonly SqlConnection _connection;
    private readonly int _commandTimeout;

    private SqlServerTargetDatabase(SqlConnection connection, int commandTimeout)
    {
        _connection = connection;
        _commandTimeout = commandTimeout;
    }

    public static async Task<SqlServerTargetDatabase> OpenAsync(string connectionString, int commandTimeoutSeconds, CancellationToken cancellationToken)
    {
        var builder = new SqlConnectionStringBuilder(connectionString) { ApplicationName = "Techub.BaseInstalada.DataLoad" };
        var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return new SqlServerTargetDatabase(connection, commandTimeoutSeconds);
    }

    /// <summary>Nome entre colchetes (escapando "]").</summary>
    public static string Quote(string name) => "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";

    private static string Table(string name) => "[dbo]." + Quote(name);

    private SqlCommand Command(string sql, SqlTransaction? transaction = null) =>
        new(sql, _connection, transaction) { CommandTimeout = _commandTimeout };

    public async Task<TargetState> ReadStateAsync(IReadOnlyList<TableSchema> tables, CancellationToken cancellationToken = default)
    {
        var migrations = new List<string>();
        var migrationsTable = false;
        await using (var exists = Command("SELECT CASE WHEN OBJECT_ID(N'[dbo].[__EFMigrationsHistory]', N'U') IS NULL THEN 0 ELSE 1 END"))
            migrationsTable = (int)(await exists.ExecuteScalarAsync(cancellationToken))! == 1;
        if (migrationsTable)
        {
            await using var command = Command("SELECT [MigrationId] FROM [dbo].[__EFMigrationsHistory] ORDER BY [MigrationId]");
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) migrations.Add(reader.GetString(0));
        }

        bool sequence;
        await using (var command = Command($"SELECT CASE WHEN OBJECT_ID(N'{CicloCodigoSequencePlan.SequenceName}', N'SO') IS NULL THEN 0 ELSE 1 END"))
            sequence = (int)(await command.ExecuteScalarAsync(cancellationToken))! == 1;

        var existing = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        await using (var command = Command("""
            SELECT t.name, c.name FROM sys.tables t JOIN sys.columns c ON c.object_id = t.object_id WHERE t.schema_id = SCHEMA_ID(N'dbo')
            """))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var table = reader.GetString(0);
                if (!existing.TryGetValue(table, out var columns)) existing[table] = columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                columns.Add(reader.GetString(1));
            }
        }

        var missingTables = new List<string>();
        var missingColumns = new List<string>();
        var counts = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in tables)
        {
            if (!existing.TryGetValue(table.Name, out var columns))
            {
                missingTables.Add(table.Name);
                continue;
            }
            missingColumns.AddRange(table.Columns.Where(c => !columns.Contains(c.Name)).Select(c => $"{table.Name}.{c.Name}"));
            await using var count = Command($"SELECT COUNT_BIG(*) FROM {Table(table.Name)}");
            counts[table.Name] = (long)(await count.ExecuteScalarAsync(cancellationToken))!;
        }
        return new TargetState(migrationsTable, migrations, sequence, missingTables, missingColumns, counts);
    }

    public async Task DeleteAllAsync(IReadOnlyList<string> tablesInDeleteOrder, CancellationToken cancellationToken = default)
    {
        await using var transaction = (SqlTransaction)await _connection.BeginTransactionAsync(cancellationToken);
        foreach (var table in tablesInDeleteOrder)
        {
            await using var command = Command($"DELETE FROM {Table(table)}", transaction);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<long> LoadTableAsync(TableLoadRequest request, IAsyncEnumerable<object?[]> rows, CancellationToken cancellationToken = default)
    {
        await using var transaction = (SqlTransaction)await _connection.BeginTransactionAsync(cancellationToken);
        var options = SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.KeepNulls | SqlBulkCopyOptions.TableLock;
        using var bulk = new SqlBulkCopy(_connection, options, transaction)
        {
            DestinationTableName = Table(request.Table),
            BatchSize = request.BatchSize,
            BulkCopyTimeout = _commandTimeout,
            EnableStreaming = true,
        };
        var schema = await ColumnTypesAsync(request.Table, request.Columns, transaction, cancellationToken);
        var batch = NewBatch(request.Columns, schema);
        foreach (var column in request.Columns) bulk.ColumnMappings.Add(column, column);

        long written = 0;
        await foreach (var row in rows.WithCancellation(cancellationToken))
        {
            batch.Rows.Add(row.Select(v => v ?? DBNull.Value).ToArray());
            if (batch.Rows.Count < request.BatchSize) continue;
            await bulk.WriteToServerAsync(batch, cancellationToken);
            written += batch.Rows.Count;
            batch.Clear();
        }
        if (batch.Rows.Count > 0)
        {
            await bulk.WriteToServerAsync(batch, cancellationToken);
            written += batch.Rows.Count;
        }

        // FK para a própria tabela (ex.: ciclo_substituto_id): gravada depois, quando todas as linhas já existem.
        foreach (var deferred in request.DeferredValues())
        {
            var where = string.Join(" AND ", request.PrimaryKey.Select((k, i) => $"{Quote(k)} = @k{i}"));
            await using var update = Command($"UPDATE {Table(request.Table)} SET {Quote(deferred.Column)} = @value WHERE {where}", transaction);
            update.Parameters.AddWithValue("@value", deferred.Value);
            for (var i = 0; i < request.PrimaryKey.Count; i++) update.Parameters.AddWithValue($"@k{i}", deferred.KeyValues[i] ?? DBNull.Value);
            if (await update.ExecuteNonQueryAsync(cancellationToken) != 1)
                throw new InvalidOperationException($"Atualização adiada de {request.Table}.{deferred.Column} não achou a linha.");
        }
        await transaction.CommitAsync(cancellationToken);
        return written;
    }

    /// <summary>Tipos .NET das colunas do destino (a <see cref="DataTable"/> do lote com os tipos certos evita conversões do SqlBulkCopy).</summary>
    private async Task<Dictionary<string, Type>> ColumnTypesAsync(string table, IReadOnlyList<string> columns, SqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = Command($"SELECT TOP (0) {string.Join(", ", columns.Select(Quote))} FROM {Table(table)}", transaction);
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SchemaOnly, cancellationToken);
        var types = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < reader.FieldCount; i++) types[reader.GetName(i)] = reader.GetFieldType(i);
        return types;
    }

    private static DataTable NewBatch(IReadOnlyList<string> columns, IReadOnlyDictionary<string, Type> types)
    {
        var table = new DataTable();
        foreach (var column in columns) table.Columns.Add(column, types.GetValueOrDefault(column, typeof(object)));
        return table;
    }

    public async Task ReseedIdentityAsync(string table, CancellationToken cancellationToken = default)
    {
        var name = Table(table).Replace("'", "''", StringComparison.Ordinal);
        await using var command = Command($"DBCC CHECKIDENT (N'{name}', RESEED) WITH NO_INFOMSGS");
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<SequenceAdjustment> AdjustCicloSequenceAsync(CancellationToken cancellationToken = default)
    {
        await using var command = Command(CicloCodigoSequencePlan.AdjustSql);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("A conferência da SEQUENCE não devolveu linha.");
        return new SequenceAdjustment(reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetInt64(1));
    }

    public async Task<TableAggregates> AggregateAsync(string table, IReadOnlyList<string> keyColumns, CancellationToken cancellationToken = default)
    {
        var sums = string.Concat(keyColumns.Select(c => $", SUM(CAST({Quote(c)} AS bigint))"));
        await using var command = Command($"SELECT COUNT_BIG(*){sums} FROM {Table(table)}");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        var values = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < keyColumns.Count; i++) values[keyColumns[i]] = reader.IsDBNull(i + 1) ? 0 : reader.GetInt64(i + 1);
        return new TableAggregates(reader.GetInt64(0), values);
    }

    public async IAsyncEnumerable<object?[]> ReadRowsAsync(string table, IReadOnlyList<string> columns, IReadOnlyList<string> orderBy,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var order = orderBy.Count > 0 ? " ORDER BY " + string.Join(", ", orderBy.Select(Quote)) : string.Empty;
        await using var command = Command($"SELECT {string.Join(", ", columns.Select(Quote))} FROM {Table(table)}{order}");
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new object?[reader.FieldCount];
            for (var i = 0; i < row.Length; i++) row[i] = await reader.IsDBNullAsync(i, cancellationToken) ? null : reader.GetValue(i);
            yield return row;
        }
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
