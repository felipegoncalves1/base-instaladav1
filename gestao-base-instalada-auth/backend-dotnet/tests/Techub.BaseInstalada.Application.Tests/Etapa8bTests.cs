using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Anexos;
using Techub.BaseInstalada.Application.Aprovacoes;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Configuracoes;
using Techub.BaseInstalada.Application.Conta;
using Techub.BaseInstalada.Application.Diretorio;
using Techub.BaseInstalada.Application.Email;
using Techub.BaseInstalada.Domain.Anexos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Storage;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Regras puras da etapa 8b — o LdapService do Node (filtro, atributos do AD, escolha da entrada, URL, mensagens de TLS), os modelos de e-mail do
/// SmtpService (com o escape de HTML do ADR-023), os tokens no formato do <c>crypto.randomUUID()</c>, os candidatos do check-ad — e, da parte A,
/// o arquivo órfão do upload de anexo (Node de 30/11).
/// </summary>
public sealed class Etapa8bTests
{
    private static LdapRuntimeConfig Config(string sam = "sAMAccountName") => new("ldaps://dc", "DC=x", "", "", "svc", "p", 5000, true, false, "", "", false,
        true, "displayName", sam, "mail", "userAccountControl", "department", "title", "manager", "lastLogonTimestamp");

    private static LdapSearchEntry Entry(params (string Name, string Value)[] attributes) =>
        new("CN=Fulano,DC=x", attributes.GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(a => a.Value).ToList(), StringComparer.OrdinalIgnoreCase));

    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    // ── LDAP ───────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Filtro_de_pesquisa_escapa_o_valor_e_tenta_as_partes_do_login()
    {
        Assert.Equal("a\\2ab\\28c\\29\\5cd\\00", LdapDirectoryService.EscapeFilterValue("a*b(c)\\d\0"));
        Assert.Equal(["TECHUB\\ana@x", "ana@x", "TECHUB\\ana"], LdapDirectoryService.BuildLoginSearchValues("  TECHUB\\ana@x  "));
        Assert.Empty(LdapDirectoryService.BuildLoginSearchValues("   "));
        Assert.Equal("(&(objectClass=user)(|(uid=ana)(userPrincipalName=ana)(mail=ana)))", LdapDirectoryService.BuildSearchFilter(Config("uid"), "ana"));
        Assert.Equal("(&(objectClass=user)(|(sAMAccountName=__invalid__)))", LdapDirectoryService.BuildSearchFilter(Config(), " "));
        var attributes = LdapDirectoryService.SearchAttributes(Config());
        Assert.Equal(attributes.Count, attributes.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains("Name", attributes);
        Assert.Contains("name", attributes); // o Set do Node distingue a caixa
    }

    [Theory]
    [InlineData("512", true)]       // NORMAL_ACCOUNT
    [InlineData("514", false)]      // ACCOUNTDISABLE (bit 2)
    [InlineData("66050", false)]
    [InlineData("TRUE", true)]
    [InlineData("no", false)]
    [InlineData("abc", null)]
    [InlineData("", true)]          // Number('') = 0 → bit 2 desligado (o Node só trata '' como ausente antes do String())
    public void Conta_habilitada_pelo_userAccountControl_como_o_Node(string value, bool? expected) =>
        Assert.Equal(expected, LdapDirectoryService.ParseEnabled([value]));

    [Fact]
    public void Entrada_do_AD_com_as_regras_de_bloqueio_expiracao_e_senha_expirada()
    {
        var entry = Entry(("sAMAccountName", " fulano "), ("userPrincipalName", "fulano@techub.local"), ("mail", "fulano@tecnoset.com.br"),
            ("displayName", "Fulano de Tal"), ("userAccountControl", "512"), ("description", "Suporte"), ("manager", "CN=Chefe,DC=x"),
            ("lastLogonTimestamp", "133000000000000000"), ("accountExpires", "9223372036854775807"));
        var user = LdapDirectoryService.MapEntry(entry, Config(), "fulano", Now)!;
        Assert.Equal(("CN=Fulano,DC=x", "Fulano de Tal", "fulano@tecnoset.com.br", "fulano", "fulano@techub.local"), (user.Dn, user.Name, user.Email,
            user.Login, user.UserPrincipalName));
        Assert.Equal((true, false, false, false), (user.Enabled, user.Locked, user.Expired, user.Restricted));
        Assert.Equal(("Suporte", "Suporte", "CN=Chefe,DC=x"), (user.Department, user.Title, user.Manager)); // description como reserva
        Assert.Equal("2022-06-18T04:26:40.000Z", user.LastLogonDate); // FILETIME → ISO UTC

        Assert.True(LdapDirectoryService.MapEntry(Entry(("lockoutTime", "1")), Config(), "x", Now)!.Locked);
        Assert.False(LdapDirectoryService.MapEntry(Entry(("lockoutTime", "1"), ("LockedOut", "false")), Config(), "x", Now)!.Locked); // LockedOut prevalece
        Assert.True(LdapDirectoryService.MapEntry(Entry(("msDS-User-Account-Control-Computed", "16")), Config(), "x", Now)!.Locked);
        Assert.True(LdapDirectoryService.MapEntry(Entry(("msDS-User-Account-Control-Computed", "8388608")), Config(), "x", Now)!.Restricted);
        Assert.True(LdapDirectoryService.MapEntry(Entry(("accountExpires", "130000000000000000")), Config(), "x", Now)!.Expired);
        Assert.False(LdapDirectoryService.MapEntry(Entry(("accountExpires", "0")), Config(), "x", Now)!.Expired);
        Assert.False(LdapDirectoryService.MapEntry(Entry(("Enabled", "False"), ("userAccountControl", "512")), Config(), "x", Now)!.Enabled ?? true);
        var semNada = LdapDirectoryService.MapEntry(Entry(), Config(), " login.digitado ", Now)!;
        Assert.Equal(("login.digitado", " login.digitado ", (bool?)null, (string?)null), (semNada.Name, semNada.Login, semNada.Enabled, semNada.LastLogonDate));
        Assert.Null(LdapDirectoryService.MapEntry(new LdapSearchEntry("", new Dictionary<string, IReadOnlyList<string>>()), Config(), "x", Now)); // sem DN
    }

    [Fact]
    public void Login_e_entrada_escolhidos_como_o_Node()
    {
        Assert.Equal("ana", LdapDirectoryService.ChooseBestLogin("TECHUB\\Ana", "ana", "ana.s@x", "a@x"));
        Assert.Equal("ana.s@x", LdapDirectoryService.ChooseBestLogin("ANA.S@x", "", "ana.s@x", "a@x"));
        Assert.Equal("sam", LdapDirectoryService.ChooseBestLogin("a@x", "sam", "", "a@x"));
        Assert.Equal("upn", LdapDirectoryService.ChooseBestLogin("x", "", "upn@dominio", ""));
        Assert.Equal("x", LdapDirectoryService.ChooseBestLogin("x", "", "", ""));

        DirectoryEntry User(string login, string? upn = null, string email = "") =>
            new("CN=" + login, login, email, login, upn, true, false, false, false, null, null, null, null);
        Assert.Null(LdapDirectoryService.PickBestEntry([], "x"));
        Assert.Equal("ana", LdapDirectoryService.PickBestEntry([User("outra"), User("ana")], "ana")!.Login);
        Assert.Equal("b", LdapDirectoryService.PickBestEntry([User("a"), User("b", "b@x")], "B@X")!.Login);
        Assert.Equal("a", LdapDirectoryService.PickBestEntry([User("a"), User("b")], "ninguem")!.Login); // empate: a primeira (sort estável)
        Assert.Equal("ana", LdapDirectoryService.PickBestEntry([User("outra"), User("ana")], "DOM\\ana")!.Login);
    }

    [Fact]
    public void Url_tempo_limite_atributos_e_mensagens_de_TLS_como_o_Node()
    {
        Assert.Equal(new LdapEndpoint("dc01", 389, false, "dc01"), LdapDirectoryService.ParseUrl("ldap://dc01"));
        Assert.Equal(new LdapEndpoint("dc01", 636, true, "dc01"), LdapDirectoryService.ParseUrl(" LDAPS://dc01 "));
        Assert.Equal(3269, LdapDirectoryService.ParseUrl("ldaps://dc01:3269").Port);
        foreach (var invalid in new[] { "http://dc01", "dc01", "", "ldap//dc01" })
            Assert.Throws<LdapInvalidUrlException>(() => LdapDirectoryService.ParseUrl(invalid));

        Assert.Equal((1000, 120000, 2500, 7777), (LdapDirectoryService.ParseNumber(500, 5000), LdapDirectoryService.ParseNumber(1e9, 5000),
            LdapDirectoryService.ParseNumber("2500.9", 5000), LdapDirectoryService.ParseNumber((string?)null, 7777)));
        Assert.Equal(1000, LdapDirectoryService.ParseNumber("", 5000)); // Number('') = 0 → limitado a 1000
        Assert.Equal(5000, LdapDirectoryService.ParseNumber("abc", 5000));
        Assert.Equal(("mail", "fallback", "x_y-1"), (LdapDirectoryService.SanitizeAttrName(" mail ", "f"), LdapDirectoryService.SanitizeAttrName("ma il;", "fallback"),
            LdapDirectoryService.SanitizeAttrName("x_y-1", "f")));
        Assert.Equal("A\nB", LdapDirectoryService.NormalizePem("  A\\nB  "));
        Assert.Equal((true, false, true), (LdapDirectoryService.ParseBoolean("yes", false), LdapDirectoryService.ParseBoolean("0", true),
            LdapDirectoryService.ParseBoolean("talvez", true)));

        Assert.Equal(LdapDirectoryService.UntrustedCertificate, LdapDirectoryService.MapTlsError(LdapErrorKind.Other, "self signed certificate in chain"));
        Assert.Equal(LdapDirectoryService.HostnameMismatch, LdapDirectoryService.MapTlsError(LdapErrorKind.Other, "Hostname/IP does not match certificate's altnames"));
        Assert.Equal(LdapDirectoryService.Unreachable, LdapDirectoryService.MapTlsError(LdapErrorKind.Other, "connect ECONNREFUSED 10.0.0.1:389"));
        Assert.Null(LdapDirectoryService.MapTlsError(LdapErrorKind.Other, "Invalid Credentials"));
        Assert.Equal(LdapDirectoryService.Unreachable, LdapDirectoryService.MapTlsError(LdapErrorKind.Unreachable, "Invalid Credentials"));
    }

    [Fact]
    public void ToInt32_dos_operadores_de_bits_do_JavaScript()
    {
        Assert.Equal((0, 512, -2, 1, 0), (JsValues.ToInt32(double.NaN), JsValues.ToInt32(512.9), JsValues.ToInt32(4294967294), JsValues.ToInt32(4294967297),
            JsValues.ToInt32(double.PositiveInfinity)));
        Assert.Equal((true, false, true), (JsValues.EnvBoolean(" ON "), JsValues.EnvBoolean("nao"), JsValues.EnvBoolean(null, true)));
    }

    // ── E-mail ─────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Modelos_de_email_iguais_aos_do_Node_com_os_valores_do_usuario_escapados()
    {
        var html = EmailTemplates.ApprovalRequest("Zé <script>alert(1)</script> & Cia", "ze@x.com", "ze\"o'", "https://bi/a?requestId=1", "https://bi/approve/t?action=reject");
        Assert.StartsWith("\n<!DOCTYPE html>\n<html>\n<body style=\"font-family: Arial, sans-serif;", html);
        Assert.Contains("O usuário <strong>Zé &lt;script&gt;alert(1)&lt;/script&gt; &amp; Cia</strong> solicitou acesso ao sistema.", html);
        Assert.Contains(">ze&quot;o&#39;</td>", html);
        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("\r", html);
        Assert.EndsWith("</body>\n</html>", html);
        // O texto puro (o HTML sem as tags) volta o que o usuário digitou, como o do Node.
        Assert.Contains("O usuário Zé <script>alert(1)</script> & Cia solicitou acesso ao sistema.", EmailService.PlainText(html));

        Assert.Contains("<p>Olá, <strong>João</strong>!</p>", EmailTemplates.ApprovalNotification("João", approved: true, null));
        var rejeicao = EmailTemplates.ApprovalNotification("João", approved: false, "Sem <b>vínculo</b>");
        Assert.Contains("<p>Motivo: Sem &lt;b&gt;vínculo&lt;/b&gt;</p>", rejeicao);
        Assert.Contains("\n             \n", EmailTemplates.Rejection("João", null)); // sem motivo, a linha fica em branco como no template literal
        Assert.Contains("Este link é válido por 1 hora.", EmailTemplates.PasswordReset("Ana", "https://bi/reset-password?token=t")); // item 12 (antes "2 horas")
    }

    [Fact]
    public async Task Envio_sem_SMTP_configurado_registra_a_falha_e_nao_chama_o_transporte()
    {
        var logs = new FakeEmailLogs();
        var transport = new FakeTransport();
        var service = new EmailService(new FakeConfigs(), logs, transport, Options.Create(new SmtpEnvOptions()), new FixedClock(new DateTime(2026, 11, 30, 10, 0, 0)));
        var result = await service.SendPasswordResetEmailAsync("ana@x.com", "Ana", "https://bi/reset", TestContext.Current.CancellationToken);
        Assert.Equal((false, "SMTP não configurado. Configure em Configurações → E-mail/SMTP."), (result.Success, result.Error));
        Assert.Equal(0, transport.Calls);
        var log = Assert.Single(logs.Entries);
        Assert.Equal(("ana@x.com", "password_reset", "FAILED", "SMTP não configurado."), (log.Recipient, log.TemplateName, log.SentStatus, log.ErrorMessage));

        // Exceção do transporte vira falha com a mensagem (nunca derruba quem envia).
        transport.Throw = new InvalidOperationException("Greeting never received");
        var configs = new FakeConfigs(("SMTP_HOST", "smtp"), ("SMTP_PORT", "abc"));
        service = new EmailService(configs, logs, transport, Options.Create(new SmtpEnvOptions()), new FixedClock(new DateTime(2026, 11, 30, 10, 0, 0)));
        result = await service.SendMailAsync("x@x.com", "Assunto", "<p>Oi</p>", "generic", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal((false, "Greeting never received"), (result.Success, result.Error));
        Assert.Equal(((int?)null, 587, false), (transport.Last!.Port, transport.Last.EffectivePort, transport.Last.Secure)); // parseInt('abc') = NaN → 587
    }

    [Fact]
    public void Tokens_no_formato_do_randomUUID_e_candidatos_do_check_ad()
    {
        var tokens = Enumerable.Range(0, 200).Select(_ => SecureTokens.RandomUuid()).ToList();
        Assert.All(tokens, t => Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$", t));
        Assert.Equal(200, tokens.Distinct().Count());

        Assert.Equal(["ana", "ana@techub.local"], ContaRules.CheckAdCandidates("ana"));
        Assert.Equal(["ana@x.com", "ana"], ContaRules.CheckAdCandidates("ana@x.com"));
        Assert.Equal(["DOM\\ana", "ana", "ana@techub.local"], ContaRules.CheckAdCandidates("DOM\\ana"));
        Assert.Equal(["@x"], ContaRules.CheckAdCandidates("@x")); // parte antes da "@" vazia não entra
        Assert.Equal("https://bi", new AccountOptions { FrontendUrl = "https://bi/" }.FrontendBase);
    }

    // ── Parte A: arquivo órfão do upload ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Upload_apaga_o_arquivo_gravado_se_o_registro_falhar()
    {
        var storage = new FakeStorage();
        var unitOfWork = new FakeUnitOfWork(() => throw new InvalidOperationException("erro do banco"));
        var businessUnit = new BusinessUnitContext();
        businessUnit.Activate(1);
        var audit = new AuditService(new FakeAuditTrail(), new FakeCurrentUser(), businessUnit);
        var service = new AttachmentService(new FakeAttachments(), storage, unitOfWork, audit, businessUnit, new FakeCurrentUser(),
            new FixedClock(new DateTime(2026, 11, 30, 10, 0, 0)), new ProjetoContextoGuard(new OperationalScopeContext(), new FakeRequestContext(), audit));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UploadAsync(7, "NF_PDF", new AttachmentUpload("nota.pdf", "application/pdf", [1, 2, 3]), TestContext.Current.CancellationToken));
        Assert.Equal("erro do banco", error.Message); // o erro segue
        var saved = Assert.Single(storage.Saved);
        Assert.Equal([saved], storage.Deleted); // o arquivo gravado é apagado (melhor esforço)
    }

    private sealed class FakeAttachments : IAttachmentRepository
    {
        public Task<AttachmentCiclo?> FindCicloAsync(int cicloId, CancellationToken cancellationToken = default) =>
            Task.FromResult<AttachmentCiclo?>(new AttachmentCiclo(cicloId, null));
        public Task<Attachment?> GetForCicloAsync(int id, int cicloId, CancellationToken cancellationToken = default) => Task.FromResult<Attachment?>(null);
        public Task<IReadOnlyList<AttachmentListItemDto>> ListAsync(int businessUnitId, string entityType, int entityId, string? category,
            CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AttachmentListItemDto>>([]);
        public void Add(Attachment attachment) { }
    }

    private sealed class FakeStorage : IFileStorage
    {
        public List<string> Saved { get; } = [];
        public List<string> Deleted { get; } = [];

        public Task<StoredFile> SaveAsync(string subDirectory, string fileName, byte[] content, CancellationToken cancellationToken = default)
        {
            var path = $"{subDirectory}/{fileName}";
            Saved.Add(path);
            return Task.FromResult(new StoredFile(path, fileName, content.Length, "hash"));
        }

        public Stream? OpenRead(string storagePath) => null;

        public Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
        {
            Deleted.Add(storagePath);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeConfigs(params (string Key, string Value)[] values) : ISystemConfigRepository
    {
        public Task<IReadOnlyList<SystemConfigEntry>> ListAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SystemConfigEntry>>(values.Where(v => keys.Contains(v.Key)).Select(v => new SystemConfigEntry(v.Key, v.Value)).ToList());
        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(values.Where(v => v.Key == key).Select(v => (string?)v.Value).FirstOrDefault());
        public Task StageUpsertAsync(IReadOnlyList<SystemConfigEntry> values, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeEmailLogs : IEmailLogRepository
    {
        public List<EmailLogEntry> Entries { get; } = [];

        public Task AddAsync(EmailLogEntry entry, CancellationToken cancellationToken = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeTransport : IEmailTransport
    {
        public int Calls { get; private set; }
        public SmtpConnection? Last { get; private set; }
        public Exception? Throw { get; set; }

        public Task<string?> SendAsync(SmtpConnection connection, EmailMessage message, CancellationToken cancellationToken = default)
        {
            Calls++;
            Last = connection;
            return Throw is null ? Task.FromResult<string?>(null) : throw Throw;
        }
    }
}
