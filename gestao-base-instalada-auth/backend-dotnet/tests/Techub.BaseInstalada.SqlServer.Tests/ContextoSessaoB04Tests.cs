using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Application.Usuarios;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.BaseInstalada.Domain.Projetos;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Bloco B04 em SQL Server real: a migration <c>B04_ContextoSessao</c> sobre um banco com refresh tokens antigos (banco até a B03), e as consultas e
/// gravações novas traduzidas — o retrato da sessão numa consulta só (sessão com refresh token, situação da empresa e perfil do vínculo), as trocas
/// condicionais do contexto (<c>UPDATE ... WHERE</c> com o contexto esperado), o encerramento da sessão, os Projetos disponíveis, o relatório dos
/// vínculos sem abrangência (AJ-USR-02), a empresa disponível no login e a empresa dona de um registro (violação de isolamento, CTX-06).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ContextoSessaoB04Tests(SqlServerFixture fixture)
{
    private const string B03 = "20261130221628_B03_Projetos";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SqlServerTestDatabase Db => fixture.Database;

    private async Task<(int User, int Bu, long Role)> UsuarioComVinculoAsync(string? statusEmpresa = null)
    {
        var user = await Db.UserAsync();
        var bu = await Db.BusinessUnitAsync();
        var role = await Db.WithDbAsync(async c =>
        {
            var r = new Role { Name = $"Perfil {TestData.Unique()}" };
            c.Roles.Add(r);
            await c.SaveChangesAsync(Ct);
            c.UserBusinessUnits.Add(new UserBusinessUnit { UserId = user, BusinessUnitId = bu, RoleId = r.Id });
            if (statusEmpresa is not null) (await c.BusinessUnits.SingleAsync(b => b.Id == bu, Ct)).Status = statusEmpresa;
            await c.SaveChangesAsync(Ct);
            return r.Id;
        });
        return (user, bu, role);
    }

    private Task<int> SessaoAsync(int user, int? bu, int? projeto = null, bool comToken = true) => Db.WithDbAsync(async c =>
    {
        var s = new UserSession { UserId = user, BusinessUnitId = bu, ProjetoId = projeto, BusinessUnitStatus = bu is null ? null : EmpresaStatus.Ativa };
        c.UserSessions.Add(s);
        await c.SaveChangesAsync(Ct);
        if (comToken)
            c.RefreshTokens.Add(new RefreshToken { UserId = user, SessionId = s.Id, TokenHash = $"sha256:b04-{Guid.NewGuid():N}", ExpiresAt = new DateTime(2099, 1, 1) });
        await c.SaveChangesAsync(Ct);
        return s.Id;
    });

    [Fact]
    public async Task Migration_B04_cria_a_sessao_e_os_refresh_tokens_antigos_ficam_sem_sessao()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct, targetMigration: B03);
        var user = await db.UserAsync();
        await using (var connection = new SqlConnection(db.ConnectionString))
        {
            await connection.OpenAsync(Ct);
            await using var insert = new SqlCommand(
                "INSERT INTO [dbo].[refresh_tokens] ([user_id], [token_hash], [expires_at]) VALUES (@u, N'sha256:antigo', '2099-01-01')", connection);
            insert.Parameters.AddWithValue("@u", user);
            await insert.ExecuteNonQueryAsync(Ct);
        }

        await db.MigrateAsync(cancellationToken: Ct);

        var antigo = await db.WithDbAsync(c => c.RefreshTokens.AsNoTracking().SingleAsync(t => t.UserId == user, Ct));
        Assert.Null(antigo.SessionId);
        Assert.Equal(0, await db.WithDbAsync(c => c.UserSessions.CountAsync(Ct)));
        // A FK nova vale: sessão inexistente é recusada pelo banco.
        await Assert.ThrowsAsync<DbUpdateException>(() => db.WithDbAsync(async c =>
        {
            c.RefreshTokens.Add(new RefreshToken { UserId = user, SessionId = 999999, TokenHash = "sha256:sem-sessao", ExpiresAt = new DateTime(2099, 1, 1) });
            return await c.SaveChangesAsync(Ct);
        }));
    }

    [Fact]
    public async Task Retrato_da_sessao_trocas_condicionais_e_encerramento()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        var (user, bu, role) = await UsuarioComVinculoAsync();
        var sessao = await SessaoAsync(user, bu);
        await using var scope = Db.Scope();
        var repo = scope.ServiceProvider.GetRequiredService<ISessionRepository>();

        var retrato = await repo.FindSnapshotAsync(sessao, user, Ct);
        Assert.NotNull(retrato);
        Assert.Equal((bu, EmpresaStatus.Ativa, (long?)role), (retrato.BusinessUnitId!.Value, retrato.BusinessUnitStatus, retrato.RoleId));
        Assert.StartsWith("T", retrato.BusinessUnitCode);
        Assert.Null(await repo.FindSnapshotAsync(sessao, user + 1, Ct)); // de outro usuário: não vale

        // Troca condicional: com o contexto esperado grava; com o esperado já mudado (outra requisição), não.
        Assert.True(await repo.TryChangeContextAsync(sessao, bu, null, null, null, null, Ct));
        Assert.False(await repo.TryChangeContextAsync(sessao, bu, null, null, null, null, Ct));
        Assert.True(await repo.TryChangeContextAsync(sessao, null, null, bu, null, EmpresaStatus.Ativa, Ct));
        Assert.True(await repo.TryChangeStoredStatusAsync(sessao, bu, EmpresaStatus.Ativa, EmpresaStatus.Inativa, Ct));
        Assert.False(await repo.TryChangeStoredStatusAsync(sessao, bu, EmpresaStatus.Ativa, EmpresaStatus.Inativa, Ct));

        // Vínculo excluído: o retrato vem sem perfil (a conferência tira a empresa do contexto).
        await Db.WithDbAsync(async c =>
        {
            (await c.UserBusinessUnits.SingleAsync(u => u.UserId == user && u.BusinessUnitId == bu, Ct)).DeletedAt = new DateTime(2026, 11, 30);
            return await c.SaveChangesAsync(Ct);
        });
        Assert.Null((await repo.FindSnapshotAsync(sessao, user, Ct))!.RoleId);

        await repo.EndAsync(sessao, Ct);
        Assert.Null(await repo.FindSnapshotAsync(sessao, user, Ct));
        Assert.Equal(0, await Db.WithDbAsync(c => c.RefreshTokens.CountAsync(t => t.SessionId == sessao, Ct)));

        // Sessão sem refresh token (encerrada pela troca de senha ou pelo administrador) não vale.
        var semToken = await SessaoAsync(user, bu, comToken: false);
        Assert.Null(await repo.FindSnapshotAsync(semToken, user, Ct));
    }

    [Fact]
    public async Task Projetos_disponiveis_e_relatorio_dos_vinculos_sem_abrangencia()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        var (user, bu, _) = await UsuarioComVinculoAsync();
        var (p1, p2, p3) = await Db.WithDbAsync(async c =>
        {
            Projeto Novo(string codigo, string status) => new()
            {
                BusinessUnitId = bu, CodigoProjeto = codigo, NomeProjeto = $"Projeto {codigo} {TestData.Unique()}", Status = status, DataInicio = new DateTime(2026, 1, 1),
            };
            var a = Novo("PB1", ProjetoStatus.Ativo);
            var b = Novo("PB2", ProjetoStatus.Ativo);
            var d = Novo("PB3", ProjetoStatus.Bloqueado);
            c.Projetos.AddRange(a, b, d);
            await c.SaveChangesAsync(Ct);
            return (a.Id, b.Id, d.Id);
        });
        await using var scope = Db.Scope();
        var repo = scope.ServiceProvider.GetRequiredService<ISessionRepository>();
        Assert.Equal([p1, p2], (await repo.ListProjetosAtivosAsync(bu, null, Ct)).Select(p => p.Id));
        Assert.Equal([p2], (await repo.ListProjetosAtivosAsync(bu, [p2, p3], Ct)).Select(p => p.Id));
        Assert.Equal((bu, ProjetoStatus.Bloqueado), ((await repo.FindProjetoAsync(p3, Ct))!.BusinessUnitId, (await repo.FindProjetoAsync(p3, Ct))!.Status));

        var usuarios = scope.ServiceProvider.GetRequiredService<IUsuarioRepository>();
        Assert.Contains(await usuarios.ListVinculosSemAbrangenciaAsync(bu, Ct), v => v.UserId == user);
        await Db.WithDbAsync(async c =>
        {
            c.UserProjectAccesses.Add(new UserProjectAccess { UserId = user, BusinessUnitId = bu, ProjetoId = p1, AccessType = AccessModes.ProjectRestricted });
            return await c.SaveChangesAsync(Ct);
        });
        Assert.DoesNotContain(await usuarios.ListVinculosSemAbrangenciaAsync(bu, Ct), v => v.UserId == user);
        Assert.DoesNotContain(await usuarios.ListVinculosSemAbrangenciaAsync(null, Ct), v => v.UserId == user);
    }

    [Fact]
    public async Task Empresa_disponivel_no_login_sessoes_encerradas_e_empresa_dona_do_registro()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        var (ativo, buAtiva, _) = await UsuarioComVinculoAsync();
        var (bloqueado, _, _) = await UsuarioComVinculoAsync(EmpresaStatus.Bloqueada);
        await using var scope = Db.Scope();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthRepository>();
        Assert.True(await auth.HasAvailableCompanyAsync(ativo, Ct));
        Assert.False(await auth.HasAvailableCompanyAsync(bloqueado, Ct));

        var encerrada = await SessaoAsync(ativo, buAtiva, comToken: false);
        var valendo = await SessaoAsync(ativo, buAtiva);
        await auth.RemoveEndedSessionsAsync(ativo, Ct);
        await scope.ServiceProvider.GetRequiredService<Data.BaseInstaladaDbContext>().SaveChangesAsync(Ct);
        var restantes = await Db.WithDbAsync(c => c.UserSessions.Where(s => s.UserId == ativo).Select(s => s.Id).ToListAsync(Ct));
        Assert.Equal([valendo], restantes);
        Assert.DoesNotContain(encerrada, restantes);

        var (cliente, evento) = await Db.WithDbAsync(async c =>
        {
            var cl = Cliente.Create(buAtiva, "Cliente B04", null, "11222333000181", "Rua A", null, null);
            c.Clientes.Add(cl);
            var ev = new DomainEvent
            {
                EventId = Guid.NewGuid().ToString(), EventType = "cliente.criado", AggregateType = "cliente", AggregateId = 1, BusinessUnitId = buAtiva, MetadataJson = "{}",
                OccurredAt = new DateTime(2026, 11, 30), PayloadJson = "{}", Status = "RECORDED",
            };
            c.DomainEvents.Add(ev);
            await c.SaveChangesAsync(Ct);
            return (cl.Id, ev.Id);
        });
        var isolamento = scope.ServiceProvider.GetRequiredService<IIsolamentoRepository>();
        Assert.Equal(buAtiva, await isolamento.FindBusinessUnitIdAsync(typeof(Cliente), cliente, Ct));
        Assert.Equal(buAtiva, await isolamento.FindBusinessUnitIdAsync(typeof(DomainEvent), evento, Ct));
        Assert.Null(await isolamento.FindBusinessUnitIdAsync(typeof(Cliente), int.MaxValue, Ct));
    }
}
