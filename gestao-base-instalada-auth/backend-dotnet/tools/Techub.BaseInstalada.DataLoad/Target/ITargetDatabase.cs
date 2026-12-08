using Techub.BaseInstalada.DataLoad.Schema;
using Techub.BaseInstalada.DataLoad.Source;

namespace Techub.BaseInstalada.DataLoad.Target;

/// <summary>
/// Situação do destino antes da carga: migrations aplicadas (<c>__EFMigrationsHistory</c>), SEQUENCE do código do ciclo, tabelas/colunas do modelo que
/// faltam no banco e as linhas que já existem em cada tabela.
/// </summary>
public sealed record TargetState(
    bool MigrationsTableExists,
    IReadOnlyList<string> AppliedMigrations,
    bool SequenceExists,
    IReadOnlyList<string> MissingTables,
    IReadOnlyList<string> MissingColumns,
    IReadOnlyDictionary<string, long> RowCounts);

/// <summary>Valor de uma FK para a própria tabela, gravado depois da carga (UPDATE pela chave primária).</summary>
public sealed record DeferredValue(object?[] KeyValues, string Column, object Value);

/// <summary>
/// Carga de uma tabela: colunas gravadas (sem as computadas nem as ausentes na origem, que recebem o padrão/NULL do destino), chave primária, tamanho do
/// lote e as FKs para a própria tabela (gravadas por <see cref="DeferredValues"/> no fim, na mesma transação).
/// </summary>
public sealed record TableLoadRequest(string Table, IReadOnlyList<string> Columns, IReadOnlyList<string> PrimaryKey, int BatchSize,
    Func<IReadOnlyList<DeferredValue>> DeferredValues);

/// <summary>Resultado do ajuste da SEQUENCE no destino: o número reiniciado e o <c>current_value</c> conferido.</summary>
public sealed record SequenceAdjustment(long Next, long? CurrentValue);

/// <summary>
/// Destino da carga (o SQL Server já migrado). <see cref="SqlServerTargetDatabase"/> em produção (SqlBulkCopy com <c>KeepIdentity</c>, constraints
/// conferidas e uma transação por tabela); dublê em memória nos testes.
/// </summary>
public interface ITargetDatabase : IAsyncDisposable
{
    Task<TargetState> ReadStateAsync(IReadOnlyList<TableSchema> tables, CancellationToken cancellationToken = default);

    /// <summary>Apaga as linhas das tabelas, nesta ordem (a inversa da carga), numa transação (<c>--truncate-target</c>).</summary>
    Task DeleteAllAsync(IReadOnlyList<string> tablesInDeleteOrder, CancellationToken cancellationToken = default);

    /// <summary>Grava as linhas numa transação (todas ou nenhuma) e devolve quantas gravou.</summary>
    Task<long> LoadTableAsync(TableLoadRequest request, IAsyncEnumerable<object?[]> rows, CancellationToken cancellationToken = default);

    /// <summary><c>DBCC CHECKIDENT (..., RESEED)</c>: a identidade continua depois do maior id copiado.</summary>
    Task ReseedIdentityAsync(string table, CancellationToken cancellationToken = default);

    /// <summary>Reinicia a SEQUENCE do código do ciclo no maior sufixo + 1 (<c>docs/carga-ciclo-codigo.sql</c>).</summary>
    Task<SequenceAdjustment> AdjustCicloSequenceAsync(CancellationToken cancellationToken = default);

    Task<TableAggregates> AggregateAsync(string table, IReadOnlyList<string> keyColumns, CancellationToken cancellationToken = default);

    IAsyncEnumerable<object?[]> ReadRowsAsync(string table, IReadOnlyList<string> columns, IReadOnlyList<string> orderBy,
        CancellationToken cancellationToken = default);
}
