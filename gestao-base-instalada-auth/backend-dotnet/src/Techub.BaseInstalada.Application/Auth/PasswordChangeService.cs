using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Auth;

/// <summary>
/// Senhas da troca (corpo <c>{ currentPassword, newPassword }</c>). Só texto conta: outro tipo no JSON vale "" (o
/// <c>typeof === 'string'</c> do Node). <see cref="CurrentPasswordAsText"/> é o <c>String(currentPassword ?? '')</c> que o
/// Node usa só para conferir a senha antes de responder PASSWORD_CHANGE_NOT_REQUIRED (número vira texto).
/// </summary>
public sealed record PasswordChangeInput(string? CurrentPassword, string? NewPassword)
{
    public string CurrentPasswordAsText { get; init; } = CurrentPassword ?? string.Empty;
}

/// <summary>Origem da troca gravada na trilha (<c>origem</c>).</summary>
public static class PasswordChangeOrigin
{
    public const string Voluntary = "voluntaria";
    public const string FirstAccess = "primeiro_acesso";
}

/// <summary>Mensagens da troca de senha (PasswordChangeService e AuthService do Node).</summary>
public static class PasswordChangeMessages
{
    public const string AdPassword = "A senha da conta de rede é trocada no Windows/AD.";
    public const string CurrentPasswordInvalid = "A senha atual está incorreta.";
    public const string SamePassword = "A nova senha deve ser diferente da atual.";
    public const string CurrentPasswordRequired = "Informe a senha atual.";
    public const string NewPasswordRequired = "Informe a nova senha.";
    public const string LoginRequired = "Informe o login.";
    public const string NotRequired = "Esta conta não precisa trocar a senha agora. Entre com a sua senha.";
}

/// <summary>
/// Troca de senha da conta local (PasswordChangeService do Node), usada pela troca voluntária (PUT /auth/me/password) e
/// pela obrigatória do primeiro acesso (POST /auth/login/change-password). Confere a senha atual, aplica a política, grava
/// o novo hash (bcrypt 12), zera <c>users.must_change_password</c> e encerra TODAS as sessões (refresh tokens) da conta —
/// quem chamou recebe um par novo em seguida. Conta de rede (AD) não tem senha local: 403. Erros por campo
/// (<c>currentPassword</c>/<c>newPassword</c>) com 400 — nunca 401 para a senha atual errada, para não derrubar a sessão
/// no navegador. A trilha (<c>troca_senha</c>, <c>troca_senha_falha</c>, <c>troca_senha_recusada</c>) nunca leva senha
/// nem hash.
/// </summary>
public sealed class PasswordChangeService(IAuthRepository repository, IPasswordHasher hasher, IUnitOfWork unitOfWork, IAuditTrail audit)
{
    private sealed record FieldIssue(string Field, string Message, string Code);

    /// <summary>Política vigente; sem a configuração (ou com erro de leitura), a forte, que é o padrão.</summary>
    public async Task<PasswordPolicyDto> GetPolicyAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return PasswordPolicyDto.FromConfig(await repository.GetSystemConfigAsync(PasswordPolicyDto.EnforceStrongPasswordKey, cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return PasswordPolicyDto.Default;
        }
    }

    /// <summary>Troca a senha; devolve quantas sessões (refresh tokens) foram encerradas.</summary>
    public async Task<Result<int>> ChangePasswordAsync(User user, PasswordChangeInput input, string origin, string? ipAddress,
        string? userAgent, CancellationToken cancellationToken = default)
    {
        Task Audit(string action, string result, Dictionary<string, object?> values) =>
            audit.LogAsync(new AuditEntry(action, "users", result)
            {
                ActorUserId = user.Id,
                TargetUserId = user.Id,
                RecordId = user.Id,
                IpAddress = ipAddress,
                UserAgent = userAgent,
                OldValues = result == AuditResult.Success ? null : values,
                NewValues = result == AuditResult.Success ? values : null,
            }, cancellationToken);

        if (user.AuthType != UserAuthType.Local)
        {
            await Audit("troca_senha_recusada", AuditResult.Error, new() { ["origem"] = origin, ["reason"] = "Conta de rede (AD) não tem senha local." });
            return new Error(ErrorType.Forbidden, PasswordChangeMessages.AdPassword, "PASSWORD_CHANGE_NOT_ALLOWED");
        }

        var currentPassword = input.CurrentPassword ?? string.Empty;
        var newPassword = input.NewPassword ?? string.Empty;

        var missing = new List<FieldIssue>();
        if (currentPassword.Length == 0) missing.Add(new("currentPassword", PasswordChangeMessages.CurrentPasswordRequired, "VALIDATION_ERROR"));
        if (newPassword.Length == 0) missing.Add(new("newPassword", PasswordChangeMessages.NewPasswordRequired, "VALIDATION_ERROR"));
        if (missing.Count > 0) return ValidationError(missing);

        var issues = new List<FieldIssue>();
        var currentMatches = hasher.Verify(currentPassword, user.PasswordHash);
        if (!currentMatches)
        {
            await Audit("troca_senha_falha", AuditResult.Error, new() { ["origem"] = origin, ["reason"] = "Senha atual incorreta." });
            issues.Add(new("currentPassword", PasswordChangeMessages.CurrentPasswordInvalid, "CURRENT_PASSWORD_INVALID"));
        }

        if (PasswordRules.Check(newPassword, await GetPolicyAsync(cancellationToken)) is { } policyMessage)
            issues.Add(new("newPassword", policyMessage, "PASSWORD_POLICY"));
        else if (currentMatches && hasher.Verify(newPassword, user.PasswordHash))
            issues.Add(new("newPassword", PasswordChangeMessages.SamePassword, "PASSWORD_REUSED"));
        if (issues.Count > 0) return ValidationError(issues);

        var wasRequired = user.MustChangePassword; // antes da gravação (o registro rastreado pode ser o mesmo objeto)
        var passwordHash = hasher.Hash(newPassword, PasswordRules.BcryptWorkFactor);
        var revoked = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (await repository.FindUserForUpdateAsync(user.Id, ct) is { } tracked)
            {
                tracked.PasswordHash = passwordHash;
                tracked.MustChangePassword = false;
            }
            var sessions = await repository.ListRefreshTokensAsync(user.Id, ct);
            foreach (var session in sessions) repository.RemoveRefreshToken(session);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success(sessions.Count);
        }, cancellationToken);
        if (revoked.IsFailure) return revoked;

        await Audit("troca_senha", AuditResult.Success, new()
        {
            ["origem"] = origin,
            ["troca_obrigatoria"] = wasRequired,
            ["sessoes_encerradas"] = revoked.Value,
        });
        return revoked.Value;
    }

    /// <summary>Um erro: o código dele; vários: VALIDATION_ERROR. Mensagem do primeiro; todos em <c>details</c>.</summary>
    private static Error ValidationError(IReadOnlyList<FieldIssue> issues) =>
        new(ErrorType.Validation, issues[0].Message, issues.Count == 1 ? issues[0].Code : "VALIDATION_ERROR",
            issues.Select(i => ErrorDetail.Field(i.Field, i.Message)).ToList());
}
