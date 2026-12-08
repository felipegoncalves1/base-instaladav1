using System.Globalization;

namespace Techub.BaseInstalada.Smoke;

/// <summary>
/// Opções do teste de fumaça. O endereço e a origem do front vêm da linha de comando (ou de <c>SMOKE_BASE_URL</c>/<c>SMOKE_ORIGIN</c>); as
/// credenciais, só das variáveis de ambiente — <c>--password</c>/<c>--token</c> são recusados para a senha não ficar no histórico do terminal.
/// </summary>
internal sealed record SmokeOptions(Uri BaseUrl, string Origin, int? EmpresaId, int TimeoutSeconds)
{
    public const string BaseUrlVariable = "SMOKE_BASE_URL";
    public const string OriginVariable = "SMOKE_ORIGIN";
    public const string LoginVariable = "SMOKE_LOGIN";
    public const string PasswordVariable = "SMOKE_PASSWORD";
    public const string TokenVariable = "SMOKE_TOKEN";
    public const string DefaultBaseUrl = "http://localhost:3000";
    public const string DefaultOrigin = "http://localhost:5173";

    public const string Usage = """
        Teste de fumaça da Api da Base Instalada (porte do smoke-homolog.ts do Node).

          dotnet run --project tools/Techub.BaseInstalada.Smoke -- [--url http://servidor:3000] [--origin https://front] [--empresa <id>] [--timeout 15]

          --url       endereço da Api, sem /api (padrão: SMOKE_BASE_URL ou http://localhost:3000)
          --origin    origem do front para conferir o CORS (padrão: SMOKE_ORIGIN ou http://localhost:5173)
          --empresa   id da empresa escolhida no contexto quando o usuário tem mais de uma (padrão: a primeira da lista)
          --timeout   segundos por requisição (padrão 15)

        Credenciais (opcionais; sem elas, só as conferências públicas) — SOMENTE por variável de ambiente:
          SMOKE_LOGIN + SMOKE_PASSWORD   login local (a sessão aberta é encerrada no fim)
          SMOKE_TOKEN                    token de acesso pronto (no lugar do login)

        Saída: 0 tudo certo, 1 alguma conferência falhou, 3 uso inválido. Nenhuma senha ou token é escrito.
        """;

    public static (SmokeOptions? Options, string? Error, bool Help) Parse(IReadOnlyList<string> args, Func<string, string?> environment)
    {
        string? url = environment(BaseUrlVariable), origin = environment(OriginVariable);
        int? empresa = null;
        var timeout = 15;
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--help" or "-h":
                    return (null, null, true);
                case "--password" or "--senha" or "--token":
                    return (null, $"{arg} não é aceito: informe a credencial só pelas variáveis {LoginVariable}/{PasswordVariable} ou {TokenVariable}.", false);
                case "--url" or "--origin" or "--empresa" or "--timeout":
                    if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                        return (null, $"{arg} exige um valor.", false);
                    var value = args[++i];
                    if (arg == "--url") url = value;
                    else if (arg == "--origin") origin = value;
                    else if (arg == "--empresa")
                    {
                        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
                            return (null, "--empresa deve ser um id positivo.", false);
                        empresa = id;
                    }
                    else if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out timeout) || timeout is < 1 or > 300)
                        return (null, "--timeout deve ser um número de 1 a 300 (segundos).", false);
                    break;
                default:
                    return (null, $"Opção desconhecida: {arg}", false);
            }
        }

        url = string.IsNullOrWhiteSpace(url) ? DefaultBaseUrl : url.Trim();
        if (!Uri.TryCreate(url.TrimEnd('/') + "/", UriKind.Absolute, out var baseUrl) || baseUrl.Scheme is not ("http" or "https"))
            return (null, "--url deve ser um endereço http(s) absoluto (ex.: http://localhost:3000).", false);
        origin = string.IsNullOrWhiteSpace(origin) ? DefaultOrigin : origin.Trim().TrimEnd('/');
        return (new SmokeOptions(baseUrl, origin, empresa, timeout), null, false);
    }
}

/// <summary>Credenciais lidas do ambiente (nunca escritas).</summary>
internal sealed record SmokeCredentials(string? Login, string? Password, string? Token)
{
    public static SmokeCredentials FromEnvironment(Func<string, string?> environment) =>
        new(Blank(environment(SmokeOptions.LoginVariable)), Blank(environment(SmokeOptions.PasswordVariable)), Blank(environment(SmokeOptions.TokenVariable)));

    public bool HasLogin => Login is not null && Password is not null;

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
