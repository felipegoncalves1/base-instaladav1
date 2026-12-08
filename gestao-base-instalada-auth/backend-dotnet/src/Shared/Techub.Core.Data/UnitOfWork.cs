using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.Core.Data;

/// <summary>
/// Unidade de trabalho sobre o contexto: grava numa transação e traduz os erros do banco — índice único (SQL Server
/// 2601/2627, com o nome do índice) em <see cref="UniqueConstraintViolationException"/> e concorrência em
/// <see cref="ConcurrencyConflictException"/>. Com o provider InMemory (testes), as etapas rodam sem transação.
/// </summary>
public partial class UnitOfWork<TContext>(TContext context) : IUnitOfWork where TContext : DbContext
{
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException(ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 } sql)
        {
            var index = UniqueIndexName().Match(sql.Message);
            throw new UniqueConstraintViolationException(ex, index.Success ? index.Groups[1].Value : null);
        }
    }

    public async Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> work,
        CancellationToken cancellationToken = default) where TResult : Result
    {
        if (!context.Database.IsRelational() || context.Database.CurrentTransaction is not null)
            return await work(cancellationToken); // InMemory (testes) ou transação já aberta pelo chamador

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var result = await work(cancellationToken);
        if (result.IsSuccess) await transaction.CommitAsync(cancellationToken);
        else await transaction.RollbackAsync(cancellationToken);
        return result; // exceção: o dispose da transação desfaz tudo
    }

    /// <summary>"... with unique index 'IX_...'" (2601) ou "... constraint 'UQ_...'" (2627).</summary>
    [GeneratedRegex("(?:unique index|constraint) '([^']+)'")]
    private static partial Regex UniqueIndexName();
}
