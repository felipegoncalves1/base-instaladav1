using System.Text.Json;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Usuarios;

/// <summary>
/// Administração de usuários (UserController + UserService do Node, com as correções de 30/11 aos defeitos da etapa 8a): listagem paginada
/// com teto, detalhe, cadastro direto pelo administrador (tudo conferido antes e gravado numa transação, senha pela política da troca de senha,
/// login <c>master</c> reservado, conflito com usuário excluído), alteração só dos campos enviados (AD grava departamento e cargo), situação
/// normalizada com a proteção do <c>master</c> e da própria conta, vínculo com BU conferido (o <c>master</c> não volta a PENDENTE) e exclusão
/// lógica com o acesso por projeto. A trilha que o Node grava pelo <c>AuditService.logWith</c> entra na mesma transação, com a máscara
/// (<see cref="DirectAuditLog"/>). Os ids da rota chegam já validados pelo controller (<see cref="UserAdminRules.ParseStrictId(string?)"/>).
/// </summary>
public sealed class UsuarioService(
    IUsuarioRepository repository,
    IAccessRepository access,
    UserContextService userContext,
    UserAccessAdminService accessAdmin,
    IPasswordHasher hasher,
    IUnitOfWork unitOfWork,
    IAuditTrail audit,
    DirectAuditLog direct,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>"Usuário não encontrado." com o 400 do <c>sendServiceError(..., 400)</c> (erro sem status no Node).</summary>
    private static Error UserNotFound => Error.Validation(UserAdminMessages.UserNotFound);

    /// <summary>GET /api/users: <c>resolvePagination</c> (padrão 1 e 10, teto 100), situação exata, busca no nome/e-mail/login, ordem pelo id.</summary>
    public async Task<Result<UserListPageDto>> ListAsync(UserListQuery query, CancellationToken cancellationToken = default)
    {
        var (page, limit, offset) = UserAdminRules.ResolvePagination(query.Page, query.Limit, UserAdminRules.UserListLimit);
        int? skip = offset <= int.MaxValue ? (int)offset : null;
        var (total, data) = await repository.ListAsync(Truthy(query.Status), Truthy(query.Query), skip, limit, cancellationToken);
        return new UserListPageDto(data, total, page, limit);
    }

    /// <summary>GET /api/users/:id: o contexto do usuário (getUserDetails, sem BU preferida).</summary>
    public async Task<Result<UserDetailsDto>> GetAsync(long userId, CancellationToken cancellationToken = default) =>
        UserAdminRules.IntKey(userId) is { } id ? await userContext.GetDetailsAsync(id, null, cancellationToken) : UserNotFound;

    /// <summary>
    /// POST /api/users (o controller já recusou os obrigatórios vazios), na ordem do <c>createUser</c>: tipo de autenticação normalizado ("LOCAL" →
    /// local; outro = 400 <c>auth_type</c>) → login "master" reservado → e-mail e login em uso (400) ou de usuário excluído (409) → senha da conta
    /// local (obrigatória e pela política da troca de senha, "A senha …") → vínculos (formato e alvos) → usuário, senha provisória, vínculos e
    /// acesso por projeto numa transação → trilha <c>criacao_usuario</c>.
    /// </summary>
    public async Task<Result<CreatedUserDto>> CreateAsync(CreateUserInput input, CancellationToken cancellationToken = default)
    {
        var name = input.Name.Value!;
        var email = input.Email.Value!;
        var login = input.Login.Value!;

        if (UserAdminRules.NormalizeAuthType(input.AuthType.Value) is not { } authType)
            return Error.Validation(UserAdminMessages.AuthTypeInvalid, "auth_type");
        if (UserAdminRules.IsMasterLogin(login)) return Error.Validation(UserAdminMessages.MasterLoginReserved, "login");
        if (await IdentityConflictAsync("email", email, null, cancellationToken) is { } emailConflict) return emailConflict;
        if (await IdentityConflictAsync("login", login, null, cancellationToken) is { } loginConflict) return loginConflict;

        string? passwordHash = null;
        if (authType == UserAuthType.Local)
        {
            if (input.Password.Length == 0) return Error.Validation(UsuarioMessages.SenhaObrigatoria, "password");
            if (PasswordRules.Check(input.Password, await PolicyAsync(cancellationToken), "A senha") is { } policyMessage)
                return Error.Validation(policyMessage, "password");
            passwordHash = hasher.Hash(input.Password, PasswordRules.BcryptWorkFactor);
        }

        IReadOnlyList<NormalizedBuAccess> links = [];
        if (input.BusinessUnits is { ValueKind: not JsonValueKind.Null } businessUnits)
        {
            // AJ-USR-02: o vínculo nasce com a abrangência ("Todos os Projetos da empresa" ou "Projetos selecionados").
            var normalized = UserAdminRules.NormalizeBuAccessConfigs(businessUnits, BuAccessRaw.FromCreateItem, requireAccessMode: true,
                AccessFieldNames.CreateLinks);
            if (normalized.IsFailure) return normalized.Error;
            if (await accessAdmin.AssertAccessTargetsAsync(normalized.Value, AccessFieldNames.CreateLinks, cancellationToken) is { } invalid)
                return invalid;
            links = normalized.Value;
        }

        var mustChangePassword = authType == UserAuthType.Local;
        var user = new User
        {
            Name = name,
            Email = email,
            Login = login,
            PasswordHash = passwordHash,
            AuthType = authType,
            Status = UserStatus.Ativo,
            Position = string.IsNullOrEmpty(input.Position.Value) ? null : input.Position.Value,
            Department = string.IsNullOrEmpty(input.Department.Value) ? null : input.Department.Value,
            MustChangePassword = mustChangePassword,
        };
        var saved = await SaveOrConflictAsync(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            repository.AddUser(user);
            await unitOfWork.SaveChangesAsync(ct);
            foreach (var link in links)
                repository.AddAssignment(new UserBusinessUnit { UserId = user.Id, BusinessUnitId = (int)link.BusinessUnitId, RoleId = link.RoleId });
            foreach (var row in UserAdminRules.ProjectAccessRows(user.Id, links)) repository.AddProjectAccess(row);
            if (links.Count > 0) await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken));
        if (saved.IsFailure) return saved.Error;

        var values = new AuditValues();
        Put(values, "name", input.Name);
        Put(values, "email", input.Email);
        Put(values, "login", input.Login);
        values["auth_type"] = authType;
        values["status"] = UserStatus.Ativo;
        Put(values, "position", input.Position);
        Put(values, "department", input.Department);
        if (input.BusinessUnits is { } raw) values["businessUnits"] = raw;
        values["must_change_password"] = mustChangePassword;
        await audit.LogAsync(new AuditEntry("criacao_usuario", "users", AuditResult.Success)
        {
            ActorUserId = currentUser.Id,
            TargetUserId = user.Id,
            RecordId = user.Id,
            NewValues = values,
        }, cancellationToken);

        return new CreatedUserDto(user.Id, mustChangePassword);
    }

    /// <summary>
    /// PATCH /api/users/:id com só os campos enviados (<c>updateProfile</c> de 30/11). Conta AD: nome, e-mail e login = 400 com um detalhe por
    /// campo enviado; departamento e cargo gravam. Conta local: nome/e-mail/login enviados são obrigatórios; e-mail e login conferidos com a tabela
    /// inteira (em uso = 400, de excluído = 409); o login do <c>master</c> não muda e ninguém recebe "master". Nada para gravar = sucesso sem trilha.
    /// </summary>
    public async Task<Result> UpdateProfileAsync(long userId, UpdateProfileInput input, CancellationToken cancellationToken = default)
    {
        var user = await FindAsync(userId, cancellationToken);
        if (user is null) return UserNotFound;

        var updates = new AuditValues();
        if (user.AuthType == UserAuthType.ActiveDirectory)
        {
            var forbidden = new[] { ("name", input.Name.HasValue), ("email", input.Email.HasValue), ("login", input.Login.HasValue) }
                .Where(f => f.Item2).Select(f => f.Item1).ToList();
            if (forbidden.Count > 0)
                return new Error(ErrorType.Validation, UserAdminMessages.AdImmutable,
                    Details: forbidden.Select(field => ErrorDetail.Field(field, UserAdminMessages.AdImmutable)).ToList());
        }
        else
        {
            if (input.Name.HasValue)
            {
                if (UsuarioRules.SanitizeText(input.Name.Value) is not { } name) return Error.Validation(UsuarioMessages.NomeObrigatorio, "name");
                updates["name"] = name;
            }
            if (input.Email.HasValue)
            {
                if (UsuarioRules.SanitizeText(input.Email.Value) is not { } email) return Error.Validation(UsuarioMessages.EmailObrigatorio, "email");
                if (await IdentityConflictAsync("email", email, user.Id, cancellationToken) is { } conflict) return conflict;
                updates["email"] = email;
            }
            if (input.Login.HasValue)
            {
                if (UsuarioRules.SanitizeText(input.Login.Value) is not { } login) return Error.Validation(UsuarioMessages.LoginObrigatorio, "login");
                // O login "master" é reservado: não muda e não passa para outra conta (o privilégio de administrador global é a coluna
                // is_global_admin desde o bloco B01).
                if (UserAdminRules.IsMasterLogin(user.Login))
                {
                    if (login != user.Login) return Error.Validation(UserAdminMessages.MasterLoginImmutable, "login");
                }
                else if (UserAdminRules.IsMasterLogin(login))
                {
                    return Error.Validation(UserAdminMessages.MasterLoginReserved, "login");
                }
                if (await IdentityConflictAsync("login", login, user.Id, cancellationToken) is { } conflict) return conflict;
                updates["login"] = login;
            }
        }
        if (input.Department.HasValue) updates["department"] = UsuarioRules.SanitizeText(input.Department.Value);
        if (input.Position.HasValue) updates["position"] = UsuarioRules.SanitizeText(input.Position.Value);
        if (updates.Count == 0) return Result.Success();

        var oldValues = new AuditValues
        {
            ["name"] = user.Name,
            ["email"] = user.Email,
            ["login"] = user.Login,
            ["department"] = string.IsNullOrEmpty(user.Department) ? null : user.Department,
            ["position"] = string.IsNullOrEmpty(user.Position) ? null : user.Position,
        };
        if (updates.TryGetValue("name", out var newName)) user.Name = (string)newName!;
        if (updates.TryGetValue("email", out var newEmail)) user.Email = (string)newEmail!;
        if (updates.TryGetValue("login", out var newLogin)) user.Login = (string)newLogin!;
        if (updates.TryGetValue("department", out var department)) user.Department = (string?)department;
        if (updates.TryGetValue("position", out var position)) user.Position = (string?)position;
        repository.AddAuditLog(direct.Create("edicao_usuario_manual", "users", user.Id, user.Id, oldValues, updates));
        return await SaveOrConflictAsync(async () =>
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }

    /// <summary>
    /// PATCH /api/users/:id/status (o controller já recusou o vazio): situação normalizada ("bloqueado" = BLOQUEADO; fora da lista ou outro tipo =
    /// 400 <c>status</c>) → usuário → proteção do <c>master</c> (só volta a ATIVO) e da própria conta → situação, sessões encerradas em
    /// BLOQUEADO/INATIVO e a trilha <c>bloqueio_inativacao</c>, numa gravação.
    /// </summary>
    public async Task<Result> UpdateStatusAsync(long userId, JsonElement status, CancellationToken cancellationToken = default)
    {
        if (UserAdminRules.NormalizeUserStatus(status) is not { } newStatus) return Error.Validation(UserAdminMessages.StatusInvalid, "status");
        var user = await FindAsync(userId, cancellationToken);
        if (user is null) return UserNotFound;
        if (UserAdminRules.StatusChangeError(user, currentUser.Id, newStatus) is { } denied) return denied;
        // AJ-USR-01: o último administrador global ativo não sai da situação ATIVO.
        if (newStatus != UserStatus.Ativo && await LastGlobalAdminErrorAsync(user, cancellationToken) is { } last) return last;

        var oldStatus = user.Status;
        user.Status = newStatus;
        if (newStatus is UserStatus.Bloqueado or UserStatus.Inativo)
            repository.RemoveRefreshTokens(await repository.ListRefreshTokensAsync(user.Id, cancellationToken));
        repository.AddAuditLog(direct.Create("bloqueio_inativacao", "users", user.Id, user.Id,
            new AuditValues { ["status"] = oldStatus }, new AuditValues { ["status"] = newStatus }));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// POST /api/users/:id/business-units (ids já estritos pelo controller): usuário → a própria conta não (voltaria a PENDENTE; o <c>master</c>
    /// pode) → BU e perfil não excluídos (400 nos campos) → vínculo existente troca o perfil, senão cria → qualquer conta que não seja o <c>master</c>
    /// volta a PENDENTE com as sessões encerradas.
    /// </summary>
    public async Task<Result> AssignBusinessUnitAsync(long userId, long businessUnitId, long roleId, CancellationToken cancellationToken = default)
    {
        var user = await FindAsync(userId, cancellationToken);
        if (user is null) return UserNotFound;

        var isMaster = UserAdminRules.IsMasterLogin(user.Login);
        if (!isMaster && user.Id == currentUser.Id) return Error.Validation(UserAdminMessages.SelfAssignment);
        // A conta master e o administrador global (AJ-USR-01) não voltam a PENDENTE: o privilégio não depende do vínculo, e o último
        // administrador global ativo não pode sair da situação ATIVO.
        var keepsStatus = isMaster || user.IsGlobalAdmin;

        if (await accessAdmin.AssertMaintainableAsync(businessUnitId, cancellationToken) is { } outraEmpresa) return outraEmpresa; // CTX-02
        var businessUnit = UserAdminRules.IntKey(businessUnitId) is { } buKey ? await repository.FindActiveBusinessUnitAsync(buKey, cancellationToken) : null;
        if (businessUnit is null) return Error.Validation(UserAdminMessages.BusinessUnitNotFound, "business_unit_id");
        if (!await repository.ActiveRoleExistsAsync(roleId, cancellationToken)) return Error.Validation(UserAdminMessages.RoleNotFound, "role_id");

        var oldStatus = user.Status;
        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var existing = await repository.FindActiveAssignmentAsync(user.Id, businessUnit.Id, ct);
            if (existing is not null)
            {
                var oldRoleId = existing.RoleId;
                existing.RoleId = roleId;
                repository.AddAuditLog(direct.Create("alteracao_papel_permissao", "user_business_units", existing.Id, user.Id,
                    new AuditValues { ["role_id"] = oldRoleId }, new AuditValues { ["role_id"] = roleId }));
            }
            else
            {
                var assignment = new UserBusinessUnit { UserId = user.Id, BusinessUnitId = businessUnit.Id, RoleId = roleId };
                repository.AddAssignment(assignment);
                await unitOfWork.SaveChangesAsync(ct);
                repository.AddAuditLog(direct.Create("alteracao_business_unit_autorizada", "user_business_units", assignment.Id, user.Id,
                    newValues: new AuditValues { ["business_unit_id"] = businessUnitId, ["role_id"] = roleId }));
            }

            // Toda mudança de BU/perfil volta para aprovação — exceto a conta master e o administrador global.
            if (!keepsStatus && oldStatus != UserStatus.Pendente)
            {
                user.Status = UserStatus.Pendente;
                repository.RemoveRefreshTokens(await repository.ListRefreshTokensAsync(user.Id, ct));
                repository.AddAuditLog(direct.Create("usuario_retorno_pendente_pos_vinculo", "users", user.Id, user.Id,
                    new AuditValues { ["status"] = oldStatus }, new AuditValues { ["status"] = UserStatus.Pendente }));
            }
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
    }

    /// <summary>
    /// DELETE /api/users/:id: exclusão lógica (INATIVO + <c>deleted_at</c>), vínculos com BU e acesso por projeto (<c>deleted_at</c>, ativo = false)
    /// excluídos e sessões encerradas, numa transação. O <c>master</c> (sem caixa) e o próprio usuário logado não podem ser excluídos.
    /// </summary>
    public async Task<Result> DeleteAsync(long userId, CancellationToken cancellationToken = default)
    {
        var user = await FindAsync(userId, cancellationToken);
        if (user is null) return UserNotFound;
        if (UserAdminRules.IsMasterLogin(user.Login) || user.Id == currentUser.Id) return Error.Validation(UsuarioMessages.NaoPodeExcluir);
        if (await LastGlobalAdminErrorAsync(user, cancellationToken) is { } last) return last;

        var now = clock.Now;
        var oldValues = new AuditValues
        {
            ["name"] = user.Name,
            ["email"] = user.Email,
            ["login"] = user.Login,
            ["auth_type"] = user.AuthType,
            ["status"] = user.Status,
        };
        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            user.Status = UserStatus.Inativo;
            user.DeletedAt = now;
            foreach (var assignment in await repository.ListActiveAssignmentsAsync(user.Id, ct)) assignment.DeletedAt = now;
            foreach (var entry in await repository.ListUndeletedProjectAccessAsync(user.Id, ct))
            {
                entry.DeletedAt = now;
                entry.Ativo = false;
            }
            repository.RemoveRefreshTokens(await repository.ListRefreshTokensAsync(user.Id, ct));
            repository.AddAuditLog(direct.Create("exclusao_usuario", "users", user.Id, user.Id, oldValues, new AuditValues
            {
                ["deleted_at"] = UsuarioRules.Iso(now, clock.UtcOffset),
                ["status"] = UserStatus.Inativo,
            }));
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
    }

    /// <summary>"Não é possível retirar o último administrador global ativo." quando a mudança tiraria o último (AJ-USR-01); nulo = pode.</summary>
    private async Task<Error?> LastGlobalAdminErrorAsync(User user, CancellationToken cancellationToken) =>
        user is { IsGlobalAdmin: true, Status: UserStatus.Ativo } && await repository.CountActiveGlobalAdminsAsync(user.Id, cancellationToken) == 0
            ? Error.Validation(AdminGlobalMessages.UltimoAdministrador, "status")
            : null;

    private async Task<User?> FindAsync(long userId, CancellationToken cancellationToken) =>
        UserAdminRules.IntKey(userId) is { } id ? await repository.FindForUpdateAsync(id, cancellationToken) : null;

    /// <summary><c>findIdentityConflict</c>: a linha (inclusive excluída) que já ocupa o e-mail/login → 400 ou 409 no campo.</summary>
    private async Task<Error?> IdentityConflictAsync(string field, string value, int? exceptUserId, CancellationToken cancellationToken) =>
        UserAdminRules.IdentityConflictError(field, await repository.FindIdentityHolderAsync(field, value, exceptUserId, cancellationToken));

    /// <summary><c>PasswordChangeService.getPolicy</c>: <c>ENFORCE_STRONG_PASSWORD</c> diferente de "false" = forte; erro de leitura = forte.</summary>
    private async Task<PasswordPolicyDto> PolicyAsync(CancellationToken cancellationToken)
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

    /// <summary><c>duplicateEntryError</c>: corrida com o índice único de e-mail/login = 409 no campo; outro índice segue o tratamento global.</summary>
    private static async Task<Result> SaveOrConflictAsync(Func<Task<Result>> save)
    {
        try
        {
            return await save();
        }
        catch (UniqueConstraintViolationException ex) when (UserAdminRules.DuplicateEntryError(ex.IndexName) is not null)
        {
            return UserAdminRules.DuplicateEntryError(ex.IndexName)!;
        }
    }

    private static void Put(AuditValues values, string key, Optional<string?> value)
    {
        if (value.HasValue) values[key] = value.Value;
    }

    private static string? Truthy(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
