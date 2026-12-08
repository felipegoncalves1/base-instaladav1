using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace Techub.BaseInstalada.Application.Auth;

/// <summary>
/// Política de senha: <c>{ strong, minLength, maxLength }</c> (nos detalhes do 409 PASSWORD_CHANGE_REQUIRED e no
/// <c>passwordPolicy</c> do GET /auth/me). Segue <c>system_configs.ENFORCE_STRONG_PASSWORD</c> (padrão: forte).
/// </summary>
public sealed record PasswordPolicyDto(
    [property: JsonPropertyName("strong")] bool Strong,
    [property: JsonPropertyName("minLength")] int MinLengthValue,
    [property: JsonPropertyName("maxLength")] int MaxLengthValue)
{
    public const int MinLength = 8;
    public const int MaxLength = 64;

    /// <summary>Chave de <c>system_configs</c> (Configurações → Segurança).</summary>
    public const string EnforceStrongPasswordKey = "ENFORCE_STRONG_PASSWORD";

    public static PasswordPolicyDto Default { get; } = new(true, MinLength, MaxLength);

    /// <summary>
    /// Política pelo valor da configuração (PasswordChangeService.getPolicy do Node): forte, salvo o texto exato
    /// <c>'false'</c>; sem a configuração, forte.
    /// </summary>
    public static PasswordPolicyDto FromConfig(string? enforceStrongPassword) =>
        new(enforceStrongPassword is null || enforceStrongPassword != "false", MinLength, MaxLength);
}

/// <summary>
/// Regras da nova senha (checkPasswordPolicy do PasswordChangeService do Node), com as mesmas mensagens:
/// <list type="bullet">
/// <item>forte: 8+ caracteres, maiúscula, minúscula, número e caractere especial;</item>
/// <item>básica: 8+ caracteres com letra e número;</item>
/// <item>em ambas: até 64 caracteres e até 72 bytes em UTF-8 (o bcrypt só considera os 72 primeiros).</item>
/// </list>
/// Os caracteres são contados por ponto de código (o <c>[...texto].length</c> do JavaScript) e as classes seguem as
/// expressões com <c>/u</c> do Node (<c>\p{Lu}</c>, <c>\p{Ll}</c>, <c>\p{L}</c>, <c>\p{Nd}</c> e
/// <c>[^\p{L}\p{N}\s]</c>), conferidas por ponto de código — não por unidade UTF-16, como faria o <c>Regex</c> do .NET.
/// </summary>
public static class PasswordRules
{
    /// <summary>Limite do bcrypt (bytes em UTF-8).</summary>
    public const int BcryptMaxBytes = 72;

    /// <summary>Custo do bcrypt da senha nova (<c>bcrypt.genSalt(12)</c> no Node).</summary>
    public const int BcryptWorkFactor = 12;

    /// <summary>
    /// Mensagem do que falta na senha; nula quando atende à política. <paramref name="subject"/> é o começo da mensagem ("A nova senha" na troca;
    /// "A senha" no cadastro pelo administrador — o <c>checkPasswordPolicy(..., subject)</c> do Node de 30/11).
    /// </summary>
    public static string? Check(string? password, PasswordPolicyDto policy, string subject = "A nova senha")
    {
        var value = password ?? string.Empty;
        var runes = value.EnumerateRunes().ToList();
        if (runes.Count > policy.MaxLengthValue || Encoding.UTF8.GetByteCount(value) > BcryptMaxBytes)
            return $"{subject} pode ter no máximo {policy.MaxLengthValue} caracteres.";

        var missing = new List<string>();
        if (runes.Count < policy.MinLengthValue) missing.Add($"pelo menos {policy.MinLengthValue} caracteres");
        if (policy.Strong)
        {
            if (!runes.Any(r => Rune.GetUnicodeCategory(r) == UnicodeCategory.UppercaseLetter)) missing.Add("uma letra maiúscula");
            if (!runes.Any(r => Rune.GetUnicodeCategory(r) == UnicodeCategory.LowercaseLetter)) missing.Add("uma letra minúscula");
            if (!runes.Any(IsDecimalDigit)) missing.Add("um número");
            if (!runes.Any(IsSpecial)) missing.Add("um caractere especial (ex.: ! @ # $ %)");
        }
        else
        {
            if (!runes.Any(IsLetter)) missing.Add("uma letra");
            if (!runes.Any(IsDecimalDigit)) missing.Add("um número");
        }
        return missing.Count > 0 ? $"{subject} precisa ter {JoinPt(missing)}." : null;
    }

    /// <summary>"a, b e c" (joinPt do Node).</summary>
    public static string JoinPt(IReadOnlyList<string> items) =>
        items.Count <= 1 ? string.Concat(items) : $"{string.Join(", ", items.Take(items.Count - 1))} e {items[^1]}";

    private static bool IsLetter(Rune rune) => Rune.GetUnicodeCategory(rune) is UnicodeCategory.UppercaseLetter
        or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter;

    private static bool IsNumber(Rune rune) => Rune.GetUnicodeCategory(rune) is UnicodeCategory.DecimalDigitNumber
        or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber;

    private static bool IsDecimalDigit(Rune rune) => Rune.GetUnicodeCategory(rune) == UnicodeCategory.DecimalDigitNumber;

    /// <summary>
    /// <c>\s</c> do JavaScript: TAB, LF, VT, FF, CR, U+FEFF, U+2028, U+2029 e a categoria Zs (espaços). Difere do
    /// <c>char.IsWhiteSpace</c> do .NET, que inclui U+0085 e não inclui U+FEFF.
    /// </summary>
    private static bool IsJsWhiteSpace(Rune rune) => rune.Value is '\t' or '\n' or '\v' or '\f' or '\r' or 0xFEFF or 0x2028 or 0x2029
        || Rune.GetUnicodeCategory(rune) == UnicodeCategory.SpaceSeparator;

    /// <summary>Qualquer caractere que não seja letra, número ou espaço (ex.: ! @ # $ % _ -).</summary>
    private static bool IsSpecial(Rune rune) => !IsLetter(rune) && !IsNumber(rune) && !IsJsWhiteSpace(rune);
}
