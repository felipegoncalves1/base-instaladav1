using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Anexos;
using Techub.BaseInstalada.Application.Aprovacoes;
using Techub.BaseInstalada.Application.Ativos;
using Techub.BaseInstalada.Application.Ativos.Importacao;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Application.Cadastros;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Application.Configuracoes;
using Techub.BaseInstalada.Application.Conta;
using Techub.BaseInstalada.Application.Contratos;
using Techub.BaseInstalada.Application.Danfe;
using Techub.BaseInstalada.Application.Dashboard;
using Techub.BaseInstalada.Application.Diretorio;
using Techub.BaseInstalada.Application.Dossie;
using Techub.BaseInstalada.Application.Email;
using Techub.BaseInstalada.Application.Empresas;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Favoritos;
using Techub.BaseInstalada.Application.Filiais;
using Techub.BaseInstalada.Application.Historico;
using Techub.BaseInstalada.Application.Home;
using Techub.BaseInstalada.Application.Integracoes;
using Techub.BaseInstalada.Application.Localidades;
using Techub.BaseInstalada.Application.Papeis;
using Techub.BaseInstalada.Application.Perfil;
using Techub.BaseInstalada.Application.Projetos;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Application.UnidadesNegocio;
using Techub.BaseInstalada.Application.Usuarios;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Authorization;

namespace Techub.BaseInstalada.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Casos de uso e serviços de aplicação (Api e Worker). O contexto por requisição (BU ativa e escopo operacional) é
    /// mutável e por escopo: só a autorização o preenche; o Worker marca o escopo como processo de sistema.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);

        // Contexto da requisição
        services.AddScoped<BusinessUnitContext>();
        services.AddScoped<ICurrentBusinessUnit>(sp => sp.GetRequiredService<BusinessUnitContext>());
        services.AddScoped<OperationalScopeContext>();
        services.AddScoped<ICurrentOperationalScope>(sp => sp.GetRequiredService<OperationalScopeContext>());

        // Acesso
        services.AddScoped<OperationalScopeService>();
        services.AddScoped<UserContextService>();
        // Contexto da sessão (bloco B04): preenchido pela autenticação; "Projeto no contexto" (CTX-03)
        services.AddScoped<SessionContextState>();
        services.AddScoped<ICurrentSessionContext>(sp => sp.GetRequiredService<SessionContextState>());
        services.AddScoped<SessionContextService>();
        services.AddScoped<ProjetoContextoGuard>();
        services.AddScoped<IsolamentoEmpresaService>();

        // Transversais: trilha (AuditService.log), eventos de domínio (outbox + catálogo) e histórico de alterações
        services.AddScoped<AuditService>();
        services.AddScoped<DirectAuditLog>(); // trilha pela transação do caso de uso (o AuditService.logWith do Node)
        services.AddScoped<DomainEventService>();
        services.AddScoped<ChangeHistoryService>();
        // Bloco B14 (ABI-04): a trilha adiada e os metadados dos eventos durante a transação externa da confirmação de Solicitação de Conciliação
        services.AddScoped<TrilhaAdiada>();
        services.AddScoped<DomainEventContexto>();

        // Módulos
        services.AddScoped<ClienteService>();
        services.AddScoped<VinculoClienteService>(); // Vínculo de Cliente (bloco B07, CLI-04/CLI-05)
        services.AddScoped<VinculoClienteTrilha>(); // trilha e eventos do Vínculo de Cliente pela transação (CLI-04/CLI-05/CLI-06, PRJ-03)
        services.AddScoped<CadastrosAuxService>();
        services.AddScoped<CatalogoReplicaService>(); // réplica do catálogo entre empresas (bloco B05, CAT-03/CAT-04)
        services.AddScoped<CatalogoConversaoService>(); // relatório e conversão do catálogo (bloco B05, CAT-05)
        services.AddScoped<ProjetoService>();
        services.AddScoped<ContratoService>();
        services.AddScoped<LocalidadeService>();
        services.AddScoped<FilialService>();
        services.AddScoped<AtivoService>();
        services.AddScoped<CicloQueryService>();
        services.AddScoped<CicloConversaoService>(); // relatório da conversão do bloco B11 (ABI-07 e ABI-13)
        services.AddScoped<CicloService>();
        services.AddScoped<CicloEventos>();
        services.AddScoped<CicloLoteService>();

        // Painel e preferências do usuário (etapa 6)
        services.AddScoped<PerfilService>();
        services.AddScoped<ListPreferencesService>();
        services.AddScoped<FavoritesService>();
        services.AddScoped<HomeService>();
        services.AddScoped<DashboardService>();

        // Dossiê e consulta dos eventos de domínio (etapa 7)
        services.AddScoped<DossieService>();
        services.AddScoped<DomainEventQueryService>();

        // Integração de escopo contratado (etapa 9)
        services.AddScoped<IntegracaoEscopoService>();
        services.AddScoped<IntegracaoQueryService>();

        // Solicitações de Conciliação do Novo OE (bloco B13): configuração da integração e recebimento (ABI-01) e a fila (ABI-02)
        services.AddScoped<IntegracaoOeConfiguracaoService>();
        services.AddScoped<SolicitacaoOeRecebimentoService>();
        services.AddScoped<SolicitacaoOeQueryService>();
        // Bloco B14: a análise (ABI-03), a decisão e as rotas do middleware para o conflito de versão e a entrega da resposta (ABI-04)
        services.AddScoped<SolicitacaoOeAcesso>();
        services.AddScoped<SolicitacaoOeAvaliador>();
        services.AddScoped<SolicitacaoOeAnaliseService>();
        services.AddScoped<SolicitacaoOeDecisaoService>();
        services.AddScoped<SolicitacaoOeIntegracaoService>();
        // Bloco B15: o estado diário dos ciclos e a carga inicial (ABI-15) e as pendências de integração (ABI-16)
        services.AddScoped<Techub.BaseInstalada.Application.EstadoDiario.EstadoDiarioService>();
        services.AddScoped<Techub.BaseInstalada.Application.PendenciasIntegracao.PendenciasIntegracaoService>();

        // Webhooks (etapa 9b): destino (SSRF), cifra dos segredos e as rotas de assinaturas/entregas. O despachante é do Worker
        // (AddApplicationWebhookDispatch).
        services.AddSingleton<WebhookTargetGuard>();
        services.AddSingleton<WebhookSecretCrypto>();
        services.AddScoped<WebhookSubscriptionService>();
        services.AddScoped<WebhookDeliveryService>();
        return services;
    }

    /// <summary>
    /// Despachante de webhooks (só o Worker): depende do <see cref="WebhookHttpClient"/>, que o Worker registra com o <see cref="HttpClient"/> da conexão
    /// protegida (política de destino conferida em cada conexão).
    /// </summary>
    public static IServiceCollection AddApplicationWebhookDispatch(this IServiceCollection services)
    {
        services.AddSingleton<WebhookEventFailureTracker>(); // falhas seguidas por evento (em memória do processo, como o Node)
        services.AddScoped<WebhookDispatcher>();
        return services;
    }

    /// <summary>
    /// Exportações e importações em planilha, anexos e DANFE (só a Api): dependem do <c>SpreadsheetExporter</c>/<c>ISpreadsheetWriter</c>,
    /// do <c>ISpreadsheetReader</c>, do <c>IFileStorage</c> e do <c>IDanfePdfRenderer</c> que a Api registra
    /// (<c>AddTechubSpreadsheetExport</c>/<c>AddTechubSpreadsheetImport</c>/<c>AddTechubLocalFileStorage</c>). Cada módulo registra aqui o
    /// seu serviço que depende dessas portas.
    /// </summary>
    public static IServiceCollection AddApplicationExports(this IServiceCollection services)
    {
        services.AddScoped<ClienteExportService>();
        services.AddScoped<EmpresaExportService>();
        services.AddScoped<ProjetoExportService>();
        services.AddScoped<ContratoExportService>();
        services.AddScoped<AtivoExportService>();
        services.AddScoped<CicloExportService>();
        services.AddScoped<ImportAtivosService>();
        services.AddScoped<AttachmentService>();
        services.AddScoped<DanfeService>();
        return services;
    }

    /// <summary>
    /// Autenticação e autorização (só a Api): dependem das portas que a Api implementa (tokens, hash, AD, BU do cabeçalho).
    /// </summary>
    public static IServiceCollection AddApplicationSecurity(this IServiceCollection services)
    {
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddSingleton<AccessTokenLifetimeCache>();
        services.AddScoped<PasswordChangeService>();
        services.AddScoped<AuthService>();
        return services;
    }

    /// <summary>
    /// Administração de acesso (só a Api, etapa 8a): usuários e acessos por BU/projeto, perfis e permissões, Business Units e consulta da
    /// trilha. O cadastro de usuário depende do <c>IPasswordHasher</c> que a Api registra.
    /// </summary>
    public static IServiceCollection AddApplicationAdministration(this IServiceCollection services)
    {
        services.AddScoped<UsuarioService>();
        services.AddScoped<UserAccessAdminService>();
        services.AddScoped<AdminGlobalService>();
        services.AddScoped<EmpresaService>();
        services.AddScoped<EmpresaConversaoService>();
        services.AddScoped<FilialConversaoService>();
        services.AddScoped<AtivoConversaoService>(); // relatório e conversão de Contratos e Ativos (bloco B10, ABI-12)
        services.AddScoped<ProjetoConversaoService>();
        services.AddScoped<LocalidadeConversaoService>(); // conversão das Localidades e dos vínculos atuais (bloco B08, CLI-07)
        services.AddScoped<PapelService>();
        services.AddScoped<BusinessUnitService>();
        services.AddScoped<AuditLogQueryService>();
        return services;
    }

    /// <summary>
    /// Conta pública, aprovação de cadastro e configurações (só a Api, etapa 8b): dependem do <c>IPasswordHasher</c>, do <c>IEmailTransport</c>
    /// (SMTP) e do <c>ILdapConnector</c> (AD) que a Api registra. Precisa de <see cref="AddApplicationAdministration"/> (o acesso por BU/projeto
    /// da aprovação completa).
    /// </summary>
    public static IServiceCollection AddApplicationAccountAndSettings(this IServiceCollection services)
    {
        services.AddScoped<EmailService>();
        services.AddScoped<LdapDirectoryService>();
        services.AddScoped<ApprovalService>();
        services.AddScoped<ContaPublicaService>();
        services.AddScoped<SmtpSettingsService>();
        services.AddScoped<SecuritySettingsService>();
        services.AddScoped<LdapSettingsService>();
        return services;
    }
}
