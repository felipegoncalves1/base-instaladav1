using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Data.Auditing;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Bloco B12 em SQL Server real (ABI-08, ABI-09, ABI-17): a migration <c>B12_MovimentacoesTrocaTecnica</c> (CHECK do motivo e FK da origem), as operações
/// com dois ciclos do mesmo Ativo respeitando o índice único do ciclo vigente (a origem sai de vigente antes de o destino entrar; na desistência, o destino
/// sai antes de a origem voltar) e a atomicidade: a falha na gravação do evento desfaz as duas gravações (o substituído e o ciclo novo; a origem e o destino).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class CiclosB12Tests(SqlServerFixture fixture)
{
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

    private sealed record Cenario(int Bu, int User, int Projeto, int Contrato, int Contrato2, int Loja1, int Loja2);

    /// <summary>Empresa, usuário, Projeto Ativo com dois Contratos e duas lojas com Código de Terceiros e Vínculo de Cliente com o Projeto desde 2020.</summary>
    private static async Task<Cenario> SeedAsync(SqlServerTestDatabase db)
    {
        var bu = await db.BusinessUnitAsync();
        var user = await db.UserAsync();
        return await db.WithDbAsync(async c =>
        {
            var projeto = await c.SaveAsync(new Projeto
            {
                BusinessUnitId = bu, CodigoProjeto = $"P{TestData.Unique()}", NomeProjeto = $"P {TestData.Unique()}", DataInicio = new DateTime(2020, 1, 1),
            });
            var contrato = await c.SaveAsync(new Contrato { BusinessUnitId = bu, ProjetoId = projeto.Id, NumeroContrato = $"CT-{TestData.Unique()}" });
            var contrato2 = await c.SaveAsync(new Contrato { BusinessUnitId = bu, ProjetoId = projeto.Id, NumeroContrato = $"CT-{TestData.Unique()}" });
            Cliente Loja(string nome) => Cliente.Create(bu, $"{nome} {TestData.Unique()}", nome, "11222333000181", $"Rua {TestData.Unique()}",
                $"{Random.Shared.Next(100000, 999999)}/01", ClienteStatus.Ativo);
            var loja1 = await c.SaveAsync(Loja("Loja Um"));
            var loja2 = await c.SaveAsync(Loja("Loja Dois"));
            c.VinculosClientes.AddRange(VinculoCliente.Create(bu, loja1.Id, projeto.Id, null, new DateTime(2020, 1, 1), null),
                VinculoCliente.Create(bu, loja2.Id, projeto.Id, null, new DateTime(2020, 1, 1), null));
            await c.SaveChangesAsync(Ct);
            return new Cenario(bu, user, projeto.Id, contrato.Id, contrato2.Id, loja1.Id, loja2.Id);
        });
    }

    /// <summary>Ciclo Ativo na loja 1, no Projeto e no Contrato do cenário, com a Data de Implantação 01/03/2026.</summary>
    private static Task<int> CicloAtivoAsync(SqlServerTestDatabase db, Cenario s, int ativo) => db.WithDbAsync(async c =>
    {
        var ciclo = TestData.Ciclo(s.Bu, ativo);
        (ciclo.ClienteId, ciclo.ProjetoId, ciclo.ContratoId) = (s.Loja1, s.Projeto, s.Contrato);
        (ciclo.DataInicio, ciclo.DataAtivacao, ciclo.Monitoramento) = (new DateTime(2026, 2, 1), new DateTime(2026, 3, 1), true);
        return (await c.SaveAsync(ciclo)).Id;
    });

    private static async Task<T> NaRequisicaoAsync<T>(IServiceProvider services, Cenario s, Func<CicloService, Task<T>> acao)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().Activate(s.Bu);
        scope.ServiceProvider.GetRequiredService<TestUser>().Id = s.User;
        scope.ServiceProvider.GetRequiredService<OperationalScopeContext>().Set(TestData.Global(s.User, s.Bu));
        return await acao(scope.ServiceProvider.GetRequiredService<CicloService>());
    }

    private static Task<string> StatusAsync(SqlServerTestDatabase db, int ciclo) =>
        Scalar<string>(db.ConnectionString, $"SELECT [status] FROM [dbo].[base_instalada_ciclos] WHERE [id] = {ciclo}");

    private static Task<int> EventosAsync(SqlServerTestDatabase db, string tipo, int ciclo) =>
        Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[domain_events] WHERE [event_type] = N'{tipo}' AND [aggregate_id] = {ciclo}");

    private static JsonElement Json(object valor) => JsonSerializer.SerializeToElement(valor);

    [Fact]
    public async Task Migration_B12_cria_a_origem_com_FK_e_o_motivo_com_CHECK()
    {
        var db = Db;
        var s = await SeedAsync(db);
        var ciclo = await CicloAtivoAsync(db, s, await db.AtivoAsync(s.Bu, $"SN-{TestData.Unique()}"));

        // O motivo fora da lista e a origem inexistente são recusados pelo banco (CHECK e FK confiáveis).
        var check = await Assert.ThrowsAsync<SqlException>(() => ExecAsync(db.ConnectionString,
            $"UPDATE [dbo].[base_instalada_ciclos] SET [motivo_movimentacao] = N'OUTRO' WHERE [id] = {ciclo}"));
        Assert.Equal(547, check.Number);
        var fk = await Assert.ThrowsAsync<SqlException>(() => ExecAsync(db.ConnectionString,
            $"UPDATE [dbo].[base_instalada_ciclos] SET [ciclo_origem_id] = -1 WHERE [id] = {ciclo}"));
        Assert.Equal(547, fk.Number);
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, """
            SELECT COUNT(*) FROM sys.check_constraints WHERE [name] = N'CK_base_instalada_ciclos_motivo_movimentacao' AND [is_not_trusted] = 0
            """));
        await ExecAsync(db.ConnectionString, $"""
            UPDATE [dbo].[base_instalada_ciclos] SET [motivo_movimentacao] = N'MUDANCA_PROJETO', [ciclo_origem_id] = {ciclo},
                   [data_saida_localidade_origem] = '2026-11-10' WHERE [id] = {ciclo}
            """);
    }

    [Fact]
    public async Task Troca_de_Endereco_desistencia_e_conclusao_respeitam_o_indice_do_ciclo_vigente()
    {
        var db = Db;
        var s = await SeedAsync(db);
        var ativo = await db.AtivoAsync(s.Bu, $"SN-{TestData.Unique()}");
        var c1 = await CicloAtivoAsync(db, s, ativo);

        // A origem passa a Em movimentação antes de o destino (Pendente, vigente) ser gravado: o índice único do ciclo vigente não reclama.
        var iniciada = await NaRequisicaoAsync(db.Services, s, ciclos => ciclos.IniciarTrocaEnderecoAsync(c1,
            new TrocaEnderecoInput { ClienteId = Json(s.Loja2), DataSaida = "2026-11-10" }, Ct));
        Assert.True(iniciada.IsSuccess, iniciada.Error?.Message);
        var c2 = iniciada.Value.Outro!.Id;
        Assert.Equal((CicloStatus.EmMovimentacao, CicloStatus.Pendente), (await StatusAsync(db, c1), await StatusAsync(db, c2)));
        Assert.Equal(1, await EventosAsync(db, CicloEventoMovimentacao.TrocaEnderecoIniciada, c1));
        Assert.Equal(0, await Scalar<int>(db.ConnectionString,
            $"SELECT COUNT(*) FROM [dbo].[domain_events] WHERE [event_type] = N'ciclo.status_alterado' AND [aggregate_id] IN ({c1}, {c2})"));

        // Desistência: o destino sai de vigente (Cancelado) antes de a origem voltar a Ativo.
        var desistida = await NaRequisicaoAsync(db.Services, s, ciclos => ciclos.DesistirTrocaEnderecoAsync(c2,
            new EtapaTrocaEnderecoInput { Justificativa = "Cliente desistiu" }, Ct));
        Assert.True(desistida.IsSuccess, desistida.Error?.Message);
        Assert.Equal((CicloStatus.Ativo, CicloStatus.Cancelado), (await StatusAsync(db, c1), await StatusAsync(db, c2)));

        // Nova troca, o destino chega a Ativo e a origem é concluída pela rota de encerramento.
        var nova = await NaRequisicaoAsync(db.Services, s, ciclos => ciclos.IniciarTrocaEnderecoAsync(c1,
            new TrocaEnderecoInput { ClienteId = Json(s.Loja2), DataSaida = "2026-11-10" }, Ct));
        Assert.True(nova.IsSuccess, nova.Error?.Message);
        var c3 = nova.Value.Outro!.Id;
        var ativado = await NaRequisicaoAsync(db.Services, s, ciclos => ciclos.TransicionarAsync(c3, new TransicionarStatusInput
        {
            Status = CicloStatus.Ativo, DataEvento = new Optional<string?>("2026-11-20"),
        }, Ct));
        Assert.True(ativado.IsSuccess, ativado.Error?.Message);
        var encerrado = await NaRequisicaoAsync(db.Services, s, ciclos => ciclos.EncerrarAsync(c1, new EncerrarCicloInput { MotivoEncerramento = "fim" }, Ct));
        Assert.True(encerrado.IsSuccess, encerrado.Error?.Message);
        Assert.Equal((CicloStatus.Encerrado, "Troca de Endereço"), (await StatusAsync(db, c1),
            await Scalar<string>(db.ConnectionString, $"SELECT [motivo_encerramento] FROM [dbo].[base_instalada_ciclos] WHERE [id] = {c1}")));
        Assert.Equal(1, await EventosAsync(db, CicloEventoMovimentacao.TrocaEnderecoConcluida, c1));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString,
            $"SELECT COUNT(*) FROM [dbo].[base_instalada_ciclos] WHERE [ativo_id] = {ativo} AND [single_active_cycle_key] IS NOT NULL"));
    }

    [Fact]
    public async Task Mudanca_de_Contrato_encerra_e_cria_o_ciclo_Ativo_do_mesmo_Ativo()
    {
        var db = Db;
        var s = await SeedAsync(db);
        var ativo = await db.AtivoAsync(s.Bu, $"SN-{TestData.Unique()}");
        var c1 = await CicloAtivoAsync(db, s, ativo);

        var mudanca = await NaRequisicaoAsync(db.Services, s, ciclos => ciclos.MudarVinculoAsync(c1,
            new MudarVinculoInput { ContratoId = Json(s.Contrato2), DataEfetiva = "2026-11-01" }, Ct));
        Assert.True(mudanca.IsSuccess, mudanca.Error?.Message);
        var c2 = mudanca.Value.Outro!.Id;
        Assert.Equal((CicloStatus.Encerrado, CicloStatus.Ativo), (await StatusAsync(db, c1), await StatusAsync(db, c2)));
        Assert.Equal(("MUDANCA_CONTRATO", c1), (await Scalar<string>(db.ConnectionString,
            $"SELECT [motivo_movimentacao] FROM [dbo].[base_instalada_ciclos] WHERE [id] = {c2}"), await Scalar<int>(db.ConnectionString,
            $"SELECT [ciclo_origem_id] FROM [dbo].[base_instalada_ciclos] WHERE [id] = {c2}")));
        Assert.Equal(1, await EventosAsync(db, CicloEventoMovimentacao.MudancaVinculoRegistrada, c1));
    }

    /// <summary>A gravação do evento falha sempre (o outbox real por baixo para as consultas).</summary>
    private sealed class FalhandoStore(DomainEventStore inner) : IDomainEventStore
    {
        public Task<(string? Code, string? Name)?> FindBusinessUnitAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
            inner.FindBusinessUnitAsync(businessUnitId, cancellationToken);

        public Task<string?> FindUserNameAsync(int userId, CancellationToken cancellationToken = default) => inner.FindUserNameAsync(userId, cancellationToken);

        public Task AppendAsync(DomainEvent domainEvent, CancellationToken cancellationToken = default) => inner.AppendAsync(domainEvent, cancellationToken);

        public void Add(DomainEvent domainEvent) => throw new InvalidOperationException("Falha simulada na gravação do evento.");
    }

    [Fact]
    public async Task Falha_na_gravacao_desfaz_as_duas_gravacoes_da_troca_tecnica_e_da_Troca_de_Endereco()
    {
        var db = Db;
        var s = await SeedAsync(db);
        var a1 = await db.AtivoAsync(s.Bu, $"SN-{TestData.Unique()}");
        var a2 = await db.AtivoAsync(s.Bu, $"SN-{TestData.Unique()}");
        var c1 = await CicloAtivoAsync(db, s, a1);
        await using var falhando = SqlServerTestDatabase.BuildServices(db.ConnectionString, services =>
        {
            services.AddScoped<DomainEventStore>();
            services.AddScoped<IDomainEventStore>(sp => new FalhandoStore(sp.GetRequiredService<DomainEventStore>()));
        });

        // Troca técnica: o substituído foi gravado (Em processo de devolução) e o ciclo novo também, na transação — o evento falha e nada fica.
        await Assert.ThrowsAsync<OperationNotRecordedException>(() => NaRequisicaoAsync(falhando, s, ciclos => ciclos.CreateAsync(new CreateCicloInput
        {
            AtivoId = Json(a2), Monitoramento = Json("SIM"), Status = CicloStatus.Pendente, TrocaTecnica = Json(true), CicloSubstitutoId = Json(c1),
            DataTroca = "2026-11-25",
        }, Ct)));
        Assert.Equal((CicloStatus.Ativo, 1), (await StatusAsync(db, c1),
            await Scalar<int>(db.ConnectionString, $"SELECT [version] FROM [dbo].[base_instalada_ciclos] WHERE [id] = {c1}")));
        Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[base_instalada_ciclos] WHERE [ativo_id] = {a2}"));
        Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[ciclo_status_history] WHERE [ciclo_id] = {c1}"));

        // Troca de Endereço: a origem (Em movimentação) e o destino gravados, o evento falha — a origem continua Ativa e o destino não existe.
        await Assert.ThrowsAsync<OperationNotRecordedException>(() => NaRequisicaoAsync(falhando, s, ciclos => ciclos.IniciarTrocaEnderecoAsync(c1,
            new TrocaEnderecoInput { ClienteId = Json(s.Loja2), DataSaida = "2026-11-10" }, Ct)));
        Assert.Equal(CicloStatus.Ativo, await StatusAsync(db, c1));
        Assert.Equal(1, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[base_instalada_ciclos] WHERE [ativo_id] = {a1}"));
        Assert.Equal(0, await Scalar<int>(db.ConnectionString, $"SELECT COUNT(*) FROM [dbo].[domain_events] WHERE [aggregate_id] = {c1}"));

        // Sem a falha, a troca técnica grava os dois ciclos e um só evento.
        var troca = await NaRequisicaoAsync(db.Services, s, ciclos => ciclos.CreateAsync(new CreateCicloInput
        {
            AtivoId = Json(a2), Monitoramento = Json("SIM"), Status = CicloStatus.Pendente, TrocaTecnica = Json(true), CicloSubstitutoId = Json(c1),
            DataTroca = "2026-11-25",
        }, Ct));
        Assert.True(troca.IsSuccess, troca.Error?.Message);
        Assert.Equal(CicloStatus.EmProcessoDevolucao, await StatusAsync(db, c1));
        Assert.Equal(1, await EventosAsync(db, CicloEventoMovimentacao.TrocaTecnicaRegistrada, troca.Value.Id));
    }
}
