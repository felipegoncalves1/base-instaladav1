using System.Text.Json;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Usuarios;

/// <summary>
/// Acesso do usuário por BU e por projeto (UserAccessService do Node, rotas <c>/api/v1/admin/...</c>, com as correções de 30/11): leitura do
/// acesso (vínculos, modo GLOBAL_BU/PROJECT_RESTRICTED, projetos e resumo das permissões do perfil), gravação do acesso inteiro (formato e alvos
/// conferidos antes; vínculos, perfis e <c>user_project_access</c>, com BUs removidas excluídas logicamente) e os projetos ativos de uma BU.
/// </summary>
public sealed class UserAccessAdminService(
    IUsuarioRepository repository,
    IAccessRepository access,
    IUnitOfWork unitOfWork,
    DirectAuditLog direct,
    IClock clock,
    ICurrentSessionContext session,
    IAuditTrail audit,
    IRequestContext request)
{
    private static Error NotFound => Error.NotFound(UsuarioMessages.NaoEncontrado);

    /// <summary>
    /// CTX-02 (manutenção de usuários): o administrador global mantém os vínculos com qualquer empresa, com ou sem empresa ativa; os demais, só o
    /// vínculo com a empresa ativa. Nulo = sem restrição (administrador global, ou fora de uma requisição de usuário).
    /// </summary>
    public int? MaintenanceBusinessUnitId => session.UserId is not null && !session.IsGlobalAdmin ? session.BusinessUnitId ?? 0 : null;

    /// <summary>
    /// CTX-02: vínculo com empresa fora da manutenção do usuário (quem não é administrador global, com outra empresa que não a ativa) = 403
    /// genérico, e a tentativa vai para a trilha como violação de isolamento. Nulo = permitido.
    /// </summary>
    public async Task<Error?> AssertMaintainableAsync(long businessUnitId, CancellationToken cancellationToken = default)
    {
        if (MaintenanceBusinessUnitId is not { } allowed || allowed == businessUnitId) return null;
        await audit.LogAsync(new AuditEntry(ContextoAuditActions.ViolacaoIsolamento, "user_business_units", AuditResult.Error)
        {
            ActorUserId = session.UserId,
            BusinessUnitId = session.BusinessUnitId,
            OldValues = new AuditValues
            {
                ["empresa_sessao"] = session.BusinessUnitId,
                ["recurso"] = $"{request.Method} {request.Path}",
                ["business_unit_id"] = businessUnitId,
                ["resultado"] = 403,
                ["motivo"] = "Vínculo de usuário com empresa diferente da empresa ativa.",
            },
        }, cancellationToken);
        return new Error(ErrorType.Forbidden, PermissionService.PermissionDeniedMessage, "FORBIDDEN");
    }

    /// <summary>GET /api/v1/admin/users/:userId/access (id já estrito; 404 para usuário inexistente ou excluído).</summary>
    public async Task<Result<UserAccessDto>> GetAccessAsync(long userId, CancellationToken cancellationToken = default)
    {
        var user = UserAdminRules.IntKey(userId) is { } id ? await access.FindUserAsync(id, cancellationToken) : null;
        if (user is null) return NotFound;

        var businessUnits = new List<BuAccessDto>();
        var scope = MaintenanceBusinessUnitId;
        foreach (var assignment in await repository.ListAccessAssignmentsAsync(user.Id, cancellationToken))
        {
            if (scope is { } only && assignment.BusinessUnitId != only) continue; // CTX-02: quem não é administrador global vê só a empresa ativa
            var (mode, projects) = await AccessDetailsAsync(user.Id, assignment.BusinessUnitId, cancellationToken);
            var permissions = await access.ListRolePermissionsAsync(assignment.RoleId, onlyActiveRolePermissions: true, cancellationToken);
            businessUnits.Add(new BuAccessDto(assignment.BusinessUnitId, assignment.BusinessUnitName, assignment.RoleId, assignment.RoleName,
                mode, projects.Select(p => p.Id).ToList(), projects, permissions));
        }

        return new UserAccessDto(
            new AccessUserDto(user.Id, user.Name, user.Email, user.Login, user.Status, user.AuthType),
            businessUnits,
            await repository.ListRolesAsync(cancellationToken),
            (await repository.ListBusinessUnitsAsync(cancellationToken)).Where(b => scope is not { } only || b.Id == only).ToList());
    }

    /// <summary>
    /// PUT /api/v1/admin/users/:userId/access (o controller já conferiu que <c>businessUnits</c> é lista e o id): usuário (404) → formato dos
    /// vínculos (<see cref="UserAdminRules.NormalizeBuAccessConfigs"/>, <c>accessMode</c> obrigatório) → alvos no banco
    /// (<see cref="AssertAccessTargetsAsync"/>) → gravação numa transação: vínculo novo ou perfil trocado, acesso por projeto refeito (o anterior
    /// excluído logicamente) e as BUs que saíram do corpo excluídas logicamente, com a trilha de cada passo. Sessões e situação não mudam.
    /// </summary>
    public async Task<Result> UpdateAccessAsync(long userId, JsonElement businessUnits, CancellationToken cancellationToken = default)
    {
        var user = UserAdminRules.IntKey(userId) is { } id ? await access.FindUserAsync(id, cancellationToken) : null;
        if (user is null) return NotFound;
        var configs = await ValidateAccessAsync(businessUnits, cancellationToken);
        if (configs.IsFailure) return configs.Error;
        return await unitOfWork.ExecuteInTransactionAsync(ct => ApplyAccessAsync(user.Id, configs.Value, ct), cancellationToken);
    }

    /// <summary>
    /// As duas conferências do <c>updateAccess</c> (formato com <c>accessMode</c> obrigatório e alvos no banco), com os erros nos campos em camelCase.
    /// Usado também pela aprovação com acesso completo, que valida antes de ativar o usuário (como o <c>approveWithFullAccess</c> de 30/11).
    /// </summary>
    internal async Task<Result<IReadOnlyList<NormalizedBuAccess>>> ValidateAccessAsync(JsonElement businessUnits, CancellationToken cancellationToken)
    {
        var configs = UserAdminRules.NormalizeBuAccessConfigs(businessUnits, BuAccessRaw.FromAccessItem, requireAccessMode: true, AccessFieldNames.Access);
        if (configs.IsFailure) return configs;
        if (await AssertAccessTargetsAsync(configs.Value, AccessFieldNames.Access, cancellationToken) is { } invalid) return invalid;
        return configs;
    }

    /// <summary>
    /// <c>assertAccessTargets</c>: para cada vínculo, na ordem — BU não excluída ("Business Unit N não encontrada ou inativa."), perfil não
    /// excluído ("Papel N não encontrado.") e, no acesso restrito, ao menos um projeto, cada um existente e da mesma BU. 400 no campo de cada erro.
    /// </summary>
    internal async Task<Error?> AssertAccessTargetsAsync(IReadOnlyList<NormalizedBuAccess> configs, AccessFieldNames fields,
        CancellationToken cancellationToken)
    {
        foreach (var config in configs)
        {
            if (await AssertMaintainableAsync(config.BusinessUnitId, cancellationToken) is { } outraEmpresa) return outraEmpresa;
            var bu = UserAdminRules.IntKey(config.BusinessUnitId) is { } buKey ? await repository.FindActiveBusinessUnitAsync(buKey, cancellationToken) : null;
            if (bu is null) return Error.Validation($"Business Unit {config.BusinessUnitId} não encontrada ou inativa.", fields.BusinessUnit);

            if (!await repository.ActiveRoleExistsAsync(config.RoleId, cancellationToken))
                return Error.Validation($"Papel {config.RoleId} não encontrado.", fields.Role);

            if (config.AccessMode != AccessModes.ProjectRestricted) continue;
            // AJ-USR-02: em "Projetos selecionados", ao menos um Projeto.
            if (config.ProjectIds.Count == 0) return Error.Validation(UserAdminMessages.AbrangenciaSemProjeto, fields.Projects);
            foreach (var projectId in config.ProjectIds)
            {
                var project = UserAdminRules.IntKey(projectId) is { } projectKey ? await repository.FindActiveProjetoAsync(projectKey, cancellationToken) : null;
                if (project is null) return Error.Validation($"Projeto {projectId} não encontrado.", fields.Projects);
                if (project.BusinessUnitId != config.BusinessUnitId)
                    return Error.Validation($"Projeto {projectId} não pertence à BU \"{bu.Name}\". Operação cross-BU não permitida.", fields.Projects);
            }
        }
        return null;
    }

    /// <summary>
    /// A gravação do <c>updateAccess</c> (já validado), dentro da transação de quem chama: vínculos, acesso por projeto, BUs removidas e a trilha
    /// de cada passo (com a máscara, como o <c>AuditService.logWith</c>). Os vínculos atuais são lidos antes de qualquer gravação, como no Node.
    /// </summary>
    internal async Task<Result> ApplyAccessAsync(int userId, IReadOnlyList<NormalizedBuAccess> configs, CancellationToken ct)
    {
        var current = await repository.ListActiveAssignmentsAsync(userId, ct);
        var now = clock.Now;
        foreach (var config in configs)
        {
            var businessUnitId = (int)config.BusinessUnitId;
            var existing = await repository.FindActiveAssignmentAsync(userId, businessUnitId, ct);
            if (existing is not null)
            {
                if (existing.RoleId != config.RoleId)
                {
                    var oldRoleId = existing.RoleId;
                    existing.RoleId = config.RoleId;
                    repository.AddAuditLog(direct.Create("alteracao_papel_permissao", "user_business_units", existing.Id, userId,
                        new AuditValues { ["business_unit_id"] = config.BusinessUnitId, ["role_id"] = oldRoleId },
                        new AuditValues { ["business_unit_id"] = config.BusinessUnitId, ["role_id"] = config.RoleId }));
                }
            }
            else
            {
                var assignment = new UserBusinessUnit { UserId = userId, BusinessUnitId = businessUnitId, RoleId = config.RoleId };
                repository.AddAssignment(assignment);
                await unitOfWork.SaveChangesAsync(ct);
                repository.AddAuditLog(direct.Create("alteracao_business_unit_autorizada", "user_business_units", assignment.Id, userId,
                    newValues: new AuditValues { ["business_unit_id"] = config.BusinessUnitId, ["role_id"] = config.RoleId }));
            }

            // Modo anterior (para a trilha), antes de refazer o acesso por projeto.
            var oldMode = await repository.HasGlobalAccessAsync(userId, businessUnitId, ct)
                ? AccessModes.GlobalBu
                : await repository.CountRestrictedEntriesAsync(userId, businessUnitId, ct) > 0 ? AccessModes.ProjectRestricted : null;

            foreach (var entry in await repository.ListActiveProjectAccessAsync(userId, businessUnitId, ct))
            {
                entry.DeletedAt = now;
                entry.Ativo = false;
            }
            await unitOfWork.SaveChangesAsync(ct); // antes das inclusões: o índice único filtrado só vale para as linhas ativas

            foreach (var row in UserAdminRules.ProjectAccessRows(userId, [config])) repository.AddProjectAccess(row);

            var scopeValues = new AuditValues
            {
                ["business_unit_id"] = config.BusinessUnitId,
                ["access_mode"] = config.AccessMode,
                ["project_ids"] = config.ProjectIds,
            };
            if (oldMode is not null && oldMode != config.AccessMode)
            {
                repository.AddAuditLog(direct.Create("alteracao_escopo_projeto", "user_project_access", null, userId,
                    new AuditValues { ["business_unit_id"] = config.BusinessUnitId, ["access_mode"] = oldMode }, scopeValues));
            }
            else if (oldMode is null)
            {
                repository.AddAuditLog(direct.Create("definicao_escopo_projeto", "user_project_access", null, userId, newValues: scopeValues));
            }
            await unitOfWork.SaveChangesAsync(ct);
        }

        // BUs que saíram do corpo: vínculo e acesso por projeto excluídos logicamente — para quem não é administrador global, só o da empresa ativa
        // (os vínculos com as outras empresas não são vistos nem mexidos, CTX-02).
        var kept = configs.Select(c => c.BusinessUnitId).ToHashSet();
        var scope = MaintenanceBusinessUnitId;
        foreach (var assignment in current.Where(c => !kept.Contains(c.BusinessUnitId) && (scope is not { } only || c.BusinessUnitId == only)))
        {
            assignment.DeletedAt = now;
            foreach (var entry in await repository.ListActiveProjectAccessAsync(userId, assignment.BusinessUnitId, ct))
            {
                entry.DeletedAt = now;
                entry.Ativo = false;
            }
            repository.AddAuditLog(direct.Create("remocao_business_unit", "user_business_units", assignment.Id, userId,
                new AuditValues { ["business_unit_id"] = assignment.BusinessUnitId, ["role_id"] = assignment.RoleId }));
        }
        await unitOfWork.SaveChangesAsync(ct);
        return Result.Success();
    }

    /// <summary>
    /// AJ-USR-02: relatório dos vínculos atuais sem abrangência (usuário, empresa e papel), para o administrador definir "Todos os Projetos da
    /// empresa" ou "Projetos selecionados" — o vínculo sem abrangência não dá acesso a nenhum Projeto e não recebe "Todos" automaticamente. O
    /// administrador global vê todas as empresas; os demais, só a empresa ativa (CTX-02).
    /// </summary>
    public Task<IReadOnlyList<VinculoSemAbrangenciaDto>> RelatorioVinculosSemAbrangenciaAsync(CancellationToken cancellationToken = default) =>
        repository.ListVinculosSemAbrangenciaAsync(MaintenanceBusinessUnitId, cancellationToken);

    /// <summary>
    /// GET /api/v1/admin/projects-by-bu/:buId (id já estrito): até 50 projetos ATIVOS da BU pelo nome, com <c>search</c> (aparado) no nome ou no
    /// código.
    /// </summary>
    public async Task<IReadOnlyList<ProjectInfoDto>> ProjectsByBusinessUnitAsync(long businessUnitId, string? search,
        CancellationToken cancellationToken = default)
    {
        if (UserAdminRules.IntKey(businessUnitId) is not { } buId) return [];
        if (MaintenanceBusinessUnitId is { } only && only != buId) return []; // CTX-02: só os Projetos da empresa ativa
        var term = search is null ? null : NodeCompat.JsTrim(search);
        return await repository.ListProjectsByBusinessUnitAsync(buId, string.IsNullOrEmpty(term) ? null : term, cancellationToken);
    }

    /// <summary>
    /// getBuAccessDetails: GLOBAL_BU ativo ("Todos os Projetos da empresa"); senão os projetos do PROJECT_RESTRICTED ("Projetos selecionados"); sem
    /// nada, <c>null</c> — o vínculo sem abrangência não dá acesso a nenhum Projeto (AJ-USR-02; saiu a compatibilidade que mostrava GLOBAL_BU).
    /// </summary>
    private async Task<(string? Mode, IReadOnlyList<ProjectInfoDto> Projects)> AccessDetailsAsync(int userId, int businessUnitId,
        CancellationToken cancellationToken)
    {
        if (await repository.HasGlobalAccessAsync(userId, businessUnitId, cancellationToken)) return (AccessModes.GlobalBu, []);
        var projects = await repository.ListRestrictedProjectsAsync(userId, businessUnitId, cancellationToken);
        return projects.Count > 0 ? (AccessModes.ProjectRestricted, projects) : (null, []);
    }
}
