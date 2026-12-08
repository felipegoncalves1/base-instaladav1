using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Sessões do servidor (bloco B04, CTX-02). A sessão é lida na autenticação, antes de existir a empresa ativa da requisição: por isso as consultas
/// de Projeto trocam o filtro global da empresa pela cláusula explícita da empresa (exceção conferida pelos testes de isolamento — a empresa já
/// foi confirmada como disponível para o usuário por quem chama). As mudanças de contexto feitas na conferência a cada requisição são gravações
/// condicionais (<c>UPDATE ... WHERE</c> com o contexto esperado): requisições paralelas que perceberam a mesma mudança gravam — e registram — uma
/// vez. Sem banco relacional (InMemory dos testes), a mesma condição é conferida na entidade rastreada.
/// </summary>
public sealed class SessionRepository(BaseInstaladaDbContext context, IClock clock) : ISessionRepository
{
    private static readonly string[] BusinessUnit = [TechubDbContext.BusinessUnitFilter];

    public Task<SessionSnapshot?> FindSnapshotAsync(int sessionId, int userId, CancellationToken cancellationToken = default) =>
        (from s in context.UserSessions.AsNoTracking()
         where s.Id == sessionId && s.UserId == userId && context.RefreshTokens.Any(t => t.SessionId == s.Id)
         join b in context.BusinessUnits on s.BusinessUnitId equals (int?)b.Id into bs
         from b in bs.DefaultIfEmpty()
         select new SessionSnapshot(
             s.Id,
             s.UserId,
             s.BusinessUnitId,
             s.ProjetoId,
             s.BusinessUnitStatus,
             b != null ? b.Status : null,
             b != null ? b.Code : null,
             b != null ? b.Name : null,
             (from ubu in context.UserBusinessUnits
              join r in context.Roles on ubu.RoleId equals r.Id
              where ubu.UserId == s.UserId && ubu.BusinessUnitId == s.BusinessUnitId
              orderby ubu.Id
              select (long?)ubu.RoleId).FirstOrDefault()))
        .FirstOrDefaultAsync(cancellationToken);

    public Task<UserSession?> FindTrackedAsync(int sessionId, CancellationToken cancellationToken = default) =>
        context.UserSessions.FirstOrDefaultAsync(s => s.Id == sessionId, cancellationToken);

    public async Task<bool> TryChangeContextAsync(int sessionId, int? expectedBusinessUnitId, int? expectedProjetoId, int? businessUnitId,
        int? projetoId, string? businessUnitStatus, CancellationToken cancellationToken = default)
    {
        var query = context.UserSessions.Where(s => s.Id == sessionId && s.BusinessUnitId == expectedBusinessUnitId && s.ProjetoId == expectedProjetoId);
        var now = clock.Now;
        if (context.Database.IsRelational())
            return await query.ExecuteUpdateAsync(u => u
                .SetProperty(s => s.BusinessUnitId, businessUnitId)
                .SetProperty(s => s.ProjetoId, projetoId)
                .SetProperty(s => s.BusinessUnitStatus, businessUnitStatus)
                .SetProperty(s => s.UpdatedAt, now), cancellationToken) == 1;

        var session = await query.FirstOrDefaultAsync(cancellationToken);
        if (session is null) return false;
        session.BusinessUnitId = businessUnitId;
        session.ProjetoId = projetoId;
        session.BusinessUnitStatus = businessUnitStatus;
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> TryChangeStoredStatusAsync(int sessionId, int businessUnitId, string? expectedStatus, string status,
        CancellationToken cancellationToken = default)
    {
        var query = context.UserSessions.Where(s => s.Id == sessionId && s.BusinessUnitId == businessUnitId && s.BusinessUnitStatus == expectedStatus);
        var now = clock.Now;
        if (context.Database.IsRelational())
            return await query.ExecuteUpdateAsync(u => u
                .SetProperty(s => s.BusinessUnitStatus, status)
                .SetProperty(s => s.UpdatedAt, now), cancellationToken) == 1;

        var session = await query.FirstOrDefaultAsync(cancellationToken);
        if (session is null) return false;
        session.BusinessUnitStatus = status;
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task EndAsync(int sessionId, CancellationToken cancellationToken = default)
    {
        if (context.Database.IsRelational())
        {
            await context.RefreshTokens.Where(t => t.SessionId == sessionId).ExecuteDeleteAsync(cancellationToken);
            await context.UserSessions.Where(s => s.Id == sessionId).ExecuteDeleteAsync(cancellationToken);
            return;
        }
        context.RefreshTokens.RemoveRange(await context.RefreshTokens.Where(t => t.SessionId == sessionId).ToListAsync(cancellationToken));
        context.UserSessions.RemoveRange(await context.UserSessions.Where(s => s.Id == sessionId).ToListAsync(cancellationToken));
        await context.SaveChangesAsync(cancellationToken);
    }

    public Task<ProjetoContextoRef?> FindProjetoAsync(int projetoId, CancellationToken cancellationToken = default) =>
        context.Projetos.IgnoreQueryFilters(BusinessUnit).AsNoTracking()
            .Where(p => p.Id == projetoId)
            .Select(p => new ProjetoContextoRef(p.Id, p.BusinessUnitId, p.CodigoProjeto, p.NomeProjeto, p.Status))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<ProjetoContextoRef>> ListProjetosAtivosAsync(int businessUnitId, IReadOnlyCollection<int>? restricao,
        CancellationToken cancellationToken = default)
    {
        var query = context.Projetos.IgnoreQueryFilters(BusinessUnit).AsNoTracking()
            .Where(p => p.BusinessUnitId == businessUnitId && p.Status == ProjetoStatus.Ativo);
        if (restricao is not null) query = query.Where(p => restricao.Contains(p.Id));
        return await query.OrderBy(p => p.CodigoProjeto).ThenBy(p => p.Id)
            .Select(p => new ProjetoContextoRef(p.Id, p.BusinessUnitId, p.CodigoProjeto, p.NomeProjeto, p.Status))
            .ToListAsync(cancellationToken);
    }

    public async Task<(string Codigo, string Nome)?> FindBusinessUnitRefAsync(int businessUnitId, CancellationToken cancellationToken = default)
    {
        var row = await context.BusinessUnits.IgnoreQueryFilters([TechubDbContext.SoftDeleteFilter]).AsNoTracking()
            .Where(b => b.Id == businessUnitId).Select(b => new { b.Code, b.Name }).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : (row.Code, row.Name);
    }
}
