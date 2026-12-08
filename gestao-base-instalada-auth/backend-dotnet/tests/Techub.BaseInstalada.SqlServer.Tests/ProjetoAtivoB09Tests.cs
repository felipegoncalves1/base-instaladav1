using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Contratos;
using Techub.BaseInstalada.Application.Dashboard;
using Techub.BaseInstalada.Application.Integracoes;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.BaseInstalada.Domain.Projetos;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Bloco B09 em SQL Server real: as consultas novas das telas que seguem o Projeto ativo (AJ-BI-02, AJ-API-02, AJ-CTR-02) traduzidas — o Dashboard só do
/// Projeto ativo (subconsultas correlacionadas dos Ativos com ciclo no Projeto e dos Clientes com Vínculo de Cliente Ativo nele), a lista de importações
/// e de itens do escopo do Projeto ativo, as opções de Contrato pelos Projetos do contexto e os ciclos de cada ativo só do Projeto ativo. O bloco não
/// muda o esquema (sem migration).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ProjetoAtivoB09Tests(SqlServerFixture fixture)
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

    private static Task<(int A, int B)> ProjetosAsync(SqlServerTestDatabase db, int bu) => db.WithDbAsync(async c =>
    {
        var a = await c.SaveAsync(new Projeto { BusinessUnitId = bu, CodigoProjeto = $"PA-{TestData.Unique()}", NomeProjeto = $"Projeto A {TestData.Unique()}", DataInicio = new DateTime(2026, 1, 1) });
        var b = await c.SaveAsync(new Projeto { BusinessUnitId = bu, CodigoProjeto = $"PB-{TestData.Unique()}", NomeProjeto = $"Projeto B {TestData.Unique()}", DataInicio = new DateTime(2026, 1, 1) });
        return (a.Id, b.Id);
    });

    [Fact]
    public async Task AJ_BI_02_Dashboard_so_do_Projeto_ativo_e_os_ciclos_de_cada_ativo_so_dele()
    {
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        var (projetoA, projetoB) = await ProjetosAsync(db, bu);
        var ativos = new List<int>();
        for (var i = 0; i < 3; i++) ativos.Add(await db.AtivoAsync(bu));
        await db.WithDbAsync(async c =>
        {
            var c1 = TestData.Ciclo(bu, ativos[0]);
            c1.ProjetoId = projetoA;
            var c2 = TestData.Ciclo(bu, ativos[1]);
            c2.ProjetoId = projetoB;
            var c3 = TestData.Ciclo(bu, ativos[1], situacao: Domain.Ciclos.CicloSituacao.Encerrado);
            c3.ProjetoId = projetoA;
            c3.DataFim = new DateTime(2026, 12, 1);
            c.BaseInstaladaCiclos.AddRange(c1, c2, c3, TestData.Ciclo(bu, ativos[2])); // o último sem Projeto
            c.Contratos.AddRange(new Contrato { BusinessUnitId = bu, ProjetoId = projetoA, NumeroContrato = "CT-A" },
                new Contrato { BusinessUnitId = bu, ProjetoId = projetoB, NumeroContrato = "CT-B" });
            var lojaA = Cliente.Create(bu, $"Loja A {TestData.Unique()}", null, "11222333000181", "Rua A", null, ClienteStatus.Ativo);
            var lojaSem = Cliente.Create(bu, $"Loja Sem {TestData.Unique()}", null, "11222333000181", "Rua B", null, ClienteStatus.Ativo);
            c.Clientes.AddRange(lojaA, lojaSem);
            await c.SaveChangesAsync(Ct);
            c.VinculosClientes.Add(VinculoCliente.Create(bu, lojaA.Id, projetoA, null, new DateTime(2026, 1, 1), null));
            return await c.SaveChangesAsync(Ct);
        });

        await using var scope = db.Scope(bu);
        var dashboard = scope.ServiceProvider.GetRequiredService<IDashboardRepository>();
        var doA = await dashboard.GetAsync(new DashboardFilter(bu, [projetoA], false, null, null, null, projetoA, null, null, null, null, null, null, null, null)
        {
            ProjetoAtivoId = projetoA,
        }, Ct);
        Assert.Equal((2, 1, 1, 1, 1, 1), (doA.TotalAtivos, doA.ProjetosAtivos, doA.ContratosAtivos, doA.ClientesAtivos, doA.CiclosAtivos, doA.CiclosEncerrados));
        var todos = await dashboard.GetAsync(new DashboardFilter(bu, null, false, null, null, null, null, null, null, null, null, null, null, null, null), Ct);
        Assert.Equal((3, 2, 2, 2, 3), (todos.TotalAtivos, todos.ProjetosAtivos, todos.ContratosAtivos, todos.ClientesAtivos, todos.CiclosAtivos));

        var ciclos = scope.ServiceProvider.GetRequiredService<ICicloRepository>();
        Assert.Equal([projetoA], (await ciclos.ListCiclosDosAtivosAsync([ativos[1]], bu, projetoA, Ct)).Select(c => c.ProjetoId!.Value));
        Assert.Equal(2, (await ciclos.ListCiclosDosAtivosAsync([ativos[1]], bu, null, Ct)).Count);

        var contratos = scope.ServiceProvider.GetRequiredService<IContratoRepository>();
        Assert.Equal(["CT-A (CONTRATO)"], (await contratos.LookupAsync(null, 20, null, null, [projetoA], Ct)).Select(l => l.Label));
    }

    [Fact]
    public async Task AJ_API_02_importacoes_e_itens_so_do_Projeto_ativo()
    {
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        var actor = await db.UserAsync();
        var (projetoA, projetoB) = await ProjetosAsync(db, bu);
        var (importA, importB, importRecusada) = await db.WithDbAsync(async c =>
        {
            IntegrationImport Import() => new() { BusinessUnitId = bu, FlowType = "ESCOPO_CONTRATADO", SourceSystem = "SQLTEST", ExternalId = TestData.Unique() };
            var a = await c.SaveAsync(Import());
            var b = await c.SaveAsync(Import());
            var recusada = await c.SaveAsync(Import());
            c.EscopoContratadoItens.AddRange(
                new EscopoContratadoItem { BusinessUnitId = bu, IntegrationImportId = a.Id, ProjetoId = projetoA, ExternalItemId = "IT-A" },
                new EscopoContratadoItem { BusinessUnitId = bu, IntegrationImportId = b.Id, ProjetoId = projetoB, ExternalItemId = "IT-B" },
                new EscopoContratadoItem { BusinessUnitId = bu, IntegrationImportId = recusada.Id, ExternalItemId = "IT-X" }); // item recusado, sem Projeto
            await c.SaveChangesAsync(Ct);
            return (a.Id, b.Id, recusada.Id);
        });

        async Task<(int[] Imports, string?[] Itens)> Query(OperationalScope operational)
        {
            await using var s = db.Scope(bu, actor, operational);
            var consultas = s.ServiceProvider.GetRequiredService<IntegracaoQueryService>();
            var imports = (await consultas.ListImportsAsync(new ImportListQuery(), Ct)).Value;
            var itens = (await consultas.ListEscopoItensAsync(new EscopoItemQuery(), Ct)).Value;
            return (imports.Data.Select(i => i.Id).Order().ToArray(), itens.Data.Select(i => i.ExternalItemId).Order().ToArray());
        }

        var comA = await Query(TestData.Global(actor, bu) with { ActiveProjectId = projetoA });
        Assert.Equal([importA], comA.Imports);
        Assert.Equal(["IT-A"], comA.Itens);
        var todos = await Query(TestData.Global(actor, bu));
        Assert.Equal([importA, importB, importRecusada], todos.Imports);
        Assert.Equal(["IT-A", "IT-B", "IT-X"], todos.Itens);
    }
}
