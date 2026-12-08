using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Ciclos;

namespace Techub.BaseInstalada.Data;

/// <summary>
/// SEQUENCE do número do código do ciclo (<c>dbo.seq_base_instalada_ciclo_codigo</c>, bigint, começa em 1). Uma regra só para o
/// cadastro manual e a integração, sem travar a tabela (o Node calcula "maior sufixo + 1" com <c>FOR UPDATE</c> na tabela
/// inteira). O índice único <c>base_instalada_ciclos_ciclo_codigo_unique</c> continua garantindo que um código nunca repete.
/// </summary>
public sealed class CicloCodigoSequence(BaseInstaladaDbContext context) : ICicloCodigoGenerator
{
    public const string Schema = "dbo";
    public const string Name = "seq_base_instalada_ciclo_codigo";

    /// <summary>
    /// <c>SELECT NEXT VALUE FOR ...</c> executado como está (sem operador LINQ: o EF embrulharia o SQL numa subconsulta, e o SQL
    /// Server não aceita <c>NEXT VALUE FOR</c> em subconsulta — erro 11719). Participa da transação aberta no contexto.
    /// </summary>
    public async Task<long> NextNumberAsync(CancellationToken cancellationToken = default) =>
        (await context.Database.SqlQuery<long>($"SELECT NEXT VALUE FOR [dbo].[seq_base_instalada_ciclo_codigo] AS [Value]")
            .ToListAsync(cancellationToken)).Single();
}
