using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Aprovacoes;

/// <summary>
/// Tokens de uso único enviados por e-mail — redefinição de senha (<c>password_reset_tokens</c>) e aprovação de cadastro
/// (<c>approval_tokens</c>) —, igual ao <c>utils/oneTimeToken.ts</c> do Node de 30/11: o link leva o token (<c>crypto.randomUUID()</c>); a coluna
/// <c>token</c> guarda só o SHA-256 em hex minúsculo (64 caracteres). A busca procura o hash do que veio no link e, se o valor tiver o formato UUID,
/// também o próprio texto (linhas antigas, gravadas em texto puro antes da correção, valem até expirar). <b>Os dois backends gravam e procuram
/// igual</b>: um reconhece o token que o outro gerou.
/// </summary>
public static partial class OneTimeTokens
{
    /// <summary>Validade do link de redefinição de senha (<c>PASSWORD_RESET_TOKEN_TTL_HOURS</c>).</summary>
    public const int PasswordResetTtlHours = 1;

    /// <summary>Validade do link de aprovação de cadastro (<c>APPROVAL_TOKEN_TTL_HOURS</c>).</summary>
    public const int ApprovalTtlHours = 48;

    /// <summary><c>hashOneTimeToken</c>: SHA-256 (hex minúsculo) do texto em UTF-8.</summary>
    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary><c>isLegacyPlainToken</c>: texto com o formato UUID (sem diferença de caixa).</summary>
    public static bool IsLegacyPlain(string token) => UuidPattern().IsMatch(token);

    /// <summary>
    /// <c>oneTimeTokenLookupValues</c>: o valor aparado (o <c>trim()</c> do JavaScript); vazio = nada a procurar; senão o hash e, se for UUID, o
    /// próprio texto.
    /// </summary>
    public static IReadOnlyList<string> LookupValues(string? token)
    {
        var value = token is null ? string.Empty : NodeCompat.JsTrim(token);
        if (value.Length == 0) return [];
        return IsLegacyPlain(value) ? [Hash(value), value] : [Hash(value)];
    }

    /// <summary><c>generateOneTimeToken</c>: o texto vai no link; o hash, para o banco.</summary>
    public static (string Token, string TokenHash) Generate()
    {
        var token = SecureTokens.RandomUuid();
        return (token, Hash(token));
    }

    [GeneratedRegex("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UuidPattern();
}

/// <summary>
/// Gravações condicionais com conferência das linhas afetadas (<c>UPDATE ... WHERE &lt;condição&gt;</c> + <c>Number(linhas) !== 1</c> do Node de
/// 30/11): duas requisições simultâneas com o mesmo link ou dois administradores agindo ao mesmo tempo não passam as duas. Executadas dentro da
/// transação do caso de uso (no SQL Server, o <c>UPDATE</c> trava a linha e a segunda requisição reavalia a condição depois da primeira).
/// </summary>
public interface IConditionalUpdates
{
    /// <summary><c>password_reset_tokens</c>: <c>used_at</c> no token ainda não usado; devolve as linhas afetadas (0 = outra requisição gastou antes).</summary>
    Task<int> ConsumeResetTokenAsync(int tokenId, DateTime usedAt, CancellationToken cancellationToken = default);

    /// <summary><c>approval_tokens</c>: <c>used_at</c> no token ainda não usado (o <c>consumeApprovalToken</c> do Node).</summary>
    Task<int> ConsumeApprovalTokenAsync(int tokenId, DateTime usedAt, CancellationToken cancellationToken = default);

    /// <summary>
    /// <c>approval_requests</c> ainda PENDENTE → <paramref name="status"/>, com autor (nulo no link), data e motivo (só na rejeição) — o
    /// <c>closePendingRequest</c> do Node.
    /// </summary>
    Task<int> ClosePendingRequestAsync(int requestId, string status, int? actionedBy, DateTime actionedAt, string? rejectionReason,
        CancellationToken cancellationToken = default);

    /// <summary><c>users</c> PENDENTE e não excluído → <paramref name="status"/> (ativação/inativação administrativa); 0 = outro administrador agiu antes.</summary>
    Task<int> ChangePendingUserStatusAsync(int userId, string status, CancellationToken cancellationToken = default);
}
