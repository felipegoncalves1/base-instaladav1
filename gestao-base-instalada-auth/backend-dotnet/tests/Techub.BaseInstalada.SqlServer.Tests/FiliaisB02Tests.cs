using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Filiais;
using Techub.BaseInstalada.Data.Migrations;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Filiais;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Bloco B02 em SQL Server real: a migration <c>B02_Filiais</c> com dados (banco até a B01, filiais gravadas, depois a B02) — conversão das filiais
/// excluídas com o relatório vazio, nada convertido com pendência e a conversão pela Api depois da correção — com a collation <c>_CI_AI</c> (código
/// repetido sem caixa e sem acento, como o índice único), e as consultas novas traduzidas (relatório com o uso por ciclo, ciclos não encerrados da
/// filial, detalhe do ciclo com a filial de entrada).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class FiliaisB02Tests
{
    private const string B01 = "20261130194643_B01_EmpresasAdminGlobal";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<int> FilialAsync(SqlServerTestDatabase db, int bu, string codigo, string nome = "Filial", DateTime? deletedAt = null) =>
        db.WithDbAsync(async c => (await c.SaveAsync(new Filial { BusinessUnitId = bu, Codigo = codigo, Nome = nome, DeletedAt = deletedAt })).Id);

    [Fact]
    public void Chave_da_marca_igual_na_migration_e_na_aplicacao() =>
        Assert.Equal(B02_Filiais.ConversaoConfigKey, FilialConversaoService.MarcaConfigKey);

    [Fact]
    public async Task Migration_converte_as_excluidas_com_o_relatorio_vazio_comparando_sem_caixa_e_sem_acento()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(ComConversao, Ct, targetMigration: B01);
        var bu = await db.BusinessUnitAsync();
        var outraBu = await db.BusinessUnitAsync();
        var ativo = await db.AtivoAsync(outraBu);
        var maio = new DateTime(2026, 5, 1);
        await FilialAsync(db, bu, "SP01");
        var repetida = await FilialAsync(db, bu, "sp01", deletedAt: maio); // sem uso, repete: continua excluída
        await FilialAsync(db, bu, "SAO1");
        var acento = await FilialAsync(db, bu, "SÃO1", deletedAt: maio); // repete sem acento (collation): continua excluída
        var unica = await FilialAsync(db, bu, "RJ01", deletedAt: maio); // vira Inativa
        var usada = await FilialAsync(db, outraBu, "MG01", deletedAt: maio); // usada, sem repetição: vira Inativa
        await CicloAsync(db, outraBu, ativo, CicloSituacao.Encerrado, filialSaida: usada);

        await db.MigrateAsync(cancellationToken: Ct);

        var filiais = await db.WithDbAsync(c => c.Filiais.IgnoreQueryFilters().ToDictionaryAsync(f => f.Id, Ct));
        Assert.NotNull(filiais[repetida].DeletedAt);
        Assert.NotNull(filiais[acento].DeletedAt);
        Assert.All(new[] { unica, usada }, id => Assert.Equal((FilialStatus.Inativo, (DateTime?)null, 1), (filiais[id].Status, filiais[id].DeletedAt, filiais[id].Version)));
        Assert.Equal(2, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'conversao_filial'"));
        var novos = await Scalar<string>(db, $"SELECT [new_values] FROM [dbo].[audit_logs] WHERE [action] = N'conversao_filial' AND [record_id] = {unica}");
        Assert.Equal("""{"status":"INATIVO","deleted_at":null,"justificativa":"Conversão FIL-01: filial excluída logicamente passa a Inativa."}""", novos);
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] = N'FILIAIS_CONVERSAO_FIL01'"));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[permissions] WHERE [module_name] = N'filiais' AND [deleted_at] IS NULL"));

        // O relatório da aplicação no mesmo banco: executada, nada pendente, as duas que continuam excluídas.
        await using var scope = db.Scope();
        var relatorio = await scope.ServiceProvider.GetRequiredService<FilialConversaoService>().RelatorioAsync(Ct);
        Assert.Equal((true, 0, 2), (relatorio.ConversaoExecutada, relatorio.Itens.Count, relatorio.PermanecemExcluidas));
    }

    [Fact]
    public async Task Migration_nao_converte_com_pendencia_e_a_conversao_pela_Api_roda_depois_da_correcao()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(ComConversao, Ct, targetMigration: B01);
        var bu = await db.BusinessUnitAsync();
        var ativo = await db.AtivoAsync(bu);
        var ativa = await FilialAsync(db, bu, "SP01");
        var excluida = await FilialAsync(db, bu, "sp01", deletedAt: new DateTime(2026, 5, 1));
        var cicloId = await CicloAsync(db, bu, ativo, CicloSituacao.Ativo, filialSaida: excluida, filialEntrada: ativa);

        await db.MigrateAsync(cancellationToken: Ct);

        Assert.NotNull(await db.WithDbAsync(c => c.Filiais.IgnoreQueryFilters().Where(f => f.Id == excluida).Select(f => f.DeletedAt).SingleAsync(Ct)));
        Assert.Equal(0, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] = N'FILIAIS_CONVERSAO_FIL01'"));
        Assert.Equal(0, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'conversao_filial'"));

        await using (var scope = db.Scope())
        {
            var relatorio = await scope.ServiceProvider.GetRequiredService<FilialConversaoService>().RelatorioAsync(Ct);
            Assert.Equal([ativa, excluida], relatorio.Itens.Select(i => i.Id));
            Assert.All(relatorio.Itens, i => Assert.Equal([FilialConversaoMotivo.CodigoRepetido], i.Motivos));
        }

        // Consultas novas traduzidas: ciclos não encerrados da filial e o detalhe do ciclo com a filial de entrada.
        await using (var scope = db.Scope(businessUnitId: bu))
        {
            var (total, ciclos) = await scope.ServiceProvider.GetRequiredService<IFilialRepository>().ListCiclosNaoEncerradosAsync(ativa, 50, Ct);
            var uso = Assert.Single(ciclos);
            Assert.Equal((1, cicloId, false, true), (total, uso.CicloId, uso.Saida, uso.Entrada));
            var detalhe = await scope.ServiceProvider.GetRequiredService<ICicloRepository>().GetDetailAsync(cicloId, bu, Ct);
            Assert.Equal(("SP01", "Filial", "ATIVO", (string?)null), (detalhe!.NfDevolucaoFilialEntradaCodigo, detalhe.NfDevolucaoFilialEntradaNome,
                detalhe.NfDevolucaoFilialEntradaStatus, detalhe.FilialSaidaCodigo)); // a de saída excluída não aparece (junção só com não excluídas)
        }

        // Correção (código da Ativa) e a conversão pela Api: a excluída usada vira Inativa sem violar o índice único.
        await db.WithDbAsync(async c =>
        {
            (await c.Filiais.SingleAsync(f => f.Id == ativa, Ct)).Codigo = "SP02";
            return await c.SaveChangesAsync(Ct);
        });
        await using (var scope = db.Scope(userId: null))
        {
            var resultado = await scope.ServiceProvider.GetRequiredService<FilialConversaoService>().ConverterAsync(Ct);
            Assert.True(resultado.IsSuccess);
            Assert.Equal(1, resultado.Value!.FiliaisConvertidas);
        }
        var convertida = await db.WithDbAsync(c => c.Filiais.SingleAsync(f => f.Id == excluida, Ct));
        Assert.Equal((FilialStatus.Inativo, "sp01"), (convertida.Status, convertida.Codigo));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] = N'FILIAIS_CONVERSAO_FIL01'"));
    }

    /// <summary>A conversão pela Api é registrada só na Api (AddApplicationAdministration): aqui, à mão.</summary>
    private static void ComConversao(IServiceCollection services) => services.AddScoped<FilialConversaoService>();

    /// <summary>O ciclo vai por SQL: o banco está na B01 e o modelo do EF já tem as colunas dos blocos seguintes (B11: <c>aditivo_id</c>).</summary>
    private static Task<int> CicloAsync(SqlServerTestDatabase db, int bu, int ativo, string situacao, int? filialSaida = null, int? filialEntrada = null) =>
        Scalar<int>(db, $"""
            INSERT INTO [dbo].[base_instalada_ciclos] ([business_unit_id], [ciclo_codigo], [ativo_id], [status], [situacao], [data_inicio],
                                                       [filial_saida_id], [nf_devolucao_filial_entrada_id])
            OUTPUT INSERTED.[id]
            VALUES ({bu}, N'T-{TestData.Unique()}', {ativo}, N'{(situacao == CicloSituacao.Ativo ? CicloStatus.Ativo : CicloStatus.Encerrado)}', N'{situacao}',
                    '2026-11-30', {Id(filialSaida)}, {Id(filialEntrada)});
            """);

    private static string Id(int? id) => id?.ToString(CultureInfo.InvariantCulture) ?? "NULL";

    private static async Task<T> Scalar<T>(SqlServerTestDatabase db, string sql)
    {
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return (T)Convert.ChangeType((await command.ExecuteScalarAsync())!, typeof(T), CultureInfo.InvariantCulture);
    }
}
