namespace Techub.BaseInstalada.Application.Diretorio;

/// <summary>
/// Reserva de LDAP das variáveis de ambiente, com os nomes e padrões do <c>env.ts</c> do Node: <c>LDAP_URL</c>, <c>LDAP_BASE_DN</c>,
/// <c>LDAP_BIND_DN</c>, <c>LDAP_BIND_PASSWORD</c>, <c>LDAP_TIMEOUT_MS</c> (padrão 5000), <c>LDAP_TLS_REJECT_UNAUTHORIZED</c> (padrão true),
/// <c>LDAP_TLS_USE_SYSTEM_CA</c>, <c>LDAP_TLS_CA_PEM</c>, <c>LDAP_TLS_SERVER_NAME</c> e <c>LDAP_TLS_SKIP_HOSTNAME_CHECK</c>; e a conta de consulta
/// <see cref="AuthUsername"/>/<see cref="AuthPassword"/> (<c>env.ldap.authUsername/authPassword</c> do Node: <c>LDAP_AUTH_USERNAME</c> ou, vazio,
/// <c>LDAP_BIND_DN</c>; <c>LDAP_AUTH_PASSWORD</c> ou <c>LDAP_BIND_PASSWORD</c>). O que estiver em <c>system_configs</c> prevalece (<c>getLdapConfig</c>).
/// </summary>
public sealed class LdapEnvOptions
{
    public string Url { get; set; } = string.Empty;
    public string BaseDn { get; set; } = string.Empty;
    public string BindDn { get; set; } = string.Empty;
    public string BindPassword { get; set; } = string.Empty;
    private string _authUsername = string.Empty;
    private string _authPassword = string.Empty;

    /// <summary><c>LDAP_AUTH_USERNAME</c>; vazio = <see cref="BindDn"/>.</summary>
    public string AuthUsername { get => _authUsername.Length > 0 ? _authUsername : BindDn; set => _authUsername = value ?? string.Empty; }

    /// <summary><c>LDAP_AUTH_PASSWORD</c>; vazio = <see cref="BindPassword"/>.</summary>
    public string AuthPassword { get => _authPassword.Length > 0 ? _authPassword : BindPassword; set => _authPassword = value ?? string.Empty; }
    public int TimeoutMs { get; set; } = 5000;
    public bool TlsRejectUnauthorized { get; set; } = true;
    public bool TlsUseSystemCa { get; set; }
    public string TlsCaPem { get; set; } = string.Empty;
    public string TlsServerName { get; set; } = string.Empty;
    public bool TlsSkipHostnameCheck { get; set; }
}

/// <summary>Servidor da URL LDAP (o <c>url.parse</c> do ldapjs): host, porta (389/636 quando ausente), TLS direto em <c>ldaps://</c> e o <c>hostname</c> da URL.</summary>
public sealed record LdapEndpoint(string Host, int Port, bool Secure, string UrlHostname);

/// <summary>
/// Conexão ao diretório com as opções de TLS do Node (<c>buildTlsOptions</c>): validar o certificado (<c>rejectUnauthorized</c>), CAs do sistema,
/// CA em PEM, nome esperado no certificado (<c>servername</c>: o informado ou o host da URL) e a opção de ignorar a conferência do nome.
/// </summary>
public sealed record LdapConnectionSettings(
    LdapEndpoint Endpoint, int TimeoutMs, bool RejectUnauthorized, bool UseSystemCa, string CaPem, string ServerName, bool SkipHostnameCheck);

/// <summary>Uma entrada da pesquisa: DN e atributos (nome sem diferença de caixa → valores em texto UTF-8).</summary>
public sealed record LdapSearchEntry(string Dn, IReadOnlyDictionary<string, IReadOnlyList<string>> Attributes);

/// <summary>Categoria da falha de comunicação (para as mensagens do <c>mapTlsError</c> do Node).</summary>
public enum LdapErrorKind
{
    /// <summary>Outra recusa do servidor ou da biblioteca (a mensagem vai no texto do erro).</summary>
    Other,

    /// <summary>Servidor inacessível (recusado, tempo esgotado, nome não resolvido, conexão derrubada).</summary>
    Unreachable,

    /// <summary>Certificado não confiável (cadeia não valida com as CAs informadas/do sistema).</summary>
    CertificateUntrusted,

    /// <summary>O nome no certificado não confere com o esperado.</summary>
    HostnameMismatch,
}

/// <summary>
/// Falha da conexão, do bind ou da pesquisa no diretório; <see cref="Exception.Message"/> = o texto do servidor/biblioteca e
/// <see cref="ResultCode"/> = o código de resultado LDAP, quando houver (49 = credenciais inválidas — o <c>InvalidCredentialsError</c> do ldapjs).
/// </summary>
public sealed class LdapConnectorException(LdapErrorKind kind, string message, Exception? innerException = null, int? resultCode = null)
    : Exception(message, innerException)
{
    /// <summary>Código LDAP de credenciais inválidas (RFC 4511).</summary>
    public const int InvalidCredentials = 49;

    public LdapErrorKind Kind { get; } = kind;

    public int? ResultCode { get; } = resultCode;
}

/// <summary>
/// URL LDAP inválida (a que o <c>ldap.createClient</c> do Node recusa). Desde 30/11 o Node não deixa o erro sair do <c>try</c> (<c>tryCreateClient</c>):
/// teste de conexão = falha com <see cref="LdapDirectoryService.UrlInvalida"/>, login AD = <c>connect</c> LDAP_CONNECTION_ERROR com a mesma mensagem e
/// check-ad = 400 <c>LDAP_URL_INVALID</c> — o <see cref="LdapDirectoryService"/> traduz; a exceção não chega às rotas.
/// </summary>
public sealed class LdapInvalidUrlException(string url) : Exception($"{url} is an invalid LDAP url");

/// <summary>Sessão aberta com o servidor (a Api implementa com a biblioteca Novell — ADR-023; dublê nos testes, sem rede).</summary>
public interface ILdapSession : IAsyncDisposable
{
    /// <summary>Bind simples com o DN (ou UPN) e a senha. Recusa = <see cref="LdapConnectorException"/>.</summary>
    Task BindAsync(string dn, string password, CancellationToken cancellationToken = default);

    /// <summary>Pesquisa em subárvore, com limite de entradas e de tempo do servidor; referências a outras partições são ignoradas.</summary>
    Task<IReadOnlyList<LdapSearchEntry>> SearchAsync(string baseDn, string filter, IReadOnlyList<string> attributes, int sizeLimit,
        int timeLimitSeconds, CancellationToken cancellationToken = default);
}

/// <summary>Abre a conexão com o diretório (TCP e, em <c>ldaps://</c>, TLS com as opções informadas).</summary>
public interface ILdapConnector
{
    Task<ILdapSession> ConnectAsync(LdapConnectionSettings settings, CancellationToken cancellationToken = default);
}
