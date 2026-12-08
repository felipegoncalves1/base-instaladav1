using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Etapa 9b, parte B: regras puras dos webhooks comparadas ao Node — cifra dos segredos (vetor gerado com o <c>crypto</c> do Node), assinatura HMAC,
/// regras de tentativa, filtros da assinatura, política de destino (SSRF), <c>JSON.stringify</c>/<c>String()</c> do JavaScript e o envio HTTP com um
/// <see cref="HttpMessageHandler"/> dublê (nenhuma chamada HTTP real).
/// </summary>
public sealed class Etapa9bWebhookRulesTests
{
    private const string KeyHex = "000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f";

    /// <summary>Gerado no Node 24: <c>createCipheriv('aes-256-gcm', key, iv=a1a2…ac)</c> de "segredo-do-webhook ção".</summary>
    private const string NodeCiphertext = "a1a2a3a4a5a6a7a8a9aaabac:7981ca26b7ca82b809c53c51942409bd:558ae01d91315142ea119f0731a0a41c0dfc0aecd086f7e8";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static WebhookSecretCrypto Crypto(string? key = KeyHex) => new(Options.Create(new WebhookCryptoOptions { EncryptionKey = key }));

    // ── Cifra e assinatura ───────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Segredo_cifrado_pelo_Node_e_decifrado_pelo_NET_e_vice_versa()
    {
        Assert.Equal("segredo-do-webhook ção", Crypto().Decrypt(NodeCiphertext));
        Assert.Equal("segredo-do-webhook ção", Crypto("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=").Decrypt(NodeCiphertext)); // a mesma chave em base64
        Assert.Equal("segredo-do-webhook ção", Crypto($"  {KeyHex.ToUpperInvariant()}\n").Decrypt(NodeCiphertext));

        var encrypted = Crypto().Encrypt("outro segredo");
        Assert.Matches("^[0-9a-f]{24}:[0-9a-f]{32}:[0-9a-f]+$", encrypted); // iv:tag:cifra em hex minúsculo, como o Node grava
        Assert.True(WebhookSecretCrypto.IsValidFormat(encrypted));
        Assert.Equal("outro segredo", Crypto().Decrypt(encrypted));
        Assert.NotEqual(encrypted, Crypto().Encrypt("outro segredo")); // IV aleatório
    }

    [Fact]
    public void Erros_da_chave_e_do_formato_com_as_mensagens_do_Node()
    {
        Assert.Equal(WebhookMessages.ChaveAusente, Assert.Throws<WebhookException>(() => Crypto(null).Encrypt("x")).Message);
        Assert.Equal(WebhookMessages.ChaveAusente, Assert.Throws<WebhookException>(() => Crypto("   ").Encrypt("x")).Message);
        Assert.Equal(WebhookMessages.ChaveInvalida, Assert.Throws<WebhookException>(() => Crypto("curta").Encrypt("x")).Message);
        Assert.Equal(WebhookMessages.FormatoCifraInvalido, Assert.Throws<WebhookException>(() => Crypto().Decrypt("aa:bb")).Message);
        var adulterado = NodeCiphertext[..^2] + "00";
        Assert.Equal(WebhookMessages.CifraNaoAutenticada, Assert.Throws<WebhookException>(() => Crypto().Decrypt(adulterado)).Message);
        Assert.Equal(WebhookMessages.CifraNaoAutenticada,
            Assert.Throws<WebhookException>(() => Crypto("ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff").Decrypt(NodeCiphertext)).Message);
        // Buffer.from(x, 'base64') do Node: alfabeto base64url aceito e caracteres estranhos ignorados.
        Assert.Equal(Convert.FromHexString(KeyHex), WebhookSecretCrypto.ParseKey("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8"));
        Assert.Equal(Convert.FromHexString(KeyHex), WebhookSecretCrypto.ParseKey("AAECAwQFBgcI CQoLDA0ODxAREhMUFRYXGBkaGxwdHh8="));
        Assert.False(WebhookSecretCrypto.IsValidFormat("a:b:c"));
    }

    [Fact]
    public void Assinatura_sha256_igual_a_do_Node_e_comparacao_em_tempo_constante()
    {
        const string body = """{"eventId":"e1","data":{"a":1}}""";
        const string expected = "sha256=ac75816a3eb256a988744b9be21f1d7da31c79b6e7a1dac19be21184613b74ce"; // createHmac no Node 24
        Assert.Equal(expected, WebhookSignature.Sign(body, "segredo-do-webhook ção"));
        Assert.True(WebhookSignature.Verify(body, expected, "segredo-do-webhook ção"));
        Assert.False(WebhookSignature.Verify(body, expected[..^1] + "0", "segredo-do-webhook ção"));
        Assert.False(WebhookSignature.Verify(body, "sha256=curta", "segredo-do-webhook ção"));
    }

    // ── Tentativas ───────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Regras_de_tentativa_e_atrasos_como_o_WebhookRetryService()
    {
        // Item 5 (Node de 30/11): qualquer 2xx (200–299) e 409 = entregue (antes só 202 e 409).
        Assert.All(new int?[] { 200, 201, 202, 204, 299, 409 }, s => Assert.True(WebhookRetryPolicy.IsSuccess(s)));
        Assert.All(new int?[] { 199, 300, 302, 404, 500, null }, s => Assert.False(WebhookRetryPolicy.IsSuccess(s)));
        Assert.All(new int?[] { 400, 401, 403, 422 }, s => Assert.True(WebhookRetryPolicy.IsDefinitiveFailure(s)));
        Assert.False(WebhookRetryPolicy.IsDefinitiveFailure(500) || WebhookRetryPolicy.IsDefinitiveFailure(null));
        Assert.True(WebhookRetryPolicy.ShouldRetry(null, 1, 5) && WebhookRetryPolicy.ShouldRetry(429, 1, 5) && WebhookRetryPolicy.ShouldRetry(503, 3, 5)
                    && WebhookRetryPolicy.ShouldRetry(302, 1, 5));
        Assert.False(WebhookRetryPolicy.ShouldRetry(400, 1, 5) || WebhookRetryPolicy.ShouldRetry(202, 1, 5) || WebhookRetryPolicy.ShouldRetry(200, 1, 5)
                     || WebhookRetryPolicy.ShouldRetry(500, 5, 5));

        var now = new DateTime(2026, 11, 30, 10, 0, 0);
        double Delay(int attempts, string? strategy = null, int? retryAfter = null, double random = 0.5) =>
            (WebhookRetryPolicy.NextRetryAt(now, attempts, strategy, retryAfter, () => random) - now).TotalMilliseconds;
        Assert.Equal((60_000, 300_000, 3_600_000, 3_600_000), (Delay(1), Delay(2), Delay(4), Delay(9)));
        Assert.Equal(120_000, Delay(1, null, 120_000)); // Retry-After prevalece
        Assert.Equal(10_000, Delay(1, """{"delays":[0,10000,20000]}"""));
        Assert.Equal(10_000, Delay(5, """{"delays":[0,10000]}""")); // índice além da lista = o último
        Assert.Equal(60_000, Delay(1, "{inválido")); // JSON mal formado = padrões
        Assert.Equal(60_000, Delay(1, "null"));
        Assert.Equal(60_000, Delay(1, """{"delays":[]}"""));
        // Node de 30/11: delays só com números finitos ≥ 0 (senão os padrões); estratégia gravada em dobro passa a valer; lista/número = padrões.
        Assert.Equal(60_000, Delay(1, """{"delays":[0,1000,"x"]}"""));
        Assert.Equal(60_000, Delay(1, """{"delays":[0,-1000]}"""));
        Assert.Equal(60_000, Delay(1, """{"delays":[0,1e400]}"""));
        Assert.Equal(1000, Delay(1, JsonSerializer.Serialize(JsonSerializer.Serialize(new { delays = new[] { 0, 1000, 2000 } }))));
        Assert.Equal(60_000, Delay(1, "[0,1000]"));
        // Dispersão opcional: ± jitterPercent% (Math.random() = 0 → −20%; 1 → +20%); nunca no Retry-After.
        Assert.Equal((48_000, 72_000, 60_000), (Delay(1, """{"jitterPercent":20}""", random: 0), Delay(1, """{"jitterPercent":20}""", random: 1),
            Delay(1, """{"jitterPercent":20}""", random: 0.5)));
        Assert.Equal(120_000, Delay(1, """{"jitterPercent":50}""", 120_000, 0));
        Assert.Equal(0, WebhookRetryPolicy.ApplyJitter(100, 300, () => 0)); // limitado a 100% e nunca negativo
    }

    // ── Filtros da assinatura ────────────────────────────────────────────────────────────────────────────────────────

    private static JsonElement Data(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void Filtros_status_filter_permissivo_e_filter_json_estrito()
    {
        Assert.True(WebhookSubscriptionFilters.MatchesStatusFilter(null, Data("""{"statusNovo":"X"}""")));
        Assert.True(WebhookSubscriptionFilters.MatchesStatusFilter("  ", Data("""{"statusNovo":"X"}""")));
        Assert.True(WebhookSubscriptionFilters.MatchesStatusFilter("ATIVO, encerrado", Data("""{"statusNovo":"Encerrado"}""")));
        Assert.True(WebhookSubscriptionFilters.MatchesStatusFilter("ATIVO", Data("""{"statusNovo":null,"status":"ativo"}""")));
        Assert.False(WebhookSubscriptionFilters.MatchesStatusFilter("ATIVO", Data("""{"statusNovo":"ENCERRADO","status":"ATIVO"}""")));
        Assert.True(WebhookSubscriptionFilters.MatchesStatusFilter("ATIVO", Data("""{"outro":1}"""))); // evento sem situação: passa
        Assert.True(WebhookSubscriptionFilters.MatchesStatusFilter(" , ", Data("""{"status":"X"}""")));

        Assert.True(WebhookSubscriptionFilters.MatchesFilterJson("""{"projetoId":[1,2],"tipo":"A"}""", Data("""{"projetoId":2,"tipo":"A"}""")));
        Assert.True(WebhookSubscriptionFilters.MatchesFilterJson("""{"projetoId":"2"}""", Data("""{"projetoId":2}"""))); // String() dos dois lados
        Assert.False(WebhookSubscriptionFilters.MatchesFilterJson("""{"projetoId":[1,2]}""", Data("""{"projetoId":3}""")));
        Assert.False(WebhookSubscriptionFilters.MatchesFilterJson("""{"projetoId":1}""", Data("""{}"""))); // campo ausente = não casa
        Assert.True(WebhookSubscriptionFilters.MatchesFilterJson("""{"x":"undefined"}""", Data("""{}"""))); // String(undefined)
        Assert.True(WebhookSubscriptionFilters.MatchesFilterJson("{mal formado", Data("""{"a":1}""")));
        // Item 6 (Node de 30/11): "null" não lança mais (antes travava o evento na fila) — sem filtro.
        Assert.True(WebhookSubscriptionFilters.MatchesFilterJson("null", Data("""{"a":1}""")));
        Assert.False(WebhookSubscriptionFilters.MatchesFilterJson(JsonSerializer.Serialize("""{"a":2}"""), Data("""{"a":1}"""))); // gravado em dobro: filtra
    }

    [Fact]
    public void ParseFilterConditions_so_objeto_filtra_como_o_Node()
    {
        // Os casos do etapa9b-correcoes.test.ts (item 6).
        foreach (var semFiltro in new[] { "null", "[1,2]", "42", "\"abc\"", "{mal formado", "  ", "", null })
            Assert.Null(WebhookSubscriptionFilters.ParseFilterConditions(semFiltro));
        Assert.Equal("""{"projetoId":1}""", WebhookSubscriptionFilters.ParseFilterConditions("""{"projetoId":1}""")!.Value.GetRawText());
        Assert.Equal("""{"projetoId":1}""",
            WebhookSubscriptionFilters.ParseFilterConditions(JsonSerializer.Serialize("""{"projetoId":1}"""))!.Value.GetRawText());
    }

    // ── JSON das assinaturas gravado uma vez (utils/storedJson.ts) ───────────────────────────────────────────────────

    [Fact]
    public void ToStored_grava_uma_camada_e_recusa_o_que_nao_e_objeto_JSON_no_campo()
    {
        // Os casos do webhook-json-gravacao.test.ts.
        Assert.Equal("""{"X-Token":"abc"}""", WebhookStoredJson.ToStored(Data("\"{\\\"X-Token\\\":\\\"abc\\\"}\""), "headersJson").Value);
        Assert.Equal("""{"X-Token":"abc"}""", WebhookStoredJson.ToStored(Data("""{"X-Token":"abc"}"""), "headersJson").Value);
        // Lista não é objeto (Node 30/11, item 110): 400 no campo, texto ou valor.
        Assert.Equal(WebhookMessages.ObjetoJsonEsperado, WebhookStoredJson.ToStored(Data("\" [1, 2] \""), "filterJson").Error?.Message);
        Assert.Equal(WebhookMessages.ObjetoJsonEsperado, WebhookStoredJson.ToStored(Data("[1,2]"), "headersJson").Error?.Message);
        foreach (var vazio in new[] { "\"\"", "\"   \"", "\"null\"", "null" })
            Assert.Equal(((string?)null, (Techub.Core.Application.Results.Error?)null), WebhookStoredJson.ToStored(Data(vazio), "filterJson"));
        Assert.Equal(((string?)null, (Techub.Core.Application.Results.Error?)null), WebhookStoredJson.ToStored(null, "filterJson"));

        void Recusa(string json, string field, string message)
        {
            var error = WebhookStoredJson.ToStored(Data(json), field).Error!;
            Assert.Equal((400, message, "field", (string?)field), (error.Status, error.Message, error.DetailsOrEmpty.Single().Entries[0].Key,
                (string?)error.DetailsOrEmpty.Single()["field"]));
        }
        Recusa("\"{x\"", "headersJson", "JSON inválido.");
        Recusa("\"5\"", "retryStrategyJson", "Informe um objeto JSON.");
        Recusa("5", "filterJson", "Informe um objeto JSON.");
        Recusa("false", "filterJson", "Informe um objeto JSON.");
        Recusa("\"\\\"texto\\\"\"", "filterJson", "Informe um objeto JSON.");
    }

    [Fact]
    public void Read_le_o_gravado_certo_e_o_gravado_em_dobro_pelas_versoes_anteriores()
    {
        Assert.Equal("""{"a":1}""", WebhookStoredJson.Read("""{"a":1}""")!.Value.GetRawText());
        Assert.Equal("""{"a":1}""", WebhookStoredJson.Read(JsonSerializer.Serialize("""{"a":1}"""))!.Value.GetRawText());
        Assert.Null(WebhookStoredJson.Read("{x"));
        Assert.Null(WebhookStoredJson.Read(null));
        Assert.Null(WebhookStoredJson.Read("   "));
        Assert.Null(WebhookStoredJson.Read(JsonSerializer.Serialize("{x"))); // texto em dobro que não é JSON
        Assert.Equal(JsonValueKind.String, WebhookStoredJson.Read("\"  \"")!.Value.ValueKind); // texto vazio fica texto (não é objeto)
        Assert.False(WebhookStoredJson.IsObject(WebhookStoredJson.Read("[1]")));
        Assert.True(WebhookStoredJson.IsObject(WebhookStoredJson.Read(JsonSerializer.Serialize("""{"b":2}"""))));
    }

    // ── JavaScript ───────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void JSON_stringify_String_e_Object_entries_do_JavaScript()
    {
        // Vetor do Node 24: JSON.stringify(JSON.parse(x)) — índices primeiro, chave repetida na primeira posição com o último valor, números do JS.
        var input = Data("""{"b":1,"2":2,"a":{"x":[1,2.50,"é\u0001",1e21,0.0000001]},"1":true,"b":3}""");
        Assert.Equal("{\"1\":true,\"2\":2,\"b\":3,\"a\":{\"x\":[1,2.5,\"é\\u0001\",1e+21,1e-7]}}", JsJson.Stringify(input));
        Assert.Equal("1,2,,,[object Object]", JsJson.ToJsString(Data("""[1,[2,null],null,{"a":1}]""")));
        Assert.Equal(("null", "undefined", "1.5", "true"), (JsJson.ToJsString(Data("null")), JsJson.ToJsString(null), JsJson.ToJsString(Data("1.50")),
            JsJson.ToJsString(Data("true"))));
        Assert.Equal([("0", "a"), ("1", "b")], JsJson.Entries(Data("\"ab\"")).Select(e => (e.Key, e.Value.GetString())));
        Assert.Empty(JsJson.Entries(Data("5")));
        Assert.Equal(3, JsJson.Get(Data("""{"a":1,"a":3}"""), "a")!.Value.GetInt32());
    }

    // ── Política de destino (SSRF) ───────────────────────────────────────────────────────────────────────────────────

    private sealed class Resolver(Dictionary<string, string[]> hosts) : IHostAddressResolver
    {
        public Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken = default) =>
            hosts.TryGetValue(host, out var addresses)
                ? Task.FromResult<IReadOnlyList<IPAddress>>(addresses.Select(IPAddress.Parse).ToList())
                : throw new System.Net.Sockets.SocketException(11001);
    }

    private static WebhookTargetGuard Guard(WebhookTargetPolicy? policy = null, Dictionary<string, string[]>? hosts = null) =>
        new(new Resolver(hosts ?? []), Options.Create(policy ?? new WebhookTargetPolicy()));

    [Fact]
    public async Task Destino_bloqueia_o_que_o_Node_bloqueia_e_os_internos_salvo_liberados()
    {
        var guard = Guard(hosts: new() { ["metadata.local"] = ["10.0.0.1", "169.254.169.254"], ["ok.exemplo"] = ["200.1.1.1"], ["interno.local"] = ["192.168.1.9"] });
        Assert.Equal(WebhookMessages.UrlInvalida, await guard.CheckAsync("nada", Ct));
        Assert.Equal(WebhookMessages.UrlInvalida, await guard.CheckAsync("/caminho/relativo", Ct));
        Assert.Equal(WebhookMessages.ProtocoloInvalido, await guard.CheckAsync("ftp://ok.exemplo", Ct));
        Assert.Equal(WebhookMessages.ProtocoloInvalido, await guard.CheckAsync("javascript:alert(1)", Ct));
        var nodeBlocked = new[] { "http://169.254.169.254/x", "http://0.0.0.0", "http://224.0.0.1", "http://255.255.255.255", "http://[fe80::1]", "http://[ff02::1]",
            "http://[::]", "http://[::ffff:169.254.169.254]", "http://[::ffff:a9fe:a9fe]" };
        var results = new List<(string Url, string? Message)>();
        foreach (var url in nodeBlocked) results.Add((url, await guard.CheckAsync(url, Ct)));
        Assert.Equal(nodeBlocked.Select(u => (u, (string?)WebhookMessages.IpBloqueado)), results);
        Assert.Equal(WebhookMessages.HostBloqueado("metadata.local"), await guard.CheckAsync("https://metadata.local/x", Ct)); // algum endereço bloqueado
        Assert.Null(await guard.CheckAsync("https://ok.exemplo/hook", Ct));
        Assert.Null(await guard.CheckAsync("HTTPS://OK.EXEMPLO/hook", Ct));
        Assert.Null(await guard.CheckAsync("https://nao-resolve.exemplo", Ct)); // DNS falhou: passa

        // Só do .NET: internos bloqueados por padrão.
        foreach (var url in new[] { "http://127.0.0.1:3000", "http://10.1.2.3", "http://172.16.0.1", "http://172.31.255.255", "http://192.168.0.10", "http://100.64.0.1",
                     "http://[::1]", "http://[fd00::1]", "http://[::ffff:127.0.0.1]" })
            Assert.Equal(WebhookMessages.IpInterno, await guard.CheckAsync(url, Ct));
        Assert.Equal(WebhookMessages.HostInterno("interno.local"), await guard.CheckAsync("http://interno.local", Ct));
        Assert.Null(await guard.CheckAsync("http://172.32.0.1", Ct)); // fora de 172.16/12
        // Node de 30/11 (item 1): os mesmos internos; IPv4 mapeado em IPv6 (inclusive hexadecimal) conferido como IPv4; o decimal do WHATWG URL.
        foreach (var url in new[] { "http://[fec0::1]", "http://[::ffff:7f00:1]", "http://[0:0:0:0:0:ffff:c0a8:0101]", "http://[fd12:3456::1]", "http://2130706433/x" })
            Assert.Equal(WebhookMessages.IpInterno, await guard.CheckAsync(url, Ct));
        Assert.Equal(WebhookMessages.IpBloqueado, await guard.CheckAsync("http://[febf::1]", Ct));
        foreach (var url in new[] { "http://100.128.0.1", "http://100.63.255.255", "http://172.15.255.255", "http://[2001:4860:4860::8888]" })
            Assert.Null(await guard.CheckAsync(url, Ct));

        // Liberados: WEBHOOK_ALLOW_PRIVATE_TARGETS=true (o comportamento do Node) ou a rede listada; o que o Node bloqueia continua bloqueado.
        var aberto = Guard(new WebhookTargetPolicy { AllowPrivateTargets = true });
        Assert.Null(await aberto.CheckAsync("http://localhost.test:1", Ct));
        Assert.Null(await aberto.CheckAsync("http://10.1.2.3", Ct));
        Assert.Equal(WebhookMessages.IpBloqueado, await aberto.CheckAsync("http://169.254.169.254", Ct));
        var policy = new WebhookTargetPolicy();
        policy.AllowedNetworks.AddRange(WebhookTargetPolicy.ParseNetworks("10.0.5.20, 192.168.10.0/24;fd00::/8"));
        var lista = Guard(policy);
        Assert.Null(await lista.CheckAsync("http://10.0.5.20/hook", Ct));
        Assert.Null(await lista.CheckAsync("http://192.168.10.77/hook", Ct));
        Assert.Equal(WebhookMessages.IpInterno, await lista.CheckAsync("http://10.0.5.21/hook", Ct));
        Assert.Throws<InvalidOperationException>(() => WebhookTargetPolicy.ParseNetworks("10.0.0.0/8, rede-errada"));

        // parseAllowedTargetNetworks do Node: separadores vírgula, ponto e vírgula ou espaço em branco; IP sozinho = /32 ou /128; bits além do prefixo
        // ignorados (como o BlockList.addSubnet); IP estrito do net.isIP; a lista nunca libera link-local/metadados.
        Assert.Equal(["10.0.5.0/24", "192.168.1.20/32", "fd00::/8", "10.0.0.0/8"],
            WebhookTargetPolicy.ParseNetworks("10.0.5.0/24; 192.168.1.20\tfd00::/8\n10.1.2.3/8").Select(n => n.ToString()));
        foreach (var invalida in new[] { "abc", "10.0.0.0/33", "::1/129", "1.2.3.4/x", "010.0.0.1", "10.0.0.1/", "1.2.3", "fe80::1%eth0", "10.0.0.0/0008" })
            Assert.Throws<InvalidOperationException>(() => WebhookTargetPolicy.ParseNetworks(invalida));
        var metadados = new WebhookTargetPolicy();
        metadados.AllowedNetworks.AddRange(WebhookTargetPolicy.ParseNetworks("169.254.0.0/16, 10.0.5.0/24"));
        Assert.Equal(WebhookMessages.IpBloqueado, await Guard(metadados).CheckAsync("http://169.254.169.254", Ct));
        Assert.Null(await Guard(metadados).CheckAsync("http://[::ffff:10.0.5.9]/x", Ct)); // mapeado: conferido como IPv4 contra a lista
    }

    // ── Envio HTTP (dublê de HttpMessageHandler) ────────────────────────────────────────────────────────────────────

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
            return await respond(request, cancellationToken);
        }
    }

    private static WebhookRequest Request(string? headers = null, string method = "post", int timeout = 10_000) => new(
        "https://hooks.cliente.com.br/bi", method, headers, "segredo-do-webhook ção", timeout, """{"eventId":"e1","data":{"a":1}}""", "e1", "ciclo.encerrado",
        "1.0", null, "e1_7", "2026-11-30T13:00:00.123Z");

    [Fact]
    public async Task Envio_com_os_cabecalhos_canonicos_a_assinatura_e_a_resposta_mascarada()
    {
        var handler = new StubHandler((_, _) =>
        {
            var response = new HttpResponseMessage((HttpStatusCode)202) { Content = new StringContent("aceito ção", Encoding.UTF8, "text/plain") };
            response.Headers.Add("Set-Cookie", "sessao=abc");
            response.Headers.Add("X-Request-Id", "r-1");
            return Task.FromResult(response);
        });
        var client = new WebhookHttpClient(new HttpClient(handler), TimeProvider.System);
        var result = await client.SendAsync(Request("""{"Authorization":"Bearer x","x-bi-signature":"falsa","Content-Type":"text/xml","X-Numero":5,"X-Origem":"bi"}"""),
            TestContext.Current.CancellationToken);

        var (sent, body) = Assert.Single(handler.Requests);
        Assert.Equal((HttpMethod.Post, "https://hooks.cliente.com.br/bi", """{"eventId":"e1","data":{"a":1}}"""), (sent.Method, sent.RequestUri!.ToString(), body));
        string Header(string name) => sent.Headers.TryGetValues(name, out var v) ? string.Join(",", v) : string.Join(",", sent.Content!.Headers.GetValues(name));
        Assert.Equal(("application/json", "e1", "ciclo.encerrado", "1.0", "", "2026-11-30T13:00:00.123Z", "e1_7", "Bearer x", "bi"),
            (Header("Content-Type"), Header("x-bi-event-id"), Header("x-bi-event-type"), Header("x-bi-event-version"), Header("x-bi-correlation-id"),
                Header("x-bi-timestamp"), Header("x-bi-idempotency-key"), Header("Authorization"), Header("X-Origem")));
        Assert.Equal("sha256=ac75816a3eb256a988744b9be21f1d7da31c79b6e7a1dac19be21184613b74ce", Header("x-bi-signature")); // a canônica, não a "falsa"
        Assert.False(sent.Headers.Contains("X-Numero")); // só valores texto

        Assert.Equal((202, "aceito ção", (int?)null, (string?)null), (result.ResponseStatus, result.ResponseBodyTruncated, result.RetryAfterMs, result.ErrorMessage));
        // Cabeçalhos registrados com a máscara do sensitiveData.ts (Authorization e Set-Cookie) e na ordem do objeto do Node.
        Assert.Equal("""{"Content-Type":"application/json","x-bi-event-id":"e1","x-bi-event-type":"ciclo.encerrado","x-bi-event-version":"1.0","x-bi-correlation-id":"","x-bi-timestamp":"2026-11-30T13:00:00.123Z","x-bi-idempotency-key":"e1_7","Authorization":"***MASKED***","X-Origem":"bi","x-bi-signature":"sha256=ac75816a3eb256a988744b9be21f1d7da31c79b6e7a1dac19be21184613b74ce"}""",
            result.RequestHeadersMaskedJson);
        using var responseHeaders = JsonDocument.Parse(result.ResponseHeadersMaskedJson);
        Assert.Equal(["content-type", "set-cookie", "x-request-id"], responseHeaders.RootElement.EnumerateObject().Select(p => p.Name)); // minúsculos e em ordem
        Assert.Equal("***MASKED***", responseHeaders.RootElement.GetProperty("set-cookie").GetString());
    }

    [Fact]
    public async Task Envio_le_Retry_After_corta_o_corpo_e_traduz_as_falhas_como_o_fetch()
    {
        var big = new string('x', WebhookHttpClient.MaxResponseBodyChars + 50);
        var handler = new StubHandler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent(big) };
            response.Headers.TryAddWithoutValidation("Retry-After", "120");
            return Task.FromResult(response);
        });
        var result = await new WebhookHttpClient(new HttpClient(handler), TimeProvider.System).SendAsync(Request(), TestContext.Current.CancellationToken);
        Assert.Equal((429, 120_000), (result.ResponseStatus, result.RetryAfterMs!.Value));
        Assert.Equal(new string('x', WebhookHttpClient.MaxResponseBodyChars) + "...[truncated]", result.ResponseBodyTruncated);

        // Erro de rede = "fetch failed" (a mensagem do fetch do Node), sem status.
        var falha = new StubHandler((_, _) => throw new HttpRequestException("No such host is known."));
        result = await new WebhookHttpClient(new HttpClient(falha), TimeProvider.System).SendAsync(Request(), TestContext.Current.CancellationToken);
        Assert.Equal(((int?)null, "fetch failed"), (result.ResponseStatus, result.ErrorMessage));

        // Destino recusado na conexão (o Worker confere cada conexão): a mensagem do guarda.
        var bloqueado = new StubHandler((_, _) => throw new HttpRequestException("x", new WebhookTargetBlockedException(WebhookMessages.IpInterno)));
        result = await new WebhookHttpClient(new HttpClient(bloqueado), TimeProvider.System).SendAsync(Request(), TestContext.Current.CancellationToken);
        Assert.Equal(WebhookMessages.IpInterno, result.ErrorMessage);

        // Tempo esgotado (o AbortController do Node).
        var lento = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        });
        result = await new WebhookHttpClient(new HttpClient(lento), TimeProvider.System).SendAsync(Request(timeout: 30), TestContext.Current.CancellationToken);
        Assert.Equal(((int?)null, "Request timeout after 30ms"), (result.ResponseStatus, result.ErrorMessage));

        // GET/HEAD com corpo: o fetch recusa antes de enviar.
        var nunca = new StubHandler((_, _) => throw new InvalidOperationException("não devia enviar"));
        result = await new WebhookHttpClient(new HttpClient(nunca), TimeProvider.System).SendAsync(Request(method: "get"), TestContext.Current.CancellationToken);
        Assert.Equal("Request with GET/HEAD method cannot have body.", result.ErrorMessage);
        Assert.Empty(nunca.Requests);

        // headers_json mal formado ou null: só os canônicos.
        Assert.Equal(8, WebhookHttpClient.BuildHeaders(Request("{mal")).Count);
        Assert.Equal(8, WebhookHttpClient.BuildHeaders(Request("null")).Count);
    }

    [Fact]
    public async Task Envio_nao_segue_redirecionamento_marca_destino_recusado_e_le_os_cabecalhos_gravados_em_dobro()
    {
        // Item 2 (Node de 30/11): o 3xx volta como resposta — uma requisição só, a tentativa falha com o motivo (nunca é sucesso).
        var redireciona = new StubHandler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Found) { Content = new StringContent("moved") };
            response.Headers.Location = new Uri("http://169.254.169.254/latest/meta-data");
            return Task.FromResult(response);
        });
        var result = await new WebhookHttpClient(new HttpClient(redireciona), TimeProvider.System).SendAsync(Request(), Ct);
        Assert.Single(redireciona.Requests);
        Assert.Equal((302, WebhookMessages.RedirecionamentoNaoSeguido(302), "moved", false), (result.ResponseStatus!.Value, result.ErrorMessage,
            result.ResponseBodyTruncated, result.BlockedTarget));
        Assert.Equal("Redirecionamento não seguido (HTTP 302): webhooks não seguem redirecionamento. Atualize a URL de destino da assinatura.",
            result.ErrorMessage);

        // Conexão recusada pela política de destino: nada da resposta e a marca de destino recusado (o despachante marca FAILED definitivo).
        var recusado = new StubHandler((_, _) => throw new HttpRequestException("x", new WebhookTargetBlockedException(WebhookMessages.HostInterno("h"))));
        result = await new WebhookHttpClient(new HttpClient(recusado), TimeProvider.System).SendAsync(Request(), Ct);
        Assert.Equal(((int?)null, "", "{}", WebhookMessages.HostInterno("h"), true), (result.ResponseStatus, result.ResponseBodyTruncated,
            result.ResponseHeadersMaskedJson, result.ErrorMessage, result.BlockedTarget));

        // Item 17: headers_json gravado em dobro pelas versões anteriores é lido (antes virava "0", "1", …); cabeçalhos da conexão ignorados; só
        // objeto; Accept e User-Agent do Node enviados (os personalizados prevalecem).
        var emDobro = JsonSerializer.Serialize("""{"X-Api-Key":"k","Host":"x","Transfer-Encoding":"chunked","user-agent":"erp/1"}""");
        var headers = WebhookHttpClient.BuildHeaders(Request(emDobro));
        Assert.Contains(new KeyValuePair<string, string>("X-Api-Key", "k"), headers);
        Assert.DoesNotContain(headers, h => h.Key is "Host" or "Transfer-Encoding" or "0");
        Assert.Equal(8, WebhookHttpClient.BuildHeaders(Request("[\"a\",\"b\"]")).Count);
        Assert.Equal(8, WebhookHttpClient.BuildHeaders(Request(JsonSerializer.Serialize("abc"))).Count);
        var ok = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted)));
        await new WebhookHttpClient(new HttpClient(ok), TimeProvider.System).SendAsync(Request(emDobro), Ct);
        var (sent, _) = Assert.Single(ok.Requests);
        Assert.Equal(("*/*", "erp/1", "k"), (string.Join(",", sent.Headers.GetValues("Accept")), string.Join(" ", sent.Headers.GetValues("User-Agent")),
            sent.Headers.GetValues("X-Api-Key").Single()));
        Assert.False(sent.Headers.Contains("Transfer-Encoding"));
        await new WebhookHttpClient(new HttpClient(ok), TimeProvider.System).SendAsync(Request(), Ct);
        Assert.Equal("node", string.Join(" ", ok.Requests[1].Request.Headers.GetValues("User-Agent")));

        // Método que não é token HTTP: a mensagem do http.request do Node.
        result = await new WebhookHttpClient(new HttpClient(ok), TimeProvider.System).SendAsync(Request(method: "X Y"), Ct);
        Assert.Equal("Method must be a valid HTTP token [\"X Y\"]", result.ErrorMessage);

        // Corpo como o Buffer.toString('utf8') do Node: o BOM fica.
        var bom = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)
        {
            Content = new ByteArrayContent([0xEF, 0xBB, 0xBF, (byte)'o', (byte)'k']),
        }));
        Assert.Equal("\uFEFFok", (await new WebhookHttpClient(new HttpClient(bom), TimeProvider.System).SendAsync(Request(), Ct)).ResponseBodyTruncated);
    }
}
