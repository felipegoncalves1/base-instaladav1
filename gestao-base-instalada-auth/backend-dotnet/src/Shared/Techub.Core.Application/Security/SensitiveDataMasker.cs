using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Techub.Core.Application.Json;

namespace Techub.Core.Application.Security;

/// <summary>
/// Mascara dados sensíveis antes de gravar trilhas de auditoria, eventos e logs: chaves sensíveis (senha, token, segredo…)
/// viram <c>***MASKED***</c>; e-mails, CPF, CNPJ e telefones são parcialmente ocultados. Nasceu como porta fiel do
/// utilitário de dados sensíveis do antigo backend Node (mesmas chaves, mesmos padrões, mesmas heurísticas por quantidade de
/// dígitos — só em texto numérico, desde a correção de 29/11 — e os formatos embutidos em texto livre), para as trilhas
/// gravadas pelos dois backends ficarem iguais; desde a B15 parte 2 (Node desligado) esta classe é a referência.
/// </summary>
public static partial class SensitiveDataMasker
{
    public const string MaskedValue = "***MASKED***";

    /// <summary>Serialização sem política de nomes (as chaves ficam como informadas) e sem escapar acentos.</summary>
    public static readonly JsonSerializerOptions RawJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly HashSet<string> SensitiveKeys = new(StringComparer.Ordinal)
    {
        "authorization", "token", "access_token", "refresh_token", "password", "senha", "secret", "client_secret",
        "apikey", "api_key", "x-api-key", "cookie", "cookies", "set-cookie", "encrypted_secret_json", "credential",
        "credentials", "bearer", "jwt", "private_key", "password_hash", "password_salt", "token_hash",
        "ldap_bind_password", "ldap_auth_password", "smtp_password", "webhook_encryption_key",
    };

    /// <summary>Árvore JSON mascarada (nulo para nulo).</summary>
    public static JsonNode? Mask(object? data)
    {
        if (data is null) return null;
        var node = data as JsonNode ?? JsonSerializer.SerializeToNode(data, data.GetType(), RawJsonOptions);
        return Sanitize(node?.DeepClone(), string.Empty);
    }

    /// <summary>JSON compacto mascarado (nulo para nulo), como o <c>JSON.stringify(sanitizePayload(x))</c> do Node.</summary>
    public static string? MaskToJson(object? data) => Mask(data)?.ToJsonString(RawJsonOptions);

    /// <summary>Uma string isolada, mascarada conforme a chave (ex.: "cnpj").</summary>
    public static string MaskString(string key, string value) => MaskStringValue(key, value);

    private static JsonNode? Sanitize(JsonNode? node, string key)
    {
        switch (node)
        {
            case JsonArray array:
                var items = array.Select(item => Sanitize(item?.DeepClone(), key)).ToArray();
                return new JsonArray(items);
            case JsonObject obj:
                var output = new JsonObject();
                foreach (var (childKey, childValue) in obj)
                {
                    output[childKey] = SensitiveKeys.Contains(childKey.ToLowerInvariant())
                        ? JsonValue.Create(MaskedValue)
                        : Sanitize(childValue?.DeepClone(), childKey);
                }
                return output;
            case JsonValue value when value.GetValueKind() == JsonValueKind.String:
                return JsonValue.Create(MaskStringValue(key, value.GetValue<string>()));
            default:
                return node;
        }
    }

    private static string MaskStringValue(string key, string value)
    {
        var normalizedKey = key.ToLowerInvariant();
        if (SensitiveKeys.Contains(normalizedKey)) return MaskedValue;

        var next = InlineSensitivePattern().Replace(value, m => $"{m.Groups[1].Value}={MaskedValue}");
        if (BearerPattern().IsMatch(next)) next = $"Bearer {MaskedValue}";
        if (EmailPattern().IsMatch(next)) next = MaskEmail(next);

        // Detecção pelo CONTEÚDO só para texto numérico ("(11) 98765-4321", "123.456.789-09"): o código "BI-2026-000001" tem
        // 10 dígitos e era mascarado como telefone (corrigido no Node em 29/11). Pelo nome do campo continua valendo.
        var numeric = LooksNumeric(next);
        var digits = DigitCount(next);
        if (normalizedKey.Contains("cpf") || (numeric && digits == 11)) return MaskDigitsPreservingTail(next, 2);
        if (normalizedKey.Contains("cnpj") || (numeric && digits == 14)) return MaskDigitsPreservingTail(next, 4);
        if (normalizedKey.Contains("telefone") || normalizedKey.Contains("phone") || normalizedKey.Contains("celular")
            || (numeric && digits is >= 10 and <= 13))
            return MaskDigitsPreservingTail(next, 2);

        // Texto livre (com letras): só o que tem formato inequívoco de CPF, CNPJ ou telefone com DDD (EMBEDDED_PII do Node),
        // preservando o resto do texto.
        if (!numeric)
        {
            next = EmbeddedCpfPattern().Replace(next, m => MaskDigitsPreservingTail(m.Value, 2));
            next = EmbeddedCnpjPattern().Replace(next, m => MaskDigitsPreservingTail(m.Value, 4));
            next = EmbeddedPhonePattern().Replace(next, m => MaskDigitsPreservingTail(m.Value, 2));
        }
        return next;
    }

    private static int DigitCount(string value) => value.Count(char.IsAsciiDigit);

    /// <summary><c>/^[\d\s().+\-/]+$/.test(value.trim())</c>: só dígitos e pontuação de documento/telefone, sem letras.</summary>
    private static bool LooksNumeric(string value)
    {
        var trimmed = NodeCompat.JsTrim(value);
        return trimmed.Length > 0
               && trimmed.All(c => char.IsAsciiDigit(c) || NodeCompat.IsJsWhitespace(c) || c is '(' or ')' or '.' or '+' or '-' or '/');
    }

    private static string MaskDigitsPreservingTail(string value, int tailLength)
    {
        var digits = new string(value.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length <= tailLength) return MaskedValue;

        var masked = new string('*', digits.Length - tailLength) + digits[^tailLength..];
        var index = 0;
        return string.Concat(value.Select(c => char.IsAsciiDigit(c) ? (index < masked.Length ? masked[index++] : '*') : c));
    }

    private static string MaskEmail(string value) =>
        EmailPattern().Replace(value, m =>
        {
            var localPart = m.Groups[1].Value;
            var domainParts = m.Groups[2].Value.Split('.');
            var domainName = domainParts[0];
            var suffix = string.Join('.', domainParts.Skip(1));
            var safeLocal = localPart.Length <= 2 ? $"{(localPart.Length > 0 ? localPart[0] : '*')}***" : $"{localPart[..2]}***";
            var safeDomain = domainName.Length <= 1 ? "*" : $"{domainName[0]}***";
            return $"{safeLocal}@{safeDomain}.{(suffix.Length > 0 ? suffix : "***")}";
        });

    [GeneratedRegex(@"\b(authorization|token|access_token|refresh_token|password|senha|secret|client_secret|api[_-]?key|x-api-key|cookie|set-cookie|credential|credentials|bearer|jwt|private_key)\b\s*[:=]\s*([^\s,;]+)",
        RegexOptions.IgnoreCase | RegexOptions.ECMAScript)]
    private static partial Regex InlineSensitivePattern();

    [GeneratedRegex(@"^bearer\s+.+", RegexOptions.IgnoreCase | RegexOptions.ECMAScript)]
    private static partial Regex BearerPattern();

    [GeneratedRegex(@"\b([A-Z0-9._%+-]{1,64})@([A-Z0-9.-]+\.[A-Z]{2,})\b", RegexOptions.IgnoreCase | RegexOptions.ECMAScript)]
    private static partial Regex EmailPattern();

    /// <summary>CPF formatado no meio do texto (<c>/\b\d{3}\.\d{3}\.\d{3}-\d{2}\b/g</c>).</summary>
    [GeneratedRegex(@"\b\d{3}\.\d{3}\.\d{3}-\d{2}\b", RegexOptions.ECMAScript)]
    private static partial Regex EmbeddedCpfPattern();

    /// <summary>CNPJ formatado no meio do texto (<c>/\b\d{2}\.\d{3}\.\d{3}\/\d{4}-\d{2}\b/g</c>).</summary>
    [GeneratedRegex(@"\b\d{2}\.\d{3}\.\d{3}/\d{4}-\d{2}\b", RegexOptions.ECMAScript)]
    private static partial Regex EmbeddedCnpjPattern();

    /// <summary>Telefone com DDD entre parênteses (<c>/\(\d{2}\)\s?\d{4,5}-?\d{4}\b/g</c>; o <c>\s</c> do JavaScript por extenso).</summary>
    [GeneratedRegex(@"\(\d{2}\)[\t\n\v\f\r \u00a0\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000\ufeff]?\d{4,5}-?\d{4}\b", RegexOptions.ECMAScript)]
    private static partial Regex EmbeddedPhonePattern();
}
