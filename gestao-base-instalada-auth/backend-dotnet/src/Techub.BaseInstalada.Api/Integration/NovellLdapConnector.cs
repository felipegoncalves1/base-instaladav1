using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Novell.Directory.Ldap;
using Techub.BaseInstalada.Application.Diretorio;

namespace Techub.BaseInstalada.Api.Integration;

/// <summary>
/// Conexão LDAP com a biblioteca Novell (MIT, gerenciada — a mesma do techub-oe): o certificado é conferido no callback, igual em Windows e
/// Linux, com as opções de TLS do Node (<c>buildTlsOptions</c>): sem validação (<c>rejectUnauthorized=false</c>), CA em PEM (só ela, ou ela e as
/// do sistema), nome esperado = <c>servername</c> (o informado ou o host da URL) e a opção de ignorar o nome. Revogação não é consultada (o Node
/// também não). Diferença conhecida: o SNI enviado é sempre o host da URL. As falhas viram <see cref="LdapConnectorException"/> com a categoria
/// para as mensagens do Node.
/// </summary>
public sealed class NovellLdapConnector(ILogger<NovellLdapConnector> logger) : ILdapConnector
{
    public async Task<ILdapSession> ConnectAsync(LdapConnectionSettings settings, CancellationToken cancellationToken = default)
    {
        var tls = new TlsOutcome();
        var options = new LdapConnectionOptions();
        if (settings.Endpoint.Secure)
        {
            options = options.UseSsl().ConfigureRemoteCertificateValidationCallback((_, certificate, chain, errors) =>
            {
                tls.Failure = CertificateFailure(certificate, chain, errors, settings);
                return tls.Failure is null;
            });
        }

        var connection = new LdapConnection(options) { ConnectionTimeout = settings.TimeoutMs };
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(settings.TimeoutMs);
            await connection.ConnectAsync(settings.Endpoint.Host, settings.Endpoint.Port, timeout.Token);
            return new NovellLdapSession(connection, settings.TimeoutMs, tls, logger);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            connection.Dispose();
            throw NovellLdapSession.Translate(ex, tls, logger);
        }
    }

    /// <summary>Falha de TLS vista no callback (para distinguir certificado de rede na exceção da biblioteca).</summary>
    internal sealed class TlsOutcome
    {
        public LdapErrorKind? Failure { get; set; }
    }

    /// <summary>
    /// Conferência do certificado como o <c>tls.connect</c> do Node com as opções da tela: nulo = aceito; senão a categoria da recusa.
    /// </summary>
    internal static LdapErrorKind? CertificateFailure(X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors,
        LdapConnectionSettings settings)
    {
        if (!settings.RejectUnauthorized) return null;
        if (certificate is null) return LdapErrorKind.CertificateUntrusted;
        using var server = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());

        var systemTrusts = (errors & (SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNotAvailable)) == 0;
        var trusted = string.IsNullOrEmpty(settings.CaPem) ? systemTrusts : CustomCaTrusts(server, chain, settings.CaPem) || settings.UseSystemCa && systemTrusts;
        if (!trusted) return LdapErrorKind.CertificateUntrusted;
        if (settings.SkipHostnameCheck) return null;
        return server.MatchesHostname(settings.ServerName.Trim('[', ']')) ? null : LdapErrorKind.HostnameMismatch;
    }

    /// <summary>Cadeia validada só com as CAs do PEM (a opção <c>ca</c> do Node troca a confiança padrão), usando os intermediários do servidor.</summary>
    private static bool CustomCaTrusts(X509Certificate2 server, X509Chain? presented, string caPem)
    {
        var roots = new X509Certificate2Collection();
        try
        {
            roots.ImportFromPem(caPem);
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or ArgumentException)
        {
            return false;
        }
        if (roots.Count == 0) return false;

        using var custom = new X509Chain();
        custom.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        custom.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        custom.ChainPolicy.CustomTrustStore.AddRange(roots);
        if (presented is not null)
            foreach (var element in presented.ChainElements) custom.ChainPolicy.ExtraStore.Add(element.Certificate);
        return custom.Build(server);
    }
}

/// <summary>Sessão aberta: bind e pesquisa com o tempo limite da configuração; desconecta ao descartar.</summary>
internal sealed class NovellLdapSession(LdapConnection connection, int timeoutMs, NovellLdapConnector.TlsOutcome tls, ILogger logger) : ILdapSession
{
    private const int SizeLimitExceeded = 4;

    public async Task BindAsync(string dn, string password, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeoutMs);
        try
        {
            await connection.BindAsync(dn, password, timeout.Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            throw Translate(ex, tls, logger);
        }
    }

    public async Task<IReadOnlyList<LdapSearchEntry>> SearchAsync(string baseDn, string filter, IReadOnlyList<string> attributes, int sizeLimit,
        int timeLimitSeconds, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeoutMs);
        var constraints = new LdapSearchConstraints { MaxResults = sizeLimit, ServerTimeLimit = timeLimitSeconds, ReferralFollowing = false };
        var names = attributes.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        try
        {
            var results = await connection.SearchAsync(baseDn, LdapConnection.ScopeSub, filter, names, false, constraints, timeout.Token);
            var entries = new List<LdapSearchEntry>();
            while (await results.HasMoreAsync(timeout.Token))
            {
                LdapEntry entry;
                try
                {
                    entry = await results.NextAsync(timeout.Token);
                }
                catch (LdapReferralException)
                {
                    continue; // referências a outras partições: ignoradas, como o Node
                }
                var values = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var name in names)
                    if (entry.GetOrDefault(name, null) is { } attribute) values[name] = attribute.StringValueArray;
                entries.Add(new LdapSearchEntry(entry.Dn, values));
            }
            return entries;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            throw Translate(ex, tls, logger);
        }
    }

    public ValueTask DisposeAsync()
    {
        try
        {
            if (connection.Connected) connection.Disconnect();
        }
        catch (Exception ex) when (ex is LdapException or IOException or SocketException)
        {
            // como o safeUnbind do Node: erro ao desconectar é ignorado
        }
        connection.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>Exceção da biblioteca → categoria e mensagem (a do servidor, quando houver — o que o ldapjs repassa).</summary>
    internal static LdapConnectorException Translate(Exception ex, NovellLdapConnector.TlsOutcome tls, ILogger logger)
    {
        var kind = tls.Failure ?? ex switch
        {
            OperationCanceledException => LdapErrorKind.Unreachable,
            LdapException { ResultCode: LdapException.LdapTimeout or LdapException.ConnectError or LdapException.ServerDown or LdapException.Unavailable }
                when ex.InnerException is not AuthenticationException => LdapErrorKind.Unreachable,
            LdapException { ResultCode: LdapException.SslHandshakeFailed } => LdapErrorKind.CertificateUntrusted,
            LdapException { InnerException: AuthenticationException } => LdapErrorKind.CertificateUntrusted,
            AuthenticationException => LdapErrorKind.CertificateUntrusted,
            SocketException or IOException => LdapErrorKind.Unreachable,
            _ => LdapErrorKind.Other,
        };
        var message = ex is LdapException { LdapErrorMessage: { Length: > 0 } serverMessage } ? serverMessage : ex.Message;
        // Só a categoria e o código no log: a mensagem do diretório pode trazer DN ou dados da conta.
        logger.LogWarning("LDAP: falha {Kind} (código {Code}).", kind, (ex as LdapException)?.ResultCode);
        return new LdapConnectorException(kind, ex is LdapException { ResultCode: SizeLimitExceeded } ? "Size Limit Exceeded" : message, ex,
            (ex as LdapException)?.ResultCode);
    }
}
