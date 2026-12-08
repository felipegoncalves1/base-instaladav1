using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Data.Tests;

/// <summary>
/// SEQUENCE do código do ciclo (ADR-019) no provider SQL Server, sem conexão: está no modelo (bigint, começa em 1) e o
/// <c>NEXT VALUE FOR</c> vai ao banco sem ser embrulhado numa subconsulta (que o SQL Server recusa com o erro 11719).
/// </summary>
public sealed class CicloCodigoSequenceTests
{
    private static BaseInstaladaDbContext SqlServerContext()
    {
        var options = new DbContextOptionsBuilder<BaseInstaladaDbContext>().UseSqlServer("Server=nao-usado;Database=nao-usado").Options;
        var businessUnit = new BusinessUnitContext();
        businessUnit.RunAsSystemProcess();
        return new BaseInstaladaDbContext(options, businessUnit);
    }

    [Fact]
    public void Sequence_esta_no_modelo()
    {
        using var context = SqlServerContext();
        var sequence = context.GetService<IDesignTimeModel>().Model.FindSequence(CicloCodigoSequence.Name, CicloCodigoSequence.Schema);

        Assert.NotNull(sequence);
        Assert.Equal((typeof(long), 1L, 1, false), (sequence.Type, sequence.StartValue, sequence.IncrementBy, sequence.IsCyclic));
    }

    [Fact]
    public void Next_value_for_vai_sem_subconsulta()
    {
        using var context = SqlServerContext();
        var sql = context.Database.SqlQuery<long>($"SELECT NEXT VALUE FOR [dbo].[seq_base_instalada_ciclo_codigo] AS [Value]").ToQueryString();

        Assert.Equal("SELECT NEXT VALUE FOR [dbo].[seq_base_instalada_ciclo_codigo] AS [Value]", sql.Trim());
    }

    [Fact]
    public void Migration_inicializa_a_sequence_pelo_maior_sufixo()
    {
        var sql = Migrations.AddCicloCodigoSequence.RestartFromExistingCodesSql;
        Assert.Contains("LIKE N'BI-%-%'", sql);
        Assert.Contains("TRY_CAST(", sql);
        Assert.Contains("ALTER SEQUENCE [dbo].[seq_base_instalada_ciclo_codigo] RESTART WITH", sql);
    }
}
