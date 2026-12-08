using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Worker;

/// <summary>Configuração do Worker que não vem do Node (seção <c>Worker</c>): a fila de e-mails, ainda um esqueleto.</summary>
public sealed class WorkerOptions
{
    public const string SectionName = "Worker";

    public bool EmailsEnabled { get; set; }
}

/// <summary>
/// Despachante de webhooks (o <c>WebhookDispatcherWorker.start()</c> do Node): com <c>WEBHOOK_WORKER_ENABLED=true</c>, a cada
/// <c>WEBHOOK_WORKER_INTERVAL_MS</c> roda um ciclo do <see cref="WebhookDispatcher"/> (recuperação das presas em IN_FLIGHT há mais de
/// <c>WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS</c>, lote <c>WEBHOOK_WORKER_BATCH_SIZE</c>) num escopo de processo de sistema; ciclos nunca se sobrepõem (o
/// <see cref="PeriodicTimer"/> espera o anterior, como a trava <c>_running</c> do Node). A cada 30 s registra o batimento em <c>system_configs</c> para o
/// <c>/webhooks/health</c> da Api. Node e .NET usam o mesmo protocolo de reserva atômica desde 30/11: despachantes dos dois lados (e várias instâncias)
/// podem rodar juntos sem enviar a mesma entrega duas vezes (ADR-027 — condições no README).
/// </summary>
public sealed class WebhookDispatcherWorker(
    IServiceScopeFactory scopes,
    IOptions<WebhookWorkerSettings> options,
    IClock clock,
    TimeProvider time,
    ILogger<WebhookDispatcherWorker> logger) : BackgroundService
{
    private static readonly TimeSpan HeartbeatEvery = TimeSpan.FromSeconds(30);
    private DateTime? _lastHeartbeat;

    /// <summary>Bloco B15 (ABI-15): a rotina do estado diário é conferida no máximo uma vez por minuto (o ciclo do despachante é de segundos).</summary>
    private static readonly TimeSpan EstadoDiarioEvery = TimeSpan.FromMinutes(1);
    private DateTime? _lastEstadoDiario;

    /// <summary><c>isRunning()</c>: o laço está ativo neste processo.</summary>
    public bool IsRunning { get; private set; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            logger.LogInformation("[WebhookWorker] Disabled (WEBHOOK_WORKER_ENABLED != true). Skipping startup.");
            return;
        }

        logger.LogInformation("[WebhookWorker] Starting — interval {Interval}ms, batch {Batch}, IN_FLIGHT recovery after {InFlight}ms", settings.IntervalMs,
            settings.BatchSize, settings.InFlightTimeoutMs);
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(settings.IntervalMs), time);
        IsRunning = true;
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken)) await RunOnceAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // desligamento
        }
        finally
        {
            IsRunning = false;
            logger.LogInformation("[WebhookWorker] Stopped.");
        }
    }

    /// <summary>Um ciclo (escopo próprio, processo de sistema): batimento (no máximo a cada 30 s) e o <see cref="WebhookDispatcher.RunCycleAsync"/>.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().RunAsSystemProcess();
        await HeartbeatAsync(scope.ServiceProvider.GetRequiredService<IWebhookDispatchStore>(), cancellationToken);
        try
        {
            await scope.ServiceProvider.GetRequiredService<WebhookDispatcher>().RunCycleAsync(options.Value.BatchSize, options.Value.InFlightTimeoutMs,
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[WebhookWorker] Unhandled cycle error");
        }
        await EstadoDiarioAsync(cancellationToken);
    }

    /// <summary>
    /// Bloco B15 (ABI-15): a rotina diária do estado dos ciclos roda no mesmo laço do despachante (nenhum agendador novo): a cada minuto, num escopo
    /// próprio de processo de sistema, <see cref="Application.EstadoDiario.EstadoDiarioService.RotinaDiariaAsync"/> confere a integração habilitada e o
    /// horário da configuração e roda uma vez por dia em cada empresa Ativa. Os eventos dos lotes vão para o outbox e este mesmo despachante os entrega.
    /// </summary>
    public async Task EstadoDiarioAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        if (_lastEstadoDiario is { } last && now - last < EstadoDiarioEvery) return;
        _lastEstadoDiario = now;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().RunAsSystemProcess();
            var concluidas = await scope.ServiceProvider.GetRequiredService<Application.EstadoDiario.EstadoDiarioService>().RotinaDiariaAsync(cancellationToken);
            if (concluidas > 0) logger.LogInformation("[EstadoDiario] {Execucoes} execução(ões) diária(s) concluída(s).", concluidas);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[EstadoDiario] Unhandled daily state error");
        }
    }

    private async Task HeartbeatAsync(IWebhookDispatchStore store, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        if (_lastHeartbeat is { } last && now - last < HeartbeatEvery) return;
        try
        {
            await store.TouchHeartbeatAsync(now.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture), cancellationToken);
            _lastHeartbeat = now;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            store.DiscardChanges();
            logger.LogWarning(ex, "[WebhookWorker] Falha ao registrar o batimento.");
        }
    }
}

/// <summary>
/// Conexão HTTP de saída dos webhooks, como o transporte do Node de 30/11 (<c>sendHttpRequest</c> + <c>createSafeLookup</c>): sem proxy, <b>sem seguir
/// redirecionamento</b> (o 3xx volta como resposta e a tentativa falha com o motivo — antes o .NET seguia até 20 conferindo cada conexão, e o Node seguia
/// para qualquer destino) e a política de destino conferida em CADA conexão aberta com o DNS resolvido na hora (DNS rebinding): endereço bloqueado = a
/// conexão nem é aberta (<see cref="WebhookTargetBlockedException"/>, com a mensagem do guarda; a entrega vai para FAILED definitivo).
/// </summary>
public static class WebhookConnection
{
    public static SocketsHttpHandler CreateHandler(WebhookTargetGuard guard, IHostAddressResolver resolver) => new()
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        ConnectCallback = (context, cancellationToken) => ConnectAsync(context.DnsEndPoint, guard, resolver, cancellationToken),
    };

    /// <summary>Resolve o nome, recusa se algum endereço for bloqueado (como o Node confere todos) e conecta no primeiro que responder.</summary>
    internal static async ValueTask<Stream> ConnectAsync(DnsEndPoint endpoint, WebhookTargetGuard guard, IHostAddressResolver resolver,
        CancellationToken cancellationToken)
    {
        var literal = IPAddress.TryParse(endpoint.Host, out var ip);
        var addresses = literal ? [ip!] : await resolver.ResolveAsync(endpoint.Host, cancellationToken);
        var kinds = addresses.Select(guard.Classify).ToList();
        if (kinds.Contains(TargetAddressKind.NeverAllowed))
            throw new WebhookTargetBlockedException(literal ? WebhookMessages.IpBloqueado : WebhookMessages.HostBloqueado(endpoint.Host));
        if (kinds.Contains(TargetAddressKind.Internal))
            throw new WebhookTargetBlockedException(literal ? WebhookMessages.IpInterno : WebhookMessages.HostInterno(endpoint.Host));

        Exception? last = null;
        foreach (var address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, endpoint.Port), cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception ex) when (ex is SocketException or IOException)
            {
                socket.Dispose();
                last = ex;
            }
        }
        throw last ?? new SocketException((int)SocketError.HostNotFound);
    }
}

/// <summary>Esqueleto da fila de e-mails (o SmtpService do Node envia na hora; a fila é uma evolução prevista, sem lógica).</summary>
public sealed class EmailQueueWorker(IOptions<WorkerOptions> options, ILogger<EmailQueueWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Fila de e-mails {Situacao} (ainda não portada).", options.Value.EmailsEnabled ? "habilitada" : "desabilitada");
        return Task.CompletedTask;
    }
}

/// <summary>Usuário de processo de sistema (sem sessão).</summary>
public sealed class SystemUser : ICurrentUser
{
    public bool IsAuthenticated => false;
    public int? Id => null;
    public string? Login => null;
    public string? Name => "system";
    public string? Email => null;
}

/// <summary>Contexto de requisição vazio (processos de sistema).</summary>
public sealed class NoRequestContext : IRequestContext
{
    public string? RequestId => null;
    public string? CorrelationId => null;
    public string? IpAddress => null;
    public string? UserAgent => null;
    public string? Method => null;
    public string? Path => null;
}
