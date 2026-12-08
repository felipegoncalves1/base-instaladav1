using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Data;

/// <summary>
/// Contexto para as ferramentas do EF (<c>dotnet ef migrations add/script</c>). Não conecta para gerar migrations nem
/// scripts; para <c>database update</c>, use a variável <c>ConnectionStrings__BaseInstalada</c>.
/// </summary>
public sealed class BaseInstaladaDbContextFactory : IDesignTimeDbContextFactory<BaseInstaladaDbContext>
{
    public BaseInstaladaDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable($"ConnectionStrings__{DependencyInjection.ConnectionName}")
                               ?? "Server=localhost;Database=base_instalada;Trusted_Connection=True;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<BaseInstaladaDbContext>().UseSqlServer(connectionString).Options;
        var businessUnit = new BusinessUnitContext();
        businessUnit.RunAsSystemProcess();
        return new BaseInstaladaDbContext(options, businessUnit);
    }
}
