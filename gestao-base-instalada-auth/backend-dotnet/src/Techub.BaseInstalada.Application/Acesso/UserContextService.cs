using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Acesso;

/// <summary>
/// Contexto do usuário logado (UserService.getUserDetails e AuthController.me do Node): empresas, empresa ativa, perfil, permissões, abrangência,
/// preferências e foto.
/// <para>
/// Bloco B01: na sessão, a lista de empresas é a das <b>empresas disponíveis</b> (EMP-03) — para o administrador global, toda empresa Ativa e,
/// só para consulta, a Inativa e a Encerrada, com ou sem vínculo (AJ-USR-01; sem vínculo, o perfil mostrado é "Administrador global", id 0);
/// para os demais, as empresas Ativas com vínculo vigente. A Bloqueada não aparece para ninguém. A consulta administrativa do usuário
/// (<c>GET /api/users/:id</c>) continua mostrando todos os vínculos.
/// </para>
/// <para>
/// Bloco B04: a empresa e o Projeto ativos vêm da sessão do servidor (CTX-02), conferida a cada requisição — o cabeçalho deixou de ser lido. Com
/// uma só empresa disponível, ela é assumida com "Todos os Projetos" (CTX-01). A escolha e a troca vão pelo <see cref="SessionContextService"/>
/// (empresa e Projeto juntos, trilha <c>contexto_alterado</c>). O <c>/auth/me</c> traz também o Projeto ativo, a marca "somente consulta" e o aviso
/// do contexto desta requisição.
/// </para>
/// </summary>
public sealed class UserContextService(
    IAccessRepository access,
    OperationalScopeService scopes,
    SessionContextService sessions,
    ICurrentSessionContext session)
{
    public const string UserNotFoundMessage = "Usuário não encontrado.";
    public const string SessionInactivityKey = "SESSION_INACTIVITY_MINUTES";

    /// <summary>GET /auth/me: contexto da sessão + minutos de inatividade + política de senha; assume a empresa quando há uma só.</summary>
    public async Task<Result<UserDetailsDto>> GetMeAsync(int userId, CancellationToken cancellationToken = default)
    {
        var user = await access.FindUserAsync(userId, cancellationToken);
        if (user is null) return Error.Validation(UserNotFoundMessage);

        var automatic = session.AutoSelecionada || await sessions.EnsureAutomaticAsync(user, cancellationToken);
        var details = await SessionDetailsAsync(user, automatic, cancellationToken);
        if (details.IsFailure) return details;

        var value = details.Value;
        return value with
        {
            SessionInactivityMinutes = await SessionInactivityMinutesAsync(cancellationToken),
            PasswordPolicy = new Optional<PasswordPolicyDto?>(value.IsLocalAccount ? await PasswordPolicyAsync(cancellationToken) : null),
        };
    }

    /// <summary>
    /// Escolha ou troca do contexto (PUT /auth/context e POST /auth/active-business-unit): empresa e Projeto juntos, conferidos pelo servidor; devolve
    /// o contexto da sessão e se mudou (o mesmo contexto não muda nada nem registra).
    /// </summary>
    public async Task<Result<(UserDetailsDto Details, bool Changed)>> SetContextAsync(int userId, int businessUnitId, int? projetoId,
        CancellationToken cancellationToken = default)
    {
        var user = await access.FindUserAsync(userId, cancellationToken);
        if (user is null) return Error.Validation(UserNotFoundMessage);
        if (session.SessionId is not { } sessionId) return new Error(ErrorType.Unauthorized, "Sessão inválida ou token expirado.", "INVALID_SESSION");

        var changed = await sessions.SetContextAsync(user, sessionId, businessUnitId, projetoId, SessionContextService.OrigemManual, cancellationToken);
        if (changed.IsFailure) return changed.Error;
        var details = await SessionDetailsAsync(user, false, cancellationToken);
        if (details.IsFailure) return details.Error;
        return (details.Value, changed.Value);
    }

    /// <summary>Lista da tela "Selecione a empresa" e da troca de contexto (CTX-01, CTX-04).</summary>
    public async Task<Result<IReadOnlyList<EmpresaContextoDto>>> ListEmpresasAsync(int userId, CancellationToken cancellationToken = default)
    {
        var user = await access.FindUserAsync(userId, cancellationToken);
        if (user is null) return Error.Validation(UserNotFoundMessage);
        return Result<IReadOnlyList<EmpresaContextoDto>>.Success(await sessions.ListEmpresasAsync(user, cancellationToken));
    }

    /// <summary>Projetos disponíveis numa empresa disponível (CTX-03); sem empresa informada, a empresa ativa.</summary>
    public async Task<Result<IReadOnlyList<ProjetoContextoDto>>> ListProjetosAsync(int userId, int? businessUnitId, CancellationToken cancellationToken = default)
    {
        var user = await access.FindUserAsync(userId, cancellationToken);
        if (user is null) return Error.Validation(UserNotFoundMessage);
        if ((businessUnitId ?? session.BusinessUnitId) is not { } buId) return Result<IReadOnlyList<ProjetoContextoDto>>.Success([]);
        return await sessions.ListProjetosAsync(user, buId, cancellationToken);
    }

    /// <summary>Política de senha (só contas locais têm senha aqui); erro de leitura = a forte, como o getPolicy do Node.</summary>
    public async Task<PasswordPolicyDto> PasswordPolicyAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return PasswordPolicyDto.FromConfig(await access.GetSystemConfigAsync(PasswordPolicyDto.EnforceStrongPasswordKey, cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return PasswordPolicyDto.Default;
        }
    }

    /// <summary>
    /// Contexto do usuário com a BU preferida (se ela estiver na lista). <paramref name="sessionContext"/>: a lista é a das empresas disponíveis
    /// para a sessão (EMP-03); senão, todos os vínculos ativos (consulta administrativa do usuário).
    /// </summary>
    public async Task<Result<UserDetailsDto>> GetDetailsAsync(int userId, int? preferredBusinessUnitId,
        CancellationToken cancellationToken = default, bool sessionContext = false)
    {
        var user = await access.FindUserAsync(userId, cancellationToken);
        if (user is null) return Error.Validation(UserNotFoundMessage);

        var assignments = sessionContext
            ? await sessions.AvailableBusinessUnitsAsync(user, cancellationToken)
            : await access.ListAssignmentsAsync(userId, cancellationToken);
        var (activeBusinessUnit, selectionMode) = ResolveActiveBusinessUnit(assignments, preferredBusinessUnitId);
        var scope = activeBusinessUnit is null ? null : await scopes.GetAsync(userId, activeBusinessUnit.BusinessUnitId, cancellationToken);
        return await BuildAsync(user, assignments, activeBusinessUnit, selectionMode, scope, cancellationToken);
    }

    /// <summary>Minutos de inatividade da sessão (SESSION_INACTIVITY_MINUTES, entre 5 e 480; padrão 30).</summary>
    public async Task<int> SessionInactivityMinutesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var value = await access.GetSystemConfigAsync(SessionInactivityKey, cancellationToken);
            if (value is null) return 30;
            var parsed = NodeCompat.ParseInt(value);
            return Math.Max(5, Math.Min(480, parsed is null or 0 ? 30 : parsed.Value));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return 30; // o Node ignora a falha de leitura e usa o padrão
        }
    }

    /// <summary>Contexto da sessão do servidor (empresa e Projeto ativos já conferidos nesta requisição).</summary>
    private async Task<Result<UserDetailsDto>> SessionDetailsAsync(User user, bool automatic, CancellationToken cancellationToken)
    {
        var assignments = await sessions.AvailableBusinessUnitsAsync(user, cancellationToken);
        var active = session.BusinessUnitId is { } buId ? assignments.FirstOrDefault(a => a.BusinessUnitId == buId) : null;
        var scope = active is null ? null : await scopes.FromSessionAsync(session, cancellationToken);
        var details = await BuildAsync(user, assignments, active, active is null ? null : automatic ? "automatic" : "manual", scope, cancellationToken);
        if (details.IsFailure) return details;
        return details.Value with
        {
            ActiveProject = new Optional<ProjetoContextoDto?>(active is null ? null : session.Projeto),
            SomenteConsulta = new Optional<bool>(active is not null && session.SomenteConsulta),
            ContextNotice = new Optional<ContextNoticeDto?>(session.Notice),
        };
    }

    private async Task<Result<UserDetailsDto>> BuildAsync(User user, IReadOnlyList<UserBusinessUnitDto> assignments, UserBusinessUnitDto? activeBusinessUnit,
        string? selectionMode, OperationalScope? scope, CancellationToken cancellationToken)
    {
        var permissions = scope?.Permissions
                          ?? (activeBusinessUnit is null
                              ? []
                              : await access.ListRolePermissionsAsync(activeBusinessUnit.RoleId, onlyActiveRolePermissions: false, cancellationToken));
        var preferences = await access.FindPreferencesAsync(user.Id, cancellationToken);
        var photoVersion = await access.FindPhotoVersionAsync(user.Id, cancellationToken);

        return new UserDetailsDto(
            user.Id, user.Name, user.Email, user.Login, user.AuthType, user.Status,
            string.IsNullOrEmpty(user.Department) ? null : user.Department,
            string.IsNullOrEmpty(user.Position) ? null : user.Position,
            user.CreatedAt, user.UpdatedAt,
            assignments,
            activeBusinessUnit,
            activeBusinessUnit?.BusinessUnitId,
            activeBusinessUnit is null ? null : new RoleRefDto(activeBusinessUnit.RoleId, activeBusinessUnit.RoleName),
            permissions,
            [],
            scope?.AccessMode,
            scope?.AllowedProjectIds ?? [],
            assignments.Count > 1 && activeBusinessUnit is null,
            selectionMode,
            preferences is null ? InterfacePreferencesDto.Default : InterfacePreferencesDto.From(preferences.MenuLayout, preferences.Theme, preferences.MenuColor),
            photoVersion is null ? null : new PhotoMetaDto(photoVersion),
            user.AuthType == UserAuthType.Local,
            user.AuthType == UserAuthType.Local && user.MustChangePassword,
            user.IsGlobalAdmin);
    }

    private static (UserBusinessUnitDto? Active, string? SelectionMode) ResolveActiveBusinessUnit(
        IReadOnlyList<UserBusinessUnitDto> assignments, int? preferredBusinessUnitId)
    {
        if (assignments.Count == 0) return (null, null);
        if (preferredBusinessUnitId is > 0)
        {
            var selected = assignments.FirstOrDefault(a => a.BusinessUnitId == preferredBusinessUnitId);
            return (selected, selected is null ? null : "manual");
        }
        return assignments.Count == 1 ? (assignments[0], "automatic") : (null, null);
    }
}
