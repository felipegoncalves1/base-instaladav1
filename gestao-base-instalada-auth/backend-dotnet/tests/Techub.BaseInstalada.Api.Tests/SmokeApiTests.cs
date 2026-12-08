using Techub.BaseInstalada.Smoke;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// B15 parte 2 (ADR-043): o teste de fumaça (<c>tools/Techub.BaseInstalada.Smoke</c>, porte do <c>smoke-homolog.ts</c> do Node) rodado contra a
/// Api em memória — prova que as conferências seguem o contrato de hoje (login, contexto da sessão do B04, listagens, encerramento da sessão) e
/// que a credencial só entra pelo ambiente.
/// </summary>
public sealed class SmokeApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await factory.GrantAdminAsync("clientes", "projetos", "contratos", "ativos", "base_instalada", "integracoes", "auditoria",
            "eventos_dominio", "webhook_events");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SmokeOptions Options(int? empresa = null) =>
        SmokeOptions.Parse(empresa is null ? [] : ["--empresa", empresa.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)], _ => null).Options!;

    private async Task<(SmokeReport Report, List<string> Log)> RunAsync(SmokeCredentials credentials, SmokeOptions? options = null)
    {
        var log = new List<string>();
        var report = await new SmokeRunner(factory.CreateClient(), options ?? Options(), credentials, log.Add).RunAsync(Ct);
        return (report, log);
    }

    [Fact]
    public async Task Com_login_de_quem_tem_duas_empresas_escolhe_a_empresa_confere_as_listagens_e_encerra_a_sessao()
    {
        var (report, log) = await RunAsync(new SmokeCredentials("admin", NodeFixtures.Password, null), Options(_s.Bu2));

        Assert.Equal(0, report.ExitCode);
        Assert.Equal(SmokeStatus.Ok, report["Health"].Status);
        Assert.Equal("test", report["Ambiente"].Detail);
        Assert.Equal(SmokeStatus.Ok, report["Rota inexistente (envelope e correlação)"].Status);
        Assert.Equal(SmokeStatus.Ok, report["CORS (http://localhost:5173)"].Status);
        Assert.Equal(SmokeStatus.Ok, report["POST aceito (sem 413)"].Status);
        Assert.Equal(SmokeStatus.Ok, report["Login"].Status);
        Assert.Equal(SmokeStatus.Ok, report["Dados sensíveis no /auth/me"].Status);
        Assert.Equal(new SmokeCheck("Contexto da sessão", SmokeStatus.Ok, $"empresa {_s.Bu2}"), report["Contexto da sessão"]);
        Assert.All(SmokeRunner.Endpoints, e => Assert.Equal(SmokeStatus.Ok, report[e.Name].Status));
        Assert.Equal(SmokeStatus.Ok, report["Encerrar a sessão do teste"].Status);
        // A sessão aberta pelo teste foi encerrada e a senha nunca aparece na saída.
        Assert.Equal(0, await factory.WithDbAsync(db => Task.FromResult(db.UserSessions.Count(s => s.UserId == _s.Admin))));
        Assert.DoesNotContain(log, l => l.Contains(NodeFixtures.Password, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Usuario_de_uma_empresa_fica_com_ela_e_listagem_sem_permissao_e_pulada_sem_falhar()
    {
        var (report, _) = await RunAsync(new SmokeCredentials("ana", NodeFixtures.Password, null));

        Assert.Equal(0, report.ExitCode);
        Assert.Equal("empresa já no contexto", report["Contexto da sessão"].Detail);
        Assert.Equal(SmokeStatus.Ok, report["Clientes"].Status); // o Operador consulta clientes
        Assert.Equal(new SmokeCheck("Auditoria", SmokeStatus.Pulado, "sem permissão para o usuário do teste (403)"), report["Auditoria"]);
    }

    [Fact]
    public async Task Sem_credencial_so_as_conferencias_publicas_e_senha_errada_falha_com_saida_1()
    {
        var (publico, _) = await RunAsync(new SmokeCredentials(null, null, null));
        Assert.Equal(0, publico.ExitCode);
        Assert.Equal(SmokeStatus.Pulado, publico["Login"].Status);
        Assert.All(SmokeRunner.Endpoints, e => Assert.Equal(SmokeStatus.Pulado, publico[e.Name].Status));

        var (errada, log) = await RunAsync(new SmokeCredentials("admin", "Senha@Errada999", null));
        Assert.Equal(1, errada.ExitCode);
        Assert.Equal(SmokeStatus.Falhou, errada["Login"].Status);
        Assert.StartsWith("status 401", errada["Login"].Detail);
        Assert.DoesNotContain(log, l => l.Contains("Senha@Errada999", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Empresa_pedida_fora_das_disponiveis_e_origem_nao_aceita_falham()
    {
        var options = SmokeOptions.Parse(["--empresa", "999", "--origin", "https://outro.exemplo.com"], _ => null).Options!;
        var (report, _) = await RunAsync(new SmokeCredentials("admin", NodeFixtures.Password, null), options);

        Assert.Equal(1, report.ExitCode);
        Assert.Equal(SmokeStatus.Falhou, report["CORS (https://outro.exemplo.com)"].Status);
        Assert.Equal(SmokeStatus.Falhou, report["Contexto da sessão"].Status);
        Assert.All(SmokeRunner.Endpoints, e => Assert.Equal(new SmokeCheck(e.Name, SmokeStatus.Pulado, "sem empresa no contexto"), report[e.Name]));
    }

    [Fact]
    public void Credencial_so_pelo_ambiente_e_opcoes_validadas()
    {
        Assert.Contains("SMOKE_PASSWORD", SmokeOptions.Parse(["--password", "x"], _ => null).Error);
        Assert.Contains("SMOKE_TOKEN", SmokeOptions.Parse(["--token", "x"], _ => null).Error);
        Assert.NotNull(SmokeOptions.Parse(["--url", "ftp://servidor"], _ => null).Error);
        Assert.NotNull(SmokeOptions.Parse(["--empresa", "0"], _ => null).Error);
        Assert.NotNull(SmokeOptions.Parse(["--timeout"], _ => null).Error);
        Assert.True(SmokeOptions.Parse(["--help"], _ => null).Help);

        var env = new Dictionary<string, string?> { ["SMOKE_BASE_URL"] = "https://bi.exemplo.com/base/", ["SMOKE_LOGIN"] = "admin", ["SMOKE_PASSWORD"] = "s", ["SMOKE_TOKEN"] = " " };
        var parsed = SmokeOptions.Parse([], k => env.GetValueOrDefault(k)).Options!;
        Assert.Equal(new Uri("https://bi.exemplo.com/base/"), parsed.BaseUrl);
        Assert.Equal(SmokeOptions.DefaultOrigin, parsed.Origin);
        var credentials = SmokeCredentials.FromEnvironment(k => env.GetValueOrDefault(k));
        Assert.True(credentials.HasLogin);
        Assert.Null(credentials.Token);
        Assert.Equal(new Uri("http://localhost:3000/"), SmokeOptions.Parse([], _ => null).Options!.BaseUrl);
    }
}
