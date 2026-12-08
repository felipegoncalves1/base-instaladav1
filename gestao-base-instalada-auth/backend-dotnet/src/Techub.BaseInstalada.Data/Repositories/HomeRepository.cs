using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Home;
using Techub.BaseInstalada.Domain.Ciclos;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Contagens e listas da tela Início (HomeService do Node). BU e exclusão lógica conferidas à mão em cada consulta, como no Node
/// (o ativo sem ciclo olha os ciclos de qualquer BU; os usuários pendentes são de todas as BUs).
/// </summary>
public sealed class HomeRepository(BaseInstaladaDbContext context) : IHomeRepository
{
    public Task<int> CountUserBusinessUnitsAsync(int userId, CancellationToken cancellationToken = default) =>
        context.UserBusinessUnits.IgnoreQueryFilters().CountAsync(u => u.UserId == userId && u.DeletedAt == null, cancellationToken);

    public Task<string?> FindBusinessUnitNameAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
        context.BusinessUnits.IgnoreQueryFilters().Where(b => b.Id == businessUnitId && b.DeletedAt == null).Select(b => b.Name).FirstOrDefaultAsync(cancellationToken);

    public Task<string?> FindRoleNameAsync(long roleId, CancellationToken cancellationToken = default) =>
        context.Roles.IgnoreQueryFilters().Where(r => r.Id == roleId && r.DeletedAt == null).Select(r => r.Name).FirstOrDefaultAsync(cancellationToken);

    public Task<int> CountPendingUsersAsync(CancellationToken cancellationToken = default) =>
        context.Users.IgnoreQueryFilters().CountAsync(u => u.Status == "PENDENTE" && u.DeletedAt == null, cancellationToken);

    public Task<int> CountCiclosAtivosAsync(int businessUnitId, IReadOnlyCollection<string> statuses, bool onlyWithoutMonitoring,
        IReadOnlyCollection<int>? projetoIds, CancellationToken cancellationToken = default)
    {
        var lista = statuses.ToList();
        var query = context.BaseInstaladaCiclos.IgnoreQueryFilters()
            .Where(c => c.BusinessUnitId == businessUnitId && c.DeletedAt == null && c.Situacao == CicloSituacao.Ativo && lista.Contains(c.Status));
        if (onlyWithoutMonitoring) query = query.Where(c => !c.Monitoramento);
        if (projetoIds is { Count: 0 }) return Task.FromResult(0); // whereRaw('1 = 0')
        if (projetoIds is not null)
        {
            var ids = projetoIds.ToList();
            query = query.Where(c => c.ProjetoId == null || ids.Contains(c.ProjetoId.Value)); // whereIn(...).orWhereNull(...)
        }
        return query.CountAsync(cancellationToken);
    }

    public Task<int> CountAtivosSemCicloAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
        context.Ativos.IgnoreQueryFilters()
            .Where(a => a.BusinessUnitId == businessUnitId && a.Status == "ATIVO" && a.DeletedAt == null)
            .CountAsync(a => !context.BaseInstaladaCiclos.IgnoreQueryFilters()
                .Any(c => c.AtivoId == a.Id && c.Situacao == CicloSituacao.Ativo && c.DeletedAt == null), cancellationToken);

    public Task<int> CountContratosVencendoAsync(int businessUnitId, DateTime hoje, DateTime limite, CancellationToken cancellationToken = default) =>
        context.Contratos.IgnoreQueryFilters()
            .CountAsync(c => c.BusinessUnitId == businessUnitId && c.Status == "ATIVO" && c.DeletedAt == null && c.DataFim != null
                             && c.DataFim > hoje && c.DataFim <= limite, cancellationToken);

    public async Task<IReadOnlyList<HomeProjetoDto>> ListProjetosAsync(int businessUnitId, bool onlyAtivos, IReadOnlyCollection<int>? ids, int? limit,
        CancellationToken cancellationToken = default)
    {
        var query = context.Projetos.IgnoreQueryFilters().AsNoTracking().Where(p => p.BusinessUnitId == businessUnitId && p.DeletedAt == null);
        if (onlyAtivos) query = query.Where(p => p.Status == "ATIVO");
        if (ids is not null)
        {
            var lista = ids.ToList();
            query = query.Where(p => lista.Contains(p.Id));
        }
        var ordered = query.OrderBy(p => p.NomeProjeto).ThenBy(p => p.Id).Select(p => new HomeProjetoDto(p.Id, p.CodigoProjeto, p.NomeProjeto, p.Status));
        return await (limit is { } max ? ordered.Take(max) : ordered).ToListAsync(cancellationToken);
    }
}
