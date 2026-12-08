using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Aprovacoes;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.BaseInstalada.Data;
using Techub.BaseInstalada.DataLoad.Planning;
using Techub.BaseInstalada.DataLoad.Target;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Webhooks;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>SEQUENCE do código do ciclo, gravações condicionais (ExecuteUpdate) com corrida real e a reserva das entregas de webhook.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class SequenceAndConcurrencyTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SqlServerTestDatabase Db
    {
        get
        {
            Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
            return fixture.Database;
        }
    }

    [Fact]
    public async Task Sequence_incrementa_sem_repetir_e_a_carga_reinicia_no_maior_sufixo_mais_um()
    {
        var db = Db;
        await using (var scope = db.Scope())
        {
            var generator = scope.ServiceProvider.GetRequiredService<ICicloCodigoGenerator>();
            var first = await generator.NextNumberAsync(Ct);
            var second = await generator.NextNumberAsync(Ct);
            Assert.Equal(first + 1, second);
        }

        // Códigos "carregados" do MySQL: o maior sufixo BI-… é 900500 (o INT-TMP fica de fora; o ano não importa).
        var bu = await db.BusinessUnitAsync();
        var a1 = await db.AtivoAsync(bu);
        var a2 = await db.AtivoAsync(bu);
        var a3 = await db.AtivoAsync(bu);
        await db.WithDbAsync(async context =>
        {
            context.BaseInstaladaCiclos.Add(TestData.Ciclo(bu, a1, "BI-2025-900500", "ENCERRADO"));
            // Sufixo pequeno de outro ano: o banco é compartilhado pela coleção e os ciclos criados pelos outros testes recebem BI-{ano atual}-… da SEQUENCE.
            context.BaseInstaladaCiclos.Add(TestData.Ciclo(bu, a2, "BI-2024-000007", "ENCERRADO"));
            context.BaseInstaladaCiclos.Add(TestData.Ciclo(bu, a3, $"INT-TMP-{Guid.NewGuid()}", "ENCERRADO"));
            return await context.SaveChangesAsync();
        });
        var codes = await db.WithDbAsync(c => c.BaseInstaladaCiclos.IgnoreQueryFilters().Select(x => x.CicloCodigo).ToListAsync());
        var expected = CicloCodigoSequencePlan.NextValue(codes);
        Assert.True(expected >= 900501);

        // O script da ferramenta de carga (o mesmo cálculo do docs/carga-ciclo-codigo.sql) no SQL Server real.
        await using (var target = await SqlServerTargetDatabase.OpenAsync(db.ConnectionString, 60, Ct))
        {
            var adjusted = await target.AdjustCicloSequenceAsync(Ct);
            Assert.Equal((expected, expected), (adjusted.Next, adjusted.CurrentValue!.Value));
        }
        await using (var scope = db.Scope())
            Assert.Equal(expected, await scope.ServiceProvider.GetRequiredService<ICicloCodigoGenerator>().NextNumberAsync(Ct));

        // O próprio docs/carga-ciclo-codigo.sql roda no SQL Server (é idempotente).
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new SqlCommand(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Docs", "carga-ciclo-codigo.sql")), connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        do
        {
            if (reader.FieldCount == 2 && reader.GetName(0) == "proximo_numero" && await reader.ReadAsync(Ct))
                Assert.Equal(expected, reader.GetInt64(0));
        } while (await reader.NextResultAsync(Ct));
    }

    [Fact]
    public async Task Token_de_redefinicao_gasto_uma_vez_com_a_segunda_requisicao_esperando_a_trava()
    {
        var db = Db;
        var user = await db.UserAsync();
        var tokenId = await db.WithDbAsync(async c => (await c.SaveAsync(new PasswordResetToken
        {
            UserId = user, Token = Guid.NewGuid().ToString("N"), ExpiresAt = DateTime.Now.AddHours(1),
        })).Id);

        await using var first = db.Scope();
        await using var second = db.Scope();
        var contextA = first.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
        var contextB = second.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
        await using var transactionA = await contextA.Database.BeginTransactionAsync(Ct);
        Assert.Equal(1, await first.ServiceProvider.GetRequiredService<IConditionalUpdates>().ConsumeResetTokenAsync(tokenId, DateTime.Now, Ct));

        // A segunda requisição chega antes do commit da primeira: o UPDATE dela espera a trava da linha e reavalia a condição.
        var race = Task.Run(async () =>
        {
            await using var transactionB = await contextB.Database.BeginTransactionAsync(Ct);
            var rows = await second.ServiceProvider.GetRequiredService<IConditionalUpdates>().ConsumeResetTokenAsync(tokenId, DateTime.Now, Ct);
            await transactionB.CommitAsync(Ct);
            return rows;
        }, Ct);
        await Task.Delay(500, Ct);
        Assert.False(race.IsCompleted); // bloqueada pela trava do UPDATE da primeira
        await transactionA.CommitAsync(Ct);
        Assert.Equal(0, await race.WaitAsync(TimeSpan.FromSeconds(30), Ct));
        Assert.NotNull(await db.WithDbAsync(c => c.PasswordResetTokens.Where(t => t.Id == tokenId).Select(t => t.UsedAt).SingleAsync()));
    }

    [Fact]
    public async Task Aprovacao_e_ativacao_pendente_fechadas_uma_vez()
    {
        var db = Db;
        var user = await db.UserAsync(status: UserStatus.Pendente);
        var admin = await db.UserAsync();
        var requestId = await db.WithDbAsync(async c => (await c.SaveAsync(new ApprovalRequest { UserId = user, RequestedAt = DateTime.Now })).Id);
        var tokenId = await db.WithDbAsync(async c => (await c.SaveAsync(new ApprovalToken
        {
            RequestId = requestId, Token = Guid.NewGuid().ToString("N"), ExpiresAt = DateTime.Now.AddDays(2),
        })).Id);

        async Task<int> Run(Func<IConditionalUpdates, Task<int>> action)
        {
            await using var scope = db.Scope();
            var context = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
            await using var transaction = await context.Database.BeginTransactionAsync(Ct);
            var rows = await action(scope.ServiceProvider.GetRequiredService<IConditionalUpdates>());
            await transaction.CommitAsync(Ct);
            return rows;
        }

        Assert.Equal(1, await Run(u => u.ConsumeApprovalTokenAsync(tokenId, DateTime.Now, Ct)));
        Assert.Equal(0, await Run(u => u.ConsumeApprovalTokenAsync(tokenId, DateTime.Now, Ct)));
        Assert.Equal(1, await Run(u => u.ClosePendingRequestAsync(requestId, ApprovalStatus.Aprovado, admin, DateTime.Now, null, Ct)));
        Assert.Equal(0, await Run(u => u.ClosePendingRequestAsync(requestId, ApprovalStatus.Rejeitado, admin, DateTime.Now, "motivo", Ct)));
        Assert.Equal(1, await Run(u => u.ChangePendingUserStatusAsync(user, UserStatus.Ativo, Ct)));
        Assert.Equal(0, await Run(u => u.ChangePendingUserStatusAsync(user, UserStatus.Inativo, Ct)));
        var request = await db.WithDbAsync(c => c.ApprovalRequests.SingleAsync(r => r.Id == requestId));
        Assert.Equal((ApprovalStatus.Aprovado, admin, (string?)null), (request.Status, request.ActionedBy!.Value, request.RejectionReason));
        Assert.Equal(UserStatus.Ativo, await db.WithDbAsync(c => c.Users.Where(u => u.Id == user).Select(u => u.Status).SingleAsync()));
    }

    [Fact]
    public async Task Duas_instancias_do_despachante_nunca_reservam_a_mesma_entrega()
    {
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        var ids = await db.WithDbAsync(async context =>
        {
            var subscription = await context.SaveAsync(new WebhookSubscription
            {
                BusinessUnitId = bu, Name = "Assinatura", EventType = "ciclo.alterado", TargetUrl = "https://hooks.techub.test/x", SecretEncrypted = "x",
            });
            var key = TestData.Unique();
            var deliveries = Enumerable.Range(1, 40).Select(i => new WebhookDelivery
            {
                SubscriptionId = subscription.Id, BusinessUnitId = bu, DomainEventId = i, EventId = $"evt-{key}-{i}", EventType = "ciclo.alterado",
                PayloadJson = "{}", IdempotencyKey = $"evt-{key}-{i}_{subscription.Id}",
                Status = i % 2 == 0 ? WebhookDeliveryStatus.Pending : WebhookDeliveryStatus.RetryScheduled, NextRetryAt = DateTime.Now.AddMinutes(-1),
            }).ToList();
            context.WebhookDeliveries.AddRange(deliveries);
            await context.SaveChangesAsync();
            return deliveries.Select(d => d.Id).ToHashSet();
        });

        async Task<List<int>> Worker()
        {
            await using var scope = db.Scope();
            var store = scope.ServiceProvider.GetRequiredService<IWebhookDispatchStore>();
            var claimed = new List<int>();
            foreach (var id in ids.OrderBy(_ => Random.Shared.Next()))
                if (await store.ClaimDeliveryAsync(id, DateTime.Now, Ct) is { } delivery) claimed.Add(delivery.Id);
            return claimed;
        }

        var results = await Task.WhenAll(Worker(), Worker(), Worker());
        var all = results.SelectMany(r => r).ToList();
        Assert.Equal(all.Count, all.Distinct().Count()); // ninguém reservou duas vezes
        Assert.Equal(ids.OrderBy(i => i), all.OrderBy(i => i));
        Assert.All(await db.WithDbAsync(c => c.WebhookDeliveries.Where(d => ids.Contains(d.Id)).Select(d => d.Status).ToListAsync()),
            s => Assert.Equal(WebhookDeliveryStatus.InFlight, s));

        // Reserva enquanto a outra instância ainda não confirmou: a segunda espera a trava e não pega.
        var pending = await db.WithDbAsync(async c => (await c.SaveAsync(new WebhookDelivery
        {
            SubscriptionId = (await c.WebhookSubscriptions.FirstAsync(s => s.BusinessUnitId == bu)).Id, BusinessUnitId = bu, DomainEventId = 999,
            EventId = $"evt-{Guid.NewGuid():N}", EventType = "ciclo.alterado", PayloadJson = "{}", IdempotencyKey = Guid.NewGuid().ToString("N"),
        })).Id);
        await using var holder = db.Scope();
        var holderContext = holder.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
        await using var holding = await holderContext.Database.BeginTransactionAsync(Ct);
        Assert.NotNull(await holder.ServiceProvider.GetRequiredService<IWebhookDispatchStore>().ClaimDeliveryAsync(pending, DateTime.Now, Ct));
        var other = Task.Run(async () =>
        {
            await using var scope = db.Scope();
            return await scope.ServiceProvider.GetRequiredService<IWebhookDispatchStore>().ClaimDeliveryAsync(pending, DateTime.Now, Ct);
        }, Ct);
        await Task.Delay(500, Ct);
        Assert.False(other.IsCompleted);
        await holding.CommitAsync(Ct);
        Assert.Null(await other.WaitAsync(TimeSpan.FromSeconds(30), Ct));
    }

    [Fact]
    public async Task Reserva_marca_updated_at_presa_em_IN_FLIGHT_volta_para_a_fila_e_reprocessar_zera_as_tentativas()
    {
        // Etapa 10b (Node de 30/11): o mesmo markInFlight (updated_at = agora), o recoverStuckInFlight e o reprocessar com attempts_count = 0 — os
        // UPDATEs condicionais (ExecuteUpdate) que o InMemory não exercita.
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        var (pendente, presa, recente, morta) = await db.WithDbAsync(async context =>
        {
            var subscription = await context.SaveAsync(new WebhookSubscription
            {
                BusinessUnitId = bu, Name = "Assinatura", EventType = "ciclo.alterado", TargetUrl = "https://hooks.techub.test/x", SecretEncrypted = "x",
            });
            WebhookDelivery Entrega(string status, int attempts, DateTime updatedAt) => new()
            {
                SubscriptionId = subscription.Id, BusinessUnitId = bu, DomainEventId = 1, EventId = $"evt-{Guid.NewGuid():N}", EventType = "ciclo.alterado",
                PayloadJson = "{}", IdempotencyKey = Guid.NewGuid().ToString("N"), Status = status, AttemptsCount = attempts, UpdatedAt = updatedAt,
                LastError = status == WebhookDeliveryStatus.DeadLetter ? "HTTP 503" : null,
                NextRetryAt = status == WebhookDeliveryStatus.DeadLetter ? new DateTime(2020, 1, 2) : null,
            };
            var rows = new[]
            {
                Entrega(WebhookDeliveryStatus.Pending, 0, new DateTime(2019, 1, 1)),
                Entrega(WebhookDeliveryStatus.InFlight, 2, new DateTime(2020, 1, 1)),
                Entrega(WebhookDeliveryStatus.InFlight, 0, new DateTime(2022, 1, 1)),
                Entrega(WebhookDeliveryStatus.DeadLetter, 5, new DateTime(2020, 1, 1)),
            };
            context.WebhookDeliveries.AddRange(rows);
            await context.SaveChangesAsync();
            return (rows[0].Id, rows[1].Id, rows[2].Id, rows[3].Id);
        });
        Task<WebhookDelivery> Get(int id) => db.WithDbAsync(c => c.WebhookDeliveries.AsNoTracking().SingleAsync(d => d.Id == id));

        await using (var scope = db.Scope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IWebhookDispatchStore>();
            var antes = DateTime.Now.AddSeconds(-2);
            Assert.NotNull(await store.ClaimDeliveryAsync(pendente, DateTime.Now, Ct));
            Assert.True((await Get(pendente)).UpdatedAt >= antes); // a reserva marca updated_at (a recuperação compara com ele)

            var agora = new DateTime(2021, 6, 1, 12, 0, 0);
            Assert.Equal(1, await store.RecoverStuckInFlightAsync(new DateTime(2021, 1, 1), agora, Ct)); // só a reservada antes do limite
        }
        var recuperada = await Get(presa);
        Assert.Equal((WebhookDeliveryStatus.RetryScheduled, 2, (DateTime?)new DateTime(2021, 6, 1, 12, 0, 0), WebhookMessages.EnvioInterrompido),
            (recuperada.Status, recuperada.AttemptsCount, recuperada.NextRetryAt, recuperada.LastError));
        Assert.Equal(WebhookDeliveryStatus.InFlight, (await Get(recente)).Status);
        Assert.Equal(WebhookDeliveryStatus.InFlight, (await Get(pendente)).Status); // reservada agora: não é "presa"

        await using (var scope = db.Scope(bu))
        {
            var repository = scope.ServiceProvider.GetRequiredService<IWebhookRepository>();
            Assert.Equal(1, await repository.ChangeDeliveryStatusAsync(morta, [WebhookDeliveryStatus.Failed, WebhookDeliveryStatus.DeadLetter],
                WebhookDeliveryStatus.Pending, resetForRetry: true, Ct));
            Assert.Equal(0, await repository.ChangeDeliveryStatusAsync(morta, [WebhookDeliveryStatus.Failed, WebhookDeliveryStatus.DeadLetter],
                WebhookDeliveryStatus.Pending, resetForRetry: true, Ct)); // a situação mudou: 0 linhas (a rota responde 404)
        }
        var reprocessada = await Get(morta);
        Assert.Equal((WebhookDeliveryStatus.Pending, 0, (DateTime?)null, (string?)null), (reprocessada.Status, reprocessada.AttemptsCount,
            reprocessada.NextRetryAt, reprocessada.LastError));
    }
}
