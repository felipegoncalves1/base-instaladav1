using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Usuarios;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Administração de usuários e acessos (UserService/UserAccessService/UserController do Node). As tabelas de acesso não têm filtro de BU;
/// os projetos têm, e aqui a BU vem da rota ou do corpo: o filtro de BU é trocado pela cláusula explícita (a exclusão lógica continua).
/// </summary>
public sealed class UsuarioRepository(BaseInstaladaDbContext context) : IUsuarioRepository
{
    private static readonly string[] BusinessUnitFilter = [TechubDbContext.BusinessUnitFilter];

    private IQueryable<Projeto> ProjetosDeQualquerBu => context.Projetos.IgnoreQueryFilters(BusinessUnitFilter);

    public async Task<(int Total, IReadOnlyList<UserListItemDto> Data)> ListAsync(string? status, string? search, int? skip, int take,
        CancellationToken cancellationToken = default)
    {
        var query = context.Users.AsNoTracking();
        if (status is not null) query = query.Where(u => u.Status == status);
        if (search is not null)
        {
            var pattern = $"%{search}%"; // como o Node: sem escapar % e _
            query = query.Where(u => EF.Functions.Like(u.Name, pattern) || EF.Functions.Like(u.Email, pattern) || EF.Functions.Like(u.Login, pattern));
        }
        var total = await query.CountAsync(cancellationToken);
        if (skip is null) return (total, []);
        // Ordem estável entre as páginas: pelo id, como o Node de 30/11.
        var data = await query.OrderBy(u => u.Id).Skip(skip.Value).Take(take)
            .Select(u => new UserListItemDto(u.Id, u.Name, u.Email, u.Login, u.AuthType, u.Status, u.Department, u.Position, u.CreatedAt))
            .ToListAsync(cancellationToken);
        return (total, data);
    }

    public Task<User?> FindForUpdateAsync(int userId, CancellationToken cancellationToken = default) =>
        context.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

    public async Task<UniqueKeyHolder?> FindIdentityHolderAsync(string field, string value, int? exceptUserId,
        CancellationToken cancellationToken = default)
    {
        // Tabela inteira (os índices únicos de e-mail e login valem também para os excluídos).
        var query = context.Users.IgnoreQueryFilters().Where(u => u.Id != exceptUserId);
        query = field == "email" ? query.Where(u => u.Email == value) : query.Where(u => u.Login == value);
        return await query.OrderBy(u => u.Id).Select(u => new UniqueKeyHolder(u.Id, u.DeletedAt != null)).FirstOrDefaultAsync(cancellationToken);
    }

    public Task<BusinessUnit?> FindActiveBusinessUnitAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
        context.BusinessUnits.AsNoTracking().FirstOrDefaultAsync(b => b.Id == businessUnitId, cancellationToken);

    public Task<bool> ActiveRoleExistsAsync(long roleId, CancellationToken cancellationToken = default) =>
        context.Roles.AnyAsync(r => r.Id == roleId, cancellationToken);

    public Task<Projeto?> FindActiveProjetoAsync(int projetoId, CancellationToken cancellationToken = default) =>
        ProjetosDeQualquerBu.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projetoId, cancellationToken);

    public Task<UserBusinessUnit?> FindActiveAssignmentAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default) =>
        context.UserBusinessUnits.OrderBy(u => u.Id).FirstOrDefaultAsync(u => u.UserId == userId && u.BusinessUnitId == businessUnitId, cancellationToken);

    public async Task<IReadOnlyList<UserBusinessUnit>> ListActiveAssignmentsAsync(int userId, CancellationToken cancellationToken = default) =>
        await context.UserBusinessUnits.Where(u => u.UserId == userId).OrderBy(u => u.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AccessAssignmentRow>> ListAccessAssignmentsAsync(int userId, CancellationToken cancellationToken = default) =>
        await (from ubu in context.UserBusinessUnits
               join bu in context.BusinessUnits on ubu.BusinessUnitId equals bu.Id
               join r in context.Roles on ubu.RoleId equals r.Id
               where ubu.UserId == userId
               orderby bu.Name, ubu.Id
               select new AccessAssignmentRow(bu.Id, bu.Name, r.Id, r.Name))
            .ToListAsync(cancellationToken);

    public Task<bool> HasGlobalAccessAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default) =>
        context.UserProjectAccesses.AnyAsync(a => a.UserId == userId && a.BusinessUnitId == businessUnitId
                                                  && a.AccessType == AccessModes.GlobalBu && a.Ativo, cancellationToken);

    public Task<int> CountRestrictedEntriesAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default) =>
        context.UserProjectAccesses.CountAsync(a => a.UserId == userId && a.BusinessUnitId == businessUnitId
                                                    && a.AccessType == AccessModes.ProjectRestricted && a.Ativo, cancellationToken);

    public async Task<IReadOnlyList<ProjectInfoDto>> ListRestrictedProjectsAsync(int userId, int businessUnitId,
        CancellationToken cancellationToken = default) =>
        // Como o getBuAccessDetails do Node: sem conferir a BU nem a situação do projeto (o escopo operacional confere).
        await (from upa in context.UserProjectAccesses
               join p in ProjetosDeQualquerBu on upa.ProjetoId equals p.Id
               where upa.UserId == userId && upa.BusinessUnitId == businessUnitId && upa.AccessType == AccessModes.ProjectRestricted && upa.Ativo
               orderby p.NomeProjeto, p.Id
               select new ProjectInfoDto(p.Id, p.CodigoProjeto, p.NomeProjeto))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<UserProjectAccess>> ListActiveProjectAccessAsync(int userId, int businessUnitId,
        CancellationToken cancellationToken = default) =>
        await context.UserProjectAccesses.Where(a => a.UserId == userId && a.BusinessUnitId == businessUnitId && a.Ativo)
            .OrderBy(a => a.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<UserProjectAccess>> ListUndeletedProjectAccessAsync(int userId, CancellationToken cancellationToken = default) =>
        await context.UserProjectAccesses.Where(a => a.UserId == userId).OrderBy(a => a.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RoleOptionDto>> ListRolesAsync(CancellationToken cancellationToken = default) =>
        await context.Roles.AsNoTracking().OrderBy(r => r.Name).ThenBy(r => r.Id).Select(r => new RoleOptionDto(r.Id, r.Name))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BusinessUnitOptionDto>> ListBusinessUnitsAsync(CancellationToken cancellationToken = default) =>
        await context.BusinessUnits.AsNoTracking().OrderBy(b => b.Name).ThenBy(b => b.Id).Select(b => new BusinessUnitOptionDto(b.Id, b.Name, b.Code))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ProjectInfoDto>> ListProjectsByBusinessUnitAsync(int businessUnitId, string? search,
        CancellationToken cancellationToken = default)
    {
        var query = ProjetosDeQualquerBu.AsNoTracking().Where(p => p.BusinessUnitId == businessUnitId && p.Status == "ATIVO");
        if (search is not null)
        {
            var pattern = $"%{search}%";
            query = query.Where(p => EF.Functions.Like(p.NomeProjeto, pattern) || EF.Functions.Like(p.CodigoProjeto, pattern));
        }
        return await query.OrderBy(p => p.NomeProjeto).ThenBy(p => p.Id).Take(50)
            .Select(p => new ProjectInfoDto(p.Id, p.CodigoProjeto, p.NomeProjeto)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RefreshToken>> ListRefreshTokensAsync(int userId, CancellationToken cancellationToken = default) =>
        await context.RefreshTokens.Where(t => t.UserId == userId).ToListAsync(cancellationToken);

    public void AddUser(User user) => context.Users.Add(user);

    public void AddAssignment(UserBusinessUnit assignment) => context.UserBusinessUnits.Add(assignment);

    public void AddProjectAccess(UserProjectAccess access) => context.UserProjectAccesses.Add(access);

    public void RemoveRefreshTokens(IEnumerable<RefreshToken> tokens) => context.RefreshTokens.RemoveRange(tokens);

    public void AddAuditLog(AuditLog row) => context.AuditLogs.Add(row);

    public Task<int> CountActiveGlobalAdminsAsync(int? exceptUserId, CancellationToken cancellationToken = default) =>
        context.Users.CountAsync(u => u.IsGlobalAdmin && u.Status == UserStatus.Ativo && (exceptUserId == null || u.Id != exceptUserId), cancellationToken);

    public async Task<IReadOnlyList<VinculoSemAbrangenciaDto>> ListVinculosSemAbrangenciaAsync(int? businessUnitId, CancellationToken cancellationToken = default) =>
        // Filtros globais de exclusão lógica valendo em user_business_units, users, business_units, roles, user_project_access e projetos.
        await (from ubu in context.UserBusinessUnits
               join u in context.Users on ubu.UserId equals u.Id
               join bu in context.BusinessUnits on ubu.BusinessUnitId equals bu.Id
               join r in context.Roles on ubu.RoleId equals r.Id
               where (businessUnitId == null || ubu.BusinessUnitId == businessUnitId)
                     && !context.UserProjectAccesses.Any(a => a.UserId == ubu.UserId && a.BusinessUnitId == ubu.BusinessUnitId && a.Ativo
                                                              && (a.AccessType == AccessModes.GlobalBu
                                                                  || (a.AccessType == AccessModes.ProjectRestricted && a.ProjetoId != null)))
               orderby bu.Name, u.Name, ubu.Id
               select new VinculoSemAbrangenciaDto(u.Id, u.Name, u.Login, u.Status, bu.Id, bu.Code, bu.Name, r.Id, r.Name))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AdministradorSemPrivilegioDto>> ListAdministradoresSemPrivilegioAsync(CancellationToken cancellationToken = default)
    {
        // Filtros globais de exclusão lógica valendo em users, user_business_units, business_units e roles (só o vínculo ativo conta).
        var rows = await (from ubu in context.UserBusinessUnits
                          join u in context.Users on ubu.UserId equals u.Id
                          join bu in context.BusinessUnits on ubu.BusinessUnitId equals bu.Id
                          join r in context.Roles on ubu.RoleId equals r.Id
                          where r.Name == PermissionService.AdministratorRole && !u.IsGlobalAdmin
                          select new { u.Id, u.Name, u.Login, u.Email, u.Status, BuId = bu.Id, bu.Code, BuName = bu.Name })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(r => r.Id)
            .Select(g => new AdministradorSemPrivilegioDto(g.Key, g.First().Name, g.First().Login, g.First().Email, g.First().Status,
                g.GroupBy(x => x.BuId).Select(b => new EmpresaRefDto(b.Key, b.First().Code, b.First().BuName)).OrderBy(e => e.Name, StringComparer.CurrentCulture).ToList()))
            .OrderBy(a => a.Name, StringComparer.CurrentCulture).ThenBy(a => a.UserId)
            .ToList();
    }
}
