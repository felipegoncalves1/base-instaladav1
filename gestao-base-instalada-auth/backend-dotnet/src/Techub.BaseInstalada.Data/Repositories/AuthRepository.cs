using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>Consultas e gravações da autenticação (AuthService do Node).</summary>
public sealed class AuthRepository(BaseInstaladaDbContext context) : IAuthRepository
{
    public Task<User?> FindUserByIdentityAsync(IReadOnlyCollection<string> candidates, CancellationToken cancellationToken = default) =>
        candidates.Count == 0
            ? Task.FromResult<User?>(null)
            : context.Users.AsNoTracking()
                .Where(u => candidates.Contains(u.Login) || candidates.Contains(u.Email))
                .OrderBy(u => u.Id)
                .FirstOrDefaultAsync(cancellationToken);

    public Task<User?> FindUserAsync(int userId, CancellationToken cancellationToken = default) =>
        context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

    public Task<User?> FindUserForUpdateAsync(int userId, CancellationToken cancellationToken = default) =>
        context.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

    public Task<RefreshToken?> FindRefreshTokenAsync(int userId, string tokenHash, CancellationToken cancellationToken = default) =>
        context.RefreshTokens.OrderBy(t => t.Id).FirstOrDefaultAsync(t => t.UserId == userId && t.TokenHash == tokenHash, cancellationToken);

    public async Task<IReadOnlyList<RefreshToken>> ListRefreshTokensAsync(int userId, CancellationToken cancellationToken = default) =>
        await context.RefreshTokens.Where(t => t.UserId == userId).ToListAsync(cancellationToken);

    public void AddRefreshToken(RefreshToken token) => context.RefreshTokens.Add(token);

    public void RemoveRefreshToken(RefreshToken token) => context.RefreshTokens.Remove(token);

    public void AddSession(UserSession session) => context.UserSessions.Add(session);

    public Task<UserSession?> FindSessionAsync(int sessionId, CancellationToken cancellationToken = default) =>
        context.UserSessions.FirstOrDefaultAsync(s => s.Id == sessionId, cancellationToken);

    public void RemoveSession(UserSession session) => context.UserSessions.Remove(session);

    public async Task RemoveEndedSessionsAsync(int userId, CancellationToken cancellationToken = default) =>
        context.UserSessions.RemoveRange(await context.UserSessions
            .Where(s => s.UserId == userId && !context.RefreshTokens.Any(t => t.SessionId == s.Id))
            .ToListAsync(cancellationToken));

    public Task<bool> HasAvailableCompanyAsync(int userId, CancellationToken cancellationToken = default) =>
        // Filtros de exclusão lógica valendo nas três tabelas (vínculo, empresa e perfil não excluídos).
        (from ubu in context.UserBusinessUnits
         join bu in context.BusinessUnits on ubu.BusinessUnitId equals bu.Id
         join r in context.Roles on ubu.RoleId equals r.Id
         where ubu.UserId == userId && bu.Status == EmpresaStatus.Ativa
         select ubu.Id).AnyAsync(cancellationToken);

    public Task<string?> GetSystemConfigAsync(string key, CancellationToken cancellationToken = default) =>
        context.SystemConfigs.Where(c => c.ConfigKey == key).OrderBy(c => c.Id).Select(c => c.ConfigValue).FirstOrDefaultAsync(cancellationToken);

    // Comparações sem caixa: a collation _CI_AI do banco (o LOWER(x) = LOWER(?) do Node impediria o uso do índice único).
    public async Task<IReadOnlyList<User>> FindActiveUsersByLoginAsync(string login, CancellationToken cancellationToken = default) =>
        await context.Users.Where(u => u.Login == login).OrderBy(u => u.Id).Take(2).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<User>> FindActiveUsersByEmailAsync(string email, CancellationToken cancellationToken = default) =>
        await context.Users.Where(u => u.Email == email).OrderBy(u => u.Id).Take(2).ToListAsync(cancellationToken);

    public Task<bool> EmailTakenByOtherAsync(string email, int? exceptUserId, CancellationToken cancellationToken = default) =>
        context.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email && (exceptUserId == null || u.Id != exceptUserId), cancellationToken);

    public Task<bool> LoginTakenByOtherAsync(string login, int? exceptUserId, CancellationToken cancellationToken = default) =>
        context.Users.IgnoreQueryFilters().AnyAsync(u => u.Login == login && (exceptUserId == null || u.Id != exceptUserId), cancellationToken);

    public void AddUser(User user) => context.Users.Add(user);

    public void AddAuditLog(Techub.BaseInstalada.Domain.Auditoria.AuditLog log) => context.AuditLogs.Add(log);
}
