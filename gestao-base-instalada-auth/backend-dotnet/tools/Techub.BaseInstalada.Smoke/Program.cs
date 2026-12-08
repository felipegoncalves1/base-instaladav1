namespace Techub.BaseInstalada.Smoke;

/// <summary>
/// Teste de fumaça da Api no ar (B15 parte 2, ADR-043). Sem instruções de nível superior: a classe fica no namespace da ferramenta e não
/// colide com o <c>Program</c> da Api nos testes, que referenciam as duas.
/// </summary>
internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var (options, error, help) = SmokeOptions.Parse(args, Environment.GetEnvironmentVariable);
        if (help)
        {
            Console.WriteLine(SmokeOptions.Usage);
            return 0;
        }
        if (options is null)
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine("Use --help para ver as opções.");
            return 3;
        }

        var credentials = SmokeCredentials.FromEnvironment(Environment.GetEnvironmentVariable);
        Console.WriteLine($"Api: {options.BaseUrl}");
        Console.WriteLine(credentials.Token is not null ? $"Autenticação: token de {SmokeOptions.TokenVariable}"
            : credentials.HasLogin ? $"Autenticação: login de {SmokeOptions.LoginVariable}"
            : "Autenticação: sem credencial (só as conferências públicas)");
        Console.WriteLine();

        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancellation.Cancel();
        };
        using var http = new HttpClient { BaseAddress = options.BaseUrl, Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds) };
        var report = await new SmokeRunner(http, options, credentials, Console.WriteLine).RunAsync(cancellation.Token);

        Console.WriteLine();
        Console.WriteLine(report.Failures == 0
            ? $"Tudo certo: {report.Checks.Count(c => c.Status == SmokeStatus.Ok)} conferência(s) ok, {report.Checks.Count(c => c.Status == SmokeStatus.Pulado)} pulada(s)."
            : $"{report.Failures} conferência(s) falharam.");
        return report.ExitCode;
    }
}
