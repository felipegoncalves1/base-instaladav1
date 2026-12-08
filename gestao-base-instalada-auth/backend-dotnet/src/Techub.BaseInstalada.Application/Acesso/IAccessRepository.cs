using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Application.Acesso;

/// <summary>Consultas de acesso: usuário, vínculos com BUs, perfis, permissões, acesso por projeto e configurações.</summary>
public interface IAccessRepository
{
    /// <summary>Usuário não excluído (com qualquer status).</summary>
    Task<User?> FindUserAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Vínculos ativos (vínculo, BU e perfil não excluídos), ordenados pelo nome da BU (getUserAssignments), com a situação da empresa
    /// (<see cref="UserBusinessUnitDto.BusinessUnitStatus"/>, fora do JSON).
    /// </summary>
    Task<IReadOnlyList<UserBusinessUnitDto>> ListAssignmentsAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Todas as empresas não excluídas (id, nome, código e situação), pelo nome.</summary>
    Task<IReadOnlyList<BusinessUnitRefDto>> ListBusinessUnitsAsync(CancellationToken cancellationToken = default);

    /// <summary>Situação da empresa não excluída; nulo = não existe ou excluída.</summary>
    Task<string?> FindBusinessUnitStatusAsync(int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>O usuário (não excluído) tem o privilégio de administrador global?</summary>
    Task<bool> IsGlobalAdminAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Todos os módulos não excluídos do catálogo com todas as ações (o privilégio de administrador global), pelo nome do módulo.</summary>
    Task<IReadOnlyList<EffectivePermissionDto>> ListAllPermissionsAsync(CancellationToken cancellationToken = default);

    /// <summary>Perfil do vínculo ativo do usuário na BU (getActiveAssignment do OperationalScopeService).</summary>
    Task<long?> FindActiveAssignmentRoleAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Todas as permissões (módulos não excluídos) com as flags do perfil, por nome do módulo. Com
    /// <paramref name="onlyActiveRolePermissions"/>, ignora as linhas de role_permissions excluídas (regra do escopo operacional).
    /// </summary>
    Task<IReadOnlyList<EffectivePermissionDto>> ListRolePermissionsAsync(long roleId, bool onlyActiveRolePermissions,
        CancellationToken cancellationToken = default);

    /// <summary>Acesso GLOBAL_BU ativo do usuário na BU.</summary>
    Task<bool> HasGlobalBuAccessAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Acesso PROJECT_RESTRICTED: se há entradas ativas e os projetos ativos permitidos (ordenados).</summary>
    Task<(bool HasRestrictedEntries, IReadOnlyList<int> AllowedProjectIds)> GetRestrictedProjectAccessAsync(int userId,
        int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>BU existente e não excluída.</summary>
    Task<bool> BusinessUnitExistsAsync(int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Valor de <c>system_configs</c> pela chave.</summary>
    Task<string?> GetSystemConfigAsync(string key, CancellationToken cancellationToken = default);

    Task<UserPreference?> FindPreferencesAsync(int userId, CancellationToken cancellationToken = default);

    Task<string?> FindPhotoVersionAsync(int userId, CancellationToken cancellationToken = default);

    // ── Rotas administrativas (authorizePermission do Node). Correção de segurança (ADR-022): o Node não filtra a exclusão lógica e um
    //    vínculo removido continuava dando acesso administrativo; aqui só vale o vínculo ativo (vínculo, BU e perfil não excluídos —
    //    o perfil da BU vem de FindActiveAssignmentRoleAsync) e a linha de role_permissions não excluída. ──

    /// <summary>Id do módulo em <c>permissions</c> (mesmo excluído, como o Node).</summary>
    Task<int?> FindPermissionIdAsync(string moduleName, CancellationToken cancellationToken = default);

    /// <summary>Linha não excluída de <c>role_permissions</c> do perfil para o módulo.</summary>
    Task<RolePermission?> FindRolePermissionAsync(long roleId, int permissionId, CancellationToken cancellationToken = default);
}
