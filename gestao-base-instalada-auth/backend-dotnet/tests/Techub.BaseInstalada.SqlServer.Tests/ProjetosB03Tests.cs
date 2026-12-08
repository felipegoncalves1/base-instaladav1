using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Projetos;
using Techub.BaseInstalada.Data.Migrations;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Bloco B03 em SQL Server real: a migration <c>B03_Projetos</c> com dados (banco até a B02, projetos gravados por SQL — o esquema ainda não tem
/// <c>origem</c> —, depois a B03): as duas conversões com os relatórios vazios e as regras da PRJ-01 aplicadas no banco (CHECKs e índice único do
/// nome), nada convertido com pendência e as conversões pela Api depois da correção (o DDL pela mesma transação), com a collation <c>_CI_AI</c>; e as
/// consultas novas traduzidas (busca sem acento, relacionamentos, ciclos não encerrados com o ativo, abrangência).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ProjetosB03Tests
{
    private const string B02 = "20261130205812_B02_Filiais";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Chaves_das_marcas_iguais_na_migration_e_na_aplicacao()
    {
        Assert.Equal(B03_Projetos.SegmentoConfigKey, ProjetoConversaoService.SegmentoMarca);
        Assert.Equal(B03_Projetos.SituacoesConfigKey, ProjetoConversaoService.SituacoesMarca);
    }

    /// <summary>Projeto gravado por SQL (o esquema da B02, sem a coluna <c>origem</c>).</summary>
    private static async Task<int> ProjetoAsync(SqlServerTestDatabase db, int bu, string codigo, string nome, string status = "ATIVO", string? segmento = null,
        bool comInicio = true, bool excluido = false)
    {
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new SqlCommand("""
            INSERT INTO [dbo].[projetos] ([business_unit_id], [codigo_projeto], [nome_projeto], [segmento], [data_inicio], [status], [deleted_at])
            OUTPUT INSERTED.[id] VALUES (@bu, @codigo, @nome, @segmento, @inicio, @status, @excluido)
            """, connection);
        command.Parameters.AddWithValue("@bu", bu);
        command.Parameters.AddWithValue("@codigo", codigo);
        command.Parameters.AddWithValue("@nome", nome);
        command.Parameters.AddWithValue("@segmento", (object?)segmento ?? DBNull.Value);
        command.Parameters.AddWithValue("@inicio", comInicio ? new DateTime(2026, 1, 1) : DBNull.Value);
        command.Parameters.AddWithValue("@status", status);
        command.Parameters.AddWithValue("@excluido", excluido ? new DateTime(2026, 5, 1) : DBNull.Value);
        return (int)(await command.ExecuteScalarAsync(Ct))!;
    }

    [Fact]
    public async Task Migration_converte_com_os_relatorios_vazios_e_aplica_as_regras_no_banco()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(ComConversao, Ct, targetMigration: B02);
        var bu = await db.BusinessUnitAsync();
        var concluido = await ProjetoAsync(db, bu, "CON1", "Concluído", "CONCLUIDO", segmento: "corporativo");
        var inativado = await ProjetoAsync(db, bu, "CAN1", "Inativado antigo", "CANCELADO", segmento: "GOVERNO", excluido: true);
        var sao = await ProjetoAsync(db, bu, "SAO1", "São Paulo");
        var repeteSemAcento = await ProjetoAsync(db, bu, "SÃO1", "Outro nome", "CANCELADO", excluido: true); // repete o código pela collation
        var minusculo = await ProjetoAsync(db, bu, "prj02", "Código minúsculo");
        // PAUSADO (só o ENUM do MySQL tinha): gravado com o CHECK desligado, como chegaria de uma carga antiga.
        await Exec(db, "ALTER TABLE [dbo].[projetos] NOCHECK CONSTRAINT [CK_projetos_status]");
        var pausado = await ProjetoAsync(db, bu, "PAU1", "Pausado", "PAUSADO");
        await Exec(db, "ALTER TABLE [dbo].[projetos] CHECK CONSTRAINT [CK_projetos_status]");

        await db.MigrateAsync(cancellationToken: Ct);

        var projetos = await db.WithDbAsync(c => c.Projetos.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(p => p.Id, Ct));
        Assert.Equal((ProjetoStatus.Encerrado, "Corporativo", ProjetoOrigem.Interno), (projetos[concluido].Status, projetos[concluido].Segmento, projetos[concluido].Origem));
        Assert.Equal((ProjetoStatus.Inativo, (DateTime?)null, "Governo"), (projetos[inativado].Status, projetos[inativado].DeletedAt, projetos[inativado].Segmento));
        Assert.NotNull(projetos[repeteSemAcento].DeletedAt);
        Assert.Equal(ProjetoStatus.Cancelado, projetos[repeteSemAcento].Status);
        Assert.Equal(("SAO1", "PRJ02"), (projetos[sao].CodigoProjeto, projetos[minusculo].CodigoProjeto));
        Assert.Equal(ProjetoStatus.Bloqueado, projetos[pausado].Status);
        Assert.Equal(4, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'conversao_projeto'"));
        Assert.Equal(2, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'conversao_segmento_projeto'"));
        var novos = await Scalar<string>(db, $"SELECT [new_values] FROM [dbo].[audit_logs] WHERE [action] = N'conversao_projeto' AND [record_id] = {inativado}");
        Assert.Equal("""{"status":"INATIVO","codigo_projeto":"CAN1","deleted_at":null,"justificativa":"Conversão PRJ-03: situações do Novo OE."}""", novos);
        Assert.Equal(2, await Scalar<int>(db,
            "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] IN (N'PROJETOS_SEGMENTO_PRJ01', N'PROJETOS_CONVERSAO_PRJ03')"));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[permissions] WHERE [module_name] = N'projetos' AND [deleted_at] IS NULL"));
        await AssertRegrasNoBancoAsync(db, bu);

        // O relatório da aplicação no mesmo banco: executada, nada pendente, o que continua excluído.
        await using var scope = db.Scope();
        var relatorio = await scope.ServiceProvider.GetRequiredService<ProjetoConversaoService>().RelatorioSituacoesAsync(Ct);
        Assert.True(relatorio.ConversaoExecutada);
        Assert.Empty(relatorio.Pendencias);
        Assert.Contains(relatorio.Casos, c => c.Id == repeteSemAcento && c.Motivos.Contains(ProjetoConversaoMotivo.PermaneceExcluido));
    }

    [Fact]
    public async Task Migration_nao_converte_com_pendencia_e_as_conversoes_pela_Api_rodam_depois_da_correcao()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(ComConversao, Ct, targetMigration: B02);
        var bu = await db.BusinessUnitAsync();
        var norte = await ProjetoAsync(db, bu, "N1", "Projeto Norte");
        var norte2 = await ProjetoAsync(db, bu, "N2", "PROJETO NORTE");
        var longo = await ProjetoAsync(db, bu, "PRJ-LONGO-12", "Código longo");
        var semInicio = await ProjetoAsync(db, bu, "SI1", "Sem início", comInicio: false);
        var varejo = await ProjetoAsync(db, bu, "V1", "Varejo", segmento: "Varejo");
        var concluido = await ProjetoAsync(db, bu, "CON1", "Concluído", "CONCLUIDO", segmento: "governo");

        await db.MigrateAsync(cancellationToken: Ct);

        Assert.Equal(0, await Scalar<int>(db,
            "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] IN (N'PROJETOS_SEGMENTO_PRJ01', N'PROJETOS_CONVERSAO_PRJ03')"));
        Assert.Equal(0, await Scalar<int>(db, "SELECT COUNT(*) FROM sys.indexes WHERE [name] = N'ux_projetos_bu_nome_active'"));
        Assert.Equal("CONCLUIDO", await Scalar<string>(db, $"SELECT [status] FROM [dbo].[projetos] WHERE [id] = {concluido}"));

        // Entre a migration e a conversão a aplicação já grava as situações novas (o CHECK de transição as aceita).
        await db.WithDbAsync(async c =>
        {
            (await c.Projetos.SingleAsync(p => p.Id == varejo, Ct)).Status = ProjetoStatus.Bloqueado;
            return await c.SaveChangesAsync(Ct);
        });

        await using (var scope = db.Scope(userId: null))
        {
            var conversao = scope.ServiceProvider.GetRequiredService<ProjetoConversaoService>();
            var segmento = await conversao.RelatorioSegmentoAsync(Ct);
            Assert.Equal([varejo], segmento.Pendencias.Select(p => p.Id));
            var situacoes = await conversao.RelatorioSituacoesAsync(Ct);
            Assert.Equal([norte, norte2, longo, semInicio], situacoes.Pendencias.Select(p => p.Id));
            Assert.True((await conversao.ConverterSituacoesAsync(Ct)).IsFailure);
        }

        // Correção na tela (aqui direto) e as conversões pela Api.
        await db.WithDbAsync(async c =>
        {
            var lista = await c.Projetos.Where(p => new[] { norte2, longo, semInicio, varejo }.Contains(p.Id)).ToListAsync(Ct);
            lista.Single(p => p.Id == norte2).NomeProjeto = "Projeto Norte II";
            lista.Single(p => p.Id == longo).CodigoProjeto = "PRJ-12";
            lista.Single(p => p.Id == semInicio).DataInicio = new DateTime(2026, 2, 1);
            lista.Single(p => p.Id == varejo).Segmento = null;
            return await c.SaveChangesAsync(Ct);
        });
        await using (var scope = db.Scope(userId: null))
        {
            var conversao = scope.ServiceProvider.GetRequiredService<ProjetoConversaoService>();
            var segmento = await conversao.ConverterSegmentoAsync(Ct);
            Assert.True(segmento.IsSuccess);
            var situacoes = await conversao.ConverterSituacoesAsync(Ct);
            Assert.True(situacoes.IsSuccess, situacoes.IsFailure ? situacoes.Error.Message : null);
        }
        var depois = await db.WithDbAsync(c => c.Projetos.AsNoTracking().SingleAsync(p => p.Id == concluido, Ct));
        Assert.Equal((ProjetoStatus.Encerrado, "Governo"), (depois.Status, depois.Segmento));
        await AssertRegrasNoBancoAsync(db, bu);
    }

    [Fact]
    public async Task Consultas_novas_traduzidas_busca_sem_acento_relacionamentos_ciclos_e_abrangencia()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct);
        var bu = await db.BusinessUnitAsync();
        var user = await db.UserAsync();
        var ativo = await db.AtivoAsync(bu, numeroSerie: $"SN-{TestData.Unique()}");
        var (expansao, outro) = await db.WithDbAsync(async c =>
        {
            var a = await c.SaveAsync(new Projeto { BusinessUnitId = bu, CodigoProjeto = "EXP-S", NomeProjeto = "Expansão Sul", DataInicio = new DateTime(2026, 12, 15),
                DataFim = new DateTime(2027, 1, 15) });
            var b = await c.SaveAsync(new Projeto { BusinessUnitId = bu, CodigoProjeto = "OUT", NomeProjeto = "Outro", DataInicio = new DateTime(2027, 3, 1),
                Status = ProjetoStatus.Bloqueado, Descricao = "Ampliação da rede" });
            await c.SaveAsync(new Domain.Contratos.Contrato { BusinessUnitId = bu, ProjetoId = a.Id, NumeroContrato = "CT-1", Status = "CANCELADO",
                DeletedAt = new DateTime(2026, 5, 1) });
            var ciclo = TestData.Ciclo(bu, ativo);
            ciclo.ProjetoId = a.Id;
            ciclo.Status = CicloStatus.Pendente;
            await c.SaveAsync(ciclo);
            await c.SaveAsync(new Domain.Acesso.UserProjectAccess { UserId = user, BusinessUnitId = bu, ProjetoId = b.Id, AccessType = "PROJECT_RESTRICTED" });
            return (a.Id, b.Id);
        });

        await using var scope = db.Scope(bu);
        var repository = scope.ServiceProvider.GetRequiredService<IProjetoRepository>();
        ProjetoListFilter Filter(string? search = null, DateTime? de = null, DateTime? ate = null, IReadOnlyCollection<int>? abrangencia = null) =>
            new(search, [ProjetoStatus.Ativo, ProjetoStatus.Bloqueado], null, null, de, ate, abrangencia, "nome_projeto", false, 0, 50);

        Assert.Equal([expansao], (await repository.ListAsync(Filter("expansao"), Ct)).Items.Select(p => p.Id)); // LIKE com a collation _CI_AI
        Assert.Equal([outro], (await repository.ListAsync(Filter("AMPLIACAO da"), Ct)).Items.Select(p => p.Id)); // a busca única também na descrição
        Assert.Equal([expansao], (await repository.ListAsync(Filter(de: new DateTime(2027, 1, 1), ate: new DateTime(2027, 1, 31)), Ct)).Items.Select(p => p.Id));
        Assert.Equal([outro], (await repository.ListAsync(Filter(abrangencia: [outro]), Ct)).Items.Select(p => p.Id));
        Assert.Equal(new ProjetoRelacionamentosDto(1, 0, 1, 0), await repository.CountRelacionamentosAsync(expansao, Ct)); // o contrato cancelado/excluído conta
        var (total, ciclos) = await repository.ListCiclosNaoEncerradosAsync(expansao, 50, Ct);
        Assert.Equal((1, "PENDENTE", ativo), (total, Assert.Single(ciclos).Status, ciclos[0].AtivoId));
        Assert.NotNull(ciclos[0].AtivoNumeroSerie);
        Assert.Equal([outro], await repository.ListAbrangenciaAsync(user, Ct)); // em qualquer situação (o Bloqueado entra)
        Assert.True(await repository.ExistsNomeAsync("EXPANSAO SUL", null, Ct));
        Assert.True(await repository.ExistsCodigoAsync("exp-s", null, Ct));
    }

    /// <summary>As regras da PRJ-01 no banco: CHECK das cinco situações, código até 10, Data de Início obrigatória e nome único (sem caixa nem acento).</summary>
    private static async Task AssertRegrasNoBancoAsync(SqlServerTestDatabase db, int bu)
    {
        var status = await Scalar<string>(db, "SELECT [definition] FROM sys.check_constraints WHERE [name] = N'CK_projetos_status'");
        Assert.Contains("BLOQUEADO", status);
        Assert.DoesNotContain("CONCLUIDO", status);
        Assert.Equal(2, await Scalar<int>(db,
            "SELECT COUNT(*) FROM sys.check_constraints WHERE [name] IN (N'chk_projetos_codigo_tamanho', N'chk_projetos_data_inicio_obrigatoria') AND [is_not_trusted] = 0"));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM sys.indexes WHERE [name] = N'ux_projetos_bu_nome_active' AND [is_unique] = 1"));

        await using var scope = db.Scope(bu);
        var context = scope.ServiceProvider.GetRequiredService<Data.BaseInstaladaDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var key = TestData.Unique();
        context.Projetos.Add(new Projeto { BusinessUnitId = bu, CodigoProjeto = $"R{key}", NomeProjeto = $"Regra {key}", DataInicio = new DateTime(2026, 1, 1) });
        await unitOfWork.SaveChangesAsync(Ct);

        context.ChangeTracker.Clear();
        context.Projetos.Add(new Projeto { BusinessUnitId = bu, CodigoProjeto = $"S{key}", NomeProjeto = $"RÉGRA {key}", DataInicio = new DateTime(2026, 1, 1) });
        var nome = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => unitOfWork.SaveChangesAsync(Ct));
        Assert.Equal("ux_projetos_bu_nome_active", nome.IndexName);

        context.ChangeTracker.Clear();
        context.Projetos.Add(new Projeto { BusinessUnitId = bu, CodigoProjeto = $"T{key}", NomeProjeto = $"Sem início {key}" });
        await Assert.ThrowsAnyAsync<Exception>(() => unitOfWork.SaveChangesAsync(Ct)); // chk_projetos_data_inicio_obrigatoria

        context.ChangeTracker.Clear();
        context.Projetos.Add(new Projeto { BusinessUnitId = bu, CodigoProjeto = "CODIGO-COM-12", NomeProjeto = $"Longo {key}", DataInicio = new DateTime(2026, 1, 1) });
        await Assert.ThrowsAnyAsync<Exception>(() => unitOfWork.SaveChangesAsync(Ct)); // chk_projetos_codigo_tamanho

        context.ChangeTracker.Clear();
        context.Projetos.Add(new Projeto { BusinessUnitId = bu, CodigoProjeto = $"U{key}", NomeProjeto = $"Pausado {key}", DataInicio = new DateTime(2026, 1, 1),
            Status = ProjetoStatus.Pausado });
        await Assert.ThrowsAnyAsync<Exception>(() => unitOfWork.SaveChangesAsync(Ct)); // CK_projetos_status (cinco situações)
    }

    /// <summary>A conversão pela Api é registrada só na Api (AddApplicationAdministration): aqui, à mão.</summary>
    private static void ComConversao(IServiceCollection services) => services.AddScoped<ProjetoConversaoService>();

    private static async Task Exec(SqlServerTestDatabase db, string sql)
    {
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<T> Scalar<T>(SqlServerTestDatabase db, string sql)
    {
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return (T)Convert.ChangeType((await command.ExecuteScalarAsync())!, typeof(T), CultureInfo.InvariantCulture);
    }
}
