using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Data.Repositories;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.Core.Application.Abstractions;
using Techub.Core.Data;
using Techub.Core.Domain.Exceptions;
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Data.Tests;

/// <summary>Filtros globais (BU e exclusão lógica) e interceptors (BU, datas) sobre o provider InMemory.</summary>
public sealed class FiltersAndInterceptorsTests : IAsyncLifetime
{
    private readonly ServiceProvider _services;
    private readonly DateTime _now = new(2026, 11, 26, 10, 0, 0);

    public FiltersAndInterceptorsTests()
    {
        var database = $"data-tests-{Guid.NewGuid():N}";
        var services = new ServiceCollection();
        services.AddSingleton<IClock>(new FixedClock(_now));
        services.AddScoped<BusinessUnitContext>();
        services.AddScoped<ICurrentBusinessUnit>(sp => sp.GetRequiredService<BusinessUnitContext>());
        services.AddTechubDataInterceptors();
        services.AddDbContext<BaseInstaladaDbContext>((sp, o) => o.UseInMemoryDatabase(database).AddInterceptors(sp.TechubInterceptors()));
        services.AddScoped<IUnitOfWork, UnitOfWork<BaseInstaladaDbContext>>();
        services.AddScoped<ClienteRepository>();
        _services = services.BuildServiceProvider();
    }

    private sealed class FixedClock(DateTime now) : IClock
    {
        public DateTime UtcNow => now.AddHours(3);
        public DateTime Now => now;
        public TimeSpan UtcOffset => TimeSpan.FromHours(-3);
    }

    public async ValueTask InitializeAsync()
    {
        await using var scope = System();
        var db = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
        db.BusinessUnits.AddRange(new BusinessUnit { Name = "BU 1", Code = "BU1" }, new BusinessUnit { Name = "BU 2", Code = "BU2" });
        db.Clientes.AddRange(
            Cliente.Create(1, "Alfa Comércio", null, "11222333000181", "Rua A", "T-1", null),
            Cliente.Create(1, "Beta Serviços", "Beta", "12ABC34501DE35", "Rua B", null, null),
            Cliente.Create(2, "Gama da Outra BU", null, "11222333000181", "Rua A", null, null));
        var excluido = Cliente.Create(1, "Delta Excluído", null, "11222333000181", "Rua D", null, null);
        excluido.Inativar();
        excluido.MarkAsDeleted(_now); // excluído logicamente (a inativação anterior à CLI-06)
        db.Clientes.Add(excluido);
        await db.SaveChangesAsync();
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private AsyncServiceScope System()
    {
        var scope = _services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().RunAsSystemProcess();
        return scope;
    }

    private AsyncServiceScope InBusinessUnit(int? id)
    {
        var scope = _services.CreateAsyncScope();
        if (id is { } bu) scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().Activate(bu);
        return scope;
    }

    [Fact]
    public async Task Consulta_ve_so_a_BU_ativa_e_sem_os_excluidos()
    {
        await using var scope = InBusinessUnit(1);
        var db = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();

        var nomes = await db.Clientes.Select(c => c.RazaoSocial).OrderBy(n => n).ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Alfa Comércio", "Beta Serviços"], nomes);
        Assert.Equal(3, await db.Clientes.IgnoreQueryFilters([TechubDbContext.SoftDeleteFilter]).CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(4, await db.Clientes.IgnoreQueryFilters().CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Sem_BU_ativa_nenhum_dado_de_BU_aparece()
    {
        await using var scope = InBusinessUnit(null);
        var db = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
        Assert.Empty(await db.Clientes.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, await db.BusinessUnits.CountAsync(TestContext.Current.CancellationToken)); // tabela sem BU: sem filtro de BU
    }

    [Fact]
    public async Task Inclusao_recebe_a_BU_ativa_e_as_datas_do_relogio()
    {
        await using var scope = InBusinessUnit(2);
        var db = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
        var cliente = Cliente.Create(0, "Novo", null, "11222333000181", "Rua N", null, null);
        db.Clientes.Add(cliente);

        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, cliente.BusinessUnitId);
        Assert.Equal(_now, cliente.CreatedAt);
        Assert.Equal(_now, cliente.UpdatedAt);
    }

    [Fact]
    public async Task Gravar_registro_de_outra_BU_e_violacao_de_isolamento()
    {
        await using var scope = InBusinessUnit(1);
        var db = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
        db.Clientes.Add(Cliente.Create(2, "Invasor", null, "11222333000181", "Rua X", null, null));

        await Assert.ThrowsAsync<BusinessUnitIsolationException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Gravacao_em_outra_BU_so_com_a_liberacao_da_operacao_e_so_enquanto_ela_dura()
    {
        // Bloco B05 (CAT-03): a réplica do catálogo libera a gravação na empresa de destino já conferida, só durante a operação.
        await using var scope = InBusinessUnit(1);
        var context = scope.ServiceProvider.GetRequiredService<BusinessUnitContext>();
        var db = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();

        Assert.False(context.IsWriteGranted(2));
        using (context.GrantWrite(2))
        {
            Assert.True(context.IsWriteGranted(2));
            Assert.False(context.IsWriteGranted(3));
            db.Fabricantes.Add(new Domain.Cadastros.Fabricante { BusinessUnitId = 2, Nome = "Réplica" });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            Assert.Equal(1, context.Id); // a empresa ativa e o filtro das consultas não mudam
            Assert.Empty(await db.Fabricantes.ToListAsync(TestContext.Current.CancellationToken));
        }
        Assert.False(context.IsWriteGranted(2));

        db.Fabricantes.Add(new Domain.Cadastros.Fabricante { BusinessUnitId = 2, Nome = "Fora da operação" });
        await Assert.ThrowsAsync<BusinessUnitIsolationException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        db.ChangeTracker.Clear();
        db.Fabricantes.Add(new Domain.Cadastros.Fabricante { BusinessUnitId = 3, Nome = "Outra empresa" });
        using (context.GrantWrite(2))
            await Assert.ThrowsAsync<BusinessUnitIsolationException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Repositorio_lista_com_busca_paginacao_e_ordenacao()
    {
        await using var scope = InBusinessUnit(1);
        var repository = scope.ServiceProvider.GetRequiredService<ClienteRepository>();

        var (items, total) = await repository.ListAsync(new ClienteListFilter([new ClienteBuscaPalavra("beta", "BETA")], null, null, null, null, null, "razao_social", 0, 10),
            TestContext.Current.CancellationToken);
        var (all, totalAll) = await repository.ListAsync(new ClienteListFilter([], null, "12ABC", null, null, null, "cnpj", 0, 1),
            TestContext.Current.CancellationToken);

        Assert.Equal(1, total);
        Assert.Equal("Beta Serviços", Assert.Single(items).RazaoSocial);
        Assert.Equal(1, totalAll);
        Assert.Equal("12ABC34501DE35", Assert.Single(all).Cnpj);
    }

    [Fact]
    public async Task Alteracao_atualiza_updated_at()
    {
        await using var scope = InBusinessUnit(1);
        var db = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
        var cliente = await db.Clientes.FirstAsync(TestContext.Current.CancellationToken);
        cliente.CreatedAt = cliente.UpdatedAt = new DateTime(2020, 1, 1);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        cliente.RazaoSocial = "Alterado";
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(_now, cliente.UpdatedAt);
    }
}
