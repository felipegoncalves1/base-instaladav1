namespace Techub.BaseInstalada.DataLoad.Source;

/// <summary>
/// Coluna da origem (MySQL, <c>information_schema.COLUMNS</c>): <see cref="DataType"/> (ex.: <c>int</c>), <see cref="ColumnType"/> (ex.:
/// <c>int unsigned</c>, <c>tinyint(1)</c>, <c>enum('A','B')</c>), nulo, tamanho em caracteres, precisão/escala e se é gerada.
/// </summary>
public sealed record SourceColumn(string Name, string DataType, string ColumnType, bool IsNullable, long? MaxLength = null, int? Precision = null,
    int? Scale = null, bool IsGenerated = false)
{
    public bool IsUnsigned => ColumnType.Contains("unsigned", StringComparison.OrdinalIgnoreCase);

    /// <summary><c>tinyint(1)</c>: o booleano do Knex (vira <c>bit</c>).</summary>
    public bool IsBooleanTinyInt => ColumnType.StartsWith("tinyint(1)", StringComparison.OrdinalIgnoreCase);

    /// <summary>Valores do <c>enum('A','B')</c> (vazio se não for enum).</summary>
    public IReadOnlyList<string> EnumValues
    {
        get
        {
            if (!DataType.Equals("enum", StringComparison.OrdinalIgnoreCase)) return [];
            var start = ColumnType.IndexOf('(');
            var end = ColumnType.LastIndexOf(')');
            if (start < 0 || end <= start) return [];
            var values = new List<string>();
            var inner = ColumnType[(start + 1)..end];
            var i = 0;
            while (i < inner.Length)
            {
                if (inner[i] != '\'') { i++; continue; }
                var sb = new System.Text.StringBuilder();
                i++;
                while (i < inner.Length)
                {
                    if (inner[i] == '\'' && i + 1 < inner.Length && inner[i + 1] == '\'') { sb.Append('\''); i += 2; continue; }
                    if (inner[i] == '\'') { i++; break; }
                    sb.Append(inner[i++]);
                }
                values.Add(sb.ToString());
            }
            return values;
        }
    }
}

/// <summary>Tabela da origem com as colunas (na ordem do banco).</summary>
public sealed record SourceTable(string Name, IReadOnlyList<SourceColumn> Columns)
{
    public SourceColumn? Column(string name) => Columns.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Contagem e somas das colunas-chave de uma tabela (validação origem × destino).</summary>
public sealed record TableAggregates(long Count, IReadOnlyDictionary<string, long> Sums);

/// <summary>
/// Origem da carga (o MySQL atual, só leitura). <see cref="MySqlSourceDatabase"/> em produção; dublês em memória nos testes. As leituras acontecem numa
/// fotografia consistente (transação só de leitura), para a conferência, a cópia e a validação verem os mesmos dados.
/// </summary>
public interface ISourceDatabase : IAsyncDisposable
{
    /// <summary>Tabelas da base (inclusive as de controle do Knex, que o runner não copia) com as colunas.</summary>
    Task<IReadOnlyList<SourceTable>> ReadSchemaAsync(CancellationToken cancellationToken = default);

    Task<long> CountAsync(string table, CancellationToken cancellationToken = default);

    /// <summary>Linhas com as colunas pedidas, na ordem de <paramref name="orderBy"/> (a chave primária).</summary>
    IAsyncEnumerable<object?[]> ReadRowsAsync(string table, IReadOnlyList<string> columns, IReadOnlyList<string> orderBy,
        CancellationToken cancellationToken = default);

    Task<TableAggregates> AggregateAsync(string table, IReadOnlyList<string> keyColumns, CancellationToken cancellationToken = default);
}
