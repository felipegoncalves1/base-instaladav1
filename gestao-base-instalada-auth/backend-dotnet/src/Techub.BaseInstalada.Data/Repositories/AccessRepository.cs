using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>Consultas de acesso (UserService/OperationalScopeService/authMiddleware do Node).</summary>
public sealed class AccessRepository(BaseInstaladaDbContext context) : IAccessRepository
{
    private static readonly string[] SoftDelete = [TechubDbContext.SoftDeleteFilter];
    private static readonly string[] BusinessUnit = [TechubDbContext.BusinessUnitFilter];

    public Task<User?> FindUserAsync(int userId, CancellationToken cancellationToken = default) =>
        context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

    public async Task<IReadOnlyList<UserBusinessUnitDto>> ListAssignmentsAsync(int userId, CancellationToken cancellationToken = default) =>
        await (from ubu in context.UserBusinessUnits
               join bu in context.BusinessUnits on ubu.BusinessUnitId equals bu.Id
               join r in context.Roles on ubu.RoleId equals r.Id
               where ubu.UserId == userId
               orderby bu.Name
               select new UserBusinessUnitDto(bu.Id, bu.Name, bu.Code, r.Id, r.Name, bu.Status))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BusinessUnitRefDto>> ListBusinessUnitsAsync(CancellationToken cancellationToken = default) =>
        await context.BusinessUnits.AsNoTracking().OrderBy(b => b.Name).ThenBy(b => b.Id)
            .Select(b => new BusinessUnitRefDto(b.Id, b.Name, b.Code, b.Status))
            .ToListAsync(cancellationToken);

    public Task<string?> FindBusinessUnitStatusAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
        context.BusinessUnits.Where(b => b.Id == businessUnitId).Select(b => b.Status).FirstOrDefaultAsync(cancellationToken);

    public Task<bool> IsGlobalAdminAsync(int userId, CancellationToken cancellationToken = default) =>
        context.Users.AnyAsync(u => u.Id == userId && u.IsGlobalAdmin, cancellationToken);

    public async Task<IReadOnlyList<EffectivePermissionDto>> ListAllPermissionsAsync(CancellationToken cancellationToken = default) =>
        await context.Permissions.AsNoTracking().OrderBy(p => p.ModuleName)
            .Select(p => new EffectivePermissionDto(p.ModuleName, p.Description == "" ? null : p.Description, true, true, true, true))
            .ToListAsync(cancellationToken);

    public async Task<long?> FindActiveAssignmentRoleAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default) =>
        await (from ubu in context.UserBusinessUnits
               join bu in context.BusinessUnits on ubu.BusinessUnitId equals bu.Id
               join r in context.Roles on ubu.RoleId equals r.Id
               where ubu.UserId == userId && ubu.BusinessUnitId == businessUnitId
               orderby ubu.Id
               select (long?)ubu.RoleId)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<EffectivePermissionDto>> ListRolePermissionsAsync(long roleId, bool onlyActiveRolePermissions,
        CancellationToken cancellationToken = default)
    {
        // LEFT JOIN como no Node: todo módulo aparece; sem linha do perfil, todas as flags false.
        var rolePermissions = context.RolePermissions.IgnoreQueryFilters(SoftDelete)
            .Where(rp => rp.RoleId == roleId && (!onlyActiveRolePermissions || rp.DeletedAt == null));
        return await (from p in context.Permissions
                      join rp in rolePermissions on p.Id equals rp.PermissionId into links
                      from rp in links.DefaultIfEmpty()
                      orderby p.ModuleName
                      select new EffectivePermissionDto(
                          p.ModuleName,
                          p.Description == "" ? null : p.Description,
                          rp != null && rp.CanCreate,
                          rp != null && rp.CanRead,
                          rp != null && rp.CanUpdate,
                          rp != null && rp.CanDelete))
            .ToListAsync(cancellationToken);
    }

    public Task<bool> HasGlobalBuAccessAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default) =>
        context.UserProjectAccesses.AnyAsync(a => a.UserId == userId && a.BusinessUnitId == businessUnitId
                                                  && a.AccessType == AccessModes.GlobalBu && a.Ativo, cancellationToken);

    public async Task<(bool HasRestrictedEntries, IReadOnlyList<int> AllowedProjectIds)> GetRestrictedProjectAccessAsync(int userId,
        int businessUnitId, CancellationToken cancellationToken = default)
    {
        var restricted = context.UserProjectAccesses.Where(a => a.UserId == userId && a.BusinessUnitId == businessUnitId
                                                                && a.AccessType == AccessModes.ProjectRestricted && a.Ativo);
        var hasEntries = await restricted.AnyAsync(cancellationToken);
        // A BU vem do parâmetro (a requisição ainda não ativou a BU no filtro global): o filtro de BU é trocado pela cláusula explícita.
        var allowed = await (from a in restricted
                             join p in context.Projetos.IgnoreQueryFilters(BusinessUnit) on a.ProjetoId equals p.Id
                             where p.BusinessUnitId == businessUnitId // em qualquer situação (B04: os dados do Projeto Inativo/Bloqueado ficam em "Todos os Projetos")
                             select p.Id)
            .Distinct()
            .OrderBy(id => id)
            .ToListAsync(cancellationToken);
        return (hasEntries, allowed);
    }

    public Task<bool> BusinessUnitExistsAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
        context.BusinessUnits.AnyAsync(b => b.Id == businessUnitId, cancellationToken);

    public Task<string?> GetSystemConfigAsync(string key, CancellationToken cancellationToken = default) =>
        context.SystemConfigs.Where(c => c.ConfigKey == key).OrderBy(c => c.Id).Select(c => c.ConfigValue).FirstOrDefaultAsync(cancellationToken);

    public Task<UserPreference?> FindPreferencesAsync(int userId, CancellationToken cancellationToken = default) =>
        context.UserPreferences.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

    public Task<string?> FindPhotoVersionAsync(int userId, CancellationToken cancellationToken = default) =>
        context.UserProfilePhotos.Where(p => p.UserId == userId).Select(p => p.Version).FirstOrDefaultAsync(cancellationToken);

    // Rotas administrativas: só vínculos ativos (filtros globais de exclusão lógica valendo) — correção de segurança do ADR-022. A passagem
    // do perfil Administrador sem empresa (HasRoleInAnyBusinessUnitAsync) saiu no bloco B01 (AJ-USR-01).
    public Task<int?> FindPermissionIdAsync(string moduleName, CancellationToken cancellationToken = default) =>
        // Node de 30/11 (authorizePermission): só a permissão não excluída.
        context.Permissions.IgnoreQueryFilters().Where(p => p.ModuleName == moduleName && p.DeletedAt == null).OrderBy(p => p.Id)
            .Select(p => (int?)p.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<RolePermission?> FindRolePermissionAsync(long roleId, int permissionId, CancellationToken cancellationToken = default) =>
        context.RolePermissions.AsNoTracking().Where(rp => rp.RoleId == roleId && rp.PermissionId == permissionId)
            .OrderBy(rp => rp.Id).FirstOrDefaultAsync(cancellationToken);
}
