using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Anexos;
using Techub.BaseInstalada.Application.Aprovacoes;
using Techub.BaseInstalada.Application.Ativos;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Application.Cadastros;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Application.Configuracoes;
using Techub.BaseInstalada.Application.Conta;
using Techub.BaseInstalada.Application.Contratos;
using Techub.BaseInstalada.Application.Dashboard;
using Techub.BaseInstalada.Application.Dossie;
using Techub.BaseInstalada.Application.Email;
using Techub.BaseInstalada.Application.Empresas;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Favoritos;
using Techub.BaseInstalada.Application.Filiais;
using Techub.BaseInstalada.Application.Historico;
using Techub.BaseInstalada.Application.Integracoes;
using Techub.BaseInstalada.Application.Home;
using Techub.BaseInstalada.Application.Localidades;
using Techub.BaseInstalada.Application.Papeis;
using Techub.BaseInstalada.Application.Perfil;
using Techub.BaseInstalada.Application.Projetos;
using Techub.BaseInstalada.Application.UnidadesNegocio;
using Techub.BaseInstalada.Application.Usuarios;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.BaseInstalada.Data.Auditing;
using Techub.BaseInstalada.Data.Eventos;
using Techub.BaseInstalada.Data.Repositories;
using Techub.Core.Application.Abstractions;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data;

public static class DependencyInjection
{
    /// <summary>Nome da connection string (<c>ConnectionStrings:BaseInstalada</c>; variável <c>ConnectionStrings__BaseInstalada</c>).</summary>
    public const string ConnectionName = "BaseInstalada";

    /// <summary>EF Core (SQL Server) com os interceptors comuns, unidade de trabalho, repositórios, trilha e outbox.</summary>
    public static IServiceCollection AddData(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<BaseInstaladaDbContext>((sp, options) => options
            .UseSqlServer(RequiredConnectionString(configuration))
            .AddInterceptors(sp.TechubInterceptors()));
        return services.AddDataServices();
    }

    /// <summary>Serviços do Data sem o registro do DbContext (os testes registram o contexto com o provider InMemory).</summary>
    public static IServiceCollection AddDataServices(this IServiceCollection services)
    {
        services.AddTechubDataInterceptors();
        services.AddScoped<IUnitOfWork, UnitOfWork<BaseInstaladaDbContext>>();
        services.AddScoped(typeof(IRepository<>), typeof(BaseInstaladaRepository<>));
        services.AddScoped<IAccessRepository, AccessRepository>();
        services.AddScoped<ISessionRepository, SessionRepository>(); // sessão do servidor com o contexto (bloco B04, CTX-02)
        services.AddScoped<IIsolamentoRepository, IsolamentoRepository>(); // violação de isolamento (bloco B04, CTX-06)
        services.AddScoped<IAuthRepository, AuthRepository>();
        services.AddScoped<IClienteRepository, ClienteRepository>();
        services.AddScoped<IVinculoClienteRepository, VinculoClienteRepository>(); // Vínculo de Cliente (bloco B07, CLI-04)
        services.AddScoped<ICadastroRepository, CadastroRepository>();
        services.AddScoped<ICatalogoReplicaRepository, CatalogoReplicaRepository>(); // [ReplicaDoCatalogo] (bloco B05, CAT-03/CAT-04)
        services.AddScoped<ICatalogoConversaoRepository, CatalogoConversaoRepository>(); // conversão do catálogo (bloco B05, CAT-05)
        services.AddScoped<IProjetoRepository, ProjetoRepository>();
        services.AddScoped<IProjetoConversaoRepository, ProjetoConversaoRepository>();
        services.AddScoped<IContratoRepository, ContratoRepository>();
        services.AddScoped<ILocalidadeRepository, LocalidadeRepository>();
        services.AddScoped<ILocalidadeConversaoRepository, LocalidadeConversaoRepository>(); // conversão das Localidades (bloco B08, CLI-07)
        services.AddScoped<IFilialRepository, FilialRepository>();
        services.AddScoped<IFilialConversaoRepository, FilialConversaoRepository>();
        services.AddScoped<IAtivoConversaoRepository, AtivoConversaoRepository>();
        services.AddScoped<IAtivoRepository, AtivoRepository>();
        services.AddScoped<ICicloRepository, CicloRepository>();
        services.AddScoped<ICicloConversaoRepository, CicloConversaoRepository>();
        services.AddScoped<ICicloEstadoRepository, CicloEstadoRepository>();
        services.AddScoped<ICicloCodigoGenerator, CicloCodigoSequence>();
        services.AddScoped<IPerfilRepository, PerfilRepository>();
        services.AddScoped<IFavoriteRepository, FavoriteRepository>();
        services.AddScoped<IHomeRepository, HomeRepository>();
        services.AddScoped<IDashboardRepository, DashboardRepository>();
        services.AddScoped<IAttachmentRepository, AttachmentRepository>();
        services.AddScoped<IDossieRepository, DossieRepository>();
        services.AddScoped<IDomainEventQueryRepository, DomainEventQueryRepository>();
        services.AddScoped<IChangeHistoryRepository, ChangeHistoryRepository>();
        services.AddScoped<IUsuarioRepository, UsuarioRepository>();
        services.AddScoped<IPapelRepository, PapelRepository>();
        services.AddScoped<IBusinessUnitRepository, BusinessUnitRepository>();
        services.AddScoped<IEmpresaRepository, EmpresaRepository>();
        services.AddScoped<IAuditLogQueryRepository, AuditLogQueryRepository>();
        services.AddScoped<ISystemConfigRepository, SystemConfigRepository>();
        services.AddScoped<IEmailLogRepository, EmailLogRepository>();
        services.AddScoped<IContaRepository, ContaRepository>();
        services.AddScoped<IApprovalRepository, ApprovalRepository>();
        services.AddScoped<IConditionalUpdates, ConditionalUpdates>();
        services.AddScoped<IWebhookRepository, WebhookRepository>();
        services.AddScoped<IWebhookDispatchStore, WebhookDispatchStore>();
        services.AddSingleton<IHostAddressResolver, DnsHostAddressResolver>();
        services.AddScoped<IIntegracaoRepository, IntegracaoRepository>();
        services.AddScoped<Techub.BaseInstalada.Application.SolicitacoesOe.ISolicitacaoOeRepository, SolicitacaoOeRepository>(); // bloco B13 (ABI-01/ABI-02)
        services.AddScoped<Techub.BaseInstalada.Application.SolicitacoesOe.ISolicitacaoOeAnaliseRepository, SolicitacaoOeAnaliseRepository>(); // bloco B14 (ABI-03/ABI-04)
        services.AddScoped<Techub.BaseInstalada.Application.EstadoDiario.IEstadoDiarioRepository, EstadoDiarioRepository>(); // bloco B15 (ABI-15)
        services.AddScoped<Techub.BaseInstalada.Application.PendenciasIntegracao.IPendenciasIntegracaoRepository, PendenciasIntegracaoRepository>(); // bloco B15 (ABI-16)
        services.AddScoped<IAuditTrail, AuditTrail>();
        services.AddScoped<IDomainEventStore, DomainEventStore>();
        services.AddScoped<IEntitySnapshotService, EntitySnapshotService>();
        return services;
    }

    public static string RequiredConnectionString(IConfiguration configuration) =>
        configuration.GetConnectionString(ConnectionName)
        ?? throw new InvalidOperationException(
            $"Connection string '{ConnectionName}' não configurada (variável de ambiente ConnectionStrings__{ConnectionName}).");

    /// <summary>Aplica as migrations pendentes (opcional na subida: <c>Database:ApplyMigrationsOnStartup=true</c>).</summary>
    public static async Task ApplyMigrationsAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
        if (context.Database.IsRelational()) await context.Database.MigrateAsync(cancellationToken);
    }
}

/// <summary>Repositório genérico do contexto da Base Instalada (<c>IRepository&lt;T&gt;</c>).</summary>
public sealed class BaseInstaladaRepository<TEntity>(BaseInstaladaDbContext context)
    : Repository<TEntity, BaseInstaladaDbContext>(context) where TEntity : class;
