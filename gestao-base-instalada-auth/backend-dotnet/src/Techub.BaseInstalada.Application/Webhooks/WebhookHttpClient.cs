using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Techub.Core.Application.Json;
using Techub.Core.Application.Security;

namespace Techub.BaseInstalada.Application.Webhooks;

/// <summary>Dados de uma tentativa (<c>SendWebhookParams</c> do Node), já com o segredo decifrado.</summary>
public sealed record WebhookRequest(
    string TargetUrl, string HttpMethod, string? HeadersJson, string Secret, int TimeoutMs, string PayloadJson, string EventId, string EventType,
    string SchemaVersion, string? CorrelationId, string IdempotencyKey, string OccurredAt);

/// <summary>
/// Resultado de uma tentativa (<c>HttpDispatchResult</c> do Node): cabeçalhos já mascarados, corpo cortado em 10 KB, duração e erro.
/// <see cref="BlockedTarget"/> = a conexão foi recusada pela política de destino (nada enviado, nada da resposta): o despachante marca FAILED definitivo.
/// </summary>
public sealed record WebhookHttpResult(
    int? ResponseStatus, string RequestHeadersMaskedJson, string ResponseHeadersMaskedJson, string ResponseBodyTruncated, int DurationMs,
    int? RetryAfterMs, string? ErrorMessage, bool BlockedTarget = false)
{
    /// <summary>Falha inesperada antes de enviar: o objeto de erro que o <c>dispatchDelivery</c> do Node monta.</summary>
    public static WebhookHttpResult BeforeSend(string? message) => new(null, "{}", "{}", string.Empty, 0, null, message ?? WebhookMessages.FalhaDesconhecida);
}

/// <summary>Erro de conexão recusada pela política de destino (SSRF), levantado pelo Worker ao abrir a conexão — a mensagem vai para a tentativa.</summary>
public sealed class WebhookTargetBlockedException(string message) : Exception(message);

/// <summary>
/// Envio HTTP de uma entrega (o <c>WebhookHttpClientService</c> do Node de 30/11, sobre o módulo <c>http</c>): cabeçalhos canônicos (<c>Content-Type</c>,
/// <c>x-bi-event-id</c>, <c>x-bi-event-type</c>, <c>x-bi-event-version</c>, <c>x-bi-correlation-id</c>, <c>x-bi-timestamp</c>,
/// <c>x-bi-idempotency-key</c>), os personalizados de <c>headers_json</c> (lido pelo <see cref="WebhookStoredJson.Read"/>: só objeto, só valores texto,
/// sem sobrepor os canônicos nem os da conexão) e a assinatura <c>x-bi-signature: sha256=…</c> do corpo; <c>Accept: */*</c> e <c>User-Agent: node</c>
/// como o Node envia (sobrepostos pelos personalizados); tempo limite da assinatura cobrindo a resposta inteira; status, cabeçalhos e o corpo (UTF-8,
/// até 10 KB + "...[truncated]"); <c>Retry-After</c> em segundos. <b>Redirecionamento (3xx) não é seguido</b>: a tentativa falha com o motivo. Cabeçalhos
/// mascarados como o <c>maskSensitiveData</c>. Erro de rede = "fetch failed"; tempo esgotado = "Request timeout after &lt;n&gt;ms"; conexão recusada pela
/// política de destino = a mensagem do guarda e <see cref="WebhookHttpResult.BlockedTarget"/>. O <see cref="HttpClient"/> vem do Worker (conexão com a
/// política de destino, sem seguir redirecionamento); nos testes, um <see cref="HttpMessageHandler"/> dublê.
/// </summary>
public sealed class WebhookHttpClient(HttpClient client, TimeProvider time)
{
    public const int MaxResponseBodyChars = 10 * 1024;

    private static readonly HashSet<string> ProtectedHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "content-type", "x-bi-event-id", "x-bi-event-type", "x-bi-event-version", "x-bi-correlation-id", "x-bi-timestamp", "x-bi-idempotency-key",
        "x-bi-signature",
    };

    /// <summary>Cabeçalhos da própria conexão (<c>CONNECTION_HEADERS</c> do Node): o cliente HTTP cuida deles; um personalizado com esses nomes é ignorado.</summary>
    private static readonly HashSet<string> ConnectionHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "host", "content-length", "transfer-encoding", "connection", "keep-alive", "upgrade", "expect", "te", "trailer", "proxy-connection",
    };

    private static readonly HashSet<string> Unsupported = new(StringComparer.Ordinal) { "CONNECT", "TRACE", "TRACK" };

    /// <summary>Cabeçalhos da tentativa, na ordem do Node (o objeto <c>headers</c> do <c>send</c>, o que vai mascarado para a tentativa).</summary>
    public static List<KeyValuePair<string, string>> BuildHeaders(WebhookRequest request)
    {
        var headers = new List<KeyValuePair<string, string>>
        {
            new("Content-Type", "application/json"),
            new("x-bi-event-id", request.EventId),
            new("x-bi-event-type", request.EventType),
            new("x-bi-event-version", request.SchemaVersion),
            new("x-bi-correlation-id", request.CorrelationId ?? string.Empty),
            new("x-bi-timestamp", request.OccurredAt),
            new("x-bi-idempotency-key", request.IdempotencyKey),
        };
        // readStoredJson tolera o texto gravado em dobro pelas versões anteriores (antes os personalizados viravam "0", "1", …); malformado = ignora.
        if (!string.IsNullOrEmpty(request.HeadersJson) && WebhookStoredJson.Read(request.HeadersJson) is { ValueKind: JsonValueKind.Object } custom)
            foreach (var (key, value) in JsJson.Entries(custom))
                if (value.ValueKind == JsonValueKind.String && !ProtectedHeaders.Contains(key) && !ConnectionHeaders.Contains(key))
                    Set(headers, key, value.GetString()!);
        Set(headers, "x-bi-signature", WebhookSignature.Sign(request.PayloadJson, request.Secret));
        return headers;
    }

    private static void Set(List<KeyValuePair<string, string>> headers, string key, string value)
    {
        var index = headers.FindIndex(h => h.Key == key);
        if (index >= 0) headers[index] = new(key, value);
        else headers.Add(new(key, value));
    }

    private static string MaskedJson(IEnumerable<KeyValuePair<string, string>> headers)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in headers) map[key] = value;
        return SensitiveDataMasker.MaskToJson(map) ?? "{}";
    }

    public async Task<WebhookHttpResult> SendAsync(WebhookRequest request, CancellationToken stoppingToken = default)
    {
        var started = time.GetTimestamp();
        var headers = BuildHeaders(request);
        var requestHeadersMasked = MaskedJson(headers);

        int? status = null;
        var responseHeaders = new List<KeyValuePair<string, string>>();
        var body = string.Empty;
        int? retryAfterMs = null;
        string? error = null;
        var blocked = false;

        var method = request.HttpMethod.ToUpperInvariant();
        if (method is "GET" or "HEAD") error = "Request with GET/HEAD method cannot have body.";
        else if (method.Length == 0) error = $"'{request.HttpMethod}' is not a valid HTTP method.";
        else if (!method.All(IsTokenChar)) error = $"Method must be a valid HTTP token [\"{method}\"]"; // ERR_INVALID_HTTP_TOKEN do http.request
        else if (Unsupported.Contains(method)) error = $"'{method}' HTTP method is unsupported.";
        else
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(Math.Max(0, request.TimeoutMs)), time);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, stoppingToken);
            try
            {
                using var message = new HttpRequestMessage(new HttpMethod(method), request.TargetUrl)
                {
                    Content = new ByteArrayContent(Encoding.UTF8.GetBytes(request.PayloadJson)),
                };
                // { Accept: '*/*', 'User-Agent': 'node', ...headers }: os personalizados (qualquer caixa) prevalecem.
                if (!headers.Any(h => h.Key.Equals("accept", StringComparison.OrdinalIgnoreCase))) message.Headers.TryAddWithoutValidation("Accept", "*/*");
                if (!headers.Any(h => h.Key.Equals("user-agent", StringComparison.OrdinalIgnoreCase))) message.Headers.TryAddWithoutValidation("User-Agent", "node");
                foreach (var (key, value) in headers)
                    if (!message.Headers.TryAddWithoutValidation(key, value)) message.Content.Headers.TryAddWithoutValidation(key, value);

                using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, linked.Token);
                status = (int)response.StatusCode;
                responseHeaders = response.Headers.Concat(response.Content.Headers)
                    .GroupBy(h => h.Key.ToLowerInvariant())
                    .OrderBy(g => g.Key, StringComparer.Ordinal)
                    .Select(g => new KeyValuePair<string, string>(g.Key, string.Join(", ", g.SelectMany(h => h.Value))))
                    .ToList();
                var retryAfter = responseHeaders.FirstOrDefault(h => h.Key == "retry-after").Value;
                if (retryAfter is not null && NodeCompat.JsParseInt(retryAfter) is var seconds && !double.IsNaN(seconds) && seconds > 0)
                    retryAfterMs = (int)Math.Min(seconds * 1000, int.MaxValue);
                // Redirecionamento não é seguido (antes seguia — SSRF por redirecionamento): a tentativa falha e o motivo fica registrado.
                if (status is >= 300 and < 400) error = WebhookMessages.RedirecionamentoNaoSeguido(status.Value);
                body = await ReadBodyAsync(response.Content, linked.Token);
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested && !stoppingToken.IsCancellationRequested)
            {
                error = $"Request timeout after {request.TimeoutMs}ms";
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                if (FindBlocked(ex) is { } refused)
                {
                    // Destino recusado na conexão (DNS trocado depois da conferência): nada foi enviado nem recebido.
                    blocked = true;
                    error = refused.Message;
                    status = null;
                    responseHeaders = [];
                    body = string.Empty;
                    retryAfterMs = null;
                }
                else
                {
                    error = "fetch failed";
                }
            }
        }

        var duration = (int)Math.Min(time.GetElapsedTime(started).TotalMilliseconds, int.MaxValue);
        return new WebhookHttpResult(status, requestHeadersMasked, MaskedJson(responseHeaders), body, duration, retryAfterMs, error, blocked);
    }

    /// <summary>
    /// O corpo como o Node de 30/11 (<c>Buffer.toString('utf8')</c>: sequência inválida = U+FFFD; o BOM fica como caractere), cortado em 10 KB com
    /// "...[truncated]" — lê só o necessário.
    /// </summary>
    private static async Task<string> ReadBodyAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false);
        var buffer = new char[MaxResponseBodyChars + 2];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await reader.ReadAsync(buffer.AsMemory(read, buffer.Length - read), cancellationToken);
            if (n == 0) break;
            read += n;
        }
        var text = new string(buffer, 0, read);
        return text.Length > MaxResponseBodyChars ? text[..MaxResponseBodyChars] + "...[truncated]" : text;
    }

    private static Exception? FindBlocked(Exception ex)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
            if (current is WebhookTargetBlockedException) return current;
        return null;
    }

    private static bool IsTokenChar(char c) => c is > ' ' and < '\u007f' && "()<>@,;:\\\"/[]?={}".IndexOf(c) < 0;
}
