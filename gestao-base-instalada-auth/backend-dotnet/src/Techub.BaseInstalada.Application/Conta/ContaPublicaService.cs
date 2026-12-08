using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Aprovacoes;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Application.Comum;
using Techub.BaseInstalada.Application.Diretorio;
using Techub.BaseInstalada.Application.Email;
using Techub.BaseInstalada.Application.Usuarios;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Conta;

/// <summary>
/// Rotas públicas de conta do AuthController do Node (versão de 30/11): cadastro (usuário PENDENTE + solicitação de aprovação), recuperação de
/// senha (token de 1 h — o SHA-256 gravado em <c>password_reset_tokens</c>, o texto no link do e-mail), redefinição (política de senha, token gasto
/// de forma atômica, encerra as sessões) e a consulta ao AD do cadastro (check-ad, só os campos do formulário). Mensagens, status e trilha como o
/// Node — inclusive o cadastro repetido, que revela o e-mail/login em uso. O token de aprovação só sai na resposta com <c>EXPOSE_APPROVAL_TOKEN</c>
/// (ADR-023) e o cadastro grava usuário, solicitação e token numa transação (ADR-012).
/// </summary>
public sealed class ContaPublicaService(
    IContaRepository repository,
    IAuthRepository auth,
    ApprovalService approvals,
    EmailService email,
    LdapDirectoryService directory,
    IPasswordHasher hasher,
    IUnitOfWork unitOfWork,
    IConditionalUpdates conditional,
    IAuditTrail audit,
    DirectAuditLog direct,
    IRequestContext request,
    IOptions<AccountOptions> options,
    IClock clock)
{
    /// <summary>Erro do <c>sendError(res, mensagem, null, 400)</c>: código BAD_REQUEST, sem detalhes.</summary>
    private static Error BadRequest(string message) => new(ErrorType.Validation, message, "BAD_REQUEST");

    /// <summary><c>{ endpoint: req.originalUrl, method: req.method }</c> que o Node grava na trilha das rotas públicas.</summary>
    private AuditValues Endpoint(string? reason = null)
    {
        var values = new AuditValues { ["endpoint"] = request.Path, ["method"] = request.Method };
        if (reason is not null) values["reason"] = reason;
        return values;
    }

    private static DateTime Seconds(DateTime value) => value.AddTicks(-(value.Ticks % TimeSpan.TicksPerSecond));

    /// <summary>
    /// POST /api/auth/register: nome, e-mail, login e tipo obrigatórios (400 BAD_REQUEST); e-mail ou login já usado — inclusive por usuário
    /// excluído — (400 BAD_REQUEST); conta <c>local</c> (exatamente) com senha de 8+ caracteres (bcrypt custo 12; outro tipo grava sem senha);
    /// o que o banco recusaria no Node (tipo fora do ENUM, texto maior que a coluna) = 400 VALIDATION_ERROR "Erro ao solicitar cadastro.".
    /// Como o Node de 30/11 (<c>createRequestWith(trx)</c> + <c>logWith(trx)</c>): usuário PENDENTE, solicitação, token e a trilha
    /// <c>criacao_usuario</c> numa transação (falha no meio = nada gravado); o e-mail aos aprovadores só depois do commit (falha não desfaz).
    /// </summary>
    public async Task<Result<RegisterResponseDto>> RegisterAsync(RegisterInput input, CancellationToken cancellationToken = default)
    {
        var name = input.Name.Value;
        var emailAddress = input.Email.Value;
        var login = input.Login.Value;
        var authType = input.AuthType.Value;
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(emailAddress) || string.IsNullOrEmpty(login) || string.IsNullOrEmpty(authType))
            return BadRequest(ContaMessages.CamposObrigatorios);

        if (await repository.EmailOrLoginExistsAsync(emailAddress, login, cancellationToken)) return BadRequest(ContaMessages.Duplicado);

        string? passwordHash = null;
        if (authType == UserAuthType.Local)
        {
            var password = input.Password.Value;
            if (string.IsNullOrEmpty(password) || password.Length < 8) return BadRequest(ContaMessages.SenhaLocal);
            passwordHash = hasher.Hash(password, PasswordRules.BcryptWorkFactor);
        }

        // O MySQL (_ai_ci) aceita o tipo em outra caixa e grava o membro do ENUM ("LOCAL" vira "local", sem senha — a comparação acima é exata).
        var storedAuthType = MySqlCompat.EnumMember(authType, UsuarioRules.AuthTypes);
        var position = string.IsNullOrEmpty(input.Position.Value) ? null : input.Position.Value;
        var department = string.IsNullOrEmpty(input.Department.Value) ? null : input.Department.Value;
        if (storedAuthType is null || !ContaRules.FitsColumns(name, emailAddress, login, position, department))
            return Error.Validation(ContaMessages.CadastroErro);

        var user = new User
        {
            Name = name,
            Email = emailAddress,
            Login = login,
            PasswordHash = passwordHash,
            AuthType = storedAuthType,
            Status = UserStatus.Pendente,
            Position = position,
            Department = department,
        };
        var values = new AuditValues();
        Put(values, "name", input.Name);
        Put(values, "email", input.Email);
        Put(values, "login", input.Login);
        Put(values, "auth_type", input.AuthType);
        values["status"] = UserStatus.Pendente;
        Put(values, "position", input.Position);
        Put(values, "department", input.Department);

        (int RequestId, string Token) created = (0, string.Empty);
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            repository.AddUser(user);
            await unitOfWork.SaveChangesAsync(ct);
            created = await approvals.CreateRequestAsync(user.Id, ct);
            repository.AddAuditLog(direct.FromEntry(new AuditEntry("criacao_usuario", "users", AuditResult.Success)
            {
                TargetUserId = user.Id, RecordId = user.Id, OldValues = Endpoint(), NewValues = values,
            }));
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);

        // E-mail aos aprovadores só depois do commit (falha no envio não desfaz o cadastro).
        await approvals.NotifyApproversAsync(user.Id, created.Token, created.RequestId, cancellationToken);

        return new RegisterResponseDto(user.Id, options.Value.ExposeApprovalToken ? created.Token : null, ContaMessages.CadastroEfetuado);
    }

    /// <summary>
    /// POST /api/auth/forgot-password: e-mail obrigatório (400); e-mail desconhecido e conta AD = o mesmo sucesso genérico (a trilha registra o
    /// motivo; conta AD com resultado ERROR — desde 30/11 a resposta não revela que a conta é de rede); senão um token de uso único de 1 h (o
    /// SHA-256 no banco, o texto no link <c>FRONTEND_URL/reset-password?token=</c> codificado) e a trilha com o resultado do envio. Com
    /// <c>EXPOSE_PASSWORD_RESET_TOKEN</c>, o token volta em <c>dev_reset_token</c>.
    /// </summary>
    public async Task<Result<DevResetTokenDto?>> ForgotPasswordAsync(string emailAddress, CancellationToken cancellationToken = default)
    {
        var user = await repository.FindByEmailAsync(emailAddress, cancellationToken);
        if (user is null)
        {
            await audit.LogAsync(new AuditEntry("recuperacao_senha_solicitada", "password_reset_tokens", AuditResult.Success)
            {
                OldValues = Endpoint("E-mail não localizado no cadastro."),
            }, cancellationToken);
            return Result<DevResetTokenDto?>.Success(null);
        }

        if (user.AuthType == UserAuthType.ActiveDirectory)
        {
            await audit.LogAsync(new AuditEntry("recuperacao_senha_solicitada", "password_reset_tokens", AuditResult.Error)
            {
                ActorUserId = user.Id, TargetUserId = user.Id, OldValues = Endpoint("Usuário AD deve alterar senha no ambiente corporativo."),
            }, cancellationToken);
            return Result<DevResetTokenDto?>.Success(null); // mesma resposta do e-mail inexistente
        }

        var (token, tokenHash) = OneTimeTokens.Generate();
        repository.AddResetToken(new PasswordResetToken
        {
            UserId = user.Id, Token = tokenHash, ExpiresAt = Seconds(clock.Now).AddHours(OneTimeTokens.PasswordResetTtlHours),
        });
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var resetLink = EmailTemplates.PasswordResetLink(token, options.Value.FrontendBase);
        var sent = await email.SendPasswordResetEmailAsync(user.Email, user.Name, resetLink, cancellationToken);
        await audit.LogAsync(new AuditEntry("recuperacao_senha_solicitada", "password_reset_tokens", sent.Success ? AuditResult.Success : AuditResult.Error)
        {
            TargetUserId = user.Id, OldValues = Endpoint(),
            NewValues = new AuditValues { ["emailSent"] = sent.Success, ["emailError"] = sent.Error },
        }, cancellationToken);

        return options.Value.ExposePasswordResetToken ? new DevResetTokenDto(token) : Result<DevResetTokenDto?>.Success(null);
    }

    /// <summary>
    /// POST /api/auth/reset-password (o controller já recusou token/senha ausentes ou que não são texto; <paramref name="token"/> aparado): token
    /// procurado pelo SHA-256 (o texto antigo também, se tiver formato UUID); inexistente ou já usado = 400 "Token inválido ou já utilizado.";
    /// vencido = 400 "Token expirado." (cada recusa com a sua trilha); senha pela política da troca (400 <c>PASSWORD_POLICY</c> no campo
    /// <c>password</c>); numa transação: gasta o token com <c>UPDATE ... WHERE used_at IS NULL</c> (0 linhas = outra requisição chegou antes: 400 e
    /// nada gravado), grava a senha com <c>must_change_password = false</c> e encerra as sessões; trilha <c>redefinicao_senha</c>
    /// <c>{ must_change_password: false, sessoes_encerradas }</c>.
    /// </summary>
    public async Task<Result> ResetPasswordAsync(string token, string newPassword, CancellationToken cancellationToken = default)
    {
        var tokenRecord = await repository.FindResetTokenAsync(OneTimeTokens.LookupValues(token), cancellationToken);
        if (tokenRecord is null)
        {
            await audit.LogAsync(new AuditEntry("redefinicao_senha_tentativa_invalida", "password_reset_tokens", AuditResult.Error)
            {
                OldValues = Endpoint("Token não localizado."),
            }, cancellationToken);
            return BadRequest(ContaMessages.TokenInvalido);
        }

        if (tokenRecord.UsedAt is not null) return await InvalidAttemptAsync(tokenRecord, cancellationToken);

        if (clock.Now > tokenRecord.ExpiresAt)
        {
            await audit.LogAsync(new AuditEntry("redefinicao_senha_tentativa_expirada", "password_reset_tokens", AuditResult.Error)
            {
                ActorUserId = tokenRecord.UserId, TargetUserId = tokenRecord.UserId, RecordId = tokenRecord.Id, OldValues = Endpoint("Token expirado."),
            }, cancellationToken);
            return BadRequest(ContaMessages.TokenExpirado);
        }

        if (PasswordRules.Check(newPassword, await GetPolicyAsync(cancellationToken)) is { } policyMessage)
            return new Error(ErrorType.Validation, policyMessage, "PASSWORD_POLICY", [ErrorDetail.Field("password", policyMessage)]);

        var hash = hasher.Hash(newPassword, PasswordRules.BcryptWorkFactor);
        var revoked = 0;
        var stored = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (await conditional.ConsumeResetTokenAsync(tokenRecord.Id, Seconds(clock.Now), ct) != 1)
                return Result.Failure(BadRequest(ContaMessages.TokenInvalido)); // desfaz: nada gravado
            revoked = await repository.StoreNewPasswordAsync(tokenRecord.UserId, hash, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
        if (stored.IsFailure) return await InvalidAttemptAsync(tokenRecord, cancellationToken);

        await audit.LogAsync(new AuditEntry("redefinicao_senha", "users", AuditResult.Success)
        {
            ActorUserId = tokenRecord.UserId, TargetUserId = tokenRecord.UserId, RecordId = tokenRecord.UserId, OldValues = Endpoint(),
            NewValues = new AuditValues { ["must_change_password"] = false, ["sessoes_encerradas"] = revoked },
        }, cancellationToken);
        return Result.Success();
    }

    /// <summary>Token já usado (antes da gravação ou na corrida dela): trilha <c>redefinicao_senha_tentativa_invalida</c> e 400.</summary>
    private async Task<Result> InvalidAttemptAsync(PasswordResetToken tokenRecord, CancellationToken cancellationToken)
    {
        await audit.LogAsync(new AuditEntry("redefinicao_senha_tentativa_invalida", "password_reset_tokens", AuditResult.Error)
        {
            ActorUserId = tokenRecord.UserId, TargetUserId = tokenRecord.UserId, RecordId = tokenRecord.Id, OldValues = Endpoint("Token já utilizado."),
        }, cancellationToken);
        return BadRequest(ContaMessages.TokenInvalido);
    }

    /// <summary><c>PasswordChangeService.getPolicy</c>: <c>ENFORCE_STRONG_PASSWORD</c> (forte salvo "false"); sem a configuração ou com erro de leitura, a forte.</summary>
    private async Task<PasswordPolicyDto> GetPolicyAsync(CancellationToken cancellationToken)
    {
        try
        {
            return PasswordPolicyDto.FromConfig(await auth.GetSystemConfigAsync(PasswordPolicyDto.EnforceStrongPasswordKey, cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return PasswordPolicyDto.Default;
        }
    }

    /// <summary>
    /// POST /api/auth/check-ad (<paramref name="login"/> = <c>String(login)</c>): login aparado e os candidatos (com <c>@techub.local</c>) — já
    /// cadastrado (login ou e-mail, não excluído) = 400; senão a busca no AD: não achado (ou AD fora do ar/não configurado) = 404
    /// <c>LDAP_USER_NOT_FOUND</c>; desabilitado/bloqueado/expirado = 403, fora do envelope; achado = só os campos do formulário
    /// (<c>buildCheckAdResponse</c> do Node de 30/11: sem UPN, DN, situação nem aliases — a rota é pública). URL LDAP inválida na configuração = 400
    /// <c>LDAP_URL_INVALID</c> com a mensagem de regra (o <c>LdapUrlError</c> do Node de 30/11; não é "usuário não encontrado").
    /// </summary>
    public async Task<CheckAdOutcome> CheckAdAsync(string login, CancellationToken cancellationToken = default)
    {
        var raw = NodeCompat.JsTrim(login);
        if (await auth.FindUserByIdentityAsync(ContaRules.CheckAdCandidates(raw), cancellationToken) is not null)
            return new CheckAdOutcome(null, BadRequest(ContaMessages.LoginJaCadastrado), null);

        DirectoryEntry? adUser;
        try
        {
            adUser = await directory.FindUserAsync(raw, cancellationToken);
        }
        catch (LdapInvalidUrlException)
        {
            return new CheckAdOutcome(null, new Error(ErrorType.Validation, LdapDirectoryService.UrlInvalida, LdapDirectoryService.UrlInvalidaCode), null);
        }
        if (adUser is null)
            return new CheckAdOutcome(null, null, new CheckAdFailure(404, "search", "LDAP_USER_NOT_FOUND", "Usuário não encontrado no Active Directory."));
        if (adUser.Enabled == false)
            return new CheckAdOutcome(null, null, new CheckAdFailure(403, "status_check", "LDAP_USER_DISABLED",
                "Usuário localizado no Active Directory, porém está desabilitado."));
        if (adUser.Locked)
            return new CheckAdOutcome(null, null, new CheckAdFailure(403, "status_check", "LDAP_USER_LOCKED",
                "Usuário localizado no Active Directory, porém está bloqueado."));
        if (adUser.Expired || adUser.Restricted)
            return new CheckAdOutcome(null, null, new CheckAdFailure(403, "status_check", "LDAP_USER_RESTRICTED",
                "Usuário localizado no Active Directory, porém não está apto para autenticação."));

        return new CheckAdOutcome(CheckAdResponseDto.From(adUser), null, null);
    }

    private static void Put(AuditValues values, string key, Optional<string?> value)
    {
        if (value.HasValue) values[key] = value.Value;
    }
}
