using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Usuarios;

/// <summary>Mensagens do privilégio de administrador global (AJ-USR-01).</summary>
public static class AdminGlobalMessages
{
    public const string UltimoAdministrador = "Não é possível retirar o último administrador global ativo.";
    public const string Concedido = "Privilégio de administrador global concedido.";
    public const string Retirado = "Privilégio de administrador global retirado.";
    public const string SemAlteracao = "O privilégio de administrador global não foi alterado.";
    public const string ValorObrigatorio = "Informe se o usuário é administrador global.";
    public const string RelatorioCarregado = "Relatório dos Administradores carregado.";
    public const string AlterarErro = "Erro ao alterar o privilégio de administrador global.";
    public const string RelatorioErro = "Erro ao carregar o relatório dos Administradores.";
}

/// <summary>
/// Privilégio de administrador global (AJ-USR-01): concessão e retirada só pelo administrador global (a rota confere), com a trilha
/// <c>concessao_admin_global</c>/<c>retirada_admin_global</c> (quem fez, o usuário e a data) na mesma transação. O último administrador global
/// ativo não perde o privilégio nem sai da situação ATIVO (<see cref="ProtegerUltimoAsync"/>, usado também na situação, na exclusão e no vínculo
/// do usuário). O relatório dos Administradores lista quem tem o perfil Administrador em alguma empresa sem o privilégio.
/// </summary>
public sealed class AdminGlobalService(IUsuarioRepository repository, IUnitOfWork unitOfWork, DirectAuditLog direct)
{
    /// <summary>PUT /api/users/:id/global-admin. Sem mudança = sucesso sem trilha.</summary>
    public async Task<Result<GlobalAdminDto>> DefinirAsync(long userId, bool conceder, CancellationToken cancellationToken = default)
    {
        var user = UserAdminRules.IntKey(userId) is { } id ? await repository.FindForUpdateAsync(id, cancellationToken) : null;
        if (user is null) return Error.NotFound(UserAdminMessages.UserNotFound);
        if (user.IsGlobalAdmin == conceder) return new GlobalAdminDto(user.Id, conceder);
        if (!conceder && await ProtegerUltimoAsync(user, cancellationToken) is { } ultimo) return ultimo;

        user.IsGlobalAdmin = conceder;
        repository.AddAuditLog(direct.Create(conceder ? "concessao_admin_global" : "retirada_admin_global", "users", user.Id, user.Id,
            new AuditValues { ["is_global_admin"] = !conceder }, new AuditValues { ["is_global_admin"] = conceder }));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new GlobalAdminDto(user.Id, conceder);
    }

    /// <summary>
    /// Recusa ("Não é possível retirar o último administrador global ativo.") a mudança que tiraria o privilégio, a situação ATIVO ou a conta
    /// do último administrador global ativo; nulo = pode.
    /// </summary>
    public async Task<Error?> ProtegerUltimoAsync(User user, CancellationToken cancellationToken = default) =>
        user is { IsGlobalAdmin: true, Status: UserStatus.Ativo } && await repository.CountActiveGlobalAdminsAsync(user.Id, cancellationToken) == 0
            ? Error.Validation(AdminGlobalMessages.UltimoAdministrador, "is_global_admin")
            : null;

    /// <summary>GET /api/v1/admin-global/relatorio-administradores.</summary>
    public Task<IReadOnlyList<AdministradorSemPrivilegioDto>> RelatorioAdministradoresAsync(CancellationToken cancellationToken = default) =>
        repository.ListAdministradoresSemPrivilegioAsync(cancellationToken);
}
