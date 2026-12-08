using Techub.BaseInstalada.Application.Auth;

namespace Techub.BaseInstalada.Application.Diretorio;

/// <summary>
/// Autenticação da conta AD no login (<c>LdapService.authenticateAdUser</c> do Node) sobre o <see cref="LdapDirectoryService"/>: falha = o estágio,
/// o código e a mensagem do Node; sucesso = os dados do AD que o login sincroniza no cadastro (<c>upsertAdUser</c>). URL LDAP inválida = falha
/// <c>connect</c> LDAP_CONNECTION_ERROR com a mensagem de regra (o Node de 30/11).
/// </summary>
public sealed class LdapDirectoryAuthenticator(LdapDirectoryService directory) : IDirectoryAuthenticator
{
    public async Task<(DirectoryUser? User, DirectoryAuthenticationFailure? Failure)> AuthenticateAsync(string login, string password,
        CancellationToken cancellationToken = default)
    {
        var (entry, failure) = await directory.AuthenticateAsync(login, password, cancellationToken);
        if (failure is not null || entry is null) return (null, failure);
        return (new DirectoryUser(entry.Login, entry.Name, entry.Email, entry.Department, entry.Title), null);
    }
}
