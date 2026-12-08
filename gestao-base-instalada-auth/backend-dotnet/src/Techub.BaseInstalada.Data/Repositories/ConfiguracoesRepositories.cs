using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Techub.BaseInstalada.Application.Configuracoes;
using Techub.BaseInstalada.Application.Email;
using Techub.BaseInstalada.Domain.Configuracoes;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// <c>system_configs</c> (sem BU nem exclusão lógica). Os valores são gravados em texto puro, como o Node (inclusive as senhas de SMTP e de
/// LDAP — ADR-023).
/// </summary>
public sealed class SystemConfigRepository(BaseInstaladaDbContext context) : ISystemConfigRepository
{
    public async Task<IReadOnlyList<SystemConfigEntry>> ListAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default)
    {
        var wanted = keys.ToList();
        return await context.SystemConfigs.AsNoTracking()
            .Where(c => wanted.Contains(c.ConfigKey))
            .OrderBy(c => c.ConfigKey).ThenBy(c => c.Id)
            .Select(c => new SystemConfigEntry(c.ConfigKey, c.ConfigValue))
            .ToListAsync(cancellationToken);
    }

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
        context.SystemConfigs.AsNoTracking().Where(c => c.ConfigKey == key).OrderBy(c => c.Id).Select(c => (string?)c.ConfigValue)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task StageUpsertAsync(IReadOnlyList<SystemConfigEntry> values, CancellationToken cancellationToken = default)
    {
        foreach (var (key, value) in values)
        {
            var existing = context.SystemConfigs.Local.FirstOrDefault(c => c.ConfigKey == key)
                           ?? await context.SystemConfigs.FirstOrDefaultAsync(c => c.ConfigKey == key, cancellationToken);
            if (existing is not null) existing.ConfigValue = value;
            else context.SystemConfigs.Add(new SystemConfig { ConfigKey = key, ConfigValue = value });
        }
    }
}

/// <summary>
/// <c>email_logs</c> (o <c>logEmail</c> do Node): grava num contexto próprio, fora da transação de quem envia, e nunca lança. Destinatário e
/// assunto cortados no tamanho das colunas (150): no Node, o insert de um texto maior falha e o registro some em silêncio (ADR-012).
/// </summary>
public sealed class EmailLogRepository(IServiceScopeFactory scopes, ILogger<EmailLogRepository> logger) : IEmailLogRepository
{
    public async Task AddAsync(EmailLogEntry entry, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
            context.EmailLogs.Add(new EmailLog
            {
                Recipient = Cut(entry.Recipient, 150),
                Subject = Cut(entry.Subject, 150),
                TemplateName = Cut(entry.TemplateName, 50),
                SentStatus = entry.SentStatus,
                ErrorMessage = entry.ErrorMessage,
                SentAt = entry.SentAt.AddTicks(-(entry.SentAt.Ticks % TimeSpan.TicksPerSecond)),
            });
            await context.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Falha ao gravar email_logs ({Template}).", entry.TemplateName);
        }
    }

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];
}
