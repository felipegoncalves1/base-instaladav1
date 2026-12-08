using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Aprovacoes;
using Techub.BaseInstalada.Application.Conta;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.Core.Application.Abstractions;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Rotas públicas de conta (AuthController do Node). Onde o Node não filtra <c>deleted_at</c> (cadastro repetido, gravação da senha nova) o
/// filtro de exclusão lógica é ignorado de propósito.
/// </summary>
public sealed class ContaRepository(BaseInstaladaDbContext context) : IContaRepository
{
    public Task<bool> EmailOrLoginExistsAsync(string email, string login, CancellationToken cancellationToken = default) =>
        // where({ email }).orWhere({ login }): inclusive usuários excluídos.
        context.Users.IgnoreQueryFilters([TechubDbContext.SoftDeleteFilter]).AnyAsync(u => u.Email == email || u.Login == login, cancellationToken);

    public Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken = default) =>
        context.Users.AsNoTracking().Where(u => u.Email == email).OrderBy(u => u.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<User?> FindForUpdateAsync(int userId, CancellationToken cancellationToken = default) =>
        // db('users').where({ id }).update(...): sem olhar deleted_at.
        context.Users.IgnoreQueryFilters([TechubDbContext.SoftDeleteFilter]).FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

    public Task<PasswordResetToken?> FindResetTokenAsync(IReadOnlyCollection<string> values, CancellationToken cancellationToken = default) =>
        // whereIn('token', [hash, texto antigo]).first()
        context.PasswordResetTokens.Where(t => values.Contains(t.Token)).OrderBy(t => t.Id).FirstOrDefaultAsync(cancellationToken);

    public async Task<int> StoreNewPasswordAsync(int userId, string passwordHash, CancellationToken cancellationToken = default)
    {
        // storeNewPassword do Node: users.where({ id }) (sem olhar deleted_at) e todos os refresh tokens da conta.
        if (await FindForUpdateAsync(userId, cancellationToken) is { } user)
        {
            user.PasswordHash = passwordHash;
            user.MustChangePassword = false;
        }
        var sessions = await ListRefreshTokensAsync(userId, cancellationToken);
        context.RefreshTokens.RemoveRange(sessions);
        return sessions.Count;
    }

    public async Task<IReadOnlyList<RefreshToken>> ListRefreshTokensAsync(int userId, CancellationToken cancellationToken = default) =>
        await context.RefreshTokens.Where(t => t.UserId == userId).ToListAsync(cancellationToken);

    public void AddUser(User user) => context.Users.Add(user);

    public void AddResetToken(PasswordResetToken token) => context.PasswordResetTokens.Add(token);

    public void RemoveRefreshTokens(IEnumerable<RefreshToken> tokens) => context.RefreshTokens.RemoveRange(tokens);

    public void AddAuditLog(AuditLog row) => context.AuditLogs.Add(row);
}

/// <summary>
/// Aprovação de cadastro (ApprovalService do Node). Usuário do token e perfil do vínculo sem filtro de exclusão (o Node não filtra); a lista de
/// pendentes junta a solicitação PENDENTE (LEFT JOIN) e ordena pela data de cadastro e pelos ids (desempate estável).
/// </summary>
public sealed class ApprovalRepository(BaseInstaladaDbContext context) : IApprovalRepository
{
    public void AddRequest(ApprovalRequest request) => context.ApprovalRequests.Add(request);

    public void AddToken(ApprovalToken token) => context.ApprovalTokens.Add(token);

    public void AddAssignment(UserBusinessUnit assignment) => context.UserBusinessUnits.Add(assignment);

    public void AddAuditLog(AuditLog row) => context.AuditLogs.Add(row);

    public Task<ApprovalToken?> FindTokenAsync(IReadOnlyCollection<string> values, CancellationToken cancellationToken = default) =>
        // whereIn('token', [hash, texto antigo]).first()
        context.ApprovalTokens.Where(t => values.Contains(t.Token)).OrderBy(t => t.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<ApprovalRequest?> FindRequestAsync(int id, CancellationToken cancellationToken = default) =>
        context.ApprovalRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<User?> FindUserAsync(int id, CancellationToken cancellationToken = default) =>
        context.Users.IgnoreQueryFilters([TechubDbContext.SoftDeleteFilter]).FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<User?> FindPendingUserAsync(int id, CancellationToken cancellationToken = default) =>
        context.Users.FirstOrDefaultAsync(u => u.Id == id && u.Status == UserStatus.Pendente, cancellationToken);

    public Task<User?> FindNotDeletedUserAsync(int id, CancellationToken cancellationToken = default) =>
        context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<ApprovalRequest?> FindLatestRequestAsync(int userId, CancellationToken cancellationToken = default) =>
        context.ApprovalRequests.AsNoTracking().Where(r => r.UserId == userId)
            .OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<ApprovalRequest>> ListPendingRequestsAsync(int userId, CancellationToken cancellationToken = default) =>
        await context.ApprovalRequests.Where(r => r.UserId == userId && r.Status == ApprovalStatus.Pendente).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ApprovalToken>> ListUnusedTokensAsync(int userId, CancellationToken cancellationToken = default) =>
        await (from t in context.ApprovalTokens
               where t.UsedAt == null && context.ApprovalRequests.Any(r => r.UserId == userId && r.Id == t.RequestId)
               select t).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PendingApprovalDto>> ListPendingAsync(CancellationToken cancellationToken = default) =>
        await (from u in context.Users.AsNoTracking()
               where u.Status == UserStatus.Pendente
               join r in context.ApprovalRequests.AsNoTracking().Where(r => r.Status == ApprovalStatus.Pendente) on u.Id equals r.UserId into requests
               from r in requests.DefaultIfEmpty()
               orderby u.CreatedAt, u.Id, r == null ? 0 : r.Id
               select new PendingApprovalDto(u.Id, u.Name, u.Email, u.Login, u.AuthType, u.CreatedAt, r == null ? null : r.Id,
                   r == null ? null : r.Status))
            .ToListAsync(cancellationToken);

    public Task<bool> RoleExistsAsync(long roleId, CancellationToken cancellationToken = default) =>
        // where({ id }).whereNull('deleted_at') — o filtro global de exclusão lógica.
        context.Roles.AnyAsync(r => r.Id == roleId, cancellationToken);

    public Task<bool> BusinessUnitExistsAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
        context.BusinessUnits.AnyAsync(b => b.Id == businessUnitId, cancellationToken);

    public Task<UserBusinessUnit?> FindActiveAssignmentAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default) =>
        // where({ user_id, business_unit_id }).whereNull('deleted_at').first() — o filtro global de exclusão lógica.
        context.UserBusinessUnits.Where(a => a.UserId == userId && a.BusinessUnitId == businessUnitId).OrderBy(a => a.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> ActiveAssignmentExistsAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default) =>
        context.UserBusinessUnits.AnyAsync(a => a.UserId == userId && a.BusinessUnitId == businessUnitId, cancellationToken);
}

/// <summary>
/// Gravações condicionais da conta pública e da aprovação (<c>UPDATE ... WHERE &lt;condição&gt;</c> com as linhas afetadas, como o Node de 30/11).
/// No SQL Server é um <c>ExecuteUpdate</c> dentro da transação do caso de uso (o UPDATE trava a linha: a segunda requisição simultânea reavalia a
/// condição e afeta 0 linhas). Com o provider InMemory (testes, sem SQL), a mesma condição é conferida na entidade rastreada e a alteração vai no
/// <c>SaveChanges</c> seguinte do caso de uso.
/// </summary>
public sealed class ConditionalUpdates(BaseInstaladaDbContext context, IClock clock) : IConditionalUpdates
{
    public async Task<int> ConsumeResetTokenAsync(int tokenId, DateTime usedAt, CancellationToken cancellationToken = default)
    {
        var query = context.PasswordResetTokens.Where(t => t.Id == tokenId && t.UsedAt == null);
        if (context.Database.IsRelational())
            return await query.ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, usedAt), cancellationToken);
        if (await query.FirstOrDefaultAsync(cancellationToken) is not { UsedAt: null } token) return 0;
        token.UsedAt = usedAt;
        return 1;
    }

    public async Task<int> ConsumeApprovalTokenAsync(int tokenId, DateTime usedAt, CancellationToken cancellationToken = default)
    {
        var query = context.ApprovalTokens.Where(t => t.Id == tokenId && t.UsedAt == null);
        if (context.Database.IsRelational())
            return await query.ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, usedAt), cancellationToken);
        if (await query.FirstOrDefaultAsync(cancellationToken) is not { UsedAt: null } token) return 0;
        token.UsedAt = usedAt;
        return 1;
    }

    public async Task<int> ClosePendingRequestAsync(int requestId, string status, int? actionedBy, DateTime actionedAt, string? rejectionReason,
        CancellationToken cancellationToken = default)
    {
        var query = context.ApprovalRequests.Where(r => r.Id == requestId && r.Status == ApprovalStatus.Pendente);
        if (context.Database.IsRelational())
            return rejectionReason is null
                ? await query.ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.Status, status).SetProperty(r => r.ActionedBy, actionedBy).SetProperty(r => r.ActionedAt, actionedAt),
                    cancellationToken)
                : await query.ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.Status, status).SetProperty(r => r.ActionedBy, actionedBy).SetProperty(r => r.ActionedAt, actionedAt)
                    .SetProperty(r => r.RejectionReason, rejectionReason), cancellationToken);
        if (await query.FirstOrDefaultAsync(cancellationToken) is not { Status: ApprovalStatus.Pendente } request) return 0;
        request.Status = status;
        request.ActionedBy = actionedBy;
        request.ActionedAt = actionedAt;
        if (rejectionReason is not null) request.RejectionReason = rejectionReason;
        return 1;
    }

    public async Task<int> ChangePendingUserStatusAsync(int userId, string status, CancellationToken cancellationToken = default)
    {
        // Filtro global de exclusão lógica: só usuário não excluído (o where({ id, status: 'PENDENTE', deleted_at: null }) do Node).
        var query = context.Users.Where(u => u.Id == userId && u.Status == UserStatus.Pendente);
        if (context.Database.IsRelational())
            return await query.ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, status).SetProperty(u => u.UpdatedAt, clock.Now), cancellationToken);
        if (await query.FirstOrDefaultAsync(cancellationToken) is not { Status: UserStatus.Pendente } user) return 0;
        user.Status = status;
        return 1;
    }
}
