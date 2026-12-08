using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Diretorio;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Auth;

/// <summary>Usuário devolvido no login.</summary>
public sealed record SessionUserDto(int Id, string Name, string Email, string Login, string AuthType);

/// <summary>Sessão emitida (<c>data</c> do POST /auth/login e do POST /auth/login/change-password): camelCase como no Node.</summary>
public sealed record LoginResponseDto(
    [property: JsonPropertyName("accessToken")] string AccessToken,
    [property: JsonPropertyName("refreshToken")] string RefreshToken,
    [property: JsonPropertyName("expiresIn")] int ExpiresIn,
    [property: JsonPropertyName("user")] SessionUserDto User);

/// <summary>Par novo de tokens (<c>data</c> do POST /auth/refresh e do PUT /auth/me/password).</summary>
public sealed record RefreshResponseDto(
    [property: JsonPropertyName("accessToken")] string AccessToken,
    [property: JsonPropertyName("refreshToken")] string RefreshToken,
    [property: JsonPropertyName("expiresIn")] int ExpiresIn);

/// <summary>Resultado do login: sessão, erro do envelope, ou falha do AD (corpo próprio, fora do envelope).</summary>
public sealed record LoginOutcome(LoginResponseDto? Session, Error? Error, DirectoryAuthenticationFailure? DirectoryFailure);

/// <summary>
/// Cadastro local que recebe os dados do AD (<c>resolveAdAccount</c> do Node de 30/11): conta existente (achada pelo login do AD, pelo e-mail do AD ou
/// a própria conta que fez o login — <see cref="MatchedBy"/> login/email/local), criação, ou ambiguidade (o login/e-mail do AD apontam para outra
/// conta: <see cref="CandidateUserIds"/>).
/// </summary>
public sealed record AdAccountResolution(string Kind, int? UserId, string? MatchedBy, IReadOnlyList<int> CandidateUserIds)
{
    public const string Existing = "existing";
    public const string Create = "create";
    public const string Ambiguous = "ambiguous";
}

/// <summary>
/// Login local (bcrypt), renovação, logout, troca de senha e emissão de sessão com as mesmas regras, mensagens, códigos e
/// registros de trilha do AuthService/AuthController do Node. Tokens compatíveis: os dois backends podem rodar em paralelo
/// na virada. O refresh token é guardado como <see cref="RefreshTokenHash"/> (SHA-256 do token inteiro), como no Node.
/// </summary>
public sealed class AuthService(
    IAuthRepository repository,
    IAuthTokenService tokens,
    IPasswordHasher hasher,
    IDirectoryAuthenticator directory,
    PasswordChangeService passwordChange,
    IUnitOfWork unitOfWork,
    IAuditTrail audit,
    DirectAuditLog directAudit,
    IClock clock,
    AccessTokenLifetimeCache lifetimeCache,
    IOptions<AuthOptions> options)
{
    public const string AdAccountAmbiguousCode = "AD_ACCOUNT_AMBIGUOUS";

    /// <summary><c>AuthService.AD_ACCOUNT_AMBIGUOUS_MESSAGE</c> do Node (30/11).</summary>
    public const string AdAccountAmbiguousMessage =
        "Há mais de um cadastro possível para este usuário do AD (o login e o e-mail do AD apontam para contas diferentes). Procure o administrador para corrigir o cadastro.";

    public const string DefaultAdDomain = "techub.local";
    public const string InvalidCredentialsMessage = "Credenciais inválidas.";
    public const string UserNotRegisteredMessage =
        "Usuário não cadastrado. Corrija o login informado ou solicite criação de usuário em Solicitar Cadastro.";
    public const string JwtExpirationConfigKey = "JWT_EXPIRATION_MINUTES";
    public const string EnforceStrongPasswordKey = PasswordPolicyDto.EnforceStrongPasswordKey;
    public const string PasswordChangeRequiredMessage = "Antes de entrar, defina uma nova senha. A senha atual é provisória.";
    public const string UserNotFoundMessage = "Usuário não encontrado.";

    /// <summary>
    /// POST /auth/login. Usuário local: bcrypt. Usuário AD (etapa 9): autenticação no AD pelo <see cref="IDirectoryAuthenticator"/> (recusa = o corpo
    /// <c>{ success: false, stage, code, message }</c> e a trilha <c>falha_login_ad</c>), sincronização do cadastro com os dados do AD
    /// (<see cref="UpsertAdUserAsync"/>) e a sessão — se o cadastro sincronizado não estiver ATIVO, "Credenciais inválidas." (como o Node).
    /// </summary>
    public async Task<LoginOutcome> LoginAsync(string? login, string? password, string? ipAddress, string? userAgent,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(login) || string.IsNullOrEmpty(password))
            return Fail(new Error(ErrorType.Validation, "Login e senha são obrigatórios.", "BAD_REQUEST"));

        var normalized = NormalizeLoginInput(login);
        var user = await repository.FindUserByIdentityAsync(BuildIdentityCandidates(normalized.Length > 0 ? normalized : login), cancellationToken);
        if (user is null)
            return Fail(new Error(ErrorType.NotFound, UserNotRegisteredMessage, "BAD_REQUEST", [ErrorDetail.Of(("userNotFound", true))]));

        if (user.Status != UserStatus.Ativo)
        {
            await LogLoginFailureAsync(user, "falha_login", new Dictionary<string, object?>
            {
                ["attemptedLogin"] = user.Login,
                ["reason"] = $"Status invalido: {user.Status}",
            }, ipAddress, userAgent, cancellationToken);
            return Fail(InvalidCredentials());
        }

        if (user.AuthType == UserAuthType.Local)
        {
            if (!hasher.Verify(password, user.PasswordHash))
            {
                await LogLoginFailureAsync(user, "falha_login", new Dictionary<string, object?>
                {
                    ["attemptedLogin"] = user.Login,
                    ["reason"] = "Senha incorreta.",
                }, ipAddress, userAgent, cancellationToken);
                return Fail(InvalidCredentials());
            }

            // AJ-USR-02: depois de conferir a senha, só entra o administrador global ou quem tem vínculo vigente com ao menos uma empresa Ativa.
            if (await NoCompanyAsync(user, ipAddress, userAgent, cancellationToken) is { } semEmpresa) return Fail(semEmpresa);

            // Senha provisória (definida pelo administrador): login e senha conferem, mas a sessão só abre depois da troca
            // (POST /auth/login/change-password). 409 sem tokens; a política de senha vai nos detalhes.
            if (user.MustChangePassword)
            {
                await audit.LogAsync(new AuditEntry("login_troca_senha_obrigatoria", "users", AuditResult.Success)
                {
                    ActorUserId = user.Id,
                    TargetUserId = user.Id,
                    RecordId = user.Id,
                    IpAddress = ipAddress,
                    UserAgent = userAgent,
                    NewValues = new Dictionary<string, object?> { ["reason"] = "Senha provisória: troca exigida antes de entrar." },
                }, cancellationToken);
                var policy = await PasswordPolicyAsync(cancellationToken);
                return Fail(new Error(ErrorType.Conflict, PasswordChangeRequiredMessage, "PASSWORD_CHANGE_REQUIRED",
                    [ErrorDetail.Of(("code", "PASSWORD_CHANGE_REQUIRED"), ("passwordPolicy", policy))]));
            }

            return new LoginOutcome(await IssueSessionAsync(user, ipAddress, userAgent, cancellationToken), null, null);
        }

        if (user.AuthType == UserAuthType.ActiveDirectory)
        {
            var identity = normalized.Length > 0 ? normalized : user.Login;
            // URL LDAP inválida = falha "connect" LDAP_CONNECTION_ERROR com a mensagem de regra (Node de 30/11; antes 401 genérico sem trilha).
            var (adUser, failure) = await directory.AuthenticateAsync(identity, password, cancellationToken);
            if (failure is not null)
            {
                await LogLoginFailureAsync(user, "falha_login_ad", new Dictionary<string, object?>
                {
                    ["attemptedLogin"] = login,
                    ["stage"] = failure.Stage,
                    ["code"] = failure.Code,
                    ["reason"] = failure.Message,
                }, ipAddress, userAgent, cancellationToken);
                return new LoginOutcome(null, null, failure);
            }
            if (adUser is null) return Fail(InvalidCredentials());

            // Sincroniza a conta que fez o login (e não uma nova achada só pelo login do AD — Node de 30/11).
            var synced = await UpsertAdUserAsync(adUser, user, login, ipAddress, userAgent, cancellationToken);
            if (!synced.IsSuccess) return Fail(synced.Error!);
            // "Acesso negado. Usuário com status: X" no Node cai no catch genérico do controller: 401 "Credenciais inválidas.".
            if (synced.Value.Status != UserStatus.Ativo) return Fail(InvalidCredentials());
            if (await NoCompanyAsync(synced.Value, ipAddress, userAgent, cancellationToken) is { } semEmpresa) return Fail(semEmpresa);
            return new LoginOutcome(await IssueSessionAsync(synced.Value, ipAddress, userAgent, cancellationToken), null, null);
        }

        return Fail(InvalidCredentials()); // "Tipo de autenticação inválido." vira credenciais inválidas no Node
    }

    /// <summary>
    /// <c>resolveAdAccount</c> do Node (30/11): procura (contas não excluídas, sem diferenciar maiúsculas) pelo login do AD e, se não achar, pelo e-mail
    /// do AD. Mais de uma conta pelo mesmo critério = ambíguo. Com a conta que fez o login (<paramref name="localUserId"/>): achou essa mesma conta =
    /// sincroniza; achou OUTRA = ambíguo (não escolhe no escuro); não achou nada = sincroniza a própria conta (nunca cria outra PENDENTE). Sem conta do
    /// login e sem nada achado = criar.
    /// </summary>
    public static AdAccountResolution ResolveAdAccount(IReadOnlyList<int> byLogin, IReadOnlyList<int> byEmail, int? localUserId)
    {
        int? candidate = null;
        var matchedBy = "login";
        if (byLogin.Count > 0)
        {
            var unique = byLogin.Distinct().ToList();
            if (unique.Count > 1) return new AdAccountResolution(AdAccountResolution.Ambiguous, null, null, unique);
            candidate = byLogin[0];
        }
        else if (byEmail.Count > 0)
        {
            var unique = byEmail.Distinct().ToList();
            if (unique.Count > 1) return new AdAccountResolution(AdAccountResolution.Ambiguous, null, null, unique);
            candidate = byEmail[0];
            matchedBy = "email";
        }

        if (candidate is { } found && localUserId is { } local && found != local)
            return new AdAccountResolution(AdAccountResolution.Ambiguous, null, null, [local, found]);
        if (candidate is { } match) return new AdAccountResolution(AdAccountResolution.Existing, match, matchedBy, []);
        if (localUserId is { } own) return new AdAccountResolution(AdAccountResolution.Existing, own, "local", []);
        return new AdAccountResolution(AdAccountResolution.Create, null, null, []);
    }

    /// <summary>
    /// <c>upsertAdUser</c> do AuthService do Node (30/11), numa transação: o login do AD (ou o da conta, ou o digitado) e o nome do AD (ou o login),
    /// aparados; <see cref="ResolveAdAccount"/>. Conta existente: nome, tipo, cargo e departamento do AD; achada pelo login/e-mail do AD, alinha também
    /// e-mail e login com o AD se livres (contas excluídas contam como ocupadas — o índice único vale para elas); achada só pelo que a pessoa digitou,
    /// mantém login e e-mail. Trilha <c>atualizacao_usuario_ad_sync</c> (com <c>matched_by</c>) pela transação, como o <c>logWith</c>. Criação (só sem a
    /// conta do login): conta AD PENDENTE e a trilha <c>criacao_usuario_ad_auto</c>. Ambíguo: nada gravado, trilha <c>falha_login_ad</c> com os ids
    /// candidatos (fora da transação) e 409 <c>AD_ACCOUNT_AMBIGUOUS</c>.
    /// </summary>
    private async Task<Result<User>> UpsertAdUserAsync(DirectoryUser adUser, User? localUser, string loginInput, string? ipAddress, string? userAgent,
        CancellationToken cancellationToken)
    {
        var adLogin = NodeCompat.JsTrim(FirstTruthy(adUser.Login, FirstTruthy(localUser?.Login, loginInput)));
        var adName = NodeCompat.JsTrim(FirstTruthy(adUser.Name, adLogin));
        var adEmailRaw = NodeCompat.JsTrim(adUser.Email ?? string.Empty);
        var adEmail = adEmailRaw;
        var adDepartment = string.IsNullOrEmpty(adUser.Department) ? null : NodeCompat.JsTrim(adUser.Department);
        var adTitle = string.IsNullOrEmpty(adUser.Title) ? null : NodeCompat.JsTrim(adUser.Title);
        IReadOnlyList<int> ambiguous = [];

        var outcome = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var byLogin = adLogin.Length > 0 ? await repository.FindActiveUsersByLoginAsync(adLogin, ct) : [];
            var byEmail = byLogin.Count == 0 && adEmail.Length > 0 ? await repository.FindActiveUsersByEmailAsync(adEmail, ct) : [];
            var resolution = ResolveAdAccount(byLogin.Select(u => u.Id).ToList(), byEmail.Select(u => u.Id).ToList(), localUser?.Id);

            if (resolution.Kind == AdAccountResolution.Ambiguous)
            {
                ambiguous = resolution.CandidateUserIds;
                return Result<User?>.Success(null);
            }

            if (resolution.Kind == AdAccountResolution.Create)
            {
                if (adEmail.Length == 0 || await repository.EmailTakenByOtherAsync(adEmail, null, ct))
                    adEmail = $"{adLogin}.{(long)(clock.UtcNow - DateTime.UnixEpoch).TotalMilliseconds}@{DefaultAdDomain}";
                var created = new User
                {
                    Name = adName,
                    Email = adEmail,
                    Login = adLogin,
                    PasswordHash = null,
                    AuthType = UserAuthType.ActiveDirectory,
                    Status = UserStatus.Pendente,
                    Position = adTitle,
                    Department = adDepartment,
                };
                repository.AddUser(created);
                await unitOfWork.SaveChangesAsync(ct);
                repository.AddAuditLog(directAudit.FromEntry(new AuditEntry("criacao_usuario_ad_auto", "users", AuditResult.Success)
                {
                    ActorUserId = null,
                    TargetUserId = created.Id,
                    RecordId = created.Id,
                    IpAddress = ipAddress,
                    UserAgent = userAgent,
                    NewValues = new AuditValues
                    {
                        ["name"] = adName,
                        ["email"] = adEmail,
                        ["login"] = adLogin,
                        ["auth_type"] = UserAuthType.ActiveDirectory,
                        ["status"] = UserStatus.Pendente,
                        ["position"] = adTitle,
                        ["department"] = adDepartment,
                    },
                }));
                await unitOfWork.SaveChangesAsync(ct);
                return Result<User?>.Success(created);
            }

            var existing = byLogin.Concat(byEmail).FirstOrDefault(u => u.Id == resolution.UserId)
                           ?? await repository.FindUserForUpdateAsync(resolution.UserId!.Value, ct)
                           ?? throw new InvalidOperationException("Conta do login AD não encontrada para sincronizar.");
            var oldValues = new AuditValues
            {
                ["name"] = existing.Name,
                ["email"] = existing.Email,
                ["login"] = existing.Login,
                ["position"] = existing.Position,
                ["department"] = existing.Department,
            };
            var update = new AuditValues
            {
                ["name"] = adName,
                ["auth_type"] = UserAuthType.ActiveDirectory,
                ["position"] = adTitle,
                ["department"] = adDepartment,
            };
            existing.Name = adName;
            existing.AuthType = UserAuthType.ActiveDirectory;
            existing.Position = adTitle;
            existing.Department = adDepartment;
            // Achada pelo login/e-mail do AD: alinha e-mail e login com o AD (se livres). Achada só pelo que a pessoa digitou: mantém os dois.
            if (resolution.MatchedBy != "local")
            {
                if (adEmail.Length > 0 && adEmail != existing.Email && !await repository.EmailTakenByOtherAsync(adEmail, existing.Id, ct))
                    update["email"] = existing.Email = adEmail;
                if (adLogin.Length > 0 && adLogin != existing.Login && !await repository.LoginTakenByOtherAsync(adLogin, existing.Id, ct))
                    update["login"] = existing.Login = adLogin;
            }
            await unitOfWork.SaveChangesAsync(ct);

            var newValues = new AuditValues(update)
            {
                ["ad_login"] = adLogin,
                ["ad_email"] = adEmailRaw.Length > 0 ? adEmailRaw : null,
                ["matched_by"] = resolution.MatchedBy,
            };
            repository.AddAuditLog(directAudit.FromEntry(new AuditEntry("atualizacao_usuario_ad_sync", "users", AuditResult.Success)
            {
                ActorUserId = existing.Id,
                TargetUserId = existing.Id,
                RecordId = existing.Id,
                IpAddress = ipAddress,
                UserAgent = userAgent,
                OldValues = oldValues,
                NewValues = newValues,
            }));
            await unitOfWork.SaveChangesAsync(ct);
            return Result<User?>.Success(existing);
        }, cancellationToken);

        if (outcome.Value is { } synced) return synced;

        await audit.LogAsync(new AuditEntry("falha_login_ad", "users", AuditResult.Error)
        {
            ActorUserId = localUser?.Id,
            IpAddress = ipAddress,
            UserAgent = userAgent,
            OldValues = new AuditValues
            {
                ["attemptedLogin"] = loginInput,
                ["code"] = AdAccountAmbiguousCode,
                ["reason"] = "Login e e-mail do AD apontam para cadastros diferentes.",
                ["adLogin"] = adLogin,
                ["adEmail"] = adEmailRaw.Length > 0 ? adEmailRaw : null,
                ["candidateUserIds"] = ambiguous,
            },
        }, cancellationToken);
        return new Error(ErrorType.Conflict, AdAccountAmbiguousMessage, AdAccountAmbiguousCode);
    }

    /// <summary><c>a || b</c> do JavaScript para textos: vazio vale o segundo.</summary>
    private static string FirstTruthy(string? first, string? second) => !string.IsNullOrEmpty(first) ? first : second ?? string.Empty;

    /// <summary>POST /auth/refresh: confere o refresh token (assinatura, usuário ativo, registro no banco), rotaciona e devolve nova sessão.</summary>
    public async Task<Result<RefreshResponseDto>> RefreshAsync(string? refreshToken, string? ipAddress, string? userAgent,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(refreshToken)) return RefreshError("REFRESH_TOKEN_MISSING");

        var validation = await tokens.ValidateRefreshTokenAsync(refreshToken);
        if (validation.Status != TokenStatus.Valid || validation.UserId is not { } userId)
        {
            var expired = validation.Status == TokenStatus.Expired;
            await audit.LogAsync(new AuditEntry(expired ? "refresh_token_expirado" : "refresh_token_invalido", "refresh_tokens", AuditResult.Error)
            {
                ActorUserId = validation.UserId,
                IpAddress = ipAddress,
                UserAgent = userAgent,
                OldValues = new Dictionary<string, object?> { ["reason"] = expired ? "Refresh token expirado." : "Refresh token inválido." },
            }, cancellationToken);
            return RefreshError(expired ? "REFRESH_TOKEN_EXPIRED" : "REFRESH_TOKEN_INVALID");
        }

        var user = await repository.FindUserAsync(userId, cancellationToken);
        if (user is null || user.Status != UserStatus.Ativo)
        {
            await audit.LogAsync(new AuditEntry("refresh_token_usuario_inativo", "users", AuditResult.Error)
            {
                ActorUserId = userId,
                RecordId = userId,
                IpAddress = ipAddress,
                UserAgent = userAgent,
                OldValues = new Dictionary<string, object?> { ["reason"] = "Usuario inexistente, removido ou nao ativo." },
            }, cancellationToken);
            return RefreshError("REFRESH_USER_NOT_ACTIVE");
        }

        var current = await FindRefreshTokenRecordAsync(user.Id, refreshToken, cancellationToken);
        if (current is null)
        {
            await audit.LogAsync(new AuditEntry("refresh_token_revogado", "refresh_tokens", AuditResult.Error)
            {
                ActorUserId = user.Id,
                IpAddress = ipAddress,
                UserAgent = userAgent,
                OldValues = new Dictionary<string, object?> { ["reason"] = "Refresh token nao encontrado (revogado/rotacionado)." },
            }, cancellationToken);
            return RefreshError("REFRESH_TOKEN_REVOKED");
        }

        if (current.ExpiresAt <= clock.Now)
        {
            repository.RemoveRefreshToken(current);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.LogAsync(new AuditEntry("refresh_token_expirado", "refresh_tokens", AuditResult.Error)
            {
                ActorUserId = user.Id,
                IpAddress = ipAddress,
                UserAgent = userAgent,
                OldValues = new Dictionary<string, object?> { ["reason"] = "Refresh token expirado no banco." },
            }, cancellationToken);
            return RefreshError("REFRESH_TOKEN_EXPIRED");
        }

        var minutes = await AccessTokenMinutesAsync(cancellationToken);
        var next = tokens.CreateRefreshToken(user.Id);

        // Rotação numa transação: o token usado sai e o novo entra (o mesmo DELETE + INSERT do Node), na mesma sessão do servidor (bloco B04: o
        // contexto continua). O token anterior ao B04, sem sessão, ganha uma sessão nova (sem contexto: a tela volta à escolha da empresa).
        var sessionId = current.SessionId;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (sessionId is null)
            {
                var session = new UserSession { UserId = user.Id };
                repository.AddSession(session);
                await unitOfWork.SaveChangesAsync(ct);
                sessionId = session.Id;
            }
            repository.RemoveRefreshToken(current);
            repository.AddRefreshToken(NewRefreshTokenRecord(user.Id, next, ipAddress, userAgent, sessionId));
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
        var accessToken = tokens.CreateAccessToken(user.Id, user.Login, minutes, sessionId);

        await audit.LogAsync(new AuditEntry("refresh_token_sucesso", "refresh_tokens", AuditResult.Success)
        {
            ActorUserId = user.Id,
            IpAddress = ipAddress,
            UserAgent = userAgent,
        }, cancellationToken);

        return new RefreshResponseDto(accessToken, next.Token, minutes * 60);
    }

    /// <summary>
    /// POST /auth/logout (pública): revoga o refresh token informado. O <c>userId</c> é lido sem conferir a assinatura (o
    /// <c>jwt.decode</c> do Node) — só serve para achar o registro, que precisa casar com o hash do token inteiro.
    /// </summary>
    public async Task<Result> LogoutAsync(string? refreshToken, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default)
    {
        Task LogInvalid(int? actorUserId, string reason) =>
            audit.LogAsync(new AuditEntry("logout_token_invalido", "refresh_tokens", AuditResult.Error)
            {
                ActorUserId = actorUserId,
                IpAddress = ipAddress,
                UserAgent = userAgent,
                OldValues = new Dictionary<string, object?> { ["reason"] = reason },
            }, cancellationToken);

        if (string.IsNullOrEmpty(refreshToken))
        {
            await LogInvalid(null, "Refresh token ausente.");
            return LogoutError("LOGOUT_TOKEN_MISSING");
        }

        var subject = tokens.DecodeUserId(refreshToken);
        if (!subject.Present)
        {
            await LogInvalid(null, "Refresh token inválido.");
            return LogoutError("LOGOUT_TOKEN_INVALID");
        }

        var record = subject.Value is { } userId ? await FindRefreshTokenRecordAsync(userId, refreshToken, cancellationToken) : null;
        if (record is null)
        {
            await LogInvalid(subject.Value, "Refresh token nao localizado ou ja revogado.");
            return LogoutError("LOGOUT_TOKEN_NOT_FOUND");
        }

        repository.RemoveRefreshToken(record);
        // Bloco B04: o logout encerra a sessão do servidor (o token de acesso dela deixa de valer na hora).
        if (record.SessionId is { } sessionId && await repository.FindSessionAsync(sessionId, cancellationToken) is { } session)
            repository.RemoveSession(session);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await audit.LogAsync(new AuditEntry("logout", "users", AuditResult.Success)
        {
            ActorUserId = record.UserId,
            RecordId = record.UserId,
            IpAddress = ipAddress,
            UserAgent = userAgent,
        }, cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// PUT /auth/me/password: troca voluntária da senha da conta logada. Encerra todas as sessões da conta e devolve um par
    /// novo de tokens para quem trocou (sem registrar login).
    /// </summary>
    public async Task<Result<RefreshResponseDto>> ChangeOwnPasswordAsync(int userId, PasswordChangeInput input, string? ipAddress,
        string? userAgent, CancellationToken cancellationToken = default, int? currentSessionId = null)
    {
        var user = await repository.FindUserAsync(userId, cancellationToken);
        if (user is null) return new Error(ErrorType.NotFound, UserNotFoundMessage, "USER_NOT_FOUND");

        var changed = await passwordChange.ChangePasswordAsync(user, input, PasswordChangeOrigin.Voluntary, ipAddress, userAgent, cancellationToken);
        if (changed.IsFailure) return changed.Error;

        // As sessões anteriores foram encerradas; a sessão nova de quem trocou continua no mesmo contexto (empresa e Projeto).
        var contexto = currentSessionId is { } sid ? await repository.FindSessionAsync(sid, cancellationToken) : null;
        var (accessToken, refreshToken, expiresIn) = await IssueTokensAsync(user, ipAddress, userAgent, cancellationToken, contexto);
        return new RefreshResponseDto(accessToken, refreshToken, expiresIn);
    }

    /// <summary>
    /// POST /auth/login/change-password (pública): troca obrigatória do primeiro acesso. Confere login e senha provisória
    /// como o login, grava a nova senha e já devolve a sessão (mesmo formato do /auth/login). Só vale para conta local ativa
    /// marcada com <c>must_change_password</c>; para as demais, a senha é conferida ANTES de dizer que a troca não é exigida
    /// (não revela o estado da conta).
    /// </summary>
    public async Task<Result<LoginResponseDto>> CompleteRequiredPasswordChangeAsync(string? login, PasswordChangeInput input,
        string? ipAddress, string? userAgent, CancellationToken cancellationToken = default)
    {
        var loginValue = (login ?? string.Empty).Trim();
        if (loginValue.Length == 0)
            return new Error(ErrorType.Validation, PasswordChangeMessages.LoginRequired, "VALIDATION_ERROR",
                [ErrorDetail.Field("login", PasswordChangeMessages.LoginRequired)]);

        var normalized = NormalizeLoginInput(loginValue);
        var user = await repository.FindUserByIdentityAsync(BuildIdentityCandidates(normalized.Length > 0 ? normalized : loginValue), cancellationToken);
        if (user is null) return new Error(ErrorType.Validation, InvalidCredentialsMessage, "INVALID_CREDENTIALS");

        if (user.Status != UserStatus.Ativo)
            return new Error(ErrorType.Forbidden, $"Acesso negado. Usuário com status: {user.Status}", "USER_INACTIVE");

        if (user.AuthType == UserAuthType.Local && !user.MustChangePassword)
        {
            if (!hasher.Verify(input.CurrentPasswordAsText, user.PasswordHash))
                return new Error(ErrorType.Validation, InvalidCredentialsMessage, "INVALID_CREDENTIALS");
            return new Error(ErrorType.Conflict, PasswordChangeMessages.NotRequired, "PASSWORD_CHANGE_NOT_REQUIRED");
        }

        // AJ-USR-02: com a senha provisória conferida, sem empresa disponível a sessão não abre (nada é gravado).
        if (hasher.Verify(input.CurrentPasswordAsText, user.PasswordHash)
            && await NoCompanyAsync(user, ipAddress, userAgent, cancellationToken) is { } semEmpresa)
            return semEmpresa;

        var changed = await passwordChange.ChangePasswordAsync(user, input, PasswordChangeOrigin.FirstAccess, ipAddress, userAgent, cancellationToken);
        if (changed.IsFailure) return changed.Error;

        return await IssueSessionAsync(user, ipAddress, userAgent, cancellationToken);
    }

    /// <summary>Minutos do token de acesso: system_configs.JWT_EXPIRATION_MINUTES ou JWT_EXPIRES_IN (1 a 1440; cache de 30 s).</summary>
    public async Task<int> AccessTokenMinutesAsync(CancellationToken cancellationToken = default)
    {
        if (lifetimeCache.TryGet(clock.UtcNow, out var cached)) return cached;

        var envMinutes = NodeDurations.NormalizeAccessTokenMinutes(NodeDurations.ParseMinutes(options.Value.AccessTokenExpiresIn));
        var minutes = envMinutes;
        try
        {
            var configured = await repository.GetSystemConfigAsync(JwtExpirationConfigKey, cancellationToken);
            if (configured is not null && double.TryParse(configured.Trim(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var parsed) && double.IsFinite(parsed) && parsed > 0)
                minutes = NodeDurations.NormalizeAccessTokenMinutes(parsed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            minutes = envMinutes;
        }

        lifetimeCache.Set(minutes, clock.UtcNow);
        return minutes;
    }

    /// <summary>Política de senha vigente (PasswordChangeService.getPolicy do Node).</summary>
    public Task<PasswordPolicyDto> PasswordPolicyAsync(CancellationToken cancellationToken = default) =>
        passwordChange.GetPolicyAsync(cancellationToken);

    /// <summary>"felipe" → "felipe@techub.local"; com '@' ou '\', como veio (normalizeLoginInput do Node).</summary>
    public static string NormalizeLoginInput(string? loginInput)
    {
        var raw = (loginInput ?? string.Empty).Trim();
        if (raw.Length == 0) return string.Empty;
        return raw.Contains('\\') || raw.Contains('@') ? raw : $"{raw}@{DefaultAdDomain}";
    }

    /// <summary>Candidatos de login/e-mail para localizar o usuário (buildIdentityCandidates do Node).</summary>
    public static IReadOnlyList<string> BuildIdentityCandidates(string? loginInput)
    {
        var raw = (loginInput ?? string.Empty).Trim();
        if (raw.Length == 0) return [];
        var set = new List<string> { raw };
        void Add(string value) { if (!set.Contains(value)) set.Add(value); }

        if (!raw.Contains('\\') && !raw.Contains('@')) Add($"{raw}@{DefaultAdDomain}");
        if (raw.Contains('\\'))
        {
            var userPart = raw.Split('\\')[^1];
            if (userPart.Length > 0)
            {
                Add(userPart);
                Add($"{userPart}@{DefaultAdDomain}");
            }
        }
        if (raw.Contains('@'))
        {
            var localPart = raw.Split('@')[0];
            if (localPart.Length > 0) Add(localPart);
        }
        return set.Select(v => v.Trim()).Where(v => v.Length > 0).ToList();
    }

    /// <summary>
    /// Par novo de tokens gravando o refresh token (issueTokens do Node: sem registrar login), numa sessão nova do servidor (bloco B04, CTX-02) —
    /// sem contexto (a escolha da empresa vem depois, CTX-01), ou com o contexto de <paramref name="contexto"/> (troca de senha). As sessões do
    /// usuário que não têm mais refresh token (encerradas) são apagadas.
    /// </summary>
    private async Task<(string AccessToken, string RefreshToken, int ExpiresIn)> IssueTokensAsync(User user, string? ipAddress,
        string? userAgent, CancellationToken cancellationToken, UserSession? contexto = null)
    {
        var minutes = await AccessTokenMinutesAsync(cancellationToken);
        var refresh = tokens.CreateRefreshToken(user.Id);
        var session = new UserSession
        {
            UserId = user.Id,
            BusinessUnitId = contexto?.BusinessUnitId,
            ProjetoId = contexto?.BusinessUnitId is null ? null : contexto.ProjetoId,
            BusinessUnitStatus = contexto?.BusinessUnitId is null ? null : contexto.BusinessUnitStatus,
        };
        await repository.RemoveEndedSessionsAsync(user.Id, cancellationToken);
        repository.AddSession(session);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        repository.AddRefreshToken(NewRefreshTokenRecord(user.Id, refresh, ipAddress, userAgent, session.Id));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var accessToken = tokens.CreateAccessToken(user.Id, user.Login, minutes, session.Id);
        return (accessToken, refresh.Token, minutes * 60);
    }

    /// <summary>
    /// AJ-USR-02: o administrador global ou quem tem vínculo vigente com ao menos uma empresa Ativa entra; os demais recebem a mensagem genérica
    /// (a mesma da conta em situação não permitida) e a tentativa vai para a trilha com o motivo "sem empresa disponível".
    /// </summary>
    private async Task<Error?> NoCompanyAsync(User user, string? ipAddress, string? userAgent, CancellationToken cancellationToken)
    {
        if (user.IsGlobalAdmin || await repository.HasAvailableCompanyAsync(user.Id, cancellationToken)) return null;
        await LogLoginFailureAsync(user, "falha_login", new Dictionary<string, object?>
        {
            ["attemptedLogin"] = user.Login,
            ["reason"] = "sem empresa disponível",
        }, ipAddress, userAgent, cancellationToken);
        return new Error(ErrorType.Forbidden, Acesso.ContextoMessages.LoginNaoPermitido, Acesso.ContextoMessages.LoginNaoPermitidoCode);
    }

    /// <summary>Sessão do login (issueSession do Node): par de tokens + registro <c>login_sucesso</c>.</summary>
    private async Task<LoginResponseDto> IssueSessionAsync(User user, string? ipAddress, string? userAgent, CancellationToken cancellationToken)
    {
        var (accessToken, refreshToken, expiresIn) = await IssueTokensAsync(user, ipAddress, userAgent, cancellationToken);

        await audit.LogAsync(new AuditEntry("login_sucesso", "users", AuditResult.Success)
        {
            ActorUserId = user.Id,
            RecordId = user.Id,
            IpAddress = ipAddress,
            UserAgent = userAgent,
        }, cancellationToken);

        return new LoginResponseDto(accessToken, refreshToken, expiresIn,
            new SessionUserDto(user.Id, user.Name, user.Email, user.Login, user.AuthType));
    }

    private RefreshToken NewRefreshTokenRecord(int userId, (string Token, DateTime ExpiresAtUtc) refresh, string? ipAddress, string? userAgent,
        int? sessionId) => new()
    {
        UserId = userId,
        SessionId = sessionId,
        TokenHash = RefreshTokenHash.Compute(refresh.Token),
        ExpiresAt = DateTime.SpecifyKind(refresh.ExpiresAtUtc + clock.UtcOffset, DateTimeKind.Unspecified),
        IpAddress = string.IsNullOrEmpty(ipAddress) ? null : ipAddress,
        UserAgent = string.IsNullOrEmpty(userAgent) ? null : Truncate(userAgent, 255),
        CreatedAt = clock.Now,
    };

    /// <summary>Busca direta pelo hash do token inteiro (findRefreshTokenRecordForUser do Node).</summary>
    private Task<RefreshToken?> FindRefreshTokenRecordAsync(int userId, string refreshToken, CancellationToken cancellationToken) =>
        repository.FindRefreshTokenAsync(userId, RefreshTokenHash.Compute(refreshToken), cancellationToken);

    private Task LogLoginFailureAsync(User user, string action, Dictionary<string, object?> oldValues, string? ipAddress,
        string? userAgent, CancellationToken cancellationToken) =>
        audit.LogAsync(new AuditEntry(action, "users", AuditResult.Error)
        {
            ActorUserId = user.Id,
            IpAddress = ipAddress,
            UserAgent = userAgent,
            OldValues = oldValues,
        }, cancellationToken);

    private static LoginOutcome Fail(Error error) => new(null, error, null);

    private static Error InvalidCredentials() => new(ErrorType.Unauthorized, InvalidCredentialsMessage, "BAD_REQUEST");

    /// <summary>Erros do refresh: status e mensagem por código; o código vai em <c>details</c> (sendError do Node).</summary>
    public static Error RefreshError(string code) => code switch
    {
        "REFRESH_TOKEN_MISSING" => new Error(ErrorType.Validation, "Refresh token não informado.", "BAD_REQUEST", [ErrorDetail.WithCode(code)]),
        "REFRESH_TOKEN_INVALID" => new Error(ErrorType.Unauthorized, "Refresh token inválido.", "BAD_REQUEST", [ErrorDetail.WithCode(code)]),
        "REFRESH_TOKEN_EXPIRED" => new Error(ErrorType.Unauthorized, "Refresh token expirado.", "BAD_REQUEST", [ErrorDetail.WithCode(code)]),
        "REFRESH_TOKEN_REVOKED" => new Error(ErrorType.Unauthorized, "Refresh token revogado ou já utilizado.", "BAD_REQUEST", [ErrorDetail.WithCode(code)]),
        "REFRESH_USER_NOT_ACTIVE" => new Error(ErrorType.Forbidden, "Usuário da sessão não está ativo.", "BAD_REQUEST", [ErrorDetail.WithCode(code)]),
        _ => new Error(ErrorType.Validation, "Falha ao renovar sessão.", "BAD_REQUEST", [ErrorDetail.WithCode(code)]),
    };

    /// <summary>Erros do logout (getLogoutErrorStatus/Message do Node); o código vai em <c>details</c>.</summary>
    public static Error LogoutError(string code) => code switch
    {
        "LOGOUT_TOKEN_MISSING" => new Error(ErrorType.Validation, "Refresh token não informado.", "BAD_REQUEST", [ErrorDetail.WithCode(code)]),
        "LOGOUT_TOKEN_INVALID" => new Error(ErrorType.Unauthorized, "Refresh token inválido.", "BAD_REQUEST", [ErrorDetail.WithCode(code)]),
        "LOGOUT_TOKEN_NOT_FOUND" => new Error(ErrorType.Unauthorized, "Refresh token inválido ou já revogado.", "BAD_REQUEST", [ErrorDetail.WithCode(code)]),
        _ => new Error(ErrorType.Validation, "Falha ao encerrar sessão.", "BAD_REQUEST", [ErrorDetail.WithCode(code)]),
    };

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}

/// <summary>Cache de 30 s dos minutos do token de acesso (o Node lê a configuração no máximo a cada 30 s).</summary>
public sealed class AccessTokenLifetimeCache
{
    private readonly Lock _gate = new();
    private (int Minutes, DateTime ExpiresAtUtc)? _entry;

    public bool TryGet(DateTime utcNow, out int minutes)
    {
        lock (_gate)
        {
            if (_entry is { } entry && entry.ExpiresAtUtc > utcNow)
            {
                minutes = entry.Minutes;
                return true;
            }
            minutes = 0;
            return false;
        }
    }

    public void Set(int minutes, DateTime utcNow)
    {
        lock (_gate) _entry = (minutes, utcNow.AddSeconds(30));
    }

    public void Clear()
    {
        lock (_gate) _entry = null;
    }
}
