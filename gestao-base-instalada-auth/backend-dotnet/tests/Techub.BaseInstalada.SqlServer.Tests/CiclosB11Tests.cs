using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Data.Migrations;
using Techub.BaseInstalada.Data.Repositories;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Bloco B11 em SQL Server real: a migration <c>B11_MaquinaEstadosConferenciaAditivo</c> com dados antigos (banco até a B10) — ABI-07: o Inativo vira
/// Encerrado (com e sem a data registrada da inativação), o Cancelado com exclusão lógica volta a aparecer, o excluído em outro status fica como está
/// (relatório), o CHECK do status recusa o Inativo novo e o índice único passa a ser pelo status vigente; ABI-10: a contagem de pendências da consulta
/// traduzida igual ao painel; ABI-13: a conversão dos ciclos de Aditivo com Contrato pai e o CHECK do Contrato pai.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class CiclosB11Tests(SqlServerFixture fixture)
{
    private const string B10 = "20261201160914_B10_EventosVersaoCodigosAtivo";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SqlServerTestDatabase Db
    {
        get
        {
            Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
            return fixture.Database;
        }
    }

    private static async Task<T> Scalar<T>(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return (T)Convert.ChangeType((await command.ExecuteScalarAsync())!, typeof(T), CultureInfo.InvariantCulture);
    }

    private static async Task ExecAsync(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static Task<int> InsertCicloAsync(string connectionString, int bu, int ativo, string codigo, string status, string situacao, string? dataFim = null,
        string? motivo = null, string? deletedAt = null) =>
        Scalar<int>(connectionString, $"""
            INSERT INTO [dbo].[base_instalada_ciclos] ([business_unit_id], [ciclo_codigo], [ativo_id], [status], [situacao], [data_inicio], [data_fim],
                                                       [motivo_encerramento], [deleted_at])
            OUTPUT INSERTED.[id]
            VALUES ({bu}, N'{codigo}', {ativo}, N'{status}', N'{situacao}', '2026-01-10', {Literal(dataFim)}, {Literal(motivo)}, {Literal(deletedAt)});
            """);

    private static string Literal(string? value) => value is null ? "NULL" : $"N'{value}'";

    private sealed record Legado(int Bu, int ComData, int SemData, int InativoExcluido, int CanceladoExcluido, int PendenteExcluido, int Ativo);

    /// <summary>Banco na B10 com os ciclos que a ABI-07 converte (gravados por SQL: o modelo atual já tem as colunas da B11).</summary>
    private static async Task<Legado> SeedLegadoAsync(SqlServerTestDatabase db, bool comInativoExcluido)
    {
        var bu = await db.BusinessUnitAsync();
        var ativo = await db.AtivoAsync(bu, $"SN-{TestData.Unique()}");
        var outro = await db.AtivoAsync(bu, $"SN-{TestData.Unique()}");
        var cs = db.ConnectionString;
        var comData = await InsertCicloAsync(cs, bu, ativo, $"L-{TestData.Unique()}", "INATIVO", "ENCERRADO", "2026-03-15", "Desativado no inventário");
        var semData = await InsertCicloAsync(cs, bu, ativo, $"L-{TestData.Unique()}", "INATIVO", "ENCERRADO");
        var inativoExcluido = comInativoExcluido
            ? await InsertCicloAsync(cs, bu, outro, $"L-{TestData.Unique()}", "INATIVO", "ENCERRADO", "2026-02-01", deletedAt: "2026-02-02")
            : 0;
        var canceladoExcluido = await InsertCicloAsync(cs, bu, outro, $"L-{TestData.Unique()}", "CANCELADO", "ENCERRADO", "2026-04-01", deletedAt: "2026-04-01");
        var pendenteExcluido = await InsertCicloAsync(cs, bu, outro, $"L-{TestData.Unique()}", "PENDENTE", "ATIVO", deletedAt: "2026-05-01");
        return new Legado(bu, comData, semData, inativoExcluido, canceladoExcluido, pendenteExcluido, ativo);
    }

    [Fact]
    public void Motivo_e_marca_iguais_na_migration_e_na_aplicacao()
    {
        Assert.Contains($"N'{CicloConversaoInativo.Motivo}'", B11_MaquinaEstadosConferenciaAditivo.ConversaoInativoSql, StringComparison.Ordinal);
        Assert.Contains($"N'{CicloConversaoInativo.ExclusaoLogicaDescontinuada}'", B11_MaquinaEstadosConferenciaAditivo.ConversaoInativoSql, StringComparison.Ordinal);
        Assert.Contains($"N'{CicloConversaoRepository.Marca}'", B11_MaquinaEstadosConferenciaAditivo.ConversaoInativoSql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABI_07_migration_converte_o_Inativo_e_traz_de_volta_os_Cancelados_e_o_relatorio_lista_o_que_ficou()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct, targetMigration: B10);
        var d = await SeedLegadoAsync(db, comInativoExcluido: true);
        await db.MigrateAsync(cancellationToken: Ct);

        var ciclos = await db.WithDbAsync(c => c.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().Where(x => x.BusinessUnitId == d.Bu)
            .ToDictionaryAsync(x => x.Id, Ct));
        // Inativo com a data registrada da inativação: Encerrado, com o motivo e a data de encerramento = a data da inativação.
        var comData = ciclos[d.ComData];
        Assert.Equal((CicloStatus.Encerrado, CicloSituacao.Encerrado, CicloConversaoInativo.Motivo, new DateTime(2026, 3, 15), new DateTime(2026, 3, 15), 2),
            (comData.Status, comData.Situacao, comData.MotivoEncerramento, comData.DataEncerramento!.Value, comData.DataFim!.Value, comData.Version));
        // Sem a data: Encerrado sem data de encerramento (nada inventado).
        Assert.Equal((CicloStatus.Encerrado, (DateTime?)null), (ciclos[d.SemData].Status, ciclos[d.SemData].DataEncerramento));
        // O histórico de status guarda a passagem, com o status Inativo como anterior, a data e o motivo anterior.
        var historico = await db.WithDbAsync(c => c.CicloStatusHistories.IgnoreQueryFilters().AsNoTracking().SingleAsync(h => h.CicloId == d.ComData, Ct));
        Assert.Equal((CicloStatus.Inativo, CicloStatus.Encerrado, CicloConversaoInativo.Motivo, (int?)null),
            (historico.StatusAnterior, historico.StatusNovo, historico.Motivo, historico.ChangedBy));
        var metadata = JsonNode.Parse(historico.MetadataJson!)!;
        Assert.Equal(("ABI-07", "INATIVO", "2026-03-15", "Desativado no inventário"), (metadata["conversao"]!.GetValue<string>(),
            metadata["statusOriginal"]!.GetValue<string>(), metadata["dataInativacao"]!.GetValue<string>(), metadata["motivoAnterior"]!.GetValue<string>()));
        Assert.Equal(2, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'conversao_ciclo_inativo' AND [business_unit_id] = {d.Bu}"));

        // O Cancelado com exclusão lógica volta a aparecer, com a trilha; o excluído em outro status fica como está.
        Assert.Null(ciclos[d.CanceladoExcluido].DeletedAt);
        Assert.Contains(CicloConversaoInativo.ExclusaoLogicaDescontinuada, await Scalar<string>(db.ConnectionString,
            $"SELECT [new_values] FROM [dbo].[audit_logs] WHERE [action] = N'conversao_ciclo_exclusao_logica' AND [record_id] = {d.CanceladoExcluido}"), StringComparison.Ordinal);
        Assert.Equal((CicloStatus.Inativo, true), (ciclos[d.InativoExcluido].Status, ciclos[d.InativoExcluido].DeletedAt is not null));
        Assert.NotNull(ciclos[d.PendenteExcluido].DeletedAt);
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] = N'CICLOS_CONVERSAO_ABI07'"));

        // O CHECK do status fica sem conferir a linha antiga (o Inativo excluído), mas recusa o Inativo novo.
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, "SELECT COUNT(*) FROM sys.check_constraints WHERE [name] = N'CK_base_instalada_ciclos_status' AND [is_not_trusted] = 1"));
        var inativoNovo = await Assert.ThrowsAsync<SqlException>(() => InsertCicloAsync(db.ConnectionString, d.Bu, d.Ativo, $"N-{TestData.Unique()}", "INATIVO", "ENCERRADO"));
        Assert.Equal(547, inativoNovo.Number);

        // Relatório da migração (administrador global): o que ficou para regularização.
        await using var scope = db.Scope(userId: null);
        var relatorio = await scope.ServiceProvider.GetRequiredService<CicloConversaoService>().RelatorioAsync(Ct);
        Assert.Equal([d.InativoExcluido], relatorio.InativosNaoConvertidos.Select(i => i.CicloId));
        Assert.Equal([d.SemData], relatorio.ConvertidosSemDataEncerramento.Select(i => i.CicloId));
        Assert.Equal(new[] { d.InativoExcluido, d.PendenteExcluido }.Order(), relatorio.ExcluidosForaDeCancelado.Select(i => i.CicloId).Order());
        Assert.NotNull(relatorio.ConvertidoEm);
    }

    [Fact]
    public async Task ABI_07_sem_Inativo_excluido_o_CHECK_fica_confiavel_e_o_indice_unico_e_pelo_status_vigente()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct, targetMigration: B10);
        var d = await SeedLegadoAsync(db, comInativoExcluido: false);
        await db.MigrateAsync(cancellationToken: Ct);

        Assert.Equal(0, await Scalar<int>(db.ConnectionString, "SELECT COUNT(*) FROM sys.check_constraints WHERE [name] = N'CK_base_instalada_ciclos_status' AND [is_not_trusted] = 1"));
        var filtro = await Scalar<string>(db.ConnectionString, "SELECT [filter_definition] FROM sys.indexes WHERE [name] = N'ux_base_instalada_single_active_cycle'");
        Assert.Contains("[status]", filtro, StringComparison.Ordinal); // o SQL Server normaliza o texto do filtro
        Assert.Contains("N'EM_IMPLANTACAO'", filtro, StringComparison.Ordinal);

        // Devolvido e Em movimentação (situação Ativo) não contam: o ciclo novo Pendente do mesmo Ativo entra; o segundo vigente, não.
        var cs = db.ConnectionString;
        await InsertCicloAsync(cs, d.Bu, d.Ativo, $"V-{TestData.Unique()}", "DEVOLVIDO", "ATIVO");
        await InsertCicloAsync(cs, d.Bu, d.Ativo, $"V-{TestData.Unique()}", "EM_MOVIMENTACAO", "ATIVO");
        await InsertCicloAsync(cs, d.Bu, d.Ativo, $"V-{TestData.Unique()}", "PENDENTE", "ATIVO");
        var segundo = await Assert.ThrowsAsync<SqlException>(() => InsertCicloAsync(cs, d.Bu, d.Ativo, $"V-{TestData.Unique()}", "ATIVO", "ATIVO"));
        Assert.Contains("ux_base_instalada_single_active_cycle", segundo.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABI_10_contagem_de_pendencias_traduzida_igual_ao_painel()
    {
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        var user = await db.UserAsync();
        var hoje = DateTime.Today;
        var (projeto, cicloIds) = await db.WithDbAsync(async c =>
        {
            var p = await c.SaveAsync(new Projeto { BusinessUnitId = bu, CodigoProjeto = $"P{TestData.Unique()}", NomeProjeto = $"P {TestData.Unique()}", DataInicio = new DateTime(2026, 1, 1) });
            var vencido = await c.SaveAsync(new Contrato { BusinessUnitId = bu, ProjetoId = p.Id, NumeroContrato = "CT-V", DataFim = hoje.AddDays(-10) });
            var vigente = await c.SaveAsync(new Contrato { BusinessUnitId = bu, ProjetoId = p.Id, NumeroContrato = "CT-OK" });
            var aditivoSemPai = await c.SaveAsync(new Contrato { BusinessUnitId = bu, ProjetoId = p.Id, NumeroContrato = "AD-SP", Tipo = ContratoTipo.Aditivo });
            var lojaSemCodigo = await c.SaveAsync(Cliente.Create(bu, "Rede", "Loja SC", "11222333000181", "Rua 1", null, null));
            var lojaOk = await c.SaveAsync(Cliente.Create(bu, "Rede", "Loja OK", "11222333000181", "Rua 2", "000123/01", null));
            var lojaInativa = await c.SaveAsync(Cliente.Create(bu, "Rede", "Loja IN", "11222333000181", "Rua 3", "000123/02", null));
            lojaInativa.Status = ClienteStatus.Inativo;
            c.VinculosClientes.AddRange(
                VinculoCliente.Create(bu, lojaOk.Id, p.Id, null, new DateTime(2020, 1, 1), null),
                VinculoCliente.Create(bu, lojaSemCodigo.Id, p.Id, null, new DateTime(2020, 1, 1), null));
            await c.SaveChangesAsync(Ct);
            Ativo NovoAtivo(string? serie, string status = AtivoStatus.Ativo) => new() { BusinessUnitId = bu, Descricao = "A", NumeroSerie = serie, Status = status };
            var a1 = await c.SaveAsync(NovoAtivo($"S{TestData.Unique()}"));
            var a2 = await c.SaveAsync(NovoAtivo(null));
            var a3 = await c.SaveAsync(NovoAtivo($"S{TestData.Unique()}", AtivoStatus.Baixado));
            var a4 = await c.SaveAsync(NovoAtivo($"S{TestData.Unique()}"));
            BaseInstaladaCiclo Ciclo(int ativo, string status, int? loja, int? contrato, DateTime? implantacao, DateTime? envio = null) => new()
            {
                BusinessUnitId = bu, AtivoId = ativo, CicloCodigo = $"T-{Guid.NewGuid():N}"[..20], Status = status, Situacao = CicloStateMachine.SituacaoOf(status),
                ProjetoId = p.Id, ClienteId = loja, ContratoId = contrato, DataInicio = new DateTime(2026, 1, 1), DataAtivacao = implantacao, DataNfSaida = envio,
            };
            var lista = new List<BaseInstaladaCiclo>
            {
                Ciclo(a1.Id, CicloStatus.Ativo, lojaOk.Id, vigente.Id, new DateTime(2026, 3, 1)),                          // 0
                Ciclo(a2.Id, CicloStatus.Ativo, lojaSemCodigo.Id, null, null, envio: hoje.AddDays(3)),                    // série, loja sem código, contrato, data, datas
                Ciclo(a3.Id, CicloStatus.Pendente, lojaInativa.Id, vencido.Id, null),                                     // baixado, loja inativa, vínculo, contrato vencido
                Ciclo(a4.Id, CicloStatus.EmImplantacao, lojaOk.Id, aditivoSemPai.Id, null),                                // aditivo sem pai
                Ciclo(a4.Id, CicloStatus.Pendente, null, null, null),                                                    // dois vigentes (a4)
                Ciclo(a1.Id, CicloStatus.Encerrado, null, null, null),                                                   // final: 0
            };
            lista[4].Situacao = CicloSituacao.Encerrado; // dado antigo incoerente (status vigente, situação Encerrado): fora do índice, no painel
            c.BaseInstaladaCiclos.AddRange(lista);
            await c.SaveChangesAsync(Ct);
            return (p.Id, lista.Select(x => x.Id).ToList());
        });

        await using var scope = db.Scope(bu, user, TestData.Global(user, bu));
        var consultas = scope.ServiceProvider.GetRequiredService<CicloQueryService>();
        var pagina = await consultas.ListAsync(new CicloListQuery(PageSize: 100, ProjetoId: projeto), Ct);
        var contagem = pagina.Data.ToDictionary(x => x.Id, x => x.PendenciasOe);
        foreach (var id in cicloIds)
        {
            var painel = await consultas.GetConferenciaOeAsync(id, Ct);
            Assert.True(painel.IsSuccess);
            Assert.Equal(painel.Value.Total, contagem[id]);
        }
        Assert.Equal([0, 5, 4, 2, 1, 0], cicloIds.Select(id => contagem[id]));
        var comPendencia = await consultas.ListAsync(new CicloListQuery(PageSize: 100, ProjetoId: projeto, PendenciaOe: true), Ct);
        Assert.Equal(cicloIds.Where(id => contagem[id] > 0).Order(), comPendencia.Data.Select(x => x.Id).Order());
    }

    [Fact]
    public async Task Busca_unica_da_Base_Instalada_traduzida_na_lista_e_no_agrupado_por_ativo_sem_acento()
    {
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        var user = await db.UserAsync();
        var u = TestData.Unique();
        var (a1, a2) = await db.WithDbAsync(async c =>
        {
            var p = await c.SaveAsync(new Projeto { BusinessUnitId = bu, CodigoProjeto = $"P{u}", NomeProjeto = $"Expansão {u}", DataInicio = new DateTime(2026, 1, 1) });
            var contrato = await c.SaveAsync(new Contrato { BusinessUnitId = bu, ProjetoId = p.Id, NumeroContrato = $"CT-{u}" });
            var loja = await c.SaveAsync(Cliente.Create(bu, "Rede", $"Loja Ação {u}", "11222333000181", "Rua 1", $"{u}/01", null));
            var um = await c.SaveAsync(new Ativo { BusinessUnitId = bu, Descricao = "A", NumeroSerie = $"S{u}", NumeroSerieLogico = $"LOG-{u}", CodigoTerceiros = $"EXT-{u}" });
            var dois = await c.SaveAsync(new Ativo { BusinessUnitId = bu, Descricao = "B", NumeroSerie = $"T{u}" });
            var c1 = TestData.Ciclo(bu, um.Id);
            (c1.ProjetoId, c1.ContratoId, c1.ClienteId) = (p.Id, contrato.Id, loja.Id);
            var c2 = TestData.Ciclo(bu, dois.Id);
            c.BaseInstaladaCiclos.AddRange(c1, c2);
            await c.SaveChangesAsync(Ct);
            return (um.Id, dois.Id);
        });

        await using var scope = db.Scope(bu, user, TestData.Global(user, bu));
        var consultas = scope.ServiceProvider.GetRequiredService<CicloQueryService>();
        foreach (var (termo, esperado) in new (string, int[])[]
                 {
                     ($"loja acao {u}", [a1]), ($"{u}/01", [a1]), ($"expansao {u}", [a1]), ($"P{u}", [a1]), ($"ct-{u}", [a1]), ($"log-{u}", [a1]),
                     ($"ext-{u}", [a1]), ($"t{u}", [a2]), ("nada-casa", []),
                 })
        {
            var lista = await consultas.ListAsync(new CicloListQuery(PageSize: 100, Search: termo), Ct);
            Assert.Equal(esperado, lista.Data.Select(x => x.AtivoId).Order());
            var agrupado = await consultas.ListPorAtivoAsync(new CicloListQuery(PageSize: 100, Search: termo), Ct);
            Assert.Equal(esperado, agrupado.Data.Select(x => x.AtivoId).Order());
        }
    }

    [Fact]
    public async Task ABI_13_conversao_dos_ciclos_de_aditivo_com_contrato_pai_e_o_CHECK_do_contrato_pai()
    {
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        var (ct1, adComPai, adSemPai, cicloComPai, cicloSemPai) = await db.WithDbAsync(async c =>
        {
            var p = await c.SaveAsync(new Projeto { BusinessUnitId = bu, CodigoProjeto = $"P{TestData.Unique()}", NomeProjeto = $"P {TestData.Unique()}", DataInicio = new DateTime(2026, 1, 1) });
            var contrato = await c.SaveAsync(new Contrato { BusinessUnitId = bu, ProjetoId = p.Id, NumeroContrato = "CT1" });
            var comPai = await c.SaveAsync(new Contrato { BusinessUnitId = bu, ProjetoId = p.Id, NumeroContrato = "AD1", Tipo = ContratoTipo.Aditivo, ContratoPaiId = contrato.Id });
            var semPai = await c.SaveAsync(new Contrato { BusinessUnitId = bu, ProjetoId = p.Id, NumeroContrato = "AD2", Tipo = ContratoTipo.Aditivo });
            var a1 = await c.SaveAsync(new Ativo { BusinessUnitId = bu, Descricao = "A1" });
            var a2 = await c.SaveAsync(new Ativo { BusinessUnitId = bu, Descricao = "A2" });
            var c1 = TestData.Ciclo(bu, a1.Id);
            c1.ContratoId = comPai.Id;
            var c2 = TestData.Ciclo(bu, a2.Id);
            c2.ContratoId = semPai.Id;
            c.BaseInstaladaCiclos.AddRange(c1, c2);
            await c.SaveChangesAsync(Ct);
            return (contrato.Id, comPai.Id, semPai.Id, c1.Id, c2.Id);
        });

        // A conversão da migration (a mesma que roda quando o Contrato pai é informado), duas vezes: idempotente.
        await ExecAsync(db.ConnectionString, B11_MaquinaEstadosConferenciaAditivo.ConversaoAditivoSql);
        await ExecAsync(db.ConnectionString, B11_MaquinaEstadosConferenciaAditivo.ConversaoAditivoSql);
        var ciclos = await db.WithDbAsync(c => c.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.Id == cicloComPai || x.Id == cicloSemPai).ToDictionaryAsync(x => x.Id, Ct));
        Assert.Equal(((int?)ct1, (int?)adComPai, 2), (ciclos[cicloComPai].ContratoId, ciclos[cicloComPai].AditivoId, ciclos[cicloComPai].Version));
        Assert.Equal(((int?)adSemPai, (int?)null), (ciclos[cicloSemPai].ContratoId, ciclos[cicloSemPai].AditivoId)); // fica como está
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'conversao_ciclo_aditivo' AND [record_id] = {cicloComPai}"));

        // Só o Aditivo tem Contrato pai, e não ele mesmo.
        var contratoComPai = await Assert.ThrowsAsync<SqlException>(() => ExecAsync(db.ConnectionString,
            $"UPDATE [dbo].[contratos] SET [contrato_pai_id] = {ct1} WHERE [id] = {ct1}"));
        Assert.Equal(547, contratoComPai.Number);
        var paraContrato = await Assert.ThrowsAsync<SqlException>(() => ExecAsync(db.ConnectionString,
            $"UPDATE [dbo].[contratos] SET [tipo] = N'CONTRATO' WHERE [id] = {adComPai}"));
        Assert.Equal(547, paraContrato.Number);
    }
}
