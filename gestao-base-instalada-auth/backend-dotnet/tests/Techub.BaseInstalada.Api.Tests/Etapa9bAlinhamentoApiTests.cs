using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Api.Hosting;
using Techub.BaseInstalada.Application.Aprovacoes;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Application.Diretorio;
using Techub.BaseInstalada.Application.Email;
using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Etapa 9b, parte A: as gravações atômicas que o Node passou a fazer em 30/11 (token gasto e solicitação/usuário alterados com
/// <c>UPDATE ... WHERE</c> + linhas afetadas, numa transação) — simulando a outra requisição que chega antes pelo <see cref="RaceSimulator"/> — e as
/// leituras do ambiente (<c>SMTP_TLS_REJECT_UNAUTHORIZED</c>, <c>LDAP_AUTH_*</c>).
/// </summary>
public sealed class Etapa9bAlinhamentoApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;
    private int _pendente;
    private int _pedido;
    private int _operador;
    private const string Token = "11111111-2222-4333-8444-555555555555";

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await factory.GrantAdminAsync("aprovacao_usuarios");
        // Bloco B01 (AJ-USR-01): a passagem do Administrador sem empresa saiu; "admin" usa as rotas administrativas como administrador global.
        await factory.GrantGlobalAdminAsync(_s.Admin);
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(-3)));
        (_pendente, _pedido, _operador) = await factory.WithDbAsync(async db =>
        {
            var user = new User { Name = "Maria Pendente", Email = "maria@empresa.com.br", Login = "maria", Status = UserStatus.Pendente, AuthType = "local" };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            var request = new ApprovalRequest { UserId = user.Id, Status = "PENDENTE", RequestedAt = new DateTime(2026, 11, 29, 9, 0, 0) };
            db.ApprovalRequests.Add(request);
            await db.SaveChangesAsync(Ct);
            db.ApprovalTokens.Add(new ApprovalToken { RequestId = request.Id, Token = OneTimeTokens.Hash(Token), ExpiresAt = new DateTime(2026, 12, 1, 9, 0, 0) });
            db.PasswordResetTokens.Add(new PasswordResetToken { UserId = _s.Ana, Token = OneTimeTokens.Hash("tok"), ExpiresAt = new DateTime(2026, 11, 30, 10, 30, 0) });
            db.RefreshTokens.Add(new RefreshToken { UserId = _s.Ana, TokenHash = "sha256:x", ExpiresAt = new DateTime(2026, 12, 7) });
            var operador = await db.Roles.SingleAsync(r => r.Name == "Operador", Ct);
            await db.SaveChangesAsync(Ct);
            return (user.Id, request.Id, (int)operador.Id);
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(HttpClient client, string url, string json)
    {
        var response = await client.PostAsync(url, Http.Body(json), Ct);
        return (response.StatusCode, await response.JsonAsync());
    }

    [Fact]
    public async Task Redefinicao_com_o_token_gasto_por_outra_requisicao_nao_grava_a_senha()
    {
        // Item 4: a conferência passou (token não usado), mas o UPDATE ... WHERE used_at IS NULL afeta 0 linhas — a outra requisição chegou antes.
        factory.Races.ResetTokenTaken = true;
        var (status, body) = await PostAsync(factory.CreateClient(), "/api/auth/reset-password", """{"token":"tok","new_password":"Nova@1234"}""");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        body.AssertError("BAD_REQUEST", "Token inválido ou já utilizado.");
        var (ana, sessions) = await factory.WithDbAsync(async db => (await db.Users.SingleAsync(u => u.Id == _s.Ana, Ct),
            await db.RefreshTokens.CountAsync(t => t.UserId == _s.Ana, Ct)));
        Assert.True(factory.Services.GetRequiredService<IPasswordHasher>().Verify(NodeFixtures.Password, ana.PasswordHash)); // senha antiga
        Assert.Equal(1, sessions);
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(Ct));
        Assert.Equal(("redefinicao_senha_tentativa_invalida", """{"endpoint":"/api/auth/reset-password","method":"POST","reason":"Token já utilizado."}"""),
            (trilha.Action, trilha.OldValues));
    }

    [Fact]
    public async Task Aprovacao_pelo_link_com_token_ou_solicitacao_gastos_por_outra_requisicao_nao_grava_nada()
    {
        // Item 11: token gasto entre a conferência e a gravação → "já foi utilizado"; solicitação fechada → "não está mais pendente". Nada gravado.
        var json = $$"""{"role_id":{{_operador}},"business_unit_id":{{_s.Bu1}}}""";
        factory.Races.ApprovalTokenTaken = true;
        (await PostAsync(factory.CreateClient(), $"/api/approval/approve/{Token}", json)).Body.AssertError("VALIDATION_ERROR", "Este link de aprovação já foi utilizado.");
        factory.Races.ApprovalTokenTaken = false;
        factory.Races.RequestClosed = true;
        (await PostAsync(factory.CreateClient(), $"/api/approval/approve/{Token}", json)).Body.AssertError("VALIDATION_ERROR", "Esta solicitação não está mais pendente.");
        (await PostAsync(factory.CreateClient(), $"/api/approval/reject/{Token}", """{"rejection_reason":"x"}""")).Body
            .AssertError("VALIDATION_ERROR", "Esta solicitação não está mais pendente.");

        var (user, links, audits) = await factory.WithDbAsync(async db => (await db.Users.SingleAsync(u => u.Id == _pendente, Ct),
            await db.UserBusinessUnits.CountAsync(u => u.UserId == _pendente, Ct), await db.AuditLogs.CountAsync(Ct)));
        Assert.Equal((UserStatus.Pendente, 0, 0), (user.Status, links, audits));
        Assert.Empty(factory.Email.Sent); // a rejeição desfeita não avisa ninguém

        // Ids que não são inteiros positivos (parseInt) = 400 "Erro ao aprovar usuário." depois de conferir o token, sem gravar.
        factory.Races.RequestClosed = false;
        (await PostAsync(factory.CreateClient(), $"/api/approval/approve/{Token}", $$"""{"role_id":"-2","business_unit_id":{{_s.Bu1}}}""")).Body
            .AssertError("VALIDATION_ERROR", "Erro ao aprovar usuário.");
    }

    [Fact]
    public async Task Aprovacao_e_rejeicao_administrativas_quando_outro_administrador_agiu_antes()
    {
        // Item 11: ativação/inativação só se ainda PENDENTE (0 linhas = 404), sem vínculo, trilha, evento nem e-mail.
        factory.Races.UserNoLongerPending = true;
        var admin = factory.ClientFor(_s.Admin, "admin");
        (await PostAsync(admin, $"/api/v1/admin/approval/{_pendente}/approve", $$"""{"role_id":{{_operador}},"business_unit_id":{{_s.Bu1}}}""")).Body
            .AssertError("NOT_FOUND", "Usuário não encontrado ou não está pendente.");
        (await PostAsync(admin, $"/api/v1/admin/approval/{_pendente}/reject", """{"reason":"Duplicado"}""")).Body
            .AssertError("NOT_FOUND", "Usuário não encontrado ou não está pendente.");
        var (links, audits, events, request) = await factory.WithDbAsync(async db => (await db.UserBusinessUnits.CountAsync(u => u.UserId == _pendente, Ct),
            await db.AuditLogs.CountAsync(a => a.Action.StartsWith("admin_"), Ct), await db.DomainEvents.CountAsync(Ct),
            await db.ApprovalRequests.SingleAsync(r => r.Id == _pedido, Ct)));
        Assert.Equal((0, 0, 0, "PENDENTE"), (links, audits, events, request.Status));
        Assert.Empty(factory.Email.Sent);
    }

    [Fact]
    public async Task Falha_no_aviso_de_rejeicao_nao_desfaz_a_rejeicao()
    {
        // Item 13: o aviso é melhor esforço — o SMTP recusa e a rejeição continua gravada.
        factory.Email.FailWith = "smtp fora";
        var (status, _) = await PostAsync(factory.CreateClient(), $"/api/approval/reject/{Token}", """{"rejection_reason":"Duplicado"}""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(UserStatus.Inativo, (await factory.WithDbAsync(db => db.Users.SingleAsync(u => u.Id == _pendente, Ct))).Status);
        Assert.Equal(("rejection_notification", "FAILED"), await factory.WithDbAsync(async db =>
        {
            var log = await db.EmailLogs.SingleAsync(Ct);
            return (log.TemplateName, log.SentStatus);
        }));
    }

    [Fact]
    public void Variaveis_SMTP_TLS_REJECT_UNAUTHORIZED_e_LDAP_AUTH_como_o_env_ts()
    {
        static IConfiguration Config(params (string Key, string Value)[] values) =>
            new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

        // Item 3: padrão true; "false" desliga.
        var smtp = new SmtpEnvOptions();
        ApiHostingExtensions.ConfigureSmtp(smtp, Config());
        Assert.True(smtp.TlsRejectUnauthorized);
        ApiHostingExtensions.ConfigureSmtp(smtp, Config(("SMTP_TLS_REJECT_UNAUTHORIZED", "false")));
        Assert.False(smtp.TlsRejectUnauthorized);

        // Item 17: LDAP_AUTH_USERNAME/LDAP_AUTH_PASSWORD, com reserva em LDAP_BIND_DN/LDAP_BIND_PASSWORD.
        var ldap = new LdapEnvOptions();
        ApiHostingExtensions.ConfigureLdap(ldap, Config(("LDAP_BIND_DN", "cn=bind"), ("LDAP_BIND_PASSWORD", "bind-env"), ("LDAP_AUTH_USERNAME", "svc@corp"),
            ("LDAP_AUTH_PASSWORD", "auth-env")));
        Assert.Equal(("svc@corp", "auth-env"), (ldap.AuthUsername, ldap.AuthPassword));
        ldap = new LdapEnvOptions();
        ApiHostingExtensions.ConfigureLdap(ldap, Config(("LDAP_BIND_DN", "cn=bind"), ("LDAP_BIND_PASSWORD", "bind-env")));
        Assert.Equal(("cn=bind", "bind-env"), (ldap.AuthUsername, ldap.AuthPassword));
    }
}
