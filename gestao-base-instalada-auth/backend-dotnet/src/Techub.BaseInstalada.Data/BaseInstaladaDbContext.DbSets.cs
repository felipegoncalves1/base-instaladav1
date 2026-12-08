// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Anexos;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Configuracoes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.BaseInstalada.Domain.Filiais;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.BaseInstalada.Domain.Localidades;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Webhooks;

namespace Techub.BaseInstalada.Data;

public partial class BaseInstaladaDbContext
{
    /// <summary>Tabela <c>approval_requests</c>.</summary>
    public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();

    /// <summary>Tabela <c>approval_tokens</c>.</summary>
    public DbSet<ApprovalToken> ApprovalTokens => Set<ApprovalToken>();

    /// <summary>Tabela <c>ativos</c>.</summary>
    public DbSet<Ativo> Ativos => Set<Ativo>();

    /// <summary>Tabela <c>attachments</c>.</summary>
    public DbSet<Attachment> Attachments => Set<Attachment>();

    /// <summary>Tabela <c>audit_logs</c>.</summary>
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    /// <summary>Tabela <c>base_instalada_ciclos</c>.</summary>
    public DbSet<BaseInstaladaCiclo> BaseInstaladaCiclos => Set<BaseInstaladaCiclo>();

    /// <summary>Tabela <c>business_units</c>.</summary>
    public DbSet<BusinessUnit> BusinessUnits => Set<BusinessUnit>();

    /// <summary>Tabela <c>ciclo_status_history</c>.</summary>
    public DbSet<CicloStatusHistory> CicloStatusHistories => Set<CicloStatusHistory>();

    /// <summary>Tabela <c>clientes</c>.</summary>
    public DbSet<Cliente> Clientes => Set<Cliente>();

    /// <summary>Tabela <c>cliente_contratos</c>.</summary>
    public DbSet<ClienteContrato> ClienteContratos => Set<ClienteContrato>();

    /// <summary>Tabela <c>cliente_projetos</c>.</summary>
    public DbSet<ClienteProjeto> ClienteProjetos => Set<ClienteProjeto>();

    /// <summary>Tabela <c>contratos</c>.</summary>
    public DbSet<Contrato> Contratos => Set<Contrato>();

    /// <summary>Tabela <c>domain_events</c>.</summary>
    public DbSet<DomainEvent> DomainEvents => Set<DomainEvent>();

    /// <summary>Tabela <c>email_logs</c>.</summary>
    public DbSet<EmailLog> EmailLogs => Set<EmailLog>();

    /// <summary>Tabela <c>escopo_contratado_itens</c>.</summary>
    public DbSet<EscopoContratadoItem> EscopoContratadoItens => Set<EscopoContratadoItem>();

    /// <summary>Tabela <c>fabricantes</c>.</summary>
    public DbSet<Fabricante> Fabricantes => Set<Fabricante>();

    /// <summary>Tabela <c>filiais</c>.</summary>
    public DbSet<Filial> Filiais => Set<Filial>();

    /// <summary>Tabela <c>integration_imports</c>.</summary>
    public DbSet<IntegrationImport> IntegrationImports => Set<IntegrationImport>();

    /// <summary>Tabela <c>integration_logs</c>.</summary>
    public DbSet<IntegrationLog> IntegrationLogs => Set<IntegrationLog>();

    /// <summary>Tabela <c>localidades</c>.</summary>
    public DbSet<Localidade> Localidades => Set<Localidade>();

    /// <summary>Tabela <c>modelos_ativo</c>.</summary>
    public DbSet<ModeloAtivo> ModelosAtivo => Set<ModeloAtivo>();

    /// <summary>Tabela <c>oe_estado_execucoes</c> (bloco B15 — ABI-15: as execuções do estado diário e da carga inicial).</summary>
    public DbSet<Techub.BaseInstalada.Domain.EstadoDiario.EstadoDiarioExecucao> EstadoDiarioExecucoes => Set<Techub.BaseInstalada.Domain.EstadoDiario.EstadoDiarioExecucao>();

    /// <summary>Tabela <c>oe_estado_lotes</c> (bloco B15 — ABI-15: os lotes de cada execução, com o evento e a entrega).</summary>
    public DbSet<Techub.BaseInstalada.Domain.EstadoDiario.EstadoDiarioLote> EstadoDiarioLotes => Set<Techub.BaseInstalada.Domain.EstadoDiario.EstadoDiarioLote>();

    /// <summary>Tabela <c>integracao_pendencias_ciencia</c> (bloco B15 — ABI-16: o registro de ciência das pendências de integração).</summary>
    public DbSet<Techub.BaseInstalada.Domain.Integracoes.IntegracaoPendenciaCiencia> IntegracaoPendenciasCiencia => Set<Techub.BaseInstalada.Domain.Integracoes.IntegracaoPendenciaCiencia>();

    /// <summary>Tabela <c>oe_solicitacoes</c> (bloco B13 — ABI-01/ABI-02: as Solicitações de Conciliação do Novo OE).</summary>
    public DbSet<SolicitacaoOe> SolicitacoesOe => Set<SolicitacaoOe>();

    /// <summary>Tabela <c>oe_solicitacao_versoes</c> (bloco B13 — ABI-01: as versões recebidas de cada solicitação).</summary>
    public DbSet<SolicitacaoOeVersao> SolicitacaoOeVersoes => Set<SolicitacaoOeVersao>();

    /// <summary>Tabela <c>oe_solicitacao_itens</c> (bloco B13 — ABI-01: os Ativos e ciclos de cada versão).</summary>
    public DbSet<SolicitacaoOeItem> SolicitacaoOeItens => Set<SolicitacaoOeItem>();

    /// <summary>Tabela <c>oe_solicitacao_dependencias</c> (bloco B13 — ABI-01: as dependências e a Troca de Endereço relacionada).</summary>
    public DbSet<SolicitacaoOeDependencia> SolicitacaoOeDependencias => Set<SolicitacaoOeDependencia>();

    /// <summary>Tabela <c>password_reset_tokens</c>.</summary>
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    /// <summary>Tabela <c>permissions</c>.</summary>
    public DbSet<Permission> Permissions => Set<Permission>();

    /// <summary>Tabela <c>projetos</c>.</summary>
    public DbSet<Projeto> Projetos => Set<Projeto>();

    /// <summary>Tabela <c>refresh_tokens</c>.</summary>
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    /// <summary>Tabela <c>roles</c>.</summary>
    public DbSet<Role> Roles => Set<Role>();

    /// <summary>Tabela <c>role_permissions</c>.</summary>
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    /// <summary>Tabela <c>system_configs</c>.</summary>
    public DbSet<SystemConfig> SystemConfigs => Set<SystemConfig>();

    /// <summary>Tabela <c>tecnologias</c>.</summary>
    public DbSet<Tecnologia> Tecnologias => Set<Tecnologia>();

    /// <summary>Tabela <c>tipos_ativo</c>.</summary>
    public DbSet<TipoAtivo> TiposAtivo => Set<TipoAtivo>();

    /// <summary>Tabela <c>users</c>.</summary>
    public DbSet<User> Users => Set<User>();

    /// <summary>Tabela <c>user_business_units</c>.</summary>
    public DbSet<UserBusinessUnit> UserBusinessUnits => Set<UserBusinessUnit>();

    /// <summary>Tabela <c>user_favorites</c>.</summary>
    public DbSet<UserFavorite> UserFavorites => Set<UserFavorite>();

    /// <summary>Tabela <c>user_preferences</c>.</summary>
    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();

    /// <summary>Tabela <c>user_profile_photos</c>.</summary>
    public DbSet<UserProfilePhoto> UserProfilePhotos => Set<UserProfilePhoto>();

    /// <summary>Tabela <c>user_project_access</c>.</summary>
    public DbSet<UserProjectAccess> UserProjectAccesses => Set<UserProjectAccess>();

    /// <summary>Tabela <c>user_sessions</c> (bloco B04: a sessão do servidor com o contexto de trabalho).</summary>
    public DbSet<UserSession> UserSessions => Set<UserSession>();

    /// <summary>Tabela <c>user_saved_filters</c>.</summary>
    public DbSet<UserSavedFilter> UserSavedFilters => Set<UserSavedFilter>();

    /// <summary>Tabela <c>user_table_preferences</c>.</summary>
    public DbSet<UserTablePreference> UserTablePreferences => Set<UserTablePreference>();

    /// <summary>Tabela <c>vinculos_clientes</c> (bloco B07, CLI-04: o Vínculo de Cliente com vigência).</summary>
    public DbSet<VinculoCliente> VinculosClientes => Set<VinculoCliente>();

    /// <summary>Tabela <c>vinculos_clientes_cobertura</c> (bloco B07, CLI-05: a versão da cobertura dos ciclos de cada loja).</summary>
    public DbSet<VinculoClienteCobertura> VinculosClientesCobertura => Set<VinculoClienteCobertura>();

    /// <summary>Tabela <c>vinculos_clientes_origens</c> (bloco B08 — CLI-07): as ligações antigas que deram origem a cada Vínculo de Cliente convertido.</summary>
    public DbSet<VinculoClienteOrigem> VinculosClientesOrigens => Set<VinculoClienteOrigem>();

    /// <summary>Tabela <c>webhook_deliveries</c>.</summary>
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();

    /// <summary>Tabela <c>webhook_delivery_attempts</c>.</summary>
    public DbSet<WebhookDeliveryAttempt> WebhookDeliveryAttempts => Set<WebhookDeliveryAttempt>();

    /// <summary>Tabela <c>webhook_subscriptions</c>.</summary>
    public DbSet<WebhookSubscription> WebhookSubscriptions => Set<WebhookSubscription>();
}
