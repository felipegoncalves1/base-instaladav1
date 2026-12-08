using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Acesso;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Empresa dona de um registro, sem os filtros globais (CTX-06): exceção conferida pelos testes de isolamento — serve só para registrar a violação
/// de isolamento da rota por identificador que respondeu 404, e não devolve o registro.
/// </summary>
public sealed class IsolamentoRepository(BaseInstaladaDbContext context) : IIsolamentoRepository
{
    private static readonly MethodInfo FindInt = typeof(IsolamentoRepository).GetMethod(nameof(FindAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;
    private static readonly MethodInfo FindNullable =
        typeof(IsolamentoRepository).GetMethod(nameof(FindNullableAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    public Task<int?> FindBusinessUnitIdAsync(Type entityType, int id, CancellationToken cancellationToken = default)
    {
        var property = context.Model.FindEntityType(entityType)?.FindProperty("BusinessUnitId")
                       ?? throw new InvalidOperationException($"{entityType.Name} não tem business_unit_id.");
        var method = (property.ClrType == typeof(int) ? FindInt : FindNullable).MakeGenericMethod(entityType);
        return (Task<int?>)method.Invoke(this, [id, cancellationToken])!;
    }

    private async Task<int?> FindAsync<T>(int id, CancellationToken cancellationToken) where T : class =>
        await context.Set<T>().IgnoreQueryFilters().AsNoTracking()
            .Where(e => EF.Property<int>(e, "Id") == id)
            .Select(e => (int?)EF.Property<int>(e, "BusinessUnitId"))
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<int?> FindNullableAsync<T>(int id, CancellationToken cancellationToken) where T : class =>
        await context.Set<T>().IgnoreQueryFilters().AsNoTracking()
            .Where(e => EF.Property<int>(e, "Id") == id)
            .Select(e => EF.Property<int?>(e, "BusinessUnitId"))
            .FirstOrDefaultAsync(cancellationToken);
}
