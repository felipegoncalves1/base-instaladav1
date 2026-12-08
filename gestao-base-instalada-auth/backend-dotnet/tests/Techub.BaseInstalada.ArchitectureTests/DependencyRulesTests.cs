extern alias worker;

using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;

namespace Techub.BaseInstalada.ArchitectureTests;

/// <summary>
/// Direção das dependências (DDD em camadas, como no techub-oe): Domain ← Application ← Data/Api. Os projetos Core
/// (src/Shared) são comuns a várias aplicações e não podem conhecer a Base Instalada.
/// </summary>
public sealed class DependencyRulesTests
{
    private static readonly Assembly CoreDomain = typeof(Core.Domain.Entities.IEntity).Assembly;
    private static readonly Assembly CoreApplication = typeof(Core.Application.Results.Result).Assembly;
    private static readonly Assembly CoreData = typeof(Core.Data.TechubDbContext).Assembly;
    private static readonly Assembly CoreApi = typeof(ApiControllerBase).Assembly;
    private static readonly Assembly Domain = typeof(Domain.Clientes.Cliente).Assembly;
    private static readonly Assembly Application = typeof(Application.DependencyInjection).Assembly;
    private static readonly Assembly Data = typeof(Data.BaseInstaladaDbContext).Assembly;
    private static readonly Assembly Api = typeof(Program).Assembly;
    private static readonly Assembly Worker = typeof(worker::Techub.BaseInstalada.Worker.WorkerOptions).Assembly;

    private static string[] References(Assembly assembly) => assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

    private static bool StartsWithAny(string name, params string[] prefixes) =>
        prefixes.Any(p => name == p || name.StartsWith(p + ".", StringComparison.Ordinal));

    public static TheoryData<string> CoreAssemblies() => new() { "Techub.Core.Domain", "Techub.Core.Application", "Techub.Core.Data", "Techub.Core.Api" };

    [Theory]
    [MemberData(nameof(CoreAssemblies))]
    public void Core_nao_referencia_a_Base_Instalada(string coreAssembly)
    {
        var assembly = new[] { CoreDomain, CoreApplication, CoreData, CoreApi }.Single(a => a.GetName().Name == coreAssembly);
        Assert.DoesNotContain(References(assembly), r => r.StartsWith("Techub.BaseInstalada", StringComparison.Ordinal));
        Assert.DoesNotContain(assembly.GetTypes(), t => t.Namespace?.Contains("BaseInstalada", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Core_Domain_so_referencia_dotnet() =>
        Assert.DoesNotContain(References(CoreDomain), r => !StartsWithAny(r, "System", "netstandard", "mscorlib"));

    [Fact]
    public void Core_Application_nao_depende_de_EF_nem_de_ASP_NET() =>
        Assert.DoesNotContain(References(CoreApplication), r => StartsWithAny(r, "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "ClosedXML", "DocumentFormat.OpenXml"));

    [Fact]
    public void Domain_so_referencia_dotnet_e_Core_Domain() =>
        Assert.DoesNotContain(References(Domain), r => !StartsWithAny(r, "System", "netstandard", "mscorlib", "Techub.Core.Domain"));

    [Fact]
    public void Application_nao_depende_de_infraestrutura()
    {
        Assert.DoesNotContain(References(Application), r => StartsWithAny(r,
            "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Microsoft.Data.SqlClient", "Techub.Core.Data", "Techub.Core.Api",
            "Techub.BaseInstalada.Data", "Techub.BaseInstalada.Api", "BCrypt.Net-Next", "Microsoft.IdentityModel", "ClosedXML",
            "DocumentFormat.OpenXml", "MailKit", "MimeKit", "Novell.Directory.Ldap", "System.DirectoryServices"));
    }

    [Fact]
    public void Data_nao_depende_da_Api_nem_do_ASP_NET() =>
        Assert.DoesNotContain(References(Data), r => StartsWithAny(r, "Techub.BaseInstalada.Api", "Techub.Core.Api", "Microsoft.AspNetCore"));

    [Fact]
    public void Smtp_e_LDAP_ficam_atras_das_portas_na_Api()
    {
        // Etapa 8b: MailKit e a biblioteca LDAP só na Api (IEmailTransport/ILdapConnector); Application, Data e Core não as conhecem.
        foreach (var assembly in new[] { Application, Data, Domain, CoreApplication, CoreData, CoreApi })
            Assert.DoesNotContain(References(assembly), r => StartsWithAny(r, "MailKit", "MimeKit", "Novell.Directory.Ldap"));
        Assert.Contains(References(Api), r => r == "MailKit");
        Assert.Contains(References(Api), r => r == "Novell.Directory.Ldap.NETStandard");
    }

    [Fact]
    public void Worker_nao_depende_da_Api() =>
        Assert.DoesNotContain(References(Worker), r => StartsWithAny(r, "Techub.BaseInstalada.Api", "Techub.Core.Api"));

    [Fact]
    public void Projetos_Core_sao_empacotaveis_e_os_da_aplicacao_nao()
    {
        // Lê os .csproj da solução (a pasta que contém Techub.BaseInstalada.slnx, acima da saída do teste).
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Techub.BaseInstalada.slnx"))) root = root.Parent;
        Assert.NotNull(root);

        foreach (var project in Directory.GetFiles(Path.Combine(root.FullName, "src"), "*.csproj", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(project);
            var name = Path.GetFileNameWithoutExtension(project);
            if (name.StartsWith("Techub.Core.", StringComparison.Ordinal))
            {
                Assert.Contains("<IsPackable>true</IsPackable>", text);
                Assert.Contains($"<PackageId>{name}</PackageId>", text);
            }
            else
            {
                Assert.DoesNotContain("<IsPackable>true</IsPackable>", text);
            }
        }
    }

    [Fact]
    public void Todo_controller_herda_a_base_e_toda_acao_declara_a_autorizacao()
    {
        var controllers = Api.GetTypes().Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract).ToList();
        Assert.NotEmpty(controllers);
        var problems = new List<string>();
        foreach (var controller in controllers)
        {
            if (!typeof(ApiControllerBase).IsAssignableFrom(controller)) problems.Add($"{controller.Name} não herda ApiControllerBase");
            foreach (var action in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                var declared = action.GetCustomAttributes(true).Concat(controller.GetCustomAttributes(true)).ToList();
                var hasRule = declared.Any(a => a is RequirePermissionAttribute or RequireActiveBusinessUnitAttribute or RequireGlobalAdminAttribute
                    or AnyAuthenticatedUserAttribute or AllowAnonymousAttribute);
                if (!hasRule) problems.Add($"{controller.Name}.{action.Name} sem regra de autorização explícita");
            }
        }
        Assert.True(problems.Count == 0, string.Join("; ", problems));
    }

    [Fact]
    public void Entidades_com_BU_tem_o_filtro_global() =>
        Assert.All(Domain.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }
                                                && typeof(Core.Domain.Entities.IBusinessUnitScoped).IsAssignableFrom(t)),
            t => Assert.NotNull(t.GetProperty(nameof(Core.Domain.Entities.IBusinessUnitScoped.BusinessUnitId))));
}
