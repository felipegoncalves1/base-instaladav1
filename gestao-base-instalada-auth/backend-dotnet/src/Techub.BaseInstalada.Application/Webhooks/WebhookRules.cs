using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Webhooks;

/// <summary>Chave dos segredos das assinaturas (<c>WEBHOOK_ENCRYPTION_KEY</c>, a mesma variável e o mesmo valor do Node).</summary>
public sealed class WebhookCryptoOptions
{
    public const string Variable = "WEBHOOK_ENCRYPTION_KEY";

    public string? EncryptionKey { get; set; }
}

/// <summary>Falha conhecida dos webhooks com a mensagem do Node (o <c>throw new Error(...)</c> que o controller repassa).</summary>
public sealed class WebhookException(string message) : Exception(message);

/// <summary>
/// Segredo da assinatura cifrado como o <c>WebhookSecretCryptoService</c> do Node: AES-256-GCM, IV aleatório de 12 bytes, tag de 16 bytes, gravado
/// como <c>&lt;iv hex&gt;:&lt;tag hex&gt;:&lt;cifra hex&gt;</c> (hex minúsculo) em <c>webhook_subscriptions.secret_encrypted</c>. A chave é a mesma
/// <c>WEBHOOK_ENCRYPTION_KEY</c>, lida pela mesma regra (64 caracteres hex, senão base64; precisa dar 32 bytes): <b>um backend decifra o que o outro
/// gravou</b>. Erros com as mensagens do Node (chave ausente/inválida, formato, tag que não confere).
/// </summary>
public sealed class WebhookSecretCrypto(IOptions<WebhookCryptoOptions> options)
{
    private const int IvLength = 12;
    private const int TagLength = 16;

    /// <summary><c>getKey</c>: aparada; 64 caracteres hex = hex; senão base64 (o <c>Buffer.from(x, 'base64')</c> tolerante do Node); 32 bytes.</summary>
    public static byte[] ParseKey(string? raw)
    {
        if (raw is null || NodeCompat.JsTrim(raw).Length == 0) throw new WebhookException(WebhookMessages.ChaveAusente);
        var text = NodeCompat.JsTrim(raw);
        var key = text.Length == 64 && text.All(char.IsAsciiHexDigit) ? Convert.FromHexString(text) : NodeBase64(text);
        return key.Length == 32 ? key : throw new WebhookException(WebhookMessages.ChaveInvalida);
    }

    public string Encrypt(string plaintext)
    {
        var key = ParseKey(options.Value.EncryptionKey);
        var iv = RandomNumberGenerator.GetBytes(IvLength);
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagLength];
        using var aes = new AesGcm(key, TagLength);
        aes.Encrypt(iv, plain, cipher, tag);
        return $"{Convert.ToHexStringLower(iv)}:{Convert.ToHexStringLower(tag)}:{Convert.ToHexStringLower(cipher)}";
    }

    /// <summary><c>decrypt</c>: três partes separadas por ":" (hex lido como o <c>Buffer.from(x, 'hex')</c> do Node); tag que não confere = a mensagem do OpenSSL.</summary>
    public string Decrypt(string ciphertext)
    {
        var key = ParseKey(options.Value.EncryptionKey);
        var parts = ciphertext.Split(':');
        if (parts.Length != 3) throw new WebhookException(WebhookMessages.FormatoCifraInvalido);
        var iv = NodeHex(parts[0]);
        var tag = NodeHex(parts[1]);
        var cipher = NodeHex(parts[2]);
        if (iv.Length != IvLength) throw new WebhookException("Invalid initialization vector");
        if (tag.Length is < 12 or > 16) throw new WebhookException($"Invalid authentication tag length: {tag.Length}");
        var plain = new byte[cipher.Length];
        try
        {
            using var aes = new AesGcm(key, tag.Length);
            aes.Decrypt(iv, cipher, tag, plain);
        }
        catch (CryptographicException)
        {
            throw new WebhookException(WebhookMessages.CifraNaoAutenticada);
        }
        return Encoding.UTF8.GetString(plain);
    }

    /// <summary><c>isValidFormat</c>: três partes, IV com 24 e tag com 32 caracteres, cifra em hex.</summary>
    public static bool IsValidFormat(string ciphertext)
    {
        var parts = ciphertext.Split(':');
        return parts.Length == 3 && parts[0].Length == IvLength * 2 && parts[1].Length == TagLength * 2 && parts[2].Length > 0
               && parts[2].All(char.IsAsciiHexDigit);
    }

    /// <summary><c>Buffer.from(texto, 'hex')</c>: pares de dígitos hex até o primeiro par inválido (sobra ímpar ignorada).</summary>
    private static byte[] NodeHex(string text)
    {
        var bytes = new List<byte>(text.Length / 2);
        for (var i = 0; i + 1 < text.Length; i += 2)
        {
            if (!char.IsAsciiHexDigit(text[i]) || !char.IsAsciiHexDigit(text[i + 1])) break;
            bytes.Add(byte.Parse(text.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }
        return [.. bytes];
    }

    /// <summary>
    /// <c>Buffer.from(texto, 'base64')</c> do Node: aceita os alfabetos base64 e base64url, ignora o que não é do alfabeto e para no primeiro "=".
    /// </summary>
    private static byte[] NodeBase64(string text)
    {
        var symbols = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c == '=') break;
            if (char.IsAsciiLetterOrDigit(c) || c is '+' or '/') symbols.Append(c);
            else if (c == '-') symbols.Append('+');
            else if (c == '_') symbols.Append('/');
        }
        var usable = symbols.Length % 4 == 1 ? symbols.Length - 1 : symbols.Length; // um símbolo solto no fim não forma byte
        var core = symbols.ToString(0, usable);
        var padded = core.PadRight(core.Length + (4 - core.Length % 4) % 4, '=');
        return padded.Length == 0 ? [] : Convert.FromBase64String(padded);
    }
}

/// <summary>Assinatura do corpo como o <c>WebhookSignatureService</c> do Node: <c>sha256=&lt;hex&gt;</c> do HMAC-SHA256 com o segredo, comparação em tempo constante.</summary>
public static class WebhookSignature
{
    public static string Sign(string rawBody, string secret) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(rawBody)));

    public static bool Verify(string rawBody, string signature, string secret)
    {
        var expected = Encoding.UTF8.GetBytes(Sign(rawBody, secret));
        var actual = Encoding.UTF8.GetBytes(signature ?? string.Empty);
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}

/// <summary>
/// Colunas JSON das assinaturas (<c>filter_json</c>, <c>headers_json</c>, <c>retry_strategy_json</c>) como o <c>utils/storedJson.ts</c> do Node de 30/11:
/// gravadas UMA vez (a tela manda texto JSON e as versões anteriores gravavam <c>JSON.stringify</c> do texto — texto dentro de texto) e lidas de forma
/// tolerante às linhas antigas gravadas em dobro (inclusive as copiadas do MySQL pela ferramenta de carga, que copia o texto como está).
/// </summary>
public static class WebhookStoredJson
{
    /// <summary>
    /// <c>toStoredJson(value, field)</c>: ausente ou <c>null</c> = nulo; texto aparado vazio = nulo; texto com JSON = o <c>JSON.stringify</c> do valor lido
    /// (<c>"null"</c> = nulo; lista/número/texto/booleano = 400 "Informe um objeto JSON."; texto que não é JSON = 400 "JSON inválido."); objeto = o
    /// <c>JSON.stringify</c>; outro tipo (inclusive lista, desde 30/11 como no Node) = 400 "Informe um objeto JSON." — sempre no campo <paramref name="field"/>.
    /// </summary>
    public static (string? Value, Error? Error) ToStored(JsonElement? value, string field)
    {
        if (value is not { } element || element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return (null, null);
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                var text = NodeCompat.JsTrim(element.GetString()!);
                if (text.Length == 0) return (null, null);
                if (!TryParse(text, out var parsed)) return (null, Error.Validation(WebhookMessages.JsonInvalido, field));
                if (parsed.ValueKind == JsonValueKind.Null) return (null, null);
                return parsed.ValueKind is JsonValueKind.Object
                    ? (JsJson.Stringify(parsed), null)
                    : (null, Error.Validation(WebhookMessages.ObjetoJsonEsperado, field));
            case JsonValueKind.Object:
                return (JsJson.Stringify(element), null);
            default:
                return (null, Error.Validation(WebhookMessages.ObjetoJsonEsperado, field));
        }
    }

    /// <summary>
    /// <c>readStoredJson(raw)</c>: nulo/vazio = nulo; o JSON lido e, se for um texto não vazio (gravado em dobro), o JSON desse texto; malformado = nulo.
    /// </summary>
    public static JsonElement? Read(string? raw)
    {
        if (raw is null || NodeCompat.JsTrim(raw).Length == 0 || !TryParse(raw, out var parsed)) return null;
        if (parsed.ValueKind == JsonValueKind.String && TryGetString(parsed) is { } inner && NodeCompat.JsTrim(inner).Length > 0)
            return TryParse(inner, out var second) ? second : null;
        return parsed;
    }

    /// <summary><c>isJsonObject</c>: objeto (não nulo, não lista).</summary>
    public static bool IsObject(JsonElement? value) => value is { ValueKind: JsonValueKind.Object };

    private static bool TryParse(string text, out JsonElement element)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            element = document.RootElement.Clone();
            return true;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        {
            element = default;
            return false;
        }
    }

    private static string? TryGetString(JsonElement element)
    {
        try
        {
            return element.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}

/// <summary>
/// Regras de tentativa do <c>WebhookRetryService</c> do Node (30/11): qualquer 2xx (200–299) e 409 = entregue (antes só 202 e 409); 400/401/403/422 =
/// falha definitiva; o resto (sem resposta, 3xx não seguido, 429, 5xx) tenta de novo até <c>max_retries</c>, com os atrasos padrão (0, 1 min, 5 min,
/// 15 min, 1 h) ou os da assinatura (<c>retry_strategy_json</c>, lido pelo <see cref="WebhookStoredJson.Read"/>: <c>delays</c> só com números finitos
/// ≥ 0, e <c>jitterPercent</c>), e o <c>Retry-After</c> do receptor prevalecendo (sem dispersão).
/// </summary>
public static class WebhookRetryPolicy
{
    private static readonly double[] DefaultDelaysMs = [0, 60_000, 300_000, 900_000, 3_600_000];

    public static bool IsDefinitiveFailure(int? status) => status is 400 or 401 or 403 or 422;

    public static bool IsSuccess(int? status) => status is (>= 200 and <= 299) or 409;

    public static bool ShouldRetry(int? status, int newAttemptsCount, int maxRetries) =>
        newAttemptsCount < maxRetries && !IsSuccess(status) && !IsDefinitiveFailure(status);

    /// <summary>
    /// <c>nextRetryAt</c> a partir de <paramref name="now"/>: <c>Retry-After</c> positivo = exatamente ele; senão o atraso do índice
    /// <paramref name="newAttemptsCount"/> (ou o último da lista) com a dispersão opcional (<paramref name="random"/> = o <c>Math.random()</c>). Estratégia
    /// que não é objeto (inclusive malformada) ou <c>delays</c> vazio/com valor que não é número finito ≥ 0 = os padrões. A estratégia gravada em dobro
    /// pelas versões anteriores passa a valer (antes era ignorada).
    /// </summary>
    public static DateTime NextRetryAt(DateTime now, int newAttemptsCount, string? retryStrategyJson, int? retryAfterMs, Func<double> random)
    {
        if (retryAfterMs is > 0) return now.AddMilliseconds(retryAfterMs.Value);

        double[] delays = DefaultDelaysMs;
        double jitterPercent = 0;
        if (WebhookStoredJson.Read(retryStrategyJson) is { ValueKind: JsonValueKind.Object } strategy)
        {
            if (JsJson.Get(strategy, "delays") is { ValueKind: JsonValueKind.Array } list && list.GetArrayLength() > 0)
            {
                var values = list.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Number ? JsNumber(e) : double.NaN).ToArray();
                if (values.All(d => double.IsFinite(d) && d >= 0)) delays = values;
            }
            if (JsJson.Get(strategy, "jitterPercent") is { ValueKind: JsonValueKind.Number } jitter && JsNumber(jitter) > 0)
                jitterPercent = Math.Min(JsNumber(jitter), 100);
        }

        var baseDelay = newAttemptsCount >= 0 && newAttemptsCount < delays.Length ? delays[newAttemptsCount] : delays[^1];
        return now.AddMilliseconds(ApplyJitter(baseDelay, jitterPercent, random));
    }

    /// <summary>Número do <c>JSON.parse</c>: fora da faixa do double = ±Infinity (o .NET recusa no <c>TryGetDouble</c>).</summary>
    private static double JsNumber(JsonElement number) =>
        number.TryGetDouble(out var value) ? value : number.GetRawText().StartsWith('-') ? double.NegativeInfinity : double.PositiveInfinity;

    /// <summary><c>applyJitter</c>: ± <paramref name="jitterPercent"/>% uniforme, arredondado como o <c>Math.round</c>, nunca negativo.</summary>
    public static double ApplyJitter(double delayMs, double jitterPercent, Func<double> random)
    {
        if (jitterPercent <= 0 || delayMs <= 0) return delayMs;
        var spread = delayMs * (jitterPercent / 100);
        var offset = (random() * 2 - 1) * spread;
        return Math.Max(0, Math.Floor(delayMs + offset + 0.5));
    }
}

/// <summary>
/// Filtros da assinatura contra o <c>data</c> do evento (<c>matchesStatusFilter</c>/<c>matchesFilterJson</c> do WebhookSubscriptionService do Node).
/// <c>status_filter</c> é permissivo (evento sem <c>statusNovo</c>/<c>status</c> passa); <c>filter_json</c> é estrito (campo ausente = não casa), com
/// as comparações pelo <c>String()</c> do JavaScript. <c>filter_json</c> que não é objeto (mal formado, <c>null</c>, lista, número) = sem filtro.
/// </summary>
public static class WebhookSubscriptionFilters
{
    public static bool MatchesStatusFilter(string? statusFilter, JsonElement data)
    {
        if (statusFilter is null || NodeCompat.JsTrim(statusFilter).Length == 0) return true;
        var candidate = JsJson.Get(data, "statusNovo") is { ValueKind: not JsonValueKind.Null } novo ? novo : JsJson.Get(data, "status");
        if (candidate is null or { ValueKind: JsonValueKind.Null }) return true;
        var allowed = statusFilter.Split(',').Select(NodeCompat.JsTrim).Where(s => s.Length > 0).ToList();
        if (allowed.Count == 0) return true;
        var text = JsJson.ToJsString(candidate).ToLowerInvariant();
        return allowed.Any(value => value.ToLowerInvariant() == text);
    }

    /// <summary>
    /// <c>parseFilterConditions</c> do Node (30/11): só um objeto JSON filtra — <c>null</c> (antes o <c>Object.entries(null)</c> lançava e o evento
    /// travava na fila), lista, número, texto e o filtro mal formado = sem filtro (nulo). Texto JSON que contém um objeto (gravado em dobro) é lido
    /// como esse objeto.
    /// </summary>
    public static JsonElement? ParseFilterConditions(string? filterJson) =>
        WebhookStoredJson.Read(filterJson) is { ValueKind: JsonValueKind.Object } conditions ? conditions : null;

    public static bool MatchesFilterJson(string? filterJson, JsonElement data)
    {
        if (ParseFilterConditions(filterJson) is not { } conditions) return true;
        return JsJson.Entries(conditions).All(entry =>
        {
            var actual = JsJson.ToJsString(JsJson.Get(data, entry.Key));
            return entry.Value.ValueKind == JsonValueKind.Array
                ? entry.Value.EnumerateArray().Any(v => JsJson.ToJsString(v) == actual)
                : JsJson.ToJsString(entry.Value) == actual;
        });
    }
}
