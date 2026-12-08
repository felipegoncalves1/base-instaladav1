using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Webhooks;

namespace Techub.BaseInstalada.Worker.Tests;

/// <summary>Registro dos serviços do Worker: todas as dependências resolvem (sem conectar no banco) e as variáveis dos webhooks chegam às opções.</summary>
public sealed class WorkerHostingTests
{
    [Fact]
    public void Servicos_do_Worker_resolvem_e_leem_as_variaveis_do_Node()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:BaseInstalada"] = "Server=nao-usado;Database=nao-usado", // nenhuma conexão é aberta
            ["WEBHOOK_WORKER_ENABLED"] = "true",
            ["WEBHOOK_WORKER_INTERVAL_MS"] = "2500",
            ["WEBHOOK_WORKER_BATCH_SIZE"] = "7",
            ["WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS"] = "120000",
            ["WEBHOOK_ENCRYPTION_KEY"] = WebhookDispatcherTests.Key,
            ["WEBHOOK_ALLOW_PRIVATE_TARGETS"] = "false",
            ["WEBHOOK_ALLOWED_TARGET_NETWORKS"] = "10.0.5.20, 192.168.10.0/24",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddBaseInstaladaWorker(configuration);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        var settings = provider.GetRequiredService<IOptions<WebhookWorkerSettings>>().Value;
        Assert.Equal((true, 2500, 7, 120_000), (settings.Enabled, settings.IntervalMs, settings.BatchSize, settings.InFlightTimeoutMs));
        Assert.Equal(2, provider.GetRequiredService<IOptions<WebhookTargetPolicy>>().Value.AllowedNetworks.Count);
        Assert.Contains(provider.GetServices<IHostedService>(), s => s is WebhookDispatcherWorker);
        using var scope = provider.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<WebhookDispatcher>());
        Assert.NotNull(provider.GetRequiredService<WebhookHttpClient>());
    }
}
