using Techub.BaseInstalada.Application;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.BaseInstalada.Data;
using Techub.BaseInstalada.Worker;
using Techub.Core.Application.Abstractions;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddBaseInstaladaWorker(builder.Configuration);

var host = builder.Build();
host.Run();

namespace Techub.BaseInstalada.Worker
{
    public static class WorkerHosting
    {
        /// <summary>
        /// Serviços do Worker: aplicação e dados (SQL Server), relógio de São Paulo, contexto de processo de sistema, as variáveis dos webhooks
        /// (<c>WEBHOOK_WORKER_*</c>, <c>WEBHOOK_ENCRYPTION_KEY</c>, política de destino), o cliente HTTP com a conexão protegida e o despachante.
        /// </summary>
        public static IServiceCollection AddBaseInstaladaWorker(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddSingleton<IClock>(new SystemClock());
            services.AddSingleton(TimeProvider.System);
            services.AddApplication();
            services.AddData(configuration);
            services.Configure<DomainEventOptions>(o =>
                o.StrictMode = DomainEventOptions.ParseStrictMode(configuration[DomainEventOptions.StrictModeVariable]));
            services.AddScoped<ICurrentUser, SystemUser>();
            services.AddScoped<IRequestContext, NoRequestContext>();
            services.Configure<WorkerOptions>(configuration.GetSection(WorkerOptions.SectionName));

            services.AddWebhookSettings(name => configuration[name]);
            services.AddSingleton(sp => new WebhookHttpClient(
                new HttpClient(WebhookConnection.CreateHandler(sp.GetRequiredService<WebhookTargetGuard>(), sp.GetRequiredService<IHostAddressResolver>()))
                {
                    Timeout = Timeout.InfiniteTimeSpan, // o tempo limite é o da assinatura (timeout_ms), em cada envio
                },
                sp.GetRequiredService<TimeProvider>()));
            services.AddApplicationWebhookDispatch();
            services.AddHostedService<WebhookDispatcherWorker>();
            services.AddHostedService<EmailQueueWorker>();
            return services;
        }
    }
}
