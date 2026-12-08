using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Techub.BaseInstalada.Api.Hosting;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// B15 parte 2 (ADR-043): a configuração de desenvolvimento saiu do <c>backend/.env</c> e foi para os user-secrets do .NET. Em Development a
/// Api os carrega (abaixo das variáveis de ambiente); no ambiente <c>test</c> a fonte sai antes de qualquer leitura, para os testes não
/// herdarem a configuração de quem os roda.
/// </summary>
public sealed class UserSecretsConfiguracaoTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private sealed class HostFake(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Techub.BaseInstalada.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    /// <summary>appsettings + user-secrets (id que não existe na máquina: nada é lido nem criado) + o ambiente informado.</summary>
    private static ConfigurationManager Configuracao(string? nodeEnv)
    {
        var configuration = new ConfigurationManager();
        configuration.AddJsonFile("appsettings.json", optional: true);
        configuration.AddUserSecrets($"bi-testes-inexistente-{Guid.NewGuid():N}");
        if (nodeEnv is not null) configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["NODE_ENV"] = nodeEnv });
        return configuration;
    }

    private static bool TemUserSecrets(IConfigurationBuilder configuration) =>
        configuration.Sources.Any(s => s is JsonConfigurationSource { Path: "secrets.json" });

    [Fact]
    public void No_ambiente_de_testes_os_user_secrets_saem_e_o_resto_fica()
    {
        var configuration = Configuracao("test");
        Assert.Equal(1, ApiHostingExtensions.RemoveUserSecretsInTests(configuration, new HostFake("Development")));
        Assert.False(TemUserSecrets(configuration));
        Assert.Contains(configuration.Sources, s => s is JsonConfigurationSource { Path: "appsettings.json" });
    }

    [Theory]
    [InlineData("development")]
    [InlineData(null)] // sem NODE_ENV/APP_ENV: o ambiente do host (Development)
    public void Em_desenvolvimento_os_user_secrets_continuam(string? nodeEnv)
    {
        var configuration = Configuracao(nodeEnv);
        Assert.Equal(0, ApiHostingExtensions.RemoveUserSecretsInTests(configuration, new HostFake("Development")));
        Assert.True(TemUserSecrets(configuration));
    }

    [Fact]
    public void A_Api_dos_testes_sobe_em_Development_sem_a_fonte_dos_user_secrets()
    {
        var root = Assert.IsAssignableFrom<IConfigurationRoot>(factory.Services.GetRequiredService<IConfiguration>());
        Assert.Equal(Environments.Development, factory.Services.GetRequiredService<IHostEnvironment>().EnvironmentName);
        Assert.DoesNotContain(root.Providers, p => p is JsonConfigurationProvider { Source.Path: "secrets.json" });
    }
}
