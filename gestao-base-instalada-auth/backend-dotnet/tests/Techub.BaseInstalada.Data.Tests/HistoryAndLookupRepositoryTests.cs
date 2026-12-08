using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Historico;
using Techub.BaseInstalada.Data.Repositories;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Filiais;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Data;
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Data.Tests;

/// <summary>
/// Consultas do histórico de alterações (HistoryService do Node) e do autocomplete de clientes, no provider InMemory:
/// filtros de BU e de excluídos como no Node, ordem e textos das chaves estrangeiras.
/// </summary>
public sealed class HistoryAndLookupRepositoryTests : IAsyncLifetime
{
    private readonly ServiceProvider _services;
    private readonly DateTime _now = new(2026, 11, 26, 10, 0, 0);
    private int _alfa, _excluido, _outraBu, _projeto, _projetoExcluido, _projetoOutraBu, _filial, _ana, _removido;

    public HistoryAndLookupRepositoryTests()
    {
        var database = $"history-tests-{Guid.NewGuid():N}";
        var services = new ServiceCollection();
        services.AddSingleton<IClock>(new FixedClock(_now));
        services.AddScoped<BusinessUnitContext>();
        services.AddScoped<ICurrentBusinessUnit>(sp => sp.GetRequiredService<BusinessUnitContext>());
        services.AddTechubDataInterceptors();
        services.AddDbContext<BaseInstaladaDbContext>((sp, o) => o.UseInMemoryDatabase(database).AddInterceptors(sp.TechubInterceptors()));
        services.AddScoped<ChangeHistoryRepository>();
        services.AddScoped<ClienteRepository>();
        _services = services.BuildServiceProvider();
    }

    private sealed class FixedClock(DateTime now) : IClock
    {
        public DateTime UtcNow => now.AddHours(3);
        public DateTime Now => now;
        public TimeSpan UtcOffset => TimeSpan.FromHours(-3);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().RunAsSystemProcess();
        var db = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();

        var alfa = Cliente.Create(1, "Alfa Comércio", "Alfa", "11222333000181", "Rua A", "T-1", null);
        var beta = Cliente.Create(1, "Beta Serviços", null, "12ABC34501DE35", "Rua B", "XPTO-9", null);
        var inativo = Cliente.Create(1, "Inativo Ltda", null, "11222333000181", "Rua I", null, "INATIVO");
        var excluido = Cliente.Create(1, "Excluído SA", null, "11222333000181", "Rua E", null, null);
        excluido.Inativar();
        excluido.MarkAsDeleted(_now); // excluído logicamente (a inativação anterior à CLI-06)
        var outraBu = Cliente.Create(2, "Outra BU", null, "11222333000181", "Rua O", null, null);
        db.Clientes.AddRange(alfa, beta, inativo, excluido, outraBu);
        var projeto = new Projeto { BusinessUnitId = 1, CodigoProjeto = "PRJ-1", NomeProjeto = "Projeto Um" };
        var projetoExcluido = new Projeto { BusinessUnitId = 1, CodigoProjeto = "PRJ-X", NomeProjeto = "Excluído", DeletedAt = _now };
        var projetoOutraBu = new Projeto { BusinessUnitId = 2, CodigoProjeto = "PRJ-2", NomeProjeto = "Da BU 2" };
        db.Projetos.AddRange(projeto, projetoExcluido, projetoOutraBu);
        var filial = new Filial { BusinessUnitId = 1, Codigo = "SP01", Nome = "São Paulo" };
        db.Filiais.Add(filial);
        var ana = new User { Name = "Ana", Email = "ana@x", Login = "ana" };
        var removido = new User { Name = "Fulano Saiu", Email = "f@x", Login = "f", DeletedAt = _now };
        db.Users.AddRange(ana, removido);
        await db.SaveChangesAsync(Ct);

        db.AuditLogs.AddRange(
            Log(alfa.Id, "criacao_cliente", ana.Id, new DateTime(2026, 11, 1, 9, 0, 0)),
            Log(alfa.Id, "edicao_cliente", removido.Id, new DateTime(2026, 11, 2, 9, 0, 0)),
            Log(alfa.Id, "edicao_cliente", 999, new DateTime(2026, 11, 2, 9, 0, 0)), // mesmo horário: id maior primeiro
            Log(alfa.Id, "edicao_cliente", ana.Id, new DateTime(2026, 11, 3, 9, 0, 0), result: "ERROR"), // falha: fora
            Log(alfa.Id, "remocao_vinculo_cliente_projeto", ana.Id, new DateTime(2026, 11, 4, 9, 0, 0), entity: "cliente_projetos"), // outra entidade
            Log(beta.Id, "edicao_cliente", ana.Id, new DateTime(2026, 11, 5, 9, 0, 0)));
        await db.SaveChangesAsync(Ct);

        (_alfa, _excluido, _outraBu, _projeto, _projetoExcluido, _projetoOutraBu, _filial, _ana, _removido) =
            (alfa.Id, excluido.Id, outraBu.Id, projeto.Id, projetoExcluido.Id, projetoOutraBu.Id, filial.Id, ana.Id, removido.Id);
    }

    private static AuditLog Log(int recordId, string action, int? actor, DateTime at, string result = "SUCCESS", string entity = "clientes") => new()
    {
        Entity = entity, RecordId = recordId, Action = action, ActorUserId = actor, Result = result, CreatedAt = at,
        NewValues = """{"status":"ATIVO"}""",
    };

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private AsyncServiceScope InBusinessUnit(int id)
    {
        var scope = _services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().Activate(id);
        return scope;
    }

    [Fact]
    public async Task Registro_da_BU_existe_mesmo_excluido_e_o_de_outra_BU_nao()
    {
        await using var scope = InBusinessUnit(1);
        var repository = scope.ServiceProvider.GetRequiredService<ChangeHistoryRepository>();

        Assert.True(await repository.RecordExistsAsync("clientes", _alfa, Ct));
        Assert.True(await repository.RecordExistsAsync("clientes", _excluido, Ct)); // o Node não filtra deleted_at
        Assert.False(await repository.RecordExistsAsync("clientes", _outraBu, Ct));
        Assert.False(await repository.RecordExistsAsync("clientes", 999_999, Ct));
        Assert.True(await repository.RecordExistsAsync("filiais", _filial, Ct)); // qualquer tabela mapeada
        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.RecordExistsAsync("tabela_inexistente", 1, Ct));
    }

    [Fact]
    public async Task Trilha_so_de_sucesso_da_entidade_mais_recente_primeiro_com_o_nome_de_quem_fez()
    {
        await using var scope = InBusinessUnit(1);
        var repository = scope.ServiceProvider.GetRequiredService<ChangeHistoryRepository>();

        var rows = await repository.ListAuditAsync("clientes", _alfa, 200, Ct);

        Assert.Equal(3, rows.Count);
        Assert.Equal([999, _removido, _ana], rows.Select(r => r.ActorUserId!.Value));
        Assert.Equal([null, "Fulano Saiu", "Ana"], rows.Select(r => r.ActorName)); // usuário excluído continua com o nome
        Assert.Single(await repository.ListAuditAsync("clientes", _alfa, 1, Ct));
    }

    [Fact]
    public async Task Textos_das_chaves_estrangeiras_sem_filtro_de_BU_nem_de_excluidos()
    {
        await using var scope = InBusinessUnit(1);
        var repository = scope.ServiceProvider.GetRequiredService<ChangeHistoryRepository>();

        var projetos = await repository.LoadLabelsAsync("projetos", [_projeto, _projetoExcluido, _projetoOutraBu, 999_999], Ct);
        var clientes = await repository.LoadLabelsAsync("clientes", [_alfa, _excluido], Ct);
        var filiais = await repository.LoadLabelsAsync("filiais", [_filial], Ct);

        Assert.Equal("PRJ-1 - Projeto Um", projetos[_projeto]);
        Assert.Equal("PRJ-X - Excluído", projetos[_projetoExcluido]);
        Assert.Equal("PRJ-2 - Da BU 2", projetos[_projetoOutraBu]);
        Assert.False(projetos.ContainsKey(999_999));
        Assert.Equal(["Alfa Comércio", "Excluído SA"], new[] { clientes[_alfa], clientes[_excluido] });
        Assert.Equal("SP01 - São Paulo", filiais[_filial]);
    }

    [Fact]
    public async Task Todas_as_tabelas_de_chave_estrangeira_tem_texto()
    {
        await using var scope = InBusinessUnit(1);
        var repository = scope.ServiceProvider.GetRequiredService<ChangeHistoryRepository>();

        foreach (var table in ChangeHistoryService.ForeignKeys.Values.Distinct())
            Assert.Empty(await repository.LoadLabelsAsync(table, [999_999], Ct));
        foreach (var resource in HistoryResources.All)
            Assert.False(await repository.RecordExistsAsync(resource.Table, 999_999, Ct));
    }

    [Fact]
    public async Task Lookup_de_clientes_so_ativos_da_BU_com_busca_ordem_e_limite()
    {
        await using var scope = InBusinessUnit(1);
        var repository = scope.ServiceProvider.GetRequiredService<ClienteRepository>();

        var all = await repository.LookupAsync(null, 20, Ct);
        var byCode = await repository.LookupAsync("XPTO", 20, Ct);
        var limited = await repository.LookupAsync(null, 1, Ct);

        Assert.Equal(["Alfa Comércio", "Beta Serviços"], all.Select(o => o.Label)); // sem inativo, excluído e outra BU
        var beta = Assert.Single(byCode);
        Assert.Equal(new Application.Clientes.ClienteLookupMeta(null, "12ABC34501DE35", "XPTO-9"), beta.Meta);
        Assert.Equal("Alfa Comércio", Assert.Single(limited).Label);
    }
}
