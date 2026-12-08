using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Techub.Core.Data.Interceptors;

namespace Techub.Core.Data;

public static class CoreDataServiceCollectionExtensions
{
    /// <summary>Registra os interceptors comuns (datas, escopo por BU e auditoria genérica de alterações).</summary>
    public static IServiceCollection AddTechubDataInterceptors(this IServiceCollection services)
    {
        services.AddScoped<TimestampsInterceptor>();
        services.AddScoped<BusinessUnitScopeInterceptor>();
        services.AddScoped<EntityChangeAuditInterceptor>();
        services.AddSingleton<VersionInterceptor>();
        return services;
    }

    /// <summary>
    /// Interceptors comuns, nesta ordem: escopo por BU (preenche/valida a BU), datas, versão (concorrência otimista) e
    /// auditoria genérica (vê os valores já preenchidos). Usado pelo registro do DbContext da aplicação e pelos testes.
    /// </summary>
    public static IInterceptor[] TechubInterceptors(this IServiceProvider services) =>
    [
        services.GetRequiredService<BusinessUnitScopeInterceptor>(),
        services.GetRequiredService<TimestampsInterceptor>(),
        services.GetRequiredService<VersionInterceptor>(),
        services.GetRequiredService<EntityChangeAuditInterceptor>(),
    ];
}
