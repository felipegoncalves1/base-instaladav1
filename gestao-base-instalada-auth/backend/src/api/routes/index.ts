import { Router } from 'express';
import { AuthController } from '../controllers/AuthController';
import { ApprovalController } from '../controllers/ApprovalController';
import { UserController } from '../controllers/UserController';
import { RoleController } from '../controllers/RoleController';
import { BuController } from '../controllers/BuController';
import { SmtpController } from '../controllers/SmtpController';
import { SecurityController } from '../controllers/SecurityController';
import { AuditController } from '../controllers/AuditController';
import { LdapController } from '../controllers/LdapController';
import { CadastrosAuxController } from '../controllers/CadastrosAuxController';
import { AtivosController } from '../controllers/AtivosController';
import { ProjetosController } from '../controllers/ProjetosController';
import { ContratosController } from '../controllers/ContratosController';
import { ClientesController } from '../controllers/ClientesController';
import { BaseInstaladaController } from '../controllers/BaseInstaladaController';
import { DashboardController } from '../controllers/DashboardController';
import { LookupController } from '../controllers/LookupController';
import { LocalidadesController } from '../controllers/LocalidadesController';
import { DomainEventsController } from '../controllers/DomainEventsController';
import { FiliaisController } from '../controllers/FiliaisController';
import { AttachmentsController, uploadMiddleware } from '../controllers/AttachmentsController';
import { authenticateToken, authorizePermission } from '../middlewares/authMiddleware';
import { requireActiveBusinessUnit, requireOperationalPermission } from '../middlewares/operationalAccessMiddleware';
import { historyHandler } from '../controllers/HistoryController';
import { ExportController } from '../controllers/ExportController';
import { CicloLoteController } from '../controllers/CicloLoteController';
import { ImportAtivosController, importUpload } from '../controllers/ImportAtivosController';
import { HISTORY_RESOURCES, type HistoryResource } from '../../services/HistoryService';
import { HomeController } from '../controllers/HomeController';
import { FavoritesController } from '../controllers/FavoritesController';
import { DossieController } from '../controllers/DossieController';
import { DanfeController } from '../controllers/DanfeController';
import { TransicaoController } from '../controllers/TransicaoController';
import { IntegracoesController } from '../controllers/IntegracoesController';
import { WebhookController } from '../controllers/WebhookController';
import { ProfileController } from '../controllers/ProfileController';

const router = Router();

// --- PUBLIC ROUTES ---
router.post('/auth/login', AuthController.login);
router.post('/auth/logout', AuthController.logout);
router.post('/auth/refresh', AuthController.refresh);
router.post('/v1/auth/refresh', AuthController.refresh);
router.post('/auth/register', AuthController.register);
router.post('/auth/forgot-password', AuthController.forgotPassword);
router.post('/auth/reset-password', AuthController.resetPassword);
router.post('/auth/check-ad', AuthController.checkAd);
router.get('/auth/business-units', BuController.listPublic);

// Link-based approvals — public token endpoints (cryptographic token = authorization)
router.get('/approval/validate/:token', ApprovalController.validate);
router.post('/approval/approve/:token', ApprovalController.approve);
router.post('/approval/reject/:token', ApprovalController.reject);

// --- AUTHENTICATED ROUTES ---
router.get('/auth/me', authenticateToken as any, AuthController.me as any);

// Troca de senha da conta local: voluntária (logado) e obrigatória no primeiro acesso.
// A segunda é pública (confere login + senha provisória, como o /auth/login) e devolve a sessão.
router.put('/auth/me/password', authenticateToken as any, AuthController.changeOwnPassword as any);
router.post('/auth/login/change-password', AuthController.completeRequiredPasswordChange);

// Personalização da própria conta (preferências de interface e foto do perfil).
// Valem para a conta, independentemente da BU ativa.
router.put('/auth/me/preferences', authenticateToken as any, ProfileController.updatePreferences as any);
router.get('/auth/me/photo', authenticateToken as any, ProfileController.getPhoto as any);
router.put('/auth/me/photo', authenticateToken as any, ProfileController.uploadPhoto as any);
router.delete('/auth/me/photo', authenticateToken as any, ProfileController.removePhoto as any);
router.get('/auth/me/table-preferences', authenticateToken as any, ProfileController.getTablePreferences as any);
router.put('/auth/me/table-preferences/:tableKey', authenticateToken as any, ProfileController.saveTablePreference as any);
router.get('/auth/me/saved-filters', authenticateToken as any, ProfileController.listSavedFilters as any);
router.post('/auth/me/saved-filters', authenticateToken as any, ProfileController.createSavedFilter as any);
router.put('/auth/me/saved-filters/:id', authenticateToken as any, ProfileController.updateSavedFilter as any);
router.delete('/auth/me/saved-filters/:id', authenticateToken as any, ProfileController.deleteSavedFilter as any);
router.post('/auth/active-business-unit', authenticateToken as any, AuthController.selectActiveBusinessUnit as any);
router.post('/v1/auth/active-business-unit', authenticateToken as any, AuthController.selectActiveBusinessUnit as any);

// Users Management
router.get('/users', authenticateToken as any, authorizePermission('usuarios', 'read') as any, UserController.list as any);
router.post('/users', authenticateToken as any, authorizePermission('usuarios', 'create') as any, UserController.create as any);
router.get('/users/:id', authenticateToken as any, authorizePermission('usuarios', 'read') as any, UserController.getById as any);
router.patch('/users/:id', authenticateToken as any, authorizePermission('usuarios', 'update') as any, UserController.updateProfile as any);
router.patch('/users/:id/status', authenticateToken as any, authorizePermission('usuarios', 'update') as any, UserController.updateStatus as any);
router.post('/users/:id/business-units', authenticateToken as any, authorizePermission('usuarios', 'update') as any, UserController.assignBU as any);
router.delete('/users/:id', authenticateToken as any, authorizePermission('usuarios', 'delete') as any, UserController.delete as any);

// Roles & Permissions
router.get('/roles', authenticateToken as any, authorizePermission('papeis_permissoes', 'read') as any, RoleController.list as any);
router.post('/roles', authenticateToken as any, authorizePermission('papeis_permissoes', 'create') as any, RoleController.create as any);
router.get('/permissions', authenticateToken as any, authorizePermission('papeis_permissoes', 'read') as any, RoleController.listPermissions as any);
router.put('/roles/:id/permissions', authenticateToken as any, authorizePermission('papeis_permissoes', 'update') as any, RoleController.updatePermissions as any);
router.delete('/roles/:id', authenticateToken as any, authorizePermission('papeis_permissoes', 'delete') as any, RoleController.delete as any);
router.get('/roles/:id/users', authenticateToken as any, authorizePermission('papeis_permissoes', 'read') as any, RoleController.listUsersByRole as any);

// Business Units
router.get('/business-units', authenticateToken as any, authorizePermission('business_units', 'read') as any, BuController.list as any);
router.post('/business-units', authenticateToken as any, authorizePermission('business_units', 'create') as any, BuController.create as any);

// SMTP Configuration
router.get('/settings/smtp', authenticateToken as any, authorizePermission('smtp', 'read') as any, SmtpController.get as any);
router.put('/settings/smtp', authenticateToken as any, authorizePermission('smtp', 'update') as any, SmtpController.update as any);
router.post('/settings/smtp/test', authenticateToken as any, authorizePermission('smtp', 'update') as any, SmtpController.test as any);

// Security & Timeout Settings
router.get('/settings/security', authenticateToken as any, authorizePermission('seguranca', 'read') as any, SecurityController.get as any);
router.put('/settings/security', authenticateToken as any, authorizePermission('seguranca', 'update') as any, SecurityController.update as any);

// LDAP/AD Configuration Settings
router.get('/settings/ldap', authenticateToken as any, authorizePermission('configuracoes_ldap', 'read') as any, LdapController.get as any);
router.put('/settings/ldap', authenticateToken as any, authorizePermission('configuracoes_ldap', 'update') as any, LdapController.update as any);
router.post('/settings/ldap/test', authenticateToken as any, authorizePermission('configuracoes_ldap', 'update') as any, LdapController.test as any);

// Audit Logging Inspection
router.get('/audit-logs', authenticateToken as any, authorizePermission('auditoria', 'read') as any, AuditController.list as any);

// ─── Cadastros Auxiliares de Ativos ─────────────────────────────────────────
const auth = authenticateToken as any;
const activeBu = requireActiveBusinessUnit as any;

// ─── Exportação .xlsx (mesma consulta da listagem; antes das rotas /:id) ──────
router.get('/v1/ativos/export', auth, activeBu, requireOperationalPermission('ativos', 'read') as any, ExportController.ativos as any);
router.get('/v1/clientes/export', auth, activeBu, requireOperationalPermission('clientes', 'read') as any, ExportController.clientes as any);
router.get('/v1/contratos/export', auth, activeBu, requireOperationalPermission('contratos', 'read') as any, ExportController.contratos as any);
router.get('/v1/projetos/export', auth, activeBu, requireOperationalPermission('projetos', 'read') as any, ExportController.projetos as any);
router.get('/v1/base-instalada/export', auth, activeBu, requireOperationalPermission('base_instalada', 'read') as any, ExportController.ciclos as any);

// ─── Importação de ativos por planilha (prévia classificada + gravação das válidas) ─
router.post('/v1/ativos/importar/previa', auth, activeBu, requireOperationalPermission('ativos', 'create') as any, importUpload as any, ImportAtivosController.previa as any);
router.post('/v1/ativos/importar', auth, activeBu, requireOperationalPermission('ativos', 'create') as any, requireOperationalPermission('ativos', 'update') as any, importUpload as any, ImportAtivosController.importar as any);

// ─── Encerramento em lote (prévia do impacto + execução; antes das rotas /:id) ─
router.post('/v1/base-instalada/encerrar-lote/previa', auth, activeBu, requireOperationalPermission('base_instalada', 'update') as any, CicloLoteController.previa as any);
router.post('/v1/base-instalada/encerrar-lote', auth, activeBu, requireOperationalPermission('base_instalada', 'update') as any, CicloLoteController.executar as any);

// ─── Histórico de alterações por registro (mesma permissão de leitura do módulo) ─
for (const [resource, cfg] of Object.entries(HISTORY_RESOURCES) as [HistoryResource, (typeof HISTORY_RESOURCES)[HistoryResource]][]) {
  // "/alteracoes" (não "/historico"): /v1/base-instalada/:id/historico já é o histórico paginado do ciclo.
  router.get(`/v1/${resource}/:id/alteracoes`, auth, activeBu, requireOperationalPermission(cfg.module, 'read') as any, historyHandler(resource) as any);
}

// Fabricantes
router.get('/v1/cadastros/fabricantes', auth, activeBu, requireOperationalPermission('fabricantes', 'read') as any, CadastrosAuxController.listFabricantes as any);
router.get('/v1/cadastros/fabricantes/:id', auth, activeBu, requireOperationalPermission('fabricantes', 'read') as any, CadastrosAuxController.getFabricante as any);
router.post('/v1/cadastros/fabricantes', auth, activeBu, requireOperationalPermission('fabricantes', 'create') as any, CadastrosAuxController.createFabricante as any);
router.put('/v1/cadastros/fabricantes/:id', auth, activeBu, requireOperationalPermission('fabricantes', 'update') as any, CadastrosAuxController.updateFabricante as any);
router.patch('/v1/cadastros/fabricantes/:id', auth, activeBu, requireOperationalPermission('fabricantes', 'update') as any, CadastrosAuxController.updateFabricante as any);
router.delete('/v1/cadastros/fabricantes/:id', auth, activeBu, requireOperationalPermission('fabricantes', 'delete') as any, CadastrosAuxController.deleteFabricante as any);

// Tecnologias
router.get('/v1/cadastros/tecnologias', auth, activeBu, requireOperationalPermission('tecnologias', 'read') as any, CadastrosAuxController.listTecnologias as any);
router.get('/v1/cadastros/tecnologias/:id', auth, activeBu, requireOperationalPermission('tecnologias', 'read') as any, CadastrosAuxController.getTecnologia as any);
router.post('/v1/cadastros/tecnologias', auth, activeBu, requireOperationalPermission('tecnologias', 'create') as any, CadastrosAuxController.createTecnologia as any);
router.put('/v1/cadastros/tecnologias/:id', auth, activeBu, requireOperationalPermission('tecnologias', 'update') as any, CadastrosAuxController.updateTecnologia as any);
router.patch('/v1/cadastros/tecnologias/:id', auth, activeBu, requireOperationalPermission('tecnologias', 'update') as any, CadastrosAuxController.updateTecnologia as any);
router.delete('/v1/cadastros/tecnologias/:id', auth, activeBu, requireOperationalPermission('tecnologias', 'delete') as any, CadastrosAuxController.deleteTecnologia as any);

// Tipos de Ativo
router.get('/v1/cadastros/tipos-ativo', auth, activeBu, requireOperationalPermission('tipos_ativo', 'read') as any, CadastrosAuxController.listTiposAtivo as any);
router.get('/v1/cadastros/tipos-ativo/:id', auth, activeBu, requireOperationalPermission('tipos_ativo', 'read') as any, CadastrosAuxController.getTipoAtivo as any);
router.post('/v1/cadastros/tipos-ativo', auth, activeBu, requireOperationalPermission('tipos_ativo', 'create') as any, CadastrosAuxController.createTipoAtivo as any);
router.put('/v1/cadastros/tipos-ativo/:id', auth, activeBu, requireOperationalPermission('tipos_ativo', 'update') as any, CadastrosAuxController.updateTipoAtivo as any);
router.patch('/v1/cadastros/tipos-ativo/:id', auth, activeBu, requireOperationalPermission('tipos_ativo', 'update') as any, CadastrosAuxController.updateTipoAtivo as any);
router.delete('/v1/cadastros/tipos-ativo/:id', auth, activeBu, requireOperationalPermission('tipos_ativo', 'delete') as any, CadastrosAuxController.deleteTipoAtivo as any);

// Modelos de Ativo
router.get('/v1/cadastros/modelos-ativo', auth, activeBu, requireOperationalPermission('modelos_ativo', 'read') as any, CadastrosAuxController.listModelosAtivo as any);
router.get('/v1/cadastros/modelos-ativo/:id', auth, activeBu, requireOperationalPermission('modelos_ativo', 'read') as any, CadastrosAuxController.getModeloAtivo as any);
router.post('/v1/cadastros/modelos-ativo', auth, activeBu, requireOperationalPermission('modelos_ativo', 'create') as any, CadastrosAuxController.createModeloAtivo as any);
router.put('/v1/cadastros/modelos-ativo/:id', auth, activeBu, requireOperationalPermission('modelos_ativo', 'update') as any, CadastrosAuxController.updateModeloAtivo as any);
router.patch('/v1/cadastros/modelos-ativo/:id', auth, activeBu, requireOperationalPermission('modelos_ativo', 'update') as any, CadastrosAuxController.updateModeloAtivo as any);
router.delete('/v1/cadastros/modelos-ativo/:id', auth, activeBu, requireOperationalPermission('modelos_ativo', 'delete') as any, CadastrosAuxController.deleteModeloAtivo as any);

// ─── Ativos ─────────────────────────────────────────────────────────────────
router.get('/v1/ativos', auth, activeBu, requireOperationalPermission('ativos', 'read') as any, AtivosController.listAtivos as any);
router.get('/v1/ativos/:id', auth, activeBu, requireOperationalPermission('ativos', 'read') as any, AtivosController.getAtivo as any);
router.post('/v1/ativos', auth, activeBu, requireOperationalPermission('ativos', 'create') as any, AtivosController.createAtivo as any);
router.put('/v1/ativos/:id', auth, activeBu, requireOperationalPermission('ativos', 'update') as any, AtivosController.updateAtivo as any);
router.patch('/v1/ativos/:id', auth, activeBu, requireOperationalPermission('ativos', 'update') as any, AtivosController.updateAtivo as any);
router.delete('/v1/ativos/:id', auth, activeBu, requireOperationalPermission('ativos', 'delete') as any, AtivosController.deleteAtivo as any);
router.get('/v1/ativos/:id/dossie', auth, activeBu, requireOperationalPermission('ativos', 'read') as any, requireOperationalPermission('base_instalada', 'read') as any, DossieController.getAtivoDossie as any);

// ─── Projetos ─────────────────────────────────────────────────────────────────
router.get('/v1/projetos', auth, activeBu, requireOperationalPermission('projetos', 'read') as any, ProjetosController.listProjetos as any);
router.get('/v1/projetos/:id/clientes', auth, activeBu, requireOperationalPermission('projetos', 'read') as any, ProjetosController.getProjetoClientes as any);
router.get('/v1/projetos/:id', auth, activeBu, requireOperationalPermission('projetos', 'read') as any, ProjetosController.getProjeto as any);
router.post('/v1/projetos', auth, activeBu, requireOperationalPermission('projetos', 'create') as any, ProjetosController.createProjeto as any);
router.put('/v1/projetos/:id', auth, activeBu, requireOperationalPermission('projetos', 'update') as any, ProjetosController.updateProjeto as any);
router.patch('/v1/projetos/:id', auth, activeBu, requireOperationalPermission('projetos', 'update') as any, ProjetosController.updateProjeto as any);
router.delete('/v1/projetos/:id', auth, activeBu, requireOperationalPermission('projetos', 'delete') as any, ProjetosController.deleteProjeto as any);

// ─── Contratos ────────────────────────────────────────────────────────────────
router.get('/v1/contratos', auth, activeBu, requireOperationalPermission('contratos', 'read') as any, ContratosController.listContratos as any);
router.get('/v1/contratos/:id', auth, activeBu, requireOperationalPermission('contratos', 'read') as any, ContratosController.getContrato as any);
router.post('/v1/contratos', auth, activeBu, requireOperationalPermission('contratos', 'create') as any, ContratosController.createContrato as any);
router.put('/v1/contratos/:id', auth, activeBu, requireOperationalPermission('contratos', 'update') as any, ContratosController.updateContrato as any);
router.patch('/v1/contratos/:id', auth, activeBu, requireOperationalPermission('contratos', 'update') as any, ContratosController.updateContrato as any);
router.delete('/v1/contratos/:id', auth, activeBu, requireOperationalPermission('contratos', 'delete') as any, ContratosController.deleteContrato as any);
router.get('/v1/contratos/:id/dossie', auth, activeBu, requireOperationalPermission('contratos', 'read') as any, requireOperationalPermission('base_instalada', 'read') as any, DossieController.getContratoDossie as any);

// ─── Clientes ────────────────────────────────────────────────────────────────
router.get('/v1/clientes', auth, activeBu, requireOperationalPermission('clientes', 'read') as any, ClientesController.listClientes as any);
router.get('/v1/clientes/:id/projetos', auth, activeBu, requireOperationalPermission('clientes', 'read') as any, ClientesController.listClienteProjetos as any);
router.get('/v1/clientes/:id/contratos', auth, activeBu, requireOperationalPermission('clientes', 'read') as any, ClientesController.listClienteContratos as any);
router.get('/v1/clientes/:id', auth, activeBu, requireOperationalPermission('clientes', 'read') as any, ClientesController.getCliente as any);
router.post('/v1/clientes', auth, activeBu, requireOperationalPermission('clientes', 'create') as any, ClientesController.createCliente as any);
router.post('/v1/clientes/:id/projetos/:projetoId', auth, activeBu, requireOperationalPermission('clientes', 'update') as any, ClientesController.addClienteProjeto as any);
router.post('/v1/clientes/:id/contratos/:contratoId', auth, activeBu, requireOperationalPermission('clientes', 'update') as any, ClientesController.addClienteContrato as any);
router.put('/v1/clientes/:id', auth, activeBu, requireOperationalPermission('clientes', 'update') as any, ClientesController.updateCliente as any);
router.patch('/v1/clientes/:id', auth, activeBu, requireOperationalPermission('clientes', 'update') as any, ClientesController.updateCliente as any);
router.delete('/v1/clientes/:id/projetos/:projetoId', auth, activeBu, requireOperationalPermission('clientes', 'update') as any, ClientesController.removeClienteProjeto as any);
router.delete('/v1/clientes/:id/contratos/:contratoId', auth, activeBu, requireOperationalPermission('clientes', 'update') as any, ClientesController.removeClienteContrato as any);
router.delete('/v1/clientes/:id', auth, activeBu, requireOperationalPermission('clientes', 'delete') as any, ClientesController.deleteCliente as any);

// ─── Base Instalada / Ciclos ─────────────────────────────────────────────────
// ─── Endpoint de leitura/UX por projeto (não substitui endpoints de integração) ──
router.get('/v1/base-instalada/projetos/:projectId/overview', auth, activeBu, requireOperationalPermission('base_instalada', 'read') as any, BaseInstaladaController.getProjectOverview as any);
router.get('/v1/base-instalada/projetos-ativos', auth, activeBu, requireOperationalPermission('base_instalada', 'read') as any, BaseInstaladaController.listProjetosComAtivos as any);
router.get('/v1/base-instalada/ciclos-por-ativo', auth, activeBu, requireOperationalPermission('base_instalada', 'read') as any, BaseInstaladaController.listCiclosPorAtivo as any);
router.get('/v1/base-instalada', auth, activeBu, requireOperationalPermission('base_instalada', 'read') as any, BaseInstaladaController.listCiclos as any);
router.get('/v1/base-instalada/:id/timeline', auth, activeBu, requireOperationalPermission('base_instalada', 'read') as any, BaseInstaladaController.getTimeline as any);
router.get('/v1/base-instalada/:id/danfe',    auth, activeBu, requireOperationalPermission('base_instalada', 'read') as any, DanfeController.getDanfe as any);
router.get('/v1/base-instalada/:id', auth, activeBu, requireOperationalPermission('base_instalada', 'read') as any, BaseInstaladaController.getCiclo as any);
router.post('/v1/base-instalada', auth, activeBu, requireOperationalPermission('base_instalada', 'create') as any, BaseInstaladaController.createCiclo as any);
router.put('/v1/base-instalada/:id', auth, activeBu, requireOperationalPermission('base_instalada', 'update') as any, BaseInstaladaController.updateCiclo as any);
router.patch('/v1/base-instalada/:id', auth, activeBu, requireOperationalPermission('base_instalada', 'update') as any, BaseInstaladaController.updateCiclo as any);
router.post('/v1/base-instalada/:id/encerrar', auth, activeBu, requireOperationalPermission('base_instalada', 'update') as any, BaseInstaladaController.encerrarCiclo as any);
router.post('/v1/base-instalada/:id/transicionar-status', auth, activeBu, requireOperationalPermission('base_instalada', 'update') as any, TransicaoController.transicionarStatus as any);
router.get('/v1/base-instalada/:id/proximas-transicoes',  auth, activeBu, requireOperationalPermission('base_instalada', 'read')   as any, TransicaoController.getProximasTransicoes as any);
router.get('/v1/base-instalada/:id/status-history',       auth, activeBu, requireOperationalPermission('base_instalada', 'read')   as any, TransicaoController.getStatusHistory as any);
router.delete('/v1/base-instalada/:id', auth, activeBu, requireOperationalPermission('base_instalada', 'delete') as any, BaseInstaladaController.deleteCiclo as any);

// ─── DANFE — geração de PDF e parse de XML NF-e ──────────────────────────────
router.post('/v1/danfe/parse',   auth, activeBu, DanfeController.parseNfe    as any);
router.post('/v1/danfe/preview', auth, activeBu, DanfeController.previewDanfe as any);

// --- Dashboard ---
router.get('/v1/dashboard/base-instalada', auth, activeBu, requireOperationalPermission('dashboard', 'read') as any, DashboardController.getDashboard as any);

// ─── Home — central operacional (autenticado, requer BU ativa) ───────────────
router.get('/v1/home', auth, activeBu, HomeController.get as any);

// ─── Favorites — favoritos de menu do usuário ────────────────────────────────
router.get('/v1/favorites',         auth, activeBu, FavoritesController.list   as any);
router.post('/v1/favorites/toggle', auth, activeBu, FavoritesController.toggle as any);
router.delete('/v1/favorites/:id',  auth, activeBu, FavoritesController.remove as any);

// ─── Admin — gestão de acesso de usuários (autenticado, requer usuarios) ──────
router.get('/v1/admin/users/:userId/access', auth, authorizePermission('usuarios', 'read') as any, UserController.getAccess as any);
router.put('/v1/admin/users/:userId/access', auth, authorizePermission('usuarios', 'update') as any, UserController.updateAccess as any);
router.get('/v1/admin/projects-by-bu/:buId', auth, authorizePermission('usuarios', 'read') as any, UserController.getProjectsByBu as any);

// ─── Admin — gestão de aprovações (autenticado, requer aprovacao_usuarios) ─────
router.get('/v1/admin/approval/pending',                   auth, authorizePermission('aprovacao_usuarios', 'read')   as any, ApprovalController.listPending          as any);
router.get('/v1/admin/approval/pending/:userId',           auth, authorizePermission('aprovacao_usuarios', 'read')   as any, ApprovalController.getPendingDetail      as any);
router.post('/v1/admin/approval/:userId/approve',          auth, authorizePermission('aprovacao_usuarios', 'update') as any, ApprovalController.adminApprove          as any);
router.post('/v1/admin/approval/:userId/approve-full',     auth, authorizePermission('aprovacao_usuarios', 'update') as any, ApprovalController.approveWithFullAccess  as any);
router.post('/v1/admin/approval/:userId/reject',           auth, authorizePermission('aprovacao_usuarios', 'update') as any, ApprovalController.adminReject            as any);

// ─── Base Instalada — histórico paginado ──────────────────────────────────────
router.get('/v1/base-instalada/:id/historico', auth, activeBu, requireOperationalPermission('base_instalada', 'read') as any, BaseInstaladaController.getHistorico as any);

// ─── Filiais ─────────────────────────────────────────────────────────────────
router.get('/v1/filiais',          auth, activeBu, requireOperationalPermission('filiais', 'read')   as any, FiliaisController.list     as any);
router.get('/v1/filiais/:id',      auth, activeBu, requireOperationalPermission('filiais', 'read')   as any, FiliaisController.getById  as any);
router.post('/v1/filiais',         auth, activeBu, requireOperationalPermission('filiais', 'create') as any, FiliaisController.create   as any);
router.put('/v1/filiais/:id',      auth, activeBu, requireOperationalPermission('filiais', 'update') as any, FiliaisController.update   as any);
router.patch('/v1/filiais/:id',    auth, activeBu, requireOperationalPermission('filiais', 'update') as any, FiliaisController.update   as any);
router.delete('/v1/filiais/:id',   auth, activeBu, requireOperationalPermission('filiais', 'delete') as any, FiliaisController.remove   as any);

// ─── Ciclo Attachments ────────────────────────────────────────────────────────
router.post('/v1/base-instalada/:cicloId/attachments',               auth, activeBu, requireOperationalPermission('base_instalada', 'update') as any, uploadMiddleware as any, AttachmentsController.upload   as any);
router.get('/v1/base-instalada/:cicloId/attachments',                auth, activeBu, requireOperationalPermission('base_instalada', 'read')   as any, AttachmentsController.list     as any);
router.get('/v1/base-instalada/:cicloId/attachments/:id/download',   auth, activeBu, requireOperationalPermission('base_instalada', 'read')   as any, AttachmentsController.download as any);
router.delete('/v1/base-instalada/:cicloId/attachments/:id',         auth, activeBu, requireOperationalPermission('base_instalada', 'update') as any, AttachmentsController.remove   as any);

// ─── Localidades ─────────────────────────────────────────────────────────────
router.get('/v1/localidades',      auth, activeBu, requireOperationalPermission('localidades', 'read')   as any, LocalidadesController.list   as any);
router.get('/v1/localidades/:id',  auth, activeBu, requireOperationalPermission('localidades', 'read')   as any, LocalidadesController.getById as any);
router.post('/v1/localidades',     auth, activeBu, requireOperationalPermission('localidades', 'create') as any, LocalidadesController.create  as any);
router.put('/v1/localidades/:id',  auth, activeBu, requireOperationalPermission('localidades', 'update') as any, LocalidadesController.update  as any);
router.patch('/v1/localidades/:id',auth, activeBu, requireOperationalPermission('localidades', 'update') as any, LocalidadesController.update  as any);
router.delete('/v1/localidades/:id',auth,activeBu, requireOperationalPermission('localidades', 'delete') as any, LocalidadesController.remove  as any);

// ─── Domain Events — eventos internos de negócio ─────────────────────────────
router.get('/v1/domain-events',                          auth, activeBu, requireOperationalPermission('eventos_dominio', 'read') as any, DomainEventsController.list         as any);
router.get('/v1/domain-events/:id(\\d+)',                auth, activeBu, requireOperationalPermission('eventos_dominio', 'read') as any, DomainEventsController.getById      as any);
router.get('/v1/domain-events/entity/:aggregateType/:aggregateId', auth, activeBu, requireOperationalPermission('eventos_dominio', 'read') as any, DomainEventsController.getByAggregate as any);

// ─── Lookups — autocomplete leve ─────────────────────────────────────────────
router.get('/v1/lookups/ativos',             auth, activeBu, requireOperationalPermission('ativos',       'read') as any, LookupController.ativos             as any);
router.get('/v1/lookups/clientes',           auth, activeBu, requireOperationalPermission('clientes',     'read') as any, LookupController.clientes           as any);
router.get('/v1/lookups/projetos',           auth, activeBu, requireOperationalPermission('projetos',     'read') as any, LookupController.projetos           as any);
router.get('/v1/lookups/contratos',          auth, activeBu, requireOperationalPermission('contratos',    'read') as any, LookupController.contratos          as any);
router.get('/v1/lookups/modelos-ativo',      auth, activeBu, requireOperationalPermission('modelos_ativo','read') as any, LookupController.modelosAtivo      as any);
router.get('/v1/lookups/fabricantes',        auth, activeBu, requireOperationalPermission('ativos',       'read') as any, LookupController.fabricantes        as any);
router.get('/v1/lookups/tecnologias',        auth, activeBu, requireOperationalPermission('ativos',       'read') as any, LookupController.tecnologias        as any);
router.get('/v1/lookups/tipos-ativo',        auth, activeBu, requireOperationalPermission('ativos',       'read') as any, LookupController.tiposAtivo         as any);
router.get('/v1/lookups/localidades',               auth, activeBu, requireOperationalPermission('localidades',   'read') as any, LookupController.localidades          as any);
router.get('/v1/lookups/ciclos-substituiveis',      auth, activeBu, requireOperationalPermission('base_instalada','read') as any, LookupController.ciclosSubstituiveis as any);
router.get('/v1/lookups/filiais',            auth, activeBu, requireOperationalPermission('filiais',       'read') as any, LookupController.filiais            as any);
router.get('/v1/lookups/areas',              auth, LookupController.areas              as any);
router.get('/v1/lookups/cargos',             auth, LookupController.cargos             as any);
router.get('/v1/lookups/departamentos',      auth, LookupController.departamentos       as any);

// ─── Integrações — Escopo Contratado ─────────────────────────────────────────
router.post('/v1/integracoes/escopo-contratado',                  auth, activeBu, requireOperationalPermission('integracoes', 'create') as any, IntegracoesController.receberEscopoContratado as any);
router.get('/v1/integracoes/importacoes',                         auth, activeBu, requireOperationalPermission('integracoes', 'read')   as any, IntegracoesController.listImports             as any);
router.get('/v1/integracoes/importacoes/:id',                     auth, activeBu, requireOperationalPermission('integracoes', 'read')   as any, IntegracoesController.getImport               as any);
router.get('/v1/integracoes/importacoes/:id/diagnostico',         auth, activeBu, requireOperationalPermission('integracoes', 'read')   as any, IntegracoesController.getDiagnostico           as any);
router.post('/v1/integracoes/importacoes/:id/reparar',            auth, activeBu, requireOperationalPermission('integracoes', 'create') as any, IntegracoesController.repararImportacao         as any);
router.get('/v1/integracoes/escopo-contratado/itens',             auth, activeBu, requireOperationalPermission('integracoes', 'read')   as any, IntegracoesController.listEscopoItens         as any);

// ─── Webhooks — dispatcher administrativo ────────────────────────────────────
// Subscriptions
router.get('/v1/webhooks/subscriptions',                       auth, activeBu, requireOperationalPermission('webhook_events', 'read')   as any, WebhookController.listSubscriptions   as any);
router.post('/v1/webhooks/subscriptions',                      auth, activeBu, requireOperationalPermission('webhook_events', 'create') as any, WebhookController.createSubscription  as any);
router.get('/v1/webhooks/subscriptions/:id',                   auth, activeBu, requireOperationalPermission('webhook_events', 'read')   as any, WebhookController.getSubscription    as any);
router.put('/v1/webhooks/subscriptions/:id',                   auth, activeBu, requireOperationalPermission('webhook_events', 'update') as any, WebhookController.updateSubscription  as any);
router.patch('/v1/webhooks/subscriptions/:id/toggle',          auth, activeBu, requireOperationalPermission('webhook_events', 'update') as any, WebhookController.toggleSubscription  as any);
router.delete('/v1/webhooks/subscriptions/:id',                auth, activeBu, requireOperationalPermission('webhook_events', 'delete') as any, WebhookController.deleteSubscription  as any);
// Deliveries
router.get('/v1/webhooks/deliveries',                          auth, activeBu, requireOperationalPermission('webhook_events', 'read')   as any, WebhookController.listDeliveries      as any);
router.get('/v1/webhooks/deliveries/:id',                      auth, activeBu, requireOperationalPermission('webhook_events', 'read')   as any, WebhookController.getDelivery         as any);
router.post('/v1/webhooks/deliveries/:id/retry',               auth, activeBu, requireOperationalPermission('webhook_events', 'update') as any, WebhookController.retryDelivery       as any);
router.post('/v1/webhooks/deliveries/:id/cancel',              auth, activeBu, requireOperationalPermission('webhook_events', 'update') as any, WebhookController.cancelDelivery      as any);
// Health
router.get('/v1/webhooks/health',                              auth, activeBu, requireOperationalPermission('webhook_events', 'read')   as any, WebhookController.getHealth            as any);
// Event catalog (drives the "Tipo de Evento" picker on the subscription form)
router.get('/v1/webhooks/event-catalog',                       auth, activeBu, requireOperationalPermission('webhook_events', 'read')   as any, WebhookController.getEventCatalog      as any);

export default router;
