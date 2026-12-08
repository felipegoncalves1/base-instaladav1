using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Application.Acesso;

/// <summary>
/// Escopo operacional do usuário numa empresa (OperationalScopeService do Node): perfil do vínculo ativo, permissões do perfil e a abrangência —
/// GLOBAL_BU ("Todos os Projetos da empresa") ou PROJECT_RESTRICTED ("Projetos selecionados").
/// <para>
/// Bloco B01: a empresa precisa estar disponível para o usuário (<see cref="EmpresaDisponibilidade"/>, EMP-03) — Ativa com vínculo vigente;
/// a Bloqueada não é de ninguém. O administrador global (AJ-USR-01) recebe todas as permissões de todos os módulos, sem vínculo, em toda
/// empresa Ativa e, só para consulta, na Inativa e na Encerrada.
/// </para>
/// <para>
/// Bloco B04: a abrangência é explícita (AJ-USR-02) — o vínculo sem nenhuma linha de acesso a Projeto não dá acesso a nenhum Projeto (saiu a regra
/// de compatibilidade que dava a empresa inteira), e "Projetos selecionados" vale para os Projetos em qualquer situação (os dados de um Projeto
/// Inativo ou Bloqueado são acessados com "Todos os Projetos", CTX-03). O escopo da requisição sai do contexto da sessão já conferido
/// (<see cref="FromSessionAsync"/>: situação da empresa, perfil e privilégio sem consultar de novo) e leva o Projeto ativo.
/// </para>
/// </summary>
public sealed class OperationalScopeService(IAccessRepository access)
{
    /// <summary>Escopo do usuário na BU, ou nulo se a empresa não está disponível para ele (sem vínculo ativo, inexistente ou na situação errada).</summary>
    public async Task<OperationalScope?> GetAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default)
    {
        var status = await access.FindBusinessUnitStatusAsync(businessUnitId, cancellationToken);
        if (status is null) return null;

        var roleId = await access.FindActiveAssignmentRoleAsync(userId, businessUnitId, cancellationToken);
        var isGlobalAdmin = await access.IsGlobalAdminAsync(userId, cancellationToken);
        var availability = EmpresaDisponibilidade.Avaliar(status, isGlobalAdmin, roleId is not null);
        if (!availability.Disponivel) return null;
        return await BuildAsync(userId, businessUnitId, roleId, status, isGlobalAdmin, availability.SomenteConsulta, null, cancellationToken);
    }

    /// <summary>
    /// Escopo da requisição a partir do contexto da sessão (CTX-02), que a autenticação já conferiu: nulo sem empresa ativa. Não relê a situação da
    /// empresa, o vínculo nem o privilégio.
    /// </summary>
    public async Task<OperationalScope?> FromSessionAsync(ICurrentSessionContext session, CancellationToken cancellationToken = default)
    {
        if (session.UserId is not { } userId || session.BusinessUnitId is not { } businessUnitId) return null;
        if (!session.IsGlobalAdmin && session.RoleId is null) return null;
        return await BuildAsync(userId, businessUnitId, session.RoleId, session.BusinessUnitStatus ?? string.Empty, session.IsGlobalAdmin,
            session.SomenteConsulta, session.Projeto?.Id, cancellationToken);
    }

    private async Task<OperationalScope> BuildAsync(int userId, int businessUnitId, long? roleId, string status, bool isGlobalAdmin,
        bool somenteConsulta, int? activeProjectId, CancellationToken cancellationToken)
    {
        if (isGlobalAdmin)
        {
            // Todas as permissões, inclusive dos módulos criados depois; todos os Projetos da empresa.
            var all = await access.ListAllPermissionsAsync(cancellationToken);
            return new OperationalScope(userId, businessUnitId, roleId ?? 0, true, [], all, AccessModes.GlobalBu)
            {
                IsGlobalAdmin = true,
                SomenteConsulta = somenteConsulta,
                BusinessUnitStatus = status,
                ActiveProjectId = activeProjectId,
            };
        }

        var permissions = await access.ListRolePermissionsAsync(roleId!.Value, onlyActiveRolePermissions: true, cancellationToken);
        if (await access.HasGlobalBuAccessAsync(userId, businessUnitId, cancellationToken))
            return new OperationalScope(userId, businessUnitId, roleId.Value, true, [], permissions, AccessModes.GlobalBu)
            {
                BusinessUnitStatus = status,
                ActiveProjectId = activeProjectId,
            };

        // "Projetos selecionados" — ou nenhuma abrangência definida: a lista vazia nunca equivale a todos os Projetos (AJ-USR-02).
        var (_, allowedProjectIds) = await access.GetRestrictedProjectAccessAsync(userId, businessUnitId, cancellationToken);
        return new OperationalScope(userId, businessUnitId, roleId.Value, false, allowedProjectIds, permissions, AccessModes.ProjectRestricted)
        {
            BusinessUnitStatus = status,
            ActiveProjectId = activeProjectId,
        };
    }
}
