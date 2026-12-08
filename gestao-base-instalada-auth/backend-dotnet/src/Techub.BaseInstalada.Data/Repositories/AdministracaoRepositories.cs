using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Papeis;
using Techub.BaseInstalada.Application.UnidadesNegocio;
using Techub.BaseInstalada.Application.Usuarios;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>Perfis e permissões (RoleController do Node, que acessa o banco direto).</summary>
public sealed class PapelRepository(BaseInstaladaDbContext context) : IPapelRepository
{
    private static readonly string[] SoftDelete = [TechubDbContext.SoftDeleteFilter];

    public async Task<IReadOnlyList<RoleDto>> ListAsync(CancellationToken cancellationToken = default) =>
        // O Node não ordena (fica a ordem do MySQL); aqui pelo id.
        await context.Roles.AsNoTracking().OrderBy(r => r.Id).Select(r => new RoleDto(r.Id, r.Name, r.Description)).ToListAsync(cancellationToken);

    public Task<UniqueKeyHolder?> FindByNameAsync(string name, CancellationToken cancellationToken = default) =>
        context.Roles.IgnoreQueryFilters().Where(r => r.Name == name).OrderBy(r => r.Id)
            .Select(r => new UniqueKeyHolder(r.Id, r.DeletedAt != null)).FirstOrDefaultAsync(cancellationToken);

    public void Add(Role role) => context.Roles.Add(role);

    public async Task<IReadOnlyList<PermissionMatrixRow>> ListMatrixAsync(long? roleId, CancellationToken cancellationToken = default)
    {
        // Node de 30/11: sem perfil, só o catálogo (sem junção); com perfil, o LEFT JOIN nas linhas não excluídas daquele perfil
        // (os filtros globais de exclusão valem nas duas tabelas). Ordem do SELECT: módulo e id.
        if (roleId is null)
            return await context.Permissions.AsNoTracking().OrderBy(p => p.ModuleName).ThenBy(p => p.Id)
                .Select(p => new PermissionMatrixRow(p.Id, p.ModuleName, p.Description, null, null, null, null))
                .ToListAsync(cancellationToken);
        var rolePermissions = context.RolePermissions.Where(rp => rp.RoleId == roleId);
        return await (from p in context.Permissions
                      join rp in rolePermissions on p.Id equals rp.PermissionId into links
                      from rp in links.DefaultIfEmpty()
                      orderby p.ModuleName, p.Id, rp == null ? 0 : rp.Id
                      select new PermissionMatrixRow(p.Id, p.ModuleName, p.Description,
                          rp == null ? null : rp.CanCreate, rp == null ? null : rp.CanRead,
                          rp == null ? null : rp.CanUpdate, rp == null ? null : rp.CanDelete))
            .ToListAsync(cancellationToken);
    }

    public Task<bool> PermissionRowExistsAsync(int permissionId, CancellationToken cancellationToken = default) =>
        context.Permissions.IgnoreQueryFilters().AnyAsync(p => p.Id == permissionId, cancellationToken);

    public async Task RemoveRolePermissionsAsync(long roleId, CancellationToken cancellationToken = default) =>
        context.RolePermissions.RemoveRange(
            await context.RolePermissions.IgnoreQueryFilters().Where(rp => rp.RoleId == roleId).ToListAsync(cancellationToken));

    public void AddRolePermission(RolePermission rolePermission) => context.RolePermissions.Add(rolePermission);

    public Task<Role?> FindForUpdateAsync(long roleId, CancellationToken cancellationToken = default) =>
        context.Roles.FirstOrDefaultAsync(r => r.Id == roleId, cancellationToken);

    public Task<bool> HasAssignmentsAsync(long roleId, CancellationToken cancellationToken = default) =>
        context.UserBusinessUnits.AnyAsync(u => u.RoleId == roleId, cancellationToken);

    public async Task<IReadOnlyList<RoleUserDto>> ListUsersAsync(long roleId, CancellationToken cancellationToken = default) =>
        // Como o Node: vínculo e usuário não excluídos; a BU entra mesmo excluída (exclusão conferida à mão — ADR-017).
        await (from ubu in context.UserBusinessUnits.IgnoreQueryFilters(SoftDelete)
               join u in context.Users on ubu.UserId equals u.Id
               join bu in context.BusinessUnits on ubu.BusinessUnitId equals bu.Id
               where ubu.RoleId == roleId && ubu.DeletedAt == null && u.DeletedAt == null
               orderby u.Name, ubu.Id
               select new RoleUserDto(u.Id, u.Name, u.Email, u.Login, bu.Id, bu.Name, bu.Code))
            .ToListAsync(cancellationToken);
}

/// <summary>Business Units (BuController do Node e a rota pública inline).</summary>
public sealed class BusinessUnitRepository(BaseInstaladaDbContext context) : IBusinessUnitRepository
{
    public async Task<IReadOnlyList<BusinessUnitDto>> ListAsync(CancellationToken cancellationToken = default) =>
        await context.BusinessUnits.AsNoTracking().OrderBy(b => b.Id).Select(b => new BusinessUnitDto(b.Id, b.Name, b.Code)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PublicBusinessUnitDto>> ListPublicAsync(CancellationToken cancellationToken = default) =>
        await context.BusinessUnits.AsNoTracking().Where(b => b.Status == Domain.Acesso.EmpresaStatus.Ativa).OrderBy(b => b.Name).ThenBy(b => b.Id)
            .Select(b => new PublicBusinessUnitDto(b.Code, b.Name))
            .ToListAsync(cancellationToken);

    public Task<int?> FindActiveIdByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        context.BusinessUnits.Where(b => b.Code == code && b.Status == Domain.Acesso.EmpresaStatus.Ativa).OrderBy(b => b.Id)
            .Select(b => (int?)b.Id).FirstOrDefaultAsync(cancellationToken);
}

/// <summary>Consulta de <c>audit_logs</c> (AuditController do Node): sem filtro de BU; nomes dos usuários sem filtro de exclusão.</summary>
public sealed class AuditLogQueryRepository(BaseInstaladaDbContext context) : IAuditLogQueryRepository
{
    public async Task<(int Total, IReadOnlyList<AuditLog> Data)> ListAsync(AuditLogFilter filter, CancellationToken cancellationToken = default)
    {
        var query = context.AuditLogs.AsNoTracking();
        if (filter.FilterByActor)
        {
            var actor = filter.ActorUserId is { } key && key is >= int.MinValue and <= int.MaxValue ? (int?)key : null;
            query = actor is { } id ? query.Where(a => a.ActorUserId == id) : query.Where(_ => false);
        }
        if (filter.Action is { } action)
        {
            var pattern = $"%{action}%"; // como o Node: sem escapar % e _
            query = query.Where(a => EF.Functions.Like(a.Action, pattern));
        }
        if (filter.From is { } from) query = query.Where(a => a.CreatedAt >= from);
        if (filter.To is { } to) query = query.Where(a => a.CreatedAt <= to);

        var total = await query.CountAsync(cancellationToken);
        if (filter.Skip is null) return (total, []);
        IQueryable<AuditLog> page = query.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).Skip(filter.Skip.Value);
        if (filter.Take is { } take) page = page.Take(take);
        return (total, await page.ToListAsync(cancellationToken));
    }

    public async Task<IReadOnlyDictionary<int, string>> UserNamesAsync(IReadOnlyCollection<int> userIds, CancellationToken cancellationToken = default) =>
        await context.Users.IgnoreQueryFilters().AsNoTracking().Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Name, cancellationToken);
}
