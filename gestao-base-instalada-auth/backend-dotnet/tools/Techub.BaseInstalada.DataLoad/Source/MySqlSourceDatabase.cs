using System.Data;
using System.Runtime.CompilerServices;
using MySqlConnector;

namespace Techub.BaseInstalada.DataLoad.Source;

/// <summary>
/// Origem MySQL (MySqlConnector, MIT), só leitura. A connection string vem da variável <c>BI_DATALOAD_MYSQL</c> (nunca registrada) e é completada com:
/// <c>AllowZeroDateTime=true</c>/<c>ConvertZeroDateTime=false</c> (data zero chega como <see cref="MySqlDateTime"/> inválido e é relatada, em vez de
/// derrubar a leitura), <c>TreatTinyAsBoolean=false</c> (o <c>tinyint(1)</c> chega como número: 0/1 viram bit e outro valor é relatado) e
/// <c>GuidFormat=None</c> (texto continua texto). A sessão usa <c>time_zone = '-03:00'</c>, como o pool de conexões do Node fazia: os
/// TIMESTAMP chegam no horário de parede de São Paulo, o mesmo dos DATETIME (migration <c>20260617200000_convert_datetimes_utc_to_sp</c>), que é o que o
/// .NET grava (ADR-004). Todas as leituras acontecem numa transação <c>WITH CONSISTENT SNAPSHOT, READ ONLY</c>: conferência, cópia e validação veem os
/// mesmos dados. As tabelas de controle do Knex (<c>knex_migrations</c>, <c>knex_migrations_lock</c>) aparecem no esquema, mas o
/// <see cref="DataLoadRunner"/> não as copia.
/// </summary>
public sealed class MySqlSourceDatabase : ISourceDatabase
{
    private readonly MySqlConnection _connection;
    private readonly int _commandTimeout;

    private MySqlSourceDatabase(MySqlConnection connection, int commandTimeout)
    {
        _connection = connection;
        _commandTimeout = commandTimeout;
    }

    /// <summary>Tabelas de controle do Knex (não são dados da aplicação).</summary>
    public static bool IsKnexControlTable(string table) => table.StartsWith("knex_migrations", StringComparison.OrdinalIgnoreCase);

    public static MySqlConnectionStringBuilder Prepare(string connectionString) => new(connectionString)
    {
        AllowZeroDateTime = true,
        ConvertZeroDateTime = false,
        TreatTinyAsBoolean = false,
        GuidFormat = MySqlGuidFormat.None,
        ApplicationName = "Techub.BaseInstalada.DataLoad",
    };

    public static async Task<MySqlSourceDatabase> OpenAsync(string connectionString, int commandTimeoutSeconds, CancellationToken cancellationToken)
    {
        var connection = new MySqlConnection(Prepare(connectionString).ConnectionString);
        await connection.OpenAsync(cancellationToken);
        var source = new MySqlSourceDatabase(connection, commandTimeoutSeconds);
        await source.ExecuteAsync("SET time_zone = '-03:00'", cancellationToken);
        await source.ExecuteAsync("SET SESSION TRANSACTION ISOLATION LEVEL REPEATABLE READ", cancellationToken);
        await source.ExecuteAsync("START TRANSACTION WITH CONSISTENT SNAPSHOT, READ ONLY", cancellationToken);
        return source;
    }

    private MySqlCommand Command(string sql) => new(sql, _connection) { CommandTimeout = _commandTimeout };

    private async Task ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        await using var command = Command(sql);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Nome entre crases (escapando a crase).</summary>
    public static string Quote(string name) => "`" + name.Replace("`", "``", StringComparison.Ordinal) + "`";

    public async Task<IReadOnlyList<SourceTable>> ReadSchemaAsync(CancellationToken cancellationToken = default)
    {
        await using var command = Command("""
            SELECT c.TABLE_NAME, c.COLUMN_NAME, c.DATA_TYPE, c.COLUMN_TYPE, c.IS_NULLABLE, c.CHARACTER_MAXIMUM_LENGTH, c.NUMERIC_PRECISION,
                   c.NUMERIC_SCALE, c.EXTRA
            FROM information_schema.COLUMNS c
            JOIN information_schema.TABLES t ON t.TABLE_SCHEMA = c.TABLE_SCHEMA AND t.TABLE_NAME = c.TABLE_NAME
            WHERE c.TABLE_SCHEMA = DATABASE() AND t.TABLE_TYPE = 'BASE TABLE'
            ORDER BY c.TABLE_NAME, c.ORDINAL_POSITION
            """);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var tables = new Dictionary<string, List<SourceColumn>>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(cancellationToken))
        {
            var table = reader.GetString(0);
            if (!tables.TryGetValue(table, out var columns)) tables[table] = columns = [];
            var extra = reader.IsDBNull(8) ? string.Empty : reader.GetString(8);
            columns.Add(new SourceColumn(
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                string.Equals(reader.GetString(4), "YES", StringComparison.OrdinalIgnoreCase),
                reader.IsDBNull(5) ? null : Convert.ToInt64(reader.GetValue(5), System.Globalization.CultureInfo.InvariantCulture),
                reader.IsDBNull(6) ? null : Convert.ToInt32(reader.GetValue(6), System.Globalization.CultureInfo.InvariantCulture),
                reader.IsDBNull(7) ? null : Convert.ToInt32(reader.GetValue(7), System.Globalization.CultureInfo.InvariantCulture),
                extra.Contains("GENERATED", StringComparison.OrdinalIgnoreCase)));
        }
        return tables.Select(t => new SourceTable(t.Key, t.Value)).OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
    }

    public async Task<long> CountAsync(string table, CancellationToken cancellationToken = default)
    {
        await using var command = Command($"SELECT COUNT(*) FROM {Quote(table)}");
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    public async IAsyncEnumerable<object?[]> ReadRowsAsync(string table, IReadOnlyList<string> columns, IReadOnlyList<string> orderBy,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var order = orderBy.Count > 0 ? " ORDER BY " + string.Join(", ", orderBy.Select(Quote)) : string.Empty;
        await using var command = Command($"SELECT {string.Join(", ", columns.Select(Quote))} FROM {Quote(table)}{order}");
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new object?[reader.FieldCount];
            for (var i = 0; i < row.Length; i++)
            {
                var value = reader.GetValue(i);
                row[i] = value is DBNull ? null : value;
            }
            yield return row;
        }
    }

    public async Task<TableAggregates> AggregateAsync(string table, IReadOnlyList<string> keyColumns, CancellationToken cancellationToken = default)
    {
        var sums = string.Concat(keyColumns.Select(c => $", CAST(COALESCE(SUM({Quote(c)}), 0) AS SIGNED)"));
        await using var command = Command($"SELECT COUNT(*){sums} FROM {Quote(table)}");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        var values = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < keyColumns.Count; i++)
            values[keyColumns[i]] = Convert.ToInt64(reader.GetValue(i + 1), System.Globalization.CultureInfo.InvariantCulture);
        return new TableAggregates(Convert.ToInt64(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture), values);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await ExecuteAsync("ROLLBACK", CancellationToken.None); // só leitura: encerra a fotografia
        }
        catch (MySqlException)
        {
            // conexão já caiu: nada a desfazer
        }
        await _connection.DisposeAsync();
    }
}
