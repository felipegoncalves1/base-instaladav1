using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Aprovacoes;
using Techub.BaseInstalada.Application.Configuracoes;
using Techub.BaseInstalada.Application.Conta;
using Techub.BaseInstalada.Application.Diretorio;
using Techub.BaseInstalada.Application.Email;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Etapa 9b, parte A: regras puras das correções do Node de 30/11 (etapa8b-correcoes.test.ts / etapa8b-ajustes.test.ts) — tokens de uso único em
/// SHA-256, e-mails (escape, texto puro, assunto, links, validade), <c>email_logs</c>, booleanos e senhas mascaradas das telas de configuração e a
/// conta de consulta do LDAP pelo ambiente. Os vetores são os mesmos dos testes do Node.
/// </summary>
public sealed class Etapa9bAlinhamentoTests
{
    private const string Uuid = "0f8fad5b-d9cb-469f-a165-70867728950e";

    // ── Item 1: tokens de uso único ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Token_gravado_e_o_SHA256_hex_e_a_busca_inclui_o_texto_antigo_so_quando_e_UUID()
    {
        Assert.Equal("2d711642b726b04401627ca9fbac32f5c8530fb1903cc4db02258717921a4881", OneTimeTokens.Hash("x")); // sha256('x') do crypto do Node
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("ação"))), OneTimeTokens.Hash("ação")); // UTF-8
        Assert.Matches("^[0-9a-f]{64}$", OneTimeTokens.Hash(Uuid));

        Assert.Equal([OneTimeTokens.Hash(Uuid), Uuid], OneTimeTokens.LookupValues(Uuid));
        Assert.Equal([OneTimeTokens.Hash(Uuid.ToUpperInvariant()), Uuid.ToUpperInvariant()], OneTimeTokens.LookupValues(Uuid.ToUpperInvariant())); // /i
        Assert.Equal([OneTimeTokens.Hash("qualquer-coisa")], OneTimeTokens.LookupValues("qualquer-coisa"));
        Assert.Equal([OneTimeTokens.Hash(Uuid), Uuid], OneTimeTokens.LookupValues($"  {Uuid}\n")); // trim() do JavaScript
        Assert.Empty(OneTimeTokens.LookupValues("   "));
        Assert.Empty(OneTimeTokens.LookupValues(null));
        // O hash gravado, usado como token, procura o hash do hash (nunca casa).
        Assert.Equal([OneTimeTokens.Hash(OneTimeTokens.Hash(Uuid))], OneTimeTokens.LookupValues(OneTimeTokens.Hash(Uuid)));

        var (token, tokenHash) = OneTimeTokens.Generate();
        Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$", token);
        Assert.Equal(OneTimeTokens.Hash(token), tokenHash);
        Assert.Equal((1, 48), (OneTimeTokens.PasswordResetTtlHours, OneTimeTokens.ApprovalTtlHours));
    }

    // ── Itens 2 e 12: e-mails ─────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Emails_escapam_o_usuario_e_os_links_e_o_texto_puro_volta_o_digitado()
    {
        const string malicioso = "<a href=\"https://golpe\">Aprovar</a> & 'x'";
        Assert.Equal("&lt;a href=&quot;https://golpe&quot;&gt;Aprovar&lt;/a&gt; &amp; &#39;x&#39;", EmailTemplates.Html(malicioso));
        Assert.Equal(("João Ação", ""), (EmailTemplates.Html("João Ação"), EmailTemplates.Html(null)));
        Assert.Equal(malicioso, EmailTemplates.PlainText($"<p>{EmailTemplates.Html(malicioso)}</p>"));
        Assert.Equal("&eacute; &#65;", EmailTemplates.PlainText("&amp;eacute; &amp;#65;")); // só desfaz o escape do Html (não decodifica entidades)

        var html = EmailTemplates.ApprovalRequest(malicioso, "a\"b@x.com", "<script>", "https://app/aprovacoes/usuarios?requestId=1&x=2",
            "https://app/approve/abc?action=reject");
        Assert.DoesNotContain("<a href=\"https://golpe\">", html);
        Assert.Contains("<strong>&lt;a href=&quot;https://golpe&quot;&gt;Aprovar&lt;/a&gt; &amp; &#39;x&#39;</strong>", html);
        Assert.Contains("a&quot;b@x.com", html);
        Assert.Contains("href=\"https://app/aprovacoes/usuarios?requestId=1&amp;x=2\"", html);
        Assert.Contains("Este link expirará em 48 horas.", html);
        Assert.Contains(malicioso, EmailTemplates.PlainText(html));

        var reset = EmailTemplates.PasswordReset("\"Ana\"", "https://app/reset-password?token=a&b");
        Assert.Contains("Olá, <strong>&quot;Ana&quot;</strong>!", reset);
        Assert.Contains("href=\"https://app/reset-password?token=a&amp;b\"", reset);
        Assert.Contains("Este link é válido por 1 hora.", reset);
        Assert.DoesNotContain("2 horas", reset);
        Assert.Equal(("1 hora", "48 horas", "2 horas"), (EmailTemplates.HoursLabel(1), EmailTemplates.HoursLabel(48), EmailTemplates.HoursLabel(2)));

        var rejeicao = EmailTemplates.ApprovalNotification("<b>Ana</b>", approved: false, "<img src=x onerror=alert(1)>");
        Assert.Contains("Olá, <strong>&lt;b&gt;Ana&lt;/b&gt;</strong>!", rejeicao);
        Assert.Contains("<p>Motivo: &lt;img src=x onerror=alert(1)&gt;</p>", rejeicao);
    }

    [Fact]
    public void Links_so_do_FRONTEND_URL_com_o_token_codificado_e_assunto_numa_linha()
    {
        Assert.Equal("https://app/reset-password?token=a%20b%2Fc%3Fd", EmailTemplates.PasswordResetLink("a b/c?d", "https://app"));
        Assert.Equal($"https://app.exemplo.com.br/reset-password?token={Uuid}",
            EmailTemplates.PasswordResetLink(Uuid, new AccountOptions { FrontendUrl = "https://app.exemplo.com.br/" }.FrontendBase));
        Assert.Equal(("https://app/aprovacoes/usuarios?requestId=9", "https://app/approve/x%2F..%2Fy%22?action=reject"),
            EmailTemplates.ApprovalLinks(9, "x/../y\"", "https://app"));
        Assert.Equal("https://app", new AccountOptions { FrontendUrl = "https://app///" }.FrontendBase); // replace(/\/+$/, '')
        Assert.Equal("a-_.!~*'()%C3%A7%20", Techub.Core.Application.Json.NodeCompat.EncodeUriComponent("a-_.!~*'()ç "));

        Assert.Equal("Ana Bcc: x@y", EmailTemplates.SingleLine("Ana\r\nBcc: x@y"));
        Assert.Equal("a b c", EmailTemplates.SingleLine("a\n\n\nb\rc"));
    }

    [Fact]
    public async Task Pedido_de_aprovacao_com_assunto_sem_quebra_e_email_logs_nos_tamanhos_das_colunas()
    {
        var logs = new MemoryEmailLogs();
        var transport = new MemoryTransport();
        var service = new EmailService(new MemoryConfigs(("SMTP_HOST", "smtp")), logs, transport, Options.Create(new SmtpEnvOptions()),
            new FixedClock(new DateTime(2026, 11, 30, 10, 0, 0)));
        await service.SendApprovalRequestEmailAsync("ap@x", "Ana\r\nBcc: x@y", "", "", "", "", TestContext.Current.CancellationToken);
        Assert.Equal("[Base Instalada] Aprovar cadastro: Ana Bcc: x@y", transport.Last!.Subject);

        // Item 18 (buildEmailLogRow): destinatário e assunto até 150, modelo até 50, erro até 500; erro vazio = nulo.
        var row = EmailService.BuildLogEntry(new string('a', 200), new string('s', 300), new string('t', 80), success: false, new string('e', 900),
            new DateTime(2026, 11, 30));
        Assert.Equal((150, 150, 50, 500, "FAILED"), (row.Recipient.Length, row.Subject.Length, row.TemplateName.Length, row.ErrorMessage!.Length, row.SentStatus));
        Assert.Equal(("Assunto", (string?)null, "SUCCESS"), (EmailService.BuildLogEntry("a@x", "Assunto", "generic", true, null, default).Subject,
            EmailService.BuildLogEntry("a@x", "Assunto", "generic", true, "", default).ErrorMessage, EmailService.BuildLogEntry("a@x", "A", "g", true, null, default).SentStatus));

        await service.SendApprovalRequestEmailAsync("ap@x", new string('N', 200), "", "", "", "", TestContext.Current.CancellationToken);
        Assert.Equal(150, logs.Entries[^1].Subject.Length);
        Assert.StartsWith("[Base Instalada] Aprovar cadastro: NNN", logs.Entries[^1].Subject);
    }

    [Fact]
    public async Task Senha_SMTP_gravada_com_a_reserva_do_ambiente()
    {
        var env = Options.Create(new SmtpEnvOptions { Password = "senha-env" });
        var clock = new FixedClock(new DateTime(2026, 11, 30));
        Assert.Equal("gravada", await new EmailService(new MemoryConfigs(("SMTP_PASSWORD", "gravada")), new MemoryEmailLogs(), new MemoryTransport(), env, clock)
            .GetStoredPasswordAsync(TestContext.Current.CancellationToken));
        Assert.Equal("senha-env", await new EmailService(new MemoryConfigs(), new MemoryEmailLogs(), new MemoryTransport(), env, clock)
            .GetStoredPasswordAsync(TestContext.Current.CancellationToken));
    }

    // ── Itens 14, 16 e 17: telas de configuração e LDAP ──────────────────────────────────────────────────────────────

    [Fact]
    public void Senha_digitada_so_vale_se_for_texto_nao_vazio_e_sem_mascara()
    {
        var body = new SettingsBody(JsonDocument.Parse("""{"a":"abc","b":"********","c":"","d":123,"e":null}""").RootElement.EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.Clone()));
        Assert.Equal(("abc", (string?)null, (string?)null, (string?)null, (string?)null, (string?)null),
            (body.UsableSecret("a"), body.UsableSecret("b"), body.UsableSecret("c"), body.UsableSecret("d"), body.UsableSecret("e"), body.UsableSecret("f")));
    }

    [Fact]
    public void Booleanos_do_LDAP_na_tela_como_o_readConfigBoolean()
    {
        foreach (var value in new[] { "0", "false", "FALSE", "no", "off", " Off ", "", null }) Assert.False(ConfigBoolean.Read(value), value);
        foreach (var value in new[] { "1", "true", "TRUE", "yes", "on" }) Assert.True(ConfigBoolean.Read(value), value);
    }

    [Fact]
    public async Task Conta_de_consulta_do_LDAP_pelo_ambiente_LDAP_AUTH_com_reserva_no_BIND_e_o_banco_primeiro()
    {
        var env = new LdapEnvOptions { BindDn = "cn=bind", BindPassword = "bind-env", AuthUsername = "svc@corp", AuthPassword = "auth-env" };
        var config = await Directory(env).GetConfigAsync(TestContext.Current.CancellationToken);
        Assert.Equal(("svc@corp", "auth-env"), (config.AuthUsername, config.AuthPassword)); // antes só LDAP_BIND_*

        // Sem LDAP_AUTH_* no ambiente: a reserva é o LDAP_BIND_* (o env.ts do Node).
        var bindOnly = new LdapEnvOptions { BindDn = "cn=bind", BindPassword = "bind-env" };
        Assert.Equal(("cn=bind", "bind-env"), (bindOnly.AuthUsername, bindOnly.AuthPassword));

        // O banco continua com prioridade.
        config = await Directory(env, ("LDAP_BIND_DN", "cn=db"), ("LDAP_BIND_PASSWORD", "pw-db")).GetConfigAsync(TestContext.Current.CancellationToken);
        Assert.Equal(("cn=db", "pw-db"), (config.AuthUsername, config.AuthPassword));
        Assert.Equal("auth-env", Directory(env).EnvironmentAuthPassword);
    }

    private static LdapDirectoryService Directory(LdapEnvOptions env, params (string Key, string Value)[] configs) =>
        new(new MemoryConfigs(configs), new NoLdapConnector(), Options.Create(env), new FixedClock(new DateTime(2026, 11, 30)), NullLogger<LdapDirectoryService>.Instance);

    // ── Dublês ───────────────────────────────────────────────────────────────────────────────────────────────────────

    private sealed class MemoryConfigs(params (string Key, string Value)[] values) : ISystemConfigRepository
    {
        public Task<IReadOnlyList<SystemConfigEntry>> ListAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SystemConfigEntry>>(values.Where(v => keys.Contains(v.Key)).Select(v => new SystemConfigEntry(v.Key, v.Value)).ToList());
        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(values.Where(v => v.Key == key).Select(v => (string?)v.Value).FirstOrDefault());
        public Task StageUpsertAsync(IReadOnlyList<SystemConfigEntry> values, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class MemoryEmailLogs : IEmailLogRepository
    {
        public List<EmailLogEntry> Entries { get; } = [];

        public Task AddAsync(EmailLogEntry entry, CancellationToken cancellationToken = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }

    private sealed class MemoryTransport : IEmailTransport
    {
        public EmailMessage? Last { get; private set; }

        public Task<string?> SendAsync(SmtpConnection connection, EmailMessage message, CancellationToken cancellationToken = default)
        {
            Last = message;
            return Task.FromResult<string?>(null);
        }
    }

    private sealed class NoLdapConnector : ILdapConnector
    {
        public Task<ILdapSession> ConnectAsync(LdapConnectionSettings settings, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Nenhum teste conecta em LDAP.");
    }
}
