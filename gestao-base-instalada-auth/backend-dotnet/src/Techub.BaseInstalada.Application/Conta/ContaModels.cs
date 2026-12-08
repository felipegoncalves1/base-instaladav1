using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Conta;

/// <summary>
/// Opções das rotas públicas de conta, com os nomes do <c>env.ts</c> do Node: <c>FRONTEND_URL</c> (links dos e-mails; padrão
/// <c>http://localhost:5173</c>), <c>EXPOSE_PASSWORD_RESET_TOKEN</c> (devolve o token de redefinição na resposta — só para desenvolvimento) e
/// <c>EXPOSE_APPROVAL_TOKEN</c> (no Node existe mas não é usada: o cadastro sempre devolve o token de aprovação; no .NET ela decide se o token
/// sai na resposta do cadastro — correção de segurança, ADR-023).
/// </summary>
public sealed class AccountOptions
{
    public string FrontendUrl { get; set; } = "http://localhost:5173";
    public bool ExposePasswordResetToken { get; set; }
    public bool ExposeApprovalToken { get; set; }

    /// <summary><c>frontendBaseUrl()</c> do SmtpService do Node de 30/11 (<c>url.replace(/\/+$/, '')</c>): sem as barras finais.</summary>
    public string FrontendBase => FrontendUrl.TrimEnd('/');
}

/// <summary>Mensagens das rotas públicas do AuthController do Node.</summary>
public static class ContaMessages
{
    public const string CamposObrigatorios = "Campos obrigatórios ausentes.";
    public const string Duplicado = "Login ou e-mail já cadastrado.";
    public const string SenhaLocal = "A senha local deve possuir pelo menos 8 caracteres.";
    public const string CadastroEfetuado = "Cadastro efetuado! Um link de ativação foi encaminhado para aprovação dos administradores.";
    public const string CadastroSolicitado = "Cadastro solicitado com sucesso.";
    public const string CadastroErro = "Erro ao solicitar cadastro.";

    public const string EmailObrigatorio = "E-mail é obrigatório.";
    public const string RecuperacaoGenerica = "Se o e-mail estiver cadastrado, um link de redefinição será enviado.";
    public const string UsuarioAd = "Usuários de Active Directory devem gerenciar senhas no portal corporativo de TI da empresa.";
    public const string RecuperacaoErro = "Erro ao processar redefinição.";

    public const string TokenESenhaObrigatorios = "Token e nova senha são obrigatórios.";
    public const string TokenInvalido = "Token inválido ou já utilizado.";
    public const string TokenExpirado = "Token expirado.";
    public const string SenhaRedefinida = "Senha redefinida com sucesso!";
    public const string RedefinicaoErro = "Erro ao redefinir senha.";

    public const string LoginObrigatorioAd = "Login é obrigatório para consulta no Active Directory.";
    public const string LoginJaCadastrado = "Usuário com este login já está cadastrado no sistema.";
    public const string LocalizadoNoAd = "Usuário localizado no AD.";
    public const string ConsultaAdErro = "Erro ao consultar AD.";
}

/// <summary>Corpo do POST /api/auth/register (textos; <c>null</c> = enviado nulo; ausente = não enviado).</summary>
public sealed record RegisterInput(
    Optional<string?> Name, Optional<string?> Email, Optional<string?> Login, Optional<string?> AuthType, Optional<string?> Password,
    Optional<string?> Position, Optional<string?> Department);

/// <summary>Resposta do cadastro: <c>{ userId, approvalToken, message }</c> — <c>approvalToken</c> só com <c>EXPOSE_APPROVAL_TOKEN</c> (ADR-023).</summary>
public sealed record RegisterResponseDto(
    [property: JsonPropertyName("userId")] int UserId,
    [property: JsonPropertyName("approvalToken"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ApprovalToken,
    [property: JsonPropertyName("message")] string Message);

/// <summary>Resposta da recuperação com <c>EXPOSE_PASSWORD_RESET_TOKEN</c>: <c>{ dev_reset_token }</c>.</summary>
public sealed record DevResetTokenDto(string DevResetToken);

/// <summary>
/// Usuário encontrado no AD (resposta do POST /api/auth/check-ad): só o que as telas de cadastro usam — o <c>buildCheckAdResponse</c> do Node de
/// 30/11 (antes ia também UPN, DN, situação e aliases, expostos a qualquer um porque a rota é pública).
/// </summary>
public sealed record CheckAdResponseDto(
    [property: JsonPropertyName("existsInAd")] bool ExistsInAd,
    [property: JsonPropertyName("fullName")] string FullName,
    [property: JsonPropertyName("username")] string Username,
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("department")] string Department,
    [property: JsonPropertyName("position")] string Position)
{
    /// <summary><c>{ existsInAd: true, fullName: name || '', username: login || '', email: email || '', department: department || '', position: title || '' }</c>.</summary>
    public static CheckAdResponseDto From(Diretorio.DirectoryEntry adUser) =>
        new(true, adUser.Name ?? string.Empty, adUser.Login ?? string.Empty, adUser.Email ?? string.Empty, adUser.Department ?? string.Empty,
            adUser.Title ?? string.Empty);
}

/// <summary>Recusa do check-ad fora do envelope: <c>{ success: false, stage, code, message }</c> com o status do Node (404/403).</summary>
public sealed record CheckAdFailure(int Status, string Stage, string Code, string Message);

/// <summary>Resultado do check-ad: o usuário, um erro no envelope (400) ou a recusa do AD fora do envelope.</summary>
public sealed record CheckAdOutcome(CheckAdResponseDto? User, Techub.Core.Application.Results.Error? Error, CheckAdFailure? Failure);

/// <summary>Consultas e gravações das rotas públicas de conta.</summary>
public interface IContaRepository
{
    /// <summary>Usuário com o e-mail OU o login, inclusive excluído (o <c>where({ email }).orWhere({ login })</c> do Node).</summary>
    Task<bool> EmailOrLoginExistsAsync(string email, string login, CancellationToken cancellationToken = default);

    /// <summary>Primeiro usuário não excluído com o e-mail (qualquer situação), pelo id.</summary>
    Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>Usuário pelo id, rastreado, mesmo excluído (o <c>update</c> do Node não filtra <c>deleted_at</c>).</summary>
    Task<User?> FindForUpdateAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Token de redefinição por um dos valores (o hash do link e, se for UUID, o texto antigo — <see cref="Aprovacoes.OneTimeTokens.LookupValues"/>), rastreado.</summary>
    Task<PasswordResetToken?> FindResetTokenAsync(IReadOnlyCollection<string> values, CancellationToken cancellationToken = default);

    /// <summary>
    /// <c>PasswordChangeService.storeNewPassword</c>: novo hash e <c>must_change_password = false</c> no usuário (mesmo excluído) e os refresh tokens
    /// da conta removidos — só prepara (quem chama grava na transação). Devolve quantas sessões foram encerradas.
    /// </summary>
    Task<int> StoreNewPasswordAsync(int userId, string passwordHash, CancellationToken cancellationToken = default);

    /// <summary>Refresh tokens do usuário (rastreados, para encerrar as sessões).</summary>
    Task<IReadOnlyList<RefreshToken>> ListRefreshTokensAsync(int userId, CancellationToken cancellationToken = default);

    void AddUser(User user);

    void AddResetToken(PasswordResetToken token);

    void RemoveRefreshTokens(IEnumerable<RefreshToken> tokens);

    /// <summary>Linha da trilha gravada pela transação do caso de uso (o <c>AuditService.logWith(trx, …)</c> do Node — ver <c>DirectAuditLog</c>).</summary>
    void AddAuditLog(Techub.BaseInstalada.Domain.Auditoria.AuditLog row);
}

/// <summary>Regras do cadastro público que o Node só descobre no banco (tamanho das colunas de <c>users</c>).</summary>
public static class ContaRules
{
    /// <summary>Tamanhos de <c>users</c>: name 150, email 150, login 50, position 100, department 100.</summary>
    public static bool FitsColumns(string name, string email, string login, string? position, string? department) =>
        name.Length <= 150 && email.Length <= 150 && login.Length <= 50 && (position?.Length ?? 0) <= 100 && (department?.Length ?? 0) <= 100;

    /// <summary>
    /// Candidatos do check-ad: o login aparado; sem "@" nem "\", também <c>login@techub.local</c>; com "@", a parte antes da primeira "@";
    /// com "\", a parte depois da última "\" e ela com <c>@techub.local</c> (o <c>Set</c> do Node, sem repetir).
    /// </summary>
    public static IReadOnlyList<string> CheckAdCandidates(string raw)
    {
        var candidates = new List<string>();
        void Add(string value)
        {
            if (!candidates.Contains(value, StringComparer.Ordinal)) candidates.Add(value);
        }
        Add(raw);
        if (!raw.Contains('@') && !raw.Contains('\\')) Add($"{raw}@techub.local");
        if (raw.Contains('@') && raw.Split('@')[0] is { Length: > 0 } localPart) Add(localPart);
        if (raw.Contains('\\') && raw.Split('\\')[^1] is { Length: > 0 } userPart)
        {
            Add(userPart);
            Add($"{userPart}@techub.local");
        }
        return candidates;
    }
}
