using Techub.Core.Application.Results;

namespace Techub.Core.Application.Abstractions;

/// <summary>
/// Unidade de trabalho: confirma as alterações rastreadas numa transação. Erros de unicidade e de concorrência do banco
/// chegam traduzidos (<see cref="UniqueConstraintViolationException"/>, <see cref="ConcurrencyConflictException"/>).
/// </summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Executa <paramref name="work"/> numa transação: confirma se o resultado for sucesso; desfaz se for falha ou se houver
    /// exceção. Use quando o caso de uso grava em etapas (cada etapa pode chamar <see cref="SaveChangesAsync"/>).
    /// </summary>
    Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> work,
        CancellationToken cancellationToken = default) where TResult : Result;
}

/// <summary>Repositório genérico mínimo; consultas específicas ficam nos repositórios de cada módulo.</summary>
public interface IRepository<TEntity> where TEntity : class
{
    /// <summary>Busca pela chave (respeita os filtros globais de BU e de exclusão lógica).</summary>
    Task<TEntity?> FindAsync(object id, CancellationToken cancellationToken = default);

    void Add(TEntity entity);

    void Remove(TEntity entity);
}

/// <summary>Gravação simultânea da mesma chave única (SQL Server 2601/2627).</summary>
public sealed class UniqueConstraintViolationException(Exception innerException, string? indexName)
    : Exception($"Registro duplicado{(indexName is null ? "" : $" ({indexName})")}.", innerException)
{
    public string? IndexName { get; } = indexName;
}

/// <summary>Outro usuário alterou ou excluiu o registro entre a leitura e a gravação (409 CONCURRENCY_CONFLICT).</summary>
public sealed class ConcurrencyConflictException(Exception? innerException = null)
    : Exception(DefaultMessage, innerException)
{
    public const string Code = "CONCURRENCY_CONFLICT";

    public const string DefaultMessage =
        "Outra pessoa alterou este registro enquanto você editava. Recarregue para ver a versão atual e refaça suas alterações.";

    /// <summary>Erro do contrato para o conflito de edição (o mesmo do <c>utils/concurrency.ts</c> do Node).</summary>
    public static Results.Error ToError() => new(Results.ErrorType.Conflict, DefaultMessage, Code);

    /// <summary>
    /// Versão enviada pela tela (<c>parseExpected</c> do Node): ausente, vazia ou que não seja inteiro ≥ 0 = sem conferência.
    /// </summary>
    public static int? ParseExpectedVersion(System.Text.Json.JsonElement? value) => value switch
    {
        { ValueKind: System.Text.Json.JsonValueKind.Number } n when n.TryGetDecimal(out var d) && d >= 0 && d == decimal.Truncate(d) && d <= int.MaxValue => (int)d,
        { ValueKind: System.Text.Json.JsonValueKind.String } s when Json.NodeCompat.ToNumber(s.GetString()) is >= 0 and var parsed => parsed,
        _ => null,
    };
}

/// <summary>
/// A operação não pôde ser registrada por inteiro (bloco B10, ABI-14): o evento de domínio que ela gera não foi montado ou gravado na mesma
/// transação. A transação é desfeita (nada da operação fica) e a requisição responde 503 <see cref="Code"/> com a mensagem — nenhum erro de
/// gravação do evento é ignorado.
/// </summary>
public sealed class OperationNotRecordedException(string message, Exception? innerException = null) : Exception(message, innerException)
{
    public const string Code = "OPERACAO_NAO_REGISTRADA";
}
